using Hangfire;
using Microsoft.EntityFrameworkCore;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed class JobSyncWorker(CareerDbContext db, IEnumerable<IJobSourceProvider> providers, JobIngestion ingestion)
{
    [DisableConcurrentExecution(300)]
    [AutomaticRetry(Attempts = 3)]
    public async Task Run(Guid sourceId, CancellationToken ct)
    {
        var source = await db.JobSources.SingleOrDefaultAsync(s => s.Id == sourceId, ct);
        if (source is null || !source.IsEnabled || source.Mode != JobSourceMode.AuthorizedApi) return;
        var provider = providers.SingleOrDefault(p => p.Code == source.Code);
        if (provider is null)
        {
            source.LastSyncStatus = "ProviderNotConfigured"; source.LastSyncAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return;
        }
        try
        {
            var batch = await provider.FetchAsync(source, ct);
            foreach (var job in batch.Jobs.GroupBy(j => j.ExternalId).Select(g => g.MaxBy(j => j.LastVerifiedAt)!))
                await ingestion.Upsert(source, job, ct);
            foreach (var job in batch.PublicJobs.GroupBy(j => j.ExternalId).Select(g => g.MaxBy(j => j.LastVerifiedAt)!))
                await ingestion.Upsert(source, job, ct);
            source.LastSyncStatus = "Success"; source.LastSyncAt = DateTime.UtcNow;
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
}

public sealed class JobMaintenance(CareerDbContext db, IBackgroundJobClient jobs)
{
    public async Task Run(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await db.Jobs.Where(j => j.IsActive && j.ApplicationDeadline != null && j.ApplicationDeadline <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, false), ct);
        await db.PublicJobs.Where(j => j.IsActive && j.ApplicationDeadline <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, false), ct);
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
        var sources = await db.JobSources.Where(s => s.IsEnabled && s.Mode == JobSourceMode.AuthorizedApi)
            .Select(s => s.Id).ToListAsync(ct);
        foreach (var id in sources) jobs.Enqueue<JobSyncWorker>(w => w.Run(id, CancellationToken.None));
    }
}

public sealed class RecurringJobSetup(IRecurringJobManager recurring, ILogger<RecurringJobSetup> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                recurring.AddOrUpdate<JobMaintenance>("job-maintenance", x => x.Run(CancellationToken.None), Cron.Hourly());
                recurring.AddOrUpdate<WhatsAppDispatcher>("whatsapp-dispatch", x => x.Run(CancellationToken.None), Cron.Minutely());
                recurring.AddOrUpdate<JobNotificationWorker>("job-notifications", x => x.Run(CancellationToken.None), "*/15 * * * *");
                recurring.AddOrUpdate<CommunicationRetentionWorker>("communication-retention", x => x.Run(CancellationToken.None), Cron.Daily());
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
