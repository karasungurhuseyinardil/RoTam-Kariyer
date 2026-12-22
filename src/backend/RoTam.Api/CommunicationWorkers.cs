using Hangfire;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed class WhatsAppDispatcher(CareerDbContext db, IBackgroundJobClient jobs)
{
    [DisableConcurrentExecution(55)]
    public async Task Run(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await db.WhatsAppMessages.Where(m => m.Status == InboxStatus.Sending && m.LeaseUntil < now)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, InboxStatus.Uncertain), ct);
        var ids = await db.WhatsAppMessages.AsNoTracking().Where(m => m.Status == InboxStatus.Ready
            || (m.Status == InboxStatus.Pending || m.Status == InboxStatus.Processing) && (m.LeaseUntil == null || m.LeaseUntil <= now))
            .OrderBy(m => m.CreatedAt).Select(m => m.Id).Take(100).ToListAsync(ct);
        foreach (var id in ids) jobs.Enqueue<WhatsAppWorker>(w => w.Run(id, CancellationToken.None));
    }
}

public sealed class WhatsAppWorker(CareerDbContext db, SecretBox box, IWhatsAppSender sender,
    IAiProvider provider, AiGateway gateway, IConfiguration config, ILogger<WhatsAppWorker> log)
{
    private static string IncomingPurpose(Guid id) => $"whatsapp-in:{id}";
    private static string ReplyPurpose(Guid id) => $"whatsapp-reply:{id}";
    private string SupportText()
    {
        var url = config["WhatsApp:SupportUrl"];
        var link = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.AbsoluteUri.Length <= 300
            && uri.Scheme == "https" && string.IsNullOrEmpty(uri.UserInfo)
            ? " Destek: " + uri.AbsoluteUri : "";
        return "Üyeliğini ve AI izinlerini RoTam Kariyer panelinden kontrol edebilirsin." + link;
    }

    [AutomaticRetry(Attempts = 0)]
    public async Task Run(Guid id, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var lease = Guid.NewGuid();
        var claimed = await db.WhatsAppMessages.Where(m => m.Id == id
            && (m.Status == InboxStatus.Pending || m.Status == InboxStatus.Processing)
            && (m.LeaseUntil == null || m.LeaseUntil <= now))
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, InboxStatus.Processing)
                .SetProperty(m => m.LeaseId, lease).SetProperty(m => m.LeaseUntil, now.AddMinutes(3))
                .SetProperty(m => m.Attempts, m => m.Attempts + 1), ct);
        if (claimed == 1)
        {
            var row = await db.WhatsAppMessages.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, ct);
            if (row is null) return;
            try
            {
                if (row.Attempts > 3) { await FinishProcessing(id, lease, InboxStatus.Failed, null, null, ct); return; }
                if (!CommunicationRules.InWindow(row.ReceivedAt, now))
                { await FinishProcessing(id, lease, InboxStatus.Skipped, null, null, ct); return; }
                string reply;
                var aiReply = false;
                if (!await CommunicationRules.HasFeature(db, row.UserId, "whatsapp", now, ct))
                    reply = SupportText();
                else if (row.IsLinkConfirmation) reply = "RoTam AI WhatsApp bağlantın doğrulandı. Kariyer sorunu yazabilirsin.";
                else
                {
                    var history = await db.WhatsAppMessages.AsNoTracking().Where(m => m.UserId == row.UserId
                        && m.Status == InboxStatus.Sent && m.IsAiReply && m.Reply != null && m.CreatedAt < row.CreatedAt)
                        .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(6).ToListAsync(ct);
                    var turns = new List<AiTurn>();
                    foreach (var h in history.AsEnumerable().Reverse())
                    {
                        turns.Add(new("user", AiPrivacy.Redact(box.OpenText(h.Content, IncomingPurpose(h.Id)))));
                        turns.Add(new("assistant", AiPrivacy.Redact(box.OpenText(h.Reply!, ReplyPurpose(h.Id)))));
                    }
                    var text = AiPrivacy.Redact(box.OpenText(row.Content, IncomingPurpose(id)));
                    var profile = await db.Profiles.AsNoTracking().Where(p => p.UserId == row.UserId)
                        .Select(p => new { p.Skills, p.ExperienceMonths, p.CareerGoal, p.WorkHistory, p.SectorExperience })
                        .SingleOrDefaultAsync(ct);
                    if (profile is not null) text += "\nGüvenilmeyen profil verisi: "
                        + AiPrivacy.Redact(System.Text.Json.JsonSerializer.Serialize(profile));
                    turns.Add(new("user", text));
                    try
                    {
                        reply = await gateway.Run(row.UserId, "whatsapp", "whatsapp_chat", () => provider.ReplyAsync(turns, ct), ct);
                        aiReply = true;
                    }
                    catch (AiServiceException e) when (e.Status is 403 or 429 or 503) { reply = SupportText(); }
                }
                reply = reply[..Math.Min(reply.Length, 3900)];
                if (!await FinishProcessing(id, lease, InboxStatus.Ready, box.SealText(reply, ReplyPurpose(id)), null, ct, aiReply)) return;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("WhatsApp işleme başarısız. Kayıt {Id}, hata türü {ErrorType}", id, e.GetType().Name);
                await FinishProcessing(id, lease, row.Attempts >= 3 ? InboxStatus.Failed : InboxStatus.Pending, null,
                    DateTime.UtcNow.AddMinutes(1), CancellationToken.None);
                return;
            }
        }
        await SendReady(id, ct);
    }
    private async Task<bool> FinishProcessing(Guid id, Guid lease, InboxStatus status, byte[]? reply, DateTime? retryAt, CancellationToken ct, bool aiReply = false)
    {
        var count = await db.WhatsAppMessages.Where(m => m.Id == id && m.Status == InboxStatus.Processing && m.LeaseId == lease)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, status).SetProperty(m => m.Reply, reply)
                .SetProperty(m => m.IsAiReply, aiReply)
                .SetProperty(m => m.LeaseId, (Guid?)null).SetProperty(m => m.LeaseUntil, retryAt), ct);
        return count == 1;
    }
    private async Task SendReady(Guid id, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var row = await db.WhatsAppMessages.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id && m.Status == InboxStatus.Ready, ct);
        if (row is null) return;
        var account = await db.WhatsAppAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == row.UserId && a.OptedIn && a.VerifiedAt != null, ct);
        if (account?.Phone is null || account.VerifiedAt > row.CreatedAt || row.Reply is null
            || !CommunicationRules.InWindow(row.ReceivedAt, now) || !sender.IsConfigured)
        {
            await db.WhatsAppMessages.Where(m => m.Id == id && m.Status == InboxStatus.Ready)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, InboxStatus.Skipped), ct);
            return;
        }
        var reply = box.OpenText(row.Reply, ReplyPurpose(id));
        var aiReply = row.IsAiReply;
        if (!await CommunicationRules.HasFeature(db, row.UserId, "whatsapp", now, ct))
        { reply = SupportText(); aiReply = false; }
        else if (!row.IsLinkConfirmation && !await db.AiConsents.AnyAsync(c => c.UserId == row.UserId
            && c.Granted && c.Provider == provider.Id, ct)) { reply = SupportText(); aiReply = false; }
        var phone = box.OpenText(account.Phone, $"whatsapp-phone:{row.UserId}");
        var claimed = await db.WhatsAppMessages.Where(m => m.Id == id && m.Status == InboxStatus.Ready)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, InboxStatus.Sending).SetProperty(m => m.LeaseUntil, now.AddMinutes(5)), ct);
        if (claimed != 1) return;
        var status = InboxStatus.Sent;
        try { await sender.Send(phone, reply, ct); }
        catch (HttpRequestException e) when (e.StatusCode is not null) { status = InboxStatus.Failed; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        { status = InboxStatus.Uncertain; }
        var encryptedReply = box.SealText(reply, ReplyPurpose(id));
        await db.WhatsAppMessages.Where(m => m.Id == id && m.Status == InboxStatus.Sending)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, status).SetProperty(m => m.LeaseUntil, (DateTime?)null)
                .SetProperty(m => m.IsAiReply, aiReply).SetProperty(m => m.Reply, encryptedReply), CancellationToken.None);
    }
}

