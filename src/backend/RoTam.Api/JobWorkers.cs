using Hangfire;
using Microsoft.EntityFrameworkCore;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed class JobSyncWorker(CareerDbContext db, IEnumerable<IJobSourceProvider> providers, JobIngestion ingestion, JobHubClient hub, ILogger<JobSyncWorker> log)
{
    [DisableConcurrentExecution(300)]
    [AutomaticRetry(Attempts = 3)]
    public async Task Run(Guid sourceId, CancellationToken ct)
    {
        var source = await db.JobSources.SingleOrDefaultAsync(s => s.Id == sourceId, ct);
        if (source is null || !source.IsEnabled || source.Mode != JobSourceMode.AuthorizedApi) return;
        // Bu kaynağı ilan servisi topluyor; iki yerden çekmek aynı ilanı iki kez yazar.
        if (source.HubManaged && hub.IsConfigured) return;
        var provider = providers.SingleOrDefault(p => p.Code == source.Code)
            ?? (!string.IsNullOrWhiteSpace(source.FeedUrl) ? providers.SingleOrDefault(p => p.Code == "rss") : null);
        if (provider is null)
        {
            source.LastSyncStatus = "ProviderNotConfigured"; source.LastSyncAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return;
        }
        try
        {
            var started = DateTime.UtcNow;
            var batch = await provider.FetchAsync(source, ct);
            await Apply(source, batch, started, ct);
        }
        catch (ProviderNotConfiguredException)
        {
            source.LastSyncStatus = "ProviderNotConfigured"; source.LastSyncAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            db.ChangeTracker.Clear();
            await db.JobSources.Where(s => s.Id == sourceId).ExecuteUpdateAsync(set => set
                .SetProperty(s => s.LastSyncStatus, "Failed").SetProperty(s => s.LastSyncAt, DateTime.UtcNow), CancellationToken.None);
            throw;
        }
    }

    /// <summary>İlanları kaydeder; tam listelerde artık bulunmayan ilanları yayından kaldırır.</summary>
    public async Task<int> Apply(JobSource source, SourceBatch batch, DateTime started, CancellationToken ct)
    {
        int saved = 0, skipped = 0;
        // Tek hatalı ilan bütün kaynağı durdurmasın.
        async Task Save(Func<Task> upsert)
        {
            try { await upsert(); saved++; }
            catch (ArgumentException e) { skipped++; log.LogWarning("{Source} ilanı atlandı: {Reason}", source.Code, e.Message); }
        }
        foreach (var job in batch.Jobs.GroupBy(j => j.ExternalId).Select(g => g.MaxBy(j => j.LastVerifiedAt)!))
            await Save(() => ingestion.Upsert(source, job, ct));
        foreach (var job in batch.PublicJobs.GroupBy(j => j.ExternalId).Select(g => g.MaxBy(j => j.LastVerifiedAt)!))
            await Save(() => ingestion.Upsert(source, job, ct));
        source.LastSyncStatus = skipped == 0 ? $"Success:{saved}" : $"Success:{saved} Skipped:{skipped}";
        source.LastSyncAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (batch.IsFullSnapshot && saved > 0)
        {
            await db.Jobs.Where(j => j.SourceId == source.Id && j.IsActive && j.LastVerifiedAt < started)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, false), ct);
            await db.PublicJobs.Where(j => j.SourceId == source.Id && j.IsActive && j.LastVerifiedAt < started)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, false), ct);
        }
        return saved;
    }
}

public sealed class JobScheduledSyncWorker(CareerDbContext db, IBackgroundJobClient jobs)
{
    [DisableConcurrentExecution(600)]
    public async Task Run(CancellationToken ct)
    {
        var sources = await db.JobSources.AsNoTracking()
            .Where(s => s.IsEnabled && s.Mode == JobSourceMode.AuthorizedApi)
            .Select(s => s.Id).ToListAsync(ct);
        foreach (var id in sources) jobs.Enqueue<JobSyncWorker>(w => w.Run(id, CancellationToken.None));
    }
}

