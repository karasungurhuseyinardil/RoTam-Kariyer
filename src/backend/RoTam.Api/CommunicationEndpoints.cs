using System.Security.Cryptography;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed record LinkWhatsAppInput(bool Consent);
public sealed record NotificationSettings(bool JobAlerts);

public static class CommunicationRules
{
    public static string HashChallenge(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    public static bool InWindow(DateTime received, DateTime now) => WhatsAppProtocol.InWindow(received, now);
    public static bool IsReady(IWhatsAppSender sender, SecretBox box, IConfiguration config) =>
        sender.IsConfigured && box.IsConfigured && WhatsAppProtocol.ValidPhone(config["WhatsApp:BusinessNumber"])
        && config.GetValue("Jobs:Enabled", true);
    public static Task<bool> HasFeature(CareerDbContext db, Guid user, string feature, DateTime now, CancellationToken ct) =>
        db.Subscriptions.AnyAsync(s => s.UserId == user && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
            && s.StartDate <= now && s.EndDate > now && db.Features.Any(f => f.PlanId == s.PlanId && f.Feature == feature), ct);
}

public static class CommunicationEndpoints
{
    private static IResult Error(int status, string message) => Results.Problem(message, statusCode: status);
    public static void MapCommunications(this WebApplication app)
    {
        var me = app.MapGroup("/api/v1/me").RequireAuthorization().RequireRateLimiting("communications");
        me.MapGet("/whatsapp", async (ClaimsPrincipal user, CareerDbContext db, IWhatsAppSender sender, SecretBox box,
            IConfiguration config, CancellationToken ct) =>
        {
            var account = await db.WhatsAppAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == user.UserId(), ct);
            var number = config["WhatsApp:BusinessNumber"];
            return Results.Ok(new { configured = CommunicationRules.IsReady(sender, box, config),
                businessNumber = WhatsAppProtocol.ValidPhone(number) ? number : null, linked = account?.VerifiedAt != null,
                pending = account?.ChallengeExpiresAt > DateTime.UtcNow });
        });
        me.MapPost("/whatsapp/link", async (LinkWhatsAppInput input, ClaimsPrincipal user, CareerDbContext db, SecretBox box,
            IWhatsAppSender sender, IConfiguration config, CancellationToken ct) =>
        {
            if (!input.Consent) return Error(400, "WhatsApp bağlantısı için onay gerekli.");
            if (!box.IsConfigured || !sender.IsConfigured || !config.GetValue("Jobs:Enabled", true)
                || !WhatsAppProtocol.ValidPhone(config["WhatsApp:BusinessNumber"]))
                return Error(503, "WhatsApp bağlantısı yapılandırılmadı.");
            var uid = user.UserId();
            var account = await db.WhatsAppAccounts.SingleOrDefaultAsync(a => a.UserId == uid, ct);
            if (account?.VerifiedAt != null) return Error(409, "Önce mevcut WhatsApp bağlantısını kaldırın.");
            if (account is null) { account = new WhatsAppAccount { UserId = uid }; db.WhatsAppAccounts.Add(account); }
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            account.ChallengeHash = CommunicationRules.HashChallenge(code);
            account.ChallengeExpiresAt = DateTime.UtcNow.AddMinutes(10); account.OptedIn = true;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "ROTAM " + code, expiresAt = account.ChallengeExpiresAt,
                businessNumber = config["WhatsApp:BusinessNumber"] });
        }).RequireAuthorization("WhatsAppAccess");
        me.MapDelete("/whatsapp", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            await db.WhatsAppAccounts.Where(a => a.UserId == user.UserId()).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });
        me.MapGet("/notification-preferences", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
            Results.Ok(new { jobAlerts = await db.NotificationPreferences.Where(p => p.UserId == user.UserId())
                .Select(p => p.JobAlerts).SingleOrDefaultAsync(ct) }));
        me.MapPut("/notification-preferences", async (NotificationSettings input, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var uid = user.UserId();
            if (input.JobAlerts && !await CommunicationRules.HasFeature(db, uid, "notifications", DateTime.UtcNow, ct))
                return Error(403, "Bu bildirimler için ilgili aktif üyelik gerekiyor.");
            var pref = await db.NotificationPreferences.SingleOrDefaultAsync(p => p.UserId == uid, ct);
            if (pref is null) { pref = new NotificationPreference { UserId = uid }; db.NotificationPreferences.Add(pref); }
            pref.JobAlerts = input.JobAlerts; await db.SaveChangesAsync(ct); return Results.NoContent();
        });
        me.MapGet("/notifications", async (ClaimsPrincipal user, CareerDbContext db, int? page, CancellationToken ct) =>
        {
            if (page is < 1 or > 1000) return Error(400, "Sayfa numarası geçersiz.");
            return Results.Ok(await db.Notifications.AsNoTracking().Where(n => n.UserId == user.UserId())
                .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Skip(((page ?? 1) - 1) * 20).Take(20)
                .Select(n => new { n.Id, n.Kind, n.ReferenceId, n.Title, n.Body, n.CreatedAt, n.ReadAt }).ToListAsync(ct));
        });
        me.MapPatch("/notifications/{id:guid}", async (Guid id, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var changed = await db.Notifications.Where(n => n.Id == id && n.UserId == user.UserId() && n.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTime.UtcNow), ct);
            return changed == 0 ? Results.NotFound() : Results.NoContent();
        });
        var hook = app.MapGroup("/webhooks/whatsapp").RequireRateLimiting("whatsapp-hook");
        hook.MapGet("", (HttpRequest request, IConfiguration config) =>
        {
            var expected = config["WhatsApp:VerifyToken"];
            var supplied = request.Query["hub.verify_token"].ToString();
            if (string.IsNullOrWhiteSpace(expected) || request.Query["hub.mode"] != "subscribe"
                || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
                    SHA256.HashData(Encoding.UTF8.GetBytes(supplied)))) return Results.StatusCode(403);
            var challenge = request.Query["hub.challenge"].ToString();
            return challenge.Length is > 0 and <= 200 ? Results.Text(challenge) : Results.BadRequest();
        });
        hook.MapPost("", Receive);
    }

    private static async Task<IResult> Receive(HttpRequest request, IConfiguration config, IWhatsAppSender sender,
        CareerDbContext db, SecretBox box, CancellationToken ct)
    {
        if (!sender.IsConfigured || !box.IsConfigured || !config.GetValue("Jobs:Enabled", true))
            return Error(503, "WhatsApp hizmeti yapılandırılmadı.");
        const int max = 256 * 1024;
        if (request.ContentLength > max) return Results.StatusCode(413);
        using var stream = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            var n = await request.Body.ReadAsync(buffer, ct);
            if (n == 0) break;
            if (stream.Length + n > max) return Results.StatusCode(413);
            stream.Write(buffer, 0, n);
        }
        var body = stream.ToArray();
        if (!WhatsAppProtocol.ValidSignature(body, request.Headers["X-Hub-Signature-256"].ToString(), config["WhatsApp:AppSecret"] ?? ""))
            return Results.StatusCode(403);
        IReadOnlyList<IncomingWhatsApp> messages;
        try { messages = WhatsAppProtocol.Parse(body, config["WhatsApp:PhoneNumberId"]!); }
        catch (JsonException) { return Results.BadRequest(); }
        foreach (var incoming in messages)
            await Store(incoming, db, box, ct);
        return Results.Ok();
    }

    private static async Task Store(IncomingWhatsApp incoming, CareerDbContext db, SecretBox box, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (!CommunicationRules.InWindow(incoming.ReceivedAt, now)) return;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Webhook tekrarlarını ve eşzamanlı bağlantı isteklerini tek işlemde sırala.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(734215901::bigint)", ct);
        if (await db.WhatsAppMessages.AnyAsync(m => m.MetaId == incoming.Id, ct)) { await tx.CommitAsync(ct); return; }
        var phoneHash = box.Fingerprint(incoming.Phone, "whatsapp-phone");
        var account = await db.WhatsAppAccounts.SingleOrDefaultAsync(a => a.PhoneHash == phoneHash && a.OptedIn, ct);
        var link = false;
        if (account is not null && incoming.Text.StartsWith("ROTAM ", StringComparison.Ordinal))
        { await tx.CommitAsync(ct); return; }
        if (account is null && incoming.Text.StartsWith("ROTAM ", StringComparison.Ordinal) && incoming.Text.Length == 38)
        {
            var hash = CommunicationRules.HashChallenge(incoming.Text[6..]);
            account = await db.WhatsAppAccounts.SingleOrDefaultAsync(a => a.ChallengeHash == hash && a.OptedIn
                && a.ChallengeExpiresAt > now && a.VerifiedAt == null, ct);
            if (account is not null && await CommunicationRules.HasFeature(db, account.UserId, "whatsapp", now, ct))
            {
                account.PhoneHash = phoneHash; account.Phone = box.SealText(incoming.Phone, $"whatsapp-phone:{account.UserId}");
                account.VerifiedAt = now; account.ChallengeHash = null; account.ChallengeExpiresAt = null; link = true;
            }
            else account = null;
        }
        if (account?.VerifiedAt is null) { await tx.CommitAsync(ct); return; }
        if (incoming.Text.Trim().ToUpperInvariant() is "DUR" or "STOP" && !link)
        {
            await db.WhatsAppAccounts.Where(a => a.UserId == account.UserId).ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct); return;
        }
        if (await db.WhatsAppMessages.CountAsync(m => m.UserId == account.UserId && m.CreatedAt > now.AddMinutes(-1), ct) >= 10)
        { await tx.CommitAsync(ct); return; }
        var row = new WhatsAppMessage { UserId = account.UserId, MetaId = incoming.Id,
            ReceivedAt = incoming.ReceivedAt > now ? now : incoming.ReceivedAt,
            IsLinkConfirmation = link, Status = InboxStatus.Pending };
        row.Content = box.SealText(link ? "" : incoming.Text, $"whatsapp-in:{row.Id}");
        db.WhatsAppMessages.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
