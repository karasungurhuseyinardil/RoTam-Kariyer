using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed record SavedSearchInput(string? Name, JobSearchCriteria? Criteria, EmailFrequency EmailFrequency);
public sealed record UnsubscribeInput(string? Token);

public static class SavedSearchEndpoints
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static IResult Problem(int status, string message) => Results.Problem(message, statusCode: status);

    public static string EmailFeature(EmailFrequency frequency) => frequency switch
    {
        EmailFrequency.Instant => "email_instant", EmailFrequency.Daily => "email_daily", _ => "email_weekly"
    };

    private static object View(SavedSearch s) => new
    {
        s.Id, s.Name, criteria = JsonSerializer.Deserialize<JobSearchCriteria>(s.Criteria, Json), s.EmailFrequency, s.CreatedAt, s.LastCheckedAt
    };

    /// <summary>Geçerliyse null, değilse kullanıcıya dönecek yanıt.</summary>
    private static async Task<IResult?> Check(SavedSearchInput input, ClaimsPrincipal user, PlanLimits limits, CancellationToken ct)
    {
        if (input.Name?.Trim() is not { Length: >= 2 and <= 100 } || !Enum.IsDefined(input.EmailFrequency)) return Problem(400, "Aramaya 2–100 karakterlik bir ad ver.");
        if (input.Criteria is null || !input.Criteria.IsValid || input.Criteria.Clean().IsEmpty) return Problem(400, "En az bir geçerli filtre seç.");
        if (input.Criteria.Clean().NeedsAdvanced && !(await limits.Get(user, "advanced_filters", false, ct)).Allowed)
            return Problem(403, "Bu filtreler üyeliğinde açık değil.");
        if (input.EmailFrequency != EmailFrequency.None && !(await limits.Get(user, EmailFeature(input.EmailFrequency), false, ct)).Allowed)
            return Problem(403, "Seçtiğin e-posta sıklığı üyeliğinde açık değil.");
        return null;
    }

    public static void MapSavedSearches(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/me/saved-searches").RequireAuthorization("SavedSearches");
        group.MapGet("", async (ClaimsPrincipal user, CareerDbContext db, PlanLimits limits, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var rows = await db.SavedSearches.AsNoTracking().Where(s => s.UserId == uid).OrderByDescending(s => s.CreatedAt).ToListAsync(ct);
            var frequencies = new List<EmailFrequency> { EmailFrequency.None };
            foreach (var f in new[] { EmailFrequency.Weekly, EmailFrequency.Daily, EmailFrequency.Instant })
                if ((await limits.Get(user, EmailFeature(f), false, ct)).Allowed) frequencies.Add(f);
            return Results.Ok(new { items = rows.Select(View), limit = (await limits.Get(user, PlanCatalog.SavedSearches, false, ct)).Max, frequencies });
        });
        group.MapPost("", async (SavedSearchInput input, ClaimsPrincipal user, CareerDbContext db, PlanLimits limits, CancellationToken ct) =>
        {
            if (await Check(input, user, limits, ct) is { } error) return error;
            var uid = user.UserId();
            var limit = await limits.Get(user, PlanCatalog.SavedSearches, false, ct);
            if (limit.Max is int max && await db.SavedSearches.CountAsync(s => s.UserId == uid, ct) >= max)
                return Problem(403, $"Üyeliğinle en fazla {max} arama kaydedebilirsin.");
            var row = new SavedSearch { UserId = uid, Name = input.Name!.Trim(), Criteria = JsonSerializer.Serialize(input.Criteria!.Clean(), Json), EmailFrequency = input.EmailFrequency };
            db.SavedSearches.Add(row);
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/v1/me/saved-searches/" + row.Id, View(row));
        });
        group.MapPut("/{id:guid}", async (Guid id, SavedSearchInput input, ClaimsPrincipal user, CareerDbContext db, PlanLimits limits, CancellationToken ct) =>
        {
            var row = await db.SavedSearches.SingleOrDefaultAsync(s => s.Id == id && s.UserId == user.UserId(), ct);
            if (row is null) return Results.NotFound();
            if (await Check(input, user, limits, ct) is { } error) return error;
            row.Name = input.Name!.Trim(); row.EmailFrequency = input.EmailFrequency; row.Criteria = JsonSerializer.Serialize(input.Criteria!.Clean(), Json);
            await db.SaveChangesAsync(ct);
            return Results.Ok(View(row));
        });
        // Üyeliği biten kullanıcı da kaydını silebilmelidir.
        app.MapDelete("/api/v1/me/saved-searches/{id:guid}", async (Guid id, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
            await db.SavedSearches.Where(s => s.Id == id && s.UserId == user.UserId()).ExecuteDeleteAsync(ct) == 0 ? Results.NotFound() : Results.NoContent())
            .RequireAuthorization();

        // Bağlantıyı açan sayfa POST gönderir; e-posta tarayıcılarının bağlantıyı önden açması tercihi değiştirmez.
        app.MapPost("/api/v1/email/unsubscribe", async (UnsubscribeInput input, CareerDbContext db, IDataProtectionProvider protection, CancellationToken ct) =>
        {
            Guid uid;
            try { uid = Guid.Parse(protection.CreateProtector(JobAlertWorker.UnsubscribePurpose).Unprotect(input.Token ?? "")); }
            catch (Exception e) when (e is CryptographicException or FormatException) { return Problem(400, "Bağlantı geçersiz."); }
            await db.SavedSearches.Where(s => s.UserId == uid).ExecuteUpdateAsync(s => s.SetProperty(x => x.EmailFrequency, EmailFrequency.None), ct);
            return Results.NoContent();
        }).RequireRateLimiting("auth");
    }
}