public sealed class JobMaintenance(CareerDbContext db)
{
    public async Task Run(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await db.Jobs.Where(j => j.IsActive && j.ApplicationDeadline != null && j.ApplicationDeadline <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, false), ct);
        await db.PublicJobs.Where(j => j.IsActive && j.ApplicationDeadline <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, false), ct);
        // İletişim bilgisi taşıyan, sonuçlanmış başvurular 30 gün sonra silinir.
        var today = PlanLimits.Today();
        var viewCutoff = today.AddDays(-30); var statCutoff = today.AddDays(-90); var alertCutoff = now.AddDays(-180);
        await db.JobViews.Where(v => v.Day < viewCutoff).ExecuteDeleteAsync(ct);
        await db.SearchStats.Where(s => s.Day < statCutoff).ExecuteDeleteAsync(ct);
        await db.JobAlerts.Where(a => a.CreatedAt < alertCutoff && !db.Jobs.Any(j => j.Id == a.JobId && j.IsActive)).ExecuteDeleteAsync(ct);
        await db.JobSubmissions.Where(x => x.Status != SubmissionStatus.Pending && x.ReviewedAt < now.AddDays(-30)).ExecuteDeleteAsync(ct);
        // Kapanalı bir ayı geçen hub ilanları veritabanını doldurmasın. Favoriye veya başvuruya eklenen ilan silinmez.
        var closedCutoff = now.AddDays(-JobQueries.ClosedRetentionDays);
        await db.Jobs.Where(j => !j.IsActive && !j.IsHidden && !j.IsDeleted && j.HubJobId != null && j.LastVerifiedAt < closedCutoff
                && db.JobSources.Any(s => s.Id == j.SourceId && s.HubManaged)
                && !db.JobReferences.Any(r => r.PrivateJobId == j.Id) && !db.Jobs.Any(m => m.MergedIntoId == j.Id))
            .ExecuteDeleteAsync(ct);
        var expiredSubs = await db.Subscriptions
            .Where(s => (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled) && s.EndDate <= now)
            .ToListAsync(ct);
        if (expiredSubs.Count > 0)
        {
            foreach (var sub in expiredSubs)
            {
                sub.Status = SubscriptionStatus.Expired;
                sub.AutoRenew = false;
                sub.RenewalDate = null;
                db.SubscriptionEvents.Add(new SubscriptionEvent
                {
                    SubscriptionId = sub.Id, EventType = "Expired",
                    Detail = "Abonelik dönemi sona erdi.", OccurredAt = now
                });
            }
            await db.SaveChangesAsync(ct);
        }
    }
}

public sealed class RecurringJobSetup(
    IRecurringJobManager recurring,
    IBackgroundJobClient jobs,
    IServiceScopeFactory scopes,
    IConfiguration config,
    ILogger<RecurringJobSetup> log) : BackgroundService
{
    private static TimeZoneInfo ResolveTurkeyTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul"); }
        catch { try { return TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time"); } catch { return TimeZoneInfo.Utc; } }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var syncCron = config["Jobs:SyncCron"] ?? "0 6,12,18 * * *";
        var syncTz = ResolveTurkeyTimeZone();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                recurring.AddOrUpdate<JobMaintenance>("job-maintenance", x => x.Run(CancellationToken.None), Cron.Hourly());
                recurring.AddOrUpdate<JobScheduledSyncWorker>("job-scheduled-sync", x => x.Run(CancellationToken.None), syncCron,
                    new RecurringJobOptions { TimeZone = syncTz });
                recurring.AddOrUpdate<WhatsAppDispatcher>("whatsapp-dispatch", x => x.Run(CancellationToken.None), Cron.Minutely());
                recurring.AddOrUpdate<JobNotificationWorker>("job-notifications", x => x.Run(CancellationToken.None), "*/15 * * * *");
                recurring.AddOrUpdate<JobHubWorker>("job-hub-sync", x => x.Run(CancellationToken.None), "*/5 * * * *");
                jobs.Enqueue<JobHubWorker>(x => x.Run(CancellationToken.None));
                recurring.AddOrUpdate<JobAlertWorker>("job-alerts", x => x.Run(CancellationToken.None), "7/15 * * * *");
                recurring.AddOrUpdate<JobAlertWorker>("job-digest-daily", x => x.SendDigest(EmailFrequency.Daily, CancellationToken.None), "0 8 * * *",
                    new RecurringJobOptions { TimeZone = syncTz });
                recurring.AddOrUpdate<JobAlertWorker>("job-digest-weekly", x => x.SendDigest(EmailFrequency.Weekly, CancellationToken.None), "0 8 * * 1",
                    new RecurringJobOptions { TimeZone = syncTz });
                recurring.AddOrUpdate<ShopierSyncWorker>("shopier-sync", x => x.Run(CancellationToken.None), "*/5 * * * *");
                jobs.Enqueue<ShopierSyncWorker>(x => x.RegisterWebhooks(CancellationToken.None));
                recurring.AddOrUpdate<CommunicationRetentionWorker>("communication-retention", x => x.Run(CancellationToken.None), Cron.Daily());

                if (config.GetValue("Jobs:SyncOnStartup", true))
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<CareerDbContext>();
                    var staleCutoff = DateTime.UtcNow.AddHours(-6);
                    var dueSources = await db.JobSources.AsNoTracking()
                        .Where(s => s.IsEnabled && s.Mode == JobSourceMode.AuthorizedApi
                            && (s.LastSyncAt == null || s.LastSyncAt < staleCutoff || s.LastSyncStatus == "ProviderNotConfigured"))
                        .Select(s => s.Id).ToListAsync(stoppingToken);
                    foreach (var id in dueSources) jobs.Enqueue<JobSyncWorker>(w => w.Run(id, CancellationToken.None));
                }
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "İlan bakım görevi zamanlanamadı. Yeniden denenecek.");
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
    }
}
