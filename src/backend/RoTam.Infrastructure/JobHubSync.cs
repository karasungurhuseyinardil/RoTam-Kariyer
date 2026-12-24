using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoTam.Application;
using RoTam.Domain;

namespace RoTam.Infrastructure;

/// <summary>
/// İlan servisindeki değişiklikleri Jobs tablosuna yansıtır. Servis özel sektör ilanlarında asıl kaynaktır; bu tablo web, mobil,
/// favori, başvuru ve eşleştirmenin okuduğu kopyadır. İmleç ilanlarla aynı işlemde kaydedilir, yarıda kalan eşitleme kaldığı yerden sürer.
/// </summary>
public sealed class JobHubSync(CareerDbContext db, JobHubClient hub, ILogger<JobHubSync> log)
{
    private const string CursorKey = "JobHub:Cursor", BeatKey = "JobHub:Heartbeat", ReplayKey = "JobHub:Replay", PushKey = "JobHub:Push:";
    private const int PageSize = 100;

    public async Task Run(CancellationToken ct)
    {
        if (!hub.IsConfigured) return;
        await SyncSources(ct);
        await PushLocalJobs(ct);
        await PullChanges(ct);
        await Heartbeat(ct);
    }

    private async Task<string?> Read(string key, CancellationToken ct) =>
        await db.SystemConfigs.AsNoTracking().Where(c => c.Key == key).Select(c => c.Value).SingleOrDefaultAsync(ct);