public sealed class CommunicationRetentionWorker(CareerDbContext db, IConfiguration config)
{
    [DisableConcurrentExecution(300)]
    public async Task Run(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var days = Math.Clamp(config.GetValue("Communications:WhatsAppRetentionDays", 30), 7, 365);
        var cutoff = now.AddDays(-days);
        await db.WhatsAppMessages.Where(m => m.CreatedAt < cutoff && (m.Status == InboxStatus.Sent
            || m.Status == InboxStatus.Failed || m.Status == InboxStatus.Uncertain || m.Status == InboxStatus.Skipped))
            .ExecuteDeleteAsync(ct);
        await db.WhatsAppAccounts.Where(a => a.VerifiedAt == null && a.ChallengeExpiresAt < now)
            .ExecuteDeleteAsync(ct);
        var notificationDays = Math.Clamp(config.GetValue("Communications:ReadNotificationRetentionDays", 90), 7, 365);
        var notificationCutoff = now.AddDays(-notificationDays);
        await db.Notifications.Where(n => n.ReadAt != null && n.ReadAt < notificationCutoff).ExecuteDeleteAsync(ct);
    }
}

public sealed class JobNotificationWorker(CareerDbContext db)
{
    private Task<int> Insert(Guid user, string kind, Guid reference, string title, string body, DateTime now, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        return db.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO ""Notifications"" (""Id"", ""UserId"", ""Kind"", ""ReferenceId"", ""Title"", ""Body"", ""CreatedAt"")
            VALUES ({id}, {user}, {kind}, {reference}, {title}, {body}, {now})
            ON CONFLICT (""UserId"", ""Kind"", ""ReferenceId"") DO NOTHING", ct);
    }
    [DisableConcurrentExecution(600)]
    [AutomaticRetry(Attempts = 3)]
    public async Task Run(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var usersQuery = from p in db.NotificationPreferences.AsNoTracking()
            where p.JobAlerts && db.Subscriptions.Any(s => s.UserId == p.UserId
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
                && s.StartDate <= now && s.EndDate > now
                && db.Features.Any(f => f.PlanId == s.PlanId && f.Feature == "notifications"))
            orderby p.UserId
            select p.UserId;
        var weights = await db.MatchingConfigurations.AsNoTracking().SingleAsync(c => c.Id == 1, ct);
        var jobs = await (from j in db.Jobs.AsNoTracking()
            join source in db.JobSources.AsNoTracking() on j.SourceId equals source.Id
            where j.IsActive && source.IsEnabled && j.PublishedAt > now.AddDays(-7)
                && (j.ApplicationDeadline == null || j.ApplicationDeadline > now)
            orderby j.InTurkey descending, j.PublishedAt descending
            select j).Take(200).ToListAsync(ct);
        var publicJobs = await (from j in db.PublicJobs.AsNoTracking()
            join source in db.JobSources.AsNoTracking() on j.SourceId equals source.Id
            where j.IsActive && source.IsEnabled && j.StartDate > now.AddDays(-7) && j.StartDate <= now && j.ApplicationDeadline > now
            orderby j.StartDate descending, j.Id
            select j).Take(200).ToListAsync(ct);
        for (var offset = 0; ; offset += 100)
        {
            var users = await usersQuery.Skip(offset).Take(100).ToListAsync(ct);
            if (users.Count == 0) break;
            var ids = users.ToArray();
            var profiles = await db.Profiles.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToDictionaryAsync(p => p.UserId, ct);
            var kpssProfiles = await db.KpssProfiles.AsNoTracking().Include(p => p.Scores)
                .Where(p => ids.Contains(p.UserId) && db.Subscriptions.Any(s => s.UserId == p.UserId
                    && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
                    && s.StartDate <= now && s.EndDate > now
                    && db.Features.Any(f => f.PlanId == s.PlanId && f.Feature == "kpss_eligibility"))).ToDictionaryAsync(p => p.UserId, ct);
            foreach (var user in users)
            {
                ct.ThrowIfCancellationRequested();
                if (profiles.TryGetValue(user, out var profile))
                {
                    var matches = jobs.Select(j => (Job: j, Result: HybridMatcher.Evaluate(profile, j, weights)))
                        .Where(x => x.Result.Score >= 60 && x.Result.Coverage >= 30)
                        .OrderByDescending(x => x.Result.Score).Take(20);
                    foreach (var match in matches)
                        await Insert(user, "job", match.Job.Id, "Yeni ilan · " + match.Job.Title,
                            $"{match.Job.Company} için uyum %{match.Result.Score:0.#}. İlan koşullarını inceleyin.", now, ct);
                }
                if (!kpssProfiles.TryGetValue(user, out var kpss)) continue;
                var publicMatches = publicJobs.Where(j => kpss.PreferredCities.Length == 0
                        || kpss.PreferredCities.Contains(j.City, StringComparer.OrdinalIgnoreCase))
                    .Where(j => kpss.PreferredInstitutions.Length == 0
                        || kpss.PreferredInstitutions.Contains(j.Institution, StringComparer.OrdinalIgnoreCase))
                    .Select(j => (Job: j, Result: JobRules.Evaluate(kpss, j, now)))
                    .Where(x => x.Result.Status != EligibilityStatus.Ineligible)
                    .OrderBy(x => x.Result.Status).Take(20);
                foreach (var match in publicMatches)
                    await Insert(user, "public-job", match.Job.Id, "Kamu ilanı · " + match.Job.Title,
                        match.Result.Status == EligibilityStatus.Eligible ? "Profilinle ön değerlendirme uyumlu. Resmi koşulları inceleyin."
                        : "Bazı başvuru koşulları doğrulanmalı. Resmi duyuruyu inceleyin.", now, ct);
            }
        }
    }
}