/// <summary>Kayıtlı aramalara uyan yeni ilanları bulur, uygulama içinde bildirir ve seçilen sıklıkta e-posta gönderir.</summary>
public sealed class JobAlertWorker(CareerDbContext db, PlanLimits limits, VerificationMailer mail, IDataProtectionProvider protection,
    IConfiguration config, ILogger<JobAlertWorker> log)
{
    public const string UnsubscribePurpose = "job-alert-unsubscribe";
    private const int MaxPerSearch = 50, MaxPerMail = 20, MaxAgeDays = 7;

    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 1)]
    public async Task Run(CancellationToken ct)
    {
        await FindMatches(ct);
        await SendMails(EmailFrequency.Instant, ct);
    }

    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 1)]
    public Task SendDigest(EmailFrequency frequency, CancellationToken ct) => SendMails(frequency, ct);

    private async Task FindMatches(CancellationToken ct)
    {
        // Sık bildirim isteyen arama önce gelir: ilan iki aramaya da uyuyorsa daha hızlı olan geçerlidir.
        var searches = await db.SavedSearches.AsNoTracking().ToListAsync(ct);
        foreach (var user in searches.GroupBy(s => s.UserId))
        {
            ct.ThrowIfCancellationRequested();
            if (!(await limits.Get(user.Key, PlanCatalog.SavedSearches, false, ct)).Allowed) continue;
            var advanced = (await limits.Get(user.Key, "advanced_filters", false, ct)).Allowed;
            foreach (var search in user.OrderBy(s => s.EmailFrequency == EmailFrequency.None ? 9 : (int)s.EmailFrequency))
            {
                var criteria = JsonSerializer.Deserialize<JobSearchCriteria>(search.Criteria, SavedSearchEndpoints.Json)!;
                if (criteria.NeedsAdvanced && !advanced) continue;
                // Yurt dışı ilanı yalnızca açıkça isteyene gider.
                criteria = criteria with { InTurkey = criteria.InTurkey ?? true };
                var now = DateTime.UtcNow;
                // Bir saatlik örtüşme, o sırada kaydedilmekte olan ilanı kaçırmamak içindir; JobAlerts tekrarını engeller.
                var from = search.LastCheckedAt.AddHours(-1) > search.CreatedAt ? search.LastCheckedAt.AddHours(-1) : search.CreatedAt;
                // Yeni eklenen bir kaynağın eski ilanları "yeni ilan" diye bildirilmez.
                var recent = now.AddDays(-MaxAgeDays);
                var jobs = await db.OpenJobs(now).Where(j => j.FirstSeenAt > from && j.PublishedAt > recent).Search(db, criteria, now)
                    .OrderByDescending(j => j.PublishedAt).Take(MaxPerSearch).Select(j => new { j.Id, j.Title, j.Company, j.Location }).ToListAsync(ct);
                foreach (var job in jobs)
                {
                    var added = await db.Database.ExecuteSqlInterpolatedAsync($@"
                        INSERT INTO ""JobAlerts"" (""UserId"", ""JobId"", ""SavedSearchId"", ""CreatedAt"") VALUES ({user.Key}, {job.Id}, {search.Id}, {now})
                        ON CONFLICT DO NOTHING", ct);
                    if (added == 0) continue;
                    var title = "Yeni ilan · " + job.Title; var body = $"{job.Company}, {job.Location}. “{search.Name}” aramana uyuyor.";
                    await db.Database.ExecuteSqlInterpolatedAsync($@"
                        INSERT INTO ""Notifications"" (""Id"", ""UserId"", ""Kind"", ""ReferenceId"", ""Title"", ""Body"", ""CreatedAt"")
                        VALUES ({Guid.NewGuid()}, {user.Key}, {"job"}, {job.Id}, {title}, {body}, {now})
                        ON CONFLICT (""UserId"", ""Kind"", ""ReferenceId"") DO NOTHING", ct);
                }
                await db.SavedSearches.Where(s => s.Id == search.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastCheckedAt, now), ct);
            }
        }
    }

    private async Task SendMails(EmailFrequency frequency, CancellationToken ct)
    {
        if (!mail.Configured) return;
        var now = DateTime.UtcNow; var oldest = now.AddDays(-8);
        var pending = db.JobAlerts.Where(a => a.EmailedAt == null && a.CreatedAt > oldest
            && db.SavedSearches.Any(s => s.Id == a.SavedSearchId && s.EmailFrequency == frequency));
        foreach (var uid in await pending.Select(a => a.UserId).Distinct().ToListAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (!(await limits.Get(uid, PlanCatalog.SavedSearches, false, ct)).Allowed
                || !(await limits.Get(uid, SavedSearchEndpoints.EmailFeature(frequency), false, ct)).Allowed) continue;
            var email = await db.Users.Where(u => u.Id == uid && u.EmailConfirmed).Select(u => u.Email).SingleOrDefaultAsync(ct);
            if (email is null) continue;
            var ids = await pending.Where(a => a.UserId == uid).Select(a => a.JobId).ToArrayAsync(ct);
            var jobs = await db.OpenJobs(now).Where(j => ids.Contains(j.Id)).OrderByDescending(j => j.PublishedAt)
                .Select(j => new { j.Id, j.Title, j.Company, j.Location }).ToListAsync(ct);
            // Önce işaretlenir: süreç gönderimden sonra kesilirse aynı ilan ikinci kez gitmez.
            var claimed = db.JobAlerts.Where(a => a.UserId == uid && ids.Contains(a.JobId));
            await claimed.ExecuteUpdateAsync(s => s.SetProperty(a => a.EmailedAt, now), ct);
            if (jobs.Count == 0) continue;
            var site = config["Client:BaseUrl"]!.TrimEnd('/');
            var lines = jobs.Take(MaxPerMail).Select(j => $"• {j.Title}\n  {j.Company}, {j.Location}\n  {site}/ilanlar/ozel/{j.Id}");
            var more = jobs.Count > MaxPerMail ? $"\n\nve {jobs.Count - MaxPerMail} ilan daha: {site}/panel/bildirimler" : "";
            var token = Uri.EscapeDataString(protection.CreateProtector(UnsubscribePurpose).Protect(uid.ToString()));
            var body = $"Kayıtlı aramalarına uyan {jobs.Count} yeni ilan var.\n\n{string.Join("\n\n", lines)}{more}\n\n"
                + $"Sıklığı değiştir: {site}/panel/kayitli-aramalar\nİlan e-postalarını kapat: {site}/e-posta-tercihi?token={token}\n";
            try { await mail.SendText(email, $"{jobs.Count} yeni ilan · RoTam Kariyer", body); }
            catch (Exception e) when (e is InvalidOperationException or HttpRequestException or System.Net.Mail.SmtpException or TaskCanceledException)
            {
                log.LogWarning("İlan e-postası gönderilemedi ({Reason}); sonraki çalışmada yeniden denenecek.", e.GetType().Name);
                await claimed.ExecuteUpdateAsync(s => s.SetProperty(a => a.EmailedAt, (DateTime?)null), CancellationToken.None);
            }
        }
    }
}

public sealed class JobHubWorker(JobHubSync sync, ILogger<JobHubWorker> log)
{
    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 0)]
    public async Task Run(CancellationToken ct)
    {
        try { await sync.Run(ct); }
        // Servis kapalıyken eldeki ilanlar yayında kalır; görev bir sonraki turda yeniden dener.
        catch (JobHubException e) { log.LogWarning("İlan servisi eşitlemesi yapılamadı: {Reason}", e.Message); }
    }
}