    private async Task Write(string key, string value, CancellationToken ct)
    {
        var entry = await db.SystemConfigs.SingleOrDefaultAsync(c => c.Key == key, ct);
        if (entry is null) { entry = new SystemConfigEntry { Key = key }; db.SystemConfigs.Add(entry); }
        entry.Value = value; entry.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Servisin kaynaklarını kaynak tablosuna ekler, açık/kapalı durumunu ve son sonucu günceller.</summary>
    private async Task SyncSources(CancellationToken ct)
    {
        var remote = await hub.Get<HubSource[]>("/sources", ct);
        var local = await db.JobSources.ToDictionaryAsync(s => s.Code, ct);
        foreach (var item in remote)
        {
            if (item.Adapter == "push") continue; // bu kaynakların sahibi RoTam API'sidir
            if (!local.TryGetValue(item.Code, out var source))
            {
                source = new JobSource { Code = item.Code, AllowedHost = item.AllowedHosts.FirstOrDefault() ?? "", TargetKind = JobKind.Private, Mode = JobSourceMode.AuthorizedApi };
                db.JobSources.Add(source);
            }
            source.HubManaged = true; source.Name = item.Name;
            // Kapatılan kaynağın ilanlarını servis kapatır; bağlantısı süren birleşik ilanlar görünür kalmalıdır.
            source.IsEnabled = item.IsEnabled || item.ActiveJobs > 0;
            source.LastSyncAt = (item.LastSuccessAt > item.LastFailureAt || item.LastFailureAt is null ? item.LastSuccessAt : item.LastFailureAt)?.UtcDateTime;
            source.LastSyncStatus = item.LastError is null ? item.LastSuccessAt is null ? null : $"Success:{item.ActiveJobs}" : "Failed";
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Burada oluşan ilanları (işveren ilanları, job-collector) kopya denetimi için servise gönderir.</summary>
    private async Task PushLocalJobs(CancellationToken ct)
    {
        var sources = await db.JobSources.AsNoTracking()
            .Where(s => !s.HubManaged && s.Mode == JobSourceMode.Manual && s.TargetKind == JobKind.Private).ToListAsync(ct);
        foreach (var source in sources)
        {
            var now = DateTime.UtcNow;
            var jobs = !source.IsEnabled ? [] : await db.Jobs.AsNoTracking()
                .Where(j => j.SourceId == source.Id && j.IsActive && !j.IsHidden && !j.IsDeleted && (j.ApplicationDeadline == null || j.ApplicationDeadline > now))
                .OrderBy(j => j.Id).ToListAsync(ct);
            var items = jobs.Select(j => new
            {
                j.ExternalId, Url = JobRules.IsAllowedUrl(j.OriginalUrl, source.AllowedHost) ? j.OriginalUrl : $"https://{source.AllowedHost}/ilanlar/ozel/{j.Id}",
                j.Title, j.Company, j.Description, j.Location, j.InTurkey, j.EmploymentType, j.WorkModel,
                SalaryText = j.SalaryRange, SalaryMin = j.MinimumSalary, SalaryMax = j.MaximumSalary, j.Currency,
                Skills = j.RequiredSkills.Take(60), CategoryHint = j.Category, j.PublishedAt, ExpiresAt = j.ApplicationDeadline
            }).ToList();
            var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(items)));
            var state = (await Read(PushKey + source.Code, ct))?.Split('|');
            // İçerik aynıysa yalnızca günde iki kez gönderilir; servis böylece ilanların hâlâ açık olduğunu bilir.
            if (state is [var sent, var at] && sent == digest && DateTime.Parse(at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) > now.AddHours(-12)) continue;
            if (state is null && items.Count == 0) continue;
            try
            {
                await hub.Execute(HttpMethod.Post, "/sources", new { source.Code, source.Name, Adapter = "push", AllowedHosts = new[] { source.AllowedHost }, Priority = 80 }, ct);
            }
            catch (JobHubException e) when (e.Status == 409) { }
            var chunks = items.Chunk(50).ToList();
            if (chunks.Count == 0) chunks.Add([]);
            for (var i = 0; i < chunks.Count; i++)
                await hub.Execute(HttpMethod.Post, $"/sources/{source.Code}/jobs", new { Jobs = chunks[i], StartedAt = now, Complete = i == chunks.Count - 1 }, ct);
            await Write(PushKey + source.Code, digest + "|" + now.ToString("O"), ct);
        }
    }

    private async Task PullChanges(CancellationToken ct)
    {
        while (true)
        {
            var state = (await Read(CursorKey, ct))?.Split('|');
            var cursor = state is [_, var c] && long.TryParse(c, out var parsed) ? parsed : 0;
            var page = await hub.Get<HubChanges>($"/jobs/changes?cursor={cursor}&limit={PageSize}", ct);
            var epoch = page.Epoch.ToString();
            if (state is [var known, _] && known != epoch)
            {
                // Servisin veritabanı yenilendi: eski kimlikler geçersiz, ilanlar kaynak kimlikleriyle yeniden eşlenir.
                log.LogWarning("İlan servisi veritabanı değişmiş; ilanlar baştan eşitleniyor.");
                await db.Jobs.Where(j => j.HubJobId != null).ExecuteUpdateAsync(s => s.SetProperty(j => j.HubJobId, (Guid?)null), ct);
                await Write(CursorKey, epoch + "|0", ct);
                continue;
            }
            if (page.Items.Length == 0) return;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                foreach (var item in page.Items) await Project(item, ct);
                await Write(CursorKey, epoch + "|" + page.Cursor, ct);
                await tx.CommitAsync(ct);
            }
            db.ChangeTracker.Clear();
            if (!page.HasMore) return;
        }
    }

    /// <summary>Tek ilanı hemen yansıtır; yönetim panelindeki işlemlerden sonra kullanılır.</summary>
    public async Task ProjectNow(Guid hubJobId, CancellationToken ct)
    {
        var item = await hub.Get<HubJob>($"/jobs/{hubJobId}", ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await Project(item, ct);
        await tx.CommitAsync(ct);
    }

    private async Task<JobListing?> Project(HubJob item, CancellationToken ct)
    {
        var active = item.Sources.Where(s => s.IsActive).ToList();
        var codes = item.Sources.Select(s => s.Code).ToArray();
        var sources = await db.JobSources.Where(s => codes.Contains(s.Code)).ToDictionaryAsync(s => s.Code, ct);
        var current = await db.Jobs.SingleOrDefaultAsync(j => j.HubJobId == item.Id, ct);

        if (item.State == "merged")
        {
            if (current is null || item.MergedIntoId is not { } target) return null;
            var survivor = await db.Jobs.SingleOrDefaultAsync(j => j.HubJobId == target, ct) ?? await Project(await hub.Get<HubJob>($"/jobs/{target}", ct), ct);
            if (survivor is not null && survivor.Id != current.Id) await MergeInto(current, survivor, ct);
            return survivor;
        }

        JobListing? local = null;
        foreach (var link in active)
            if (sources.TryGetValue(link.Code, out var s) && !s.HubManaged)
                local ??= await db.Jobs.SingleOrDefaultAsync(j => j.SourceId == s.Id && j.ExternalId == link.ExternalId && j.MergedIntoId == null, ct);

        if (current is not null && local is not null && current.Id != local.Id)
        {
            // Burada yazılan ilan, servisin bulduğu kopyanın yerine geçer.
            current.HubJobId = null;
            await db.SaveChangesAsync(ct);
            if (sources.Values.All(s => s.Id != current.SourceId || s.HubManaged)) await MergeInto(current, local, ct);
        }
        else if (current is not null && local is null && !await db.JobSources.AnyAsync(s => s.Id == current.SourceId && s.HubManaged, ct))
        {
            if (active.Count == 0) { current.HubRevision = item.Revision; await db.SaveChangesAsync(ct); return current; }
            // Yerel ilan bu gruptan ayrıldı; kalan kaynaklar kendi satırını alır.
            current.HubJobId = null;
            await db.SaveChangesAsync(ct);
            current = null;
        }

        var job = local ?? current ?? await Adopt(item, sources, ct);
        if (job is null)
        {
            if (active.Count == 0) return null; // hiç görünmemiş kapalı ilan
            job = new JobListing { ExternalId = "hub:" + item.Id, FirstSeenAt = item.FirstSeenAt.UtcDateTime };
            db.Jobs.Add(job);
        }
        job.HubJobId = item.Id; job.HubRevision = item.Revision; job.LastVerifiedAt = item.LastSeenAt.UtcDateTime;
        job.IsVerified = item.IsVerified; job.CompanyLogoUrl = item.Company?.LogoUrl;
        if (local is null) Fill(job, item, sources);
        else
        {
            job.City ??= item.City; job.District ??= item.District; job.Seniority ??= item.Seniority; job.EducationLevel ??= Education(item.EducationLevel);
        }
        if (item.State is "deleted") { job.IsDeleted = true; job.IsActive = false; }
        if (item.State is "hidden") { job.IsHidden = true; job.IsActive = false; }
        await db.SaveChangesAsync(ct);

        await db.JobSourceLinks.Where(l => l.JobId == job.Id).ExecuteDeleteAsync(ct);
        db.JobSourceLinks.AddRange(item.Sources.Select(s => new JobSourceLink
        {
            JobId = job.Id, SourceCode = s.Code, SourceName = s.Name, IsActive = s.IsActive,
            // Adayın başvuru bilgisi RoTam'da olan ilanın dış bağlantısı yoktur.
            Url = local is not null && sources.TryGetValue(s.Code, out var owner) && owner.Id == local.SourceId ? local.OriginalUrl : s.Url
        }));
        await db.SaveChangesAsync(ct);
        return job;
    }

    private static EducationLevel? Education(string? value) => Enum.TryParse<EducationLevel>(value, out var level) ? level : null;

    private void Fill(JobListing job, HubJob item, Dictionary<string, JobSource> sources)
    {
        var primary = item.Sources.FirstOrDefault(s => s.IsPrimary) ?? item.Sources.FirstOrDefault();
        if (primary is not null && sources.TryGetValue(primary.Code, out var source)) { job.SourceId = source.Id; job.OriginalUrl = primary.Url; }
        job.Title = item.Title; job.Company = item.Company?.Name ?? JobQueries.UnknownCompany; job.Description = item.Description;
        job.Location = item.Location; job.City = item.City; job.District = item.District; job.InTurkey = item.InTurkey;
        job.EmploymentType = JobLabels.Employment(item.EmploymentType); job.WorkModel = JobLabels.WorkModel(item.WorkModel);
        job.Seniority = item.Seniority; job.ExperienceLevel = JobLabels.Seniority(item.Seniority); job.EducationLevel = Education(item.EducationLevel);
        job.MinimumExperienceMonths = item.ExperienceMonths; job.Sector = item.Sector;
        job.MinimumSalary = item.SalaryMin; job.MaximumSalary = item.SalaryMax; job.Currency = item.Currency;
        job.SalaryRange = item.SalaryText ?? SalaryText(item.SalaryMin, item.SalaryMax, item.Currency);
        job.RequiredSkills = item.Skills; job.PreferredSkills = [];
        job.PublishedAt = item.PublishedAt.UtcDateTime; job.ApplicationDeadline = item.ExpiresAt?.UtcDateTime;
        if (!job.CategoryLocked)
            job.Category = JobCategories.Classify(JobKind.Private, item.Title)
                ?? (item.CategoryHint is { } hint && JobCategories.IsKnown(JobKind.Private, hint) ? hint : null);
        job.IsHidden = item.State == "hidden"; job.IsDeleted = item.State == "deleted"; job.MergedIntoId = null;
        job.IsActive = item.State == "active";
    }

    private static string? SalaryText(decimal? min, decimal? max, string? currency)
    {
        if (min is null && max is null) return null;
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var amounts = new[] { min, max }.Where(v => v is not null).Select(v => v!.Value.ToString("N0", tr)).Distinct();
        return $"{string.Join(" – ", amounts)} {(currency == "TRY" ? "TL" : currency)} / ay".Replace("  ", " ");
    }

    /// <summary>Servis devreye girmeden önce bu API'nin topladığı aynı ilan varsa favoriler ve başvurular korunarak devralınır.</summary>
    private async Task<JobListing?> Adopt(HubJob item, Dictionary<string, JobSource> sources, CancellationToken ct)
    {
        JobListing? adopted = null;
        foreach (var link in item.Sources)
        {
            if (!sources.TryGetValue(link.Code, out var source) || !source.HubManaged) continue;
            var row = await db.Jobs.Where(j => j.HubJobId == null && j.MergedIntoId == null && (j.SourceId == source.Id && j.ExternalId == link.ExternalId
                || j.ExternalId.StartsWith("hub:") && db.JobSourceLinks.Any(l => l.JobId == j.Id && l.SourceCode == link.Code && l.Url == link.Url)))
                .OrderBy(j => j.FirstSeenAt).FirstOrDefaultAsync(ct);
            if (row is null || row.Id == adopted?.Id) continue;
            if (adopted is null) { adopted = row; continue; }
            await MergeInto(row, adopted, ct);
        }
        if (adopted is null) return null;
        if (adopted.IsHidden && item.State == "active")
        {
            // Yöneticinin daha önce gizlediği ilan servis devreye girince yeniden yayınlanmasın.
            await hub.Execute(HttpMethod.Patch, $"/jobs/{item.Id}", new { IsHidden = true }, ct);
        }
        adopted.ExternalId = "hub:" + item.Id;
        return adopted;
    }

    private async Task MergeInto(JobListing from, JobListing into, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        var old = await db.JobReferences.SingleOrDefaultAsync(r => r.PrivateJobId == from.Id, ct);
        if (old is not null)
        {
            var kept = await db.JobReferences.SingleOrDefaultAsync(r => r.PrivateJobId == into.Id, ct);
            if (kept is null) { old.PrivateJobId = into.Id; await db.SaveChangesAsync(ct); }
            else
            {
                await db.SavedJobs.Where(s => s.JobReferenceId == old.Id && !db.SavedJobs.Any(x => x.UserId == s.UserId && x.JobReferenceId == kept.Id))
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.JobReferenceId, kept.Id), ct);
                await db.SavedJobs.Where(s => s.JobReferenceId == old.Id).ExecuteDeleteAsync(ct);
                // Aynı kullanıcının iki kaydı varsa notları kaybetmemek için eski başvuru kendi ilanında kalır.
                await db.Applications.Where(a => a.JobReferenceId == old.Id && !db.Applications.Any(x => x.UserId == a.UserId && x.JobReferenceId == kept.Id))
                    .ExecuteUpdateAsync(u => u.SetProperty(a => a.JobReferenceId, kept.Id), ct);
            }
        }
        await db.JobAlerts.Where(a => a.JobId == from.Id && !db.JobAlerts.Any(x => x.UserId == a.UserId && x.JobId == into.Id))
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.JobId, into.Id), ct);
        await db.JobMatches.Where(m => m.JobId == from.Id).ExecuteDeleteAsync(ct);
        await db.JobSourceLinks.Where(l => l.JobId == from.Id).ExecuteDeleteAsync(ct);
        await db.Jobs.Where(j => j.MergedIntoId == from.Id).ExecuteUpdateAsync(u => u.SetProperty(j => j.MergedIntoId, into.Id), ct);
        if (from.FirstSeenAt < into.FirstSeenAt) into.FirstSeenAt = from.FirstSeenAt;
        from.MergedIntoId = into.Id; from.IsActive = false; from.HubJobId = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Saatte bir son görülme zamanlarını tazeler ve iki tarafın aynı ilanları açık tuttuğunu denetler.</summary>
    private async Task Heartbeat(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        static DateTime At(string? value) => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : DateTime.MinValue;
        if (At(await Read(BeatKey, ct)) > now.AddMinutes(-55)) return;
        var beat = await hub.Get<HubHeartbeat>("/jobs/heartbeat", ct);
        var ids = beat.Items.Select(i => i.Id).ToArray();
        var seen = beat.Items.Select(i => i.LastSeenAt.UtcDateTime).ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE ""Jobs"" SET ""LastVerifiedAt"" = b.seen FROM unnest({ids}, {seen}) AS b(id, seen)
            WHERE ""Jobs"".""HubJobId"" = b.id AND ""Jobs"".""LastVerifiedAt"" < b.seen", ct);
        await Write(BeatKey, now.ToString("O"), ct);
        // Servisin bilmediği eski kayıtları artık kimse doğrulamaz; bir hafta sonra yayından kalkar.
        var orphaned = now.AddDays(-7);
        await db.Jobs.Where(j => j.IsActive && j.HubJobId == null && j.LastVerifiedAt < orphaned && db.JobSources.Any(s => s.Id == j.SourceId && s.HubManaged))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, false), ct);

        var mine = await db.Jobs.AsNoTracking().Where(j => j.HubJobId != null && j.MergedIntoId == null)
            .Select(j => new { Id = j.HubJobId!.Value, j.HubRevision, j.IsActive, Managed = db.JobSources.Any(s => s.Id == j.SourceId && s.HubManaged) }).ToDictionaryAsync(j => j.Id, ct);
        var cursor = (await Read(CursorKey, ct))?.Split('|') is [_, var c] && long.TryParse(c, out var parsed) ? parsed : 0;
        var open = ids.ToHashSet();
        var drift = beat.Items.Count(i => i.Revision <= cursor && (!mine.TryGetValue(i.Id, out var j) || j.HubRevision < i.Revision))
            + mine.Values.Count(j => j.Managed && j.IsActive && !open.Contains(j.Id));
        // Servis bu sırada değişmiş olabilir; yalnızca kalıcı fark için günde en çok bir kez baştan okunur.
        if (drift == 0 || At(await Read(ReplayKey, ct)) > now.AddHours(-24)) return;
        log.LogWarning("{Count} ilan servisle uyuşmuyor; değişiklikler baştan okunuyor.", drift);
        await Write(ReplayKey, now.ToString("O"), ct);
        await Write(CursorKey, beat.Epoch + "|0", ct);
        await PullChanges(ct);
    }
}
