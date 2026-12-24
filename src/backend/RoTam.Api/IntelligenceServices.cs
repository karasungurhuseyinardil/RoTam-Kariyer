using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed class AiServiceException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed class AiGateway(CareerDbContext db, IAiProvider provider, IConfiguration config)
{
    public async Task<T> Run<T>(Guid user, string feature, string operation, Func<Task<T>> action, CancellationToken ct)
    {
        if (!provider.IsConfigured) throw new AiServiceException(503, "AI sağlayıcısı yapılandırılmadı.");
        if (!await db.AiConsents.AnyAsync(c => c.UserId == user && c.Granted && c.Provider == provider.Id, ct))
            throw new AiServiceException(403, "Bu sağlayıcı için AI veri aktarımı onayı gerekli.");
        var now = DateTime.UtcNow;
        var limits = await (from s in db.Subscriptions
            join f in db.Features on s.PlanId equals f.PlanId
            where s.UserId == user && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
                && s.StartDate <= now && s.EndDate > now && f.Feature == feature
            select f.MonthlyQuota).ToListAsync(ct);
        // Yöneticiler paketsiz de kullanabilir; genel aylık üst sınır onlar için de geçerlidir.
        if (limits.Count == 0 && await db.UserRoles.AnyAsync(r => r.UserId == user
            && db.Roles.Any(x => x.Id == r.RoleId && x.Name == "Admin"), ct)) limits.Add(null);
        if (limits.Count == 0) throw new AiServiceException(403, "Aktif üyelik bu özelliğe izin vermiyor.");
        var configuredCap = config.GetValue("Ai:MonthlyRequestLimit", 200);
        var overrideEntry = await db.SystemConfigs.AsNoTracking().SingleOrDefaultAsync(c => c.Key == "Ai:MonthlyRequestLimit", ct);
        if (overrideEntry is not null && int.TryParse(overrideEntry.Value, out var parsedCap)) configuredCap = parsedCap;
        var cap = Math.Clamp(configuredCap, 1, 10000);
        var planCaps = limits.Where(x => x.HasValue).Select(x => x!.Value).ToArray();
        int? featureCap = limits.Any(x => x is null) ? null : planCaps.Max();
        if (featureCap is < 1) throw new AiServiceException(429, "Aylık AI kotası doldu.");
        var period = now.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var log = new AiUsageLog { UserId = user, Operation = operation, Feature = feature, Status = "Started" };
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO ""AiUsageCounters"" (""UserId"", ""Period"", ""Count"") VALUES ({user}, {period}, 1)
                ON CONFLICT (""UserId"", ""Period"") DO UPDATE SET ""Count"" = ""AiUsageCounters"".""Count"" + 1
                WHERE ""AiUsageCounters"".""Count"" < {cap}", ct);
            if (changed == 0) throw new AiServiceException(429, "Aylık AI kotası doldu.");
            if (featureCap is int limit && await db.AiUsageLogs.CountAsync(l => l.UserId == user && l.Feature == feature
                && l.CreatedAt >= new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc), ct) >= limit)
                throw new AiServiceException(429, "Bu özellik için aylık AI kotası doldu.");
            db.AiUsageLogs.Add(log); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        try
        {
            var result = await action();
            log.Status = "Success"; await db.SaveChangesAsync(ct);
            return result;
        }
        catch (Exception e) when (e is AiProviderException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.Status = "Failed"; await db.SaveChangesAsync(CancellationToken.None);
            throw new AiServiceException(502, "AI sağlayıcısına ulaşılamadı veya yanıt doğrulanamadı.");
        }
    }
}

public sealed class MatchService(CareerDbContext db, IAiProvider provider, AiGateway gateway)
{
    private const int CandidatePool = 1500;
    private static string JobText(JobListing job)
    {
        var text = job.Title + "\n" + string.Join(", ", job.RequiredSkills) + "\n" + job.Description;
        return AiPrivacy.Redact(text[..Math.Min(text.Length, 12000)]);
    }
    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    public async Task<int> Refresh(Guid user, bool semantic, CancellationToken ct)
    {
        var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == user, ct)
            ?? throw new AiServiceException(400, "Önce kariyer profilini oluştur.");
        var weights = await db.MatchingConfigurations.AsNoTracking().SingleAsync(x => x.Id == 1, ct);
        var now = DateTime.UtcNow;
        // Geniş havuz puanlanır, yalnızca en uygun 200 ilan saklanır.
        var pool = await db.OpenJobs(now).OrderByDescending(j => j.InTurkey).ThenByDescending(j => j.PublishedAt).ThenBy(j => j.Id).Take(CandidatePool).ToListAsync(ct);
        var jobs = pool.Select(j => (Job: j, Result: HybridMatcher.Evaluate(profile, j, weights)))
            .OrderByDescending(x => x.Result.Score * Math.Min(1, x.Result.Coverage / 40)).ThenByDescending(x => x.Job.PublishedAt).Take(200).Select(x => x.Job).ToList();
        var vectors = new Dictionary<Guid, double>();
        if (semantic && jobs.Count > 0)
        {
            var profileText = string.Join("\n", new[] { profile.Skills, profile.CareerGoal, profile.WorkHistory, profile.SectorExperience }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            if (string.IsNullOrWhiteSpace(profileText)) throw new AiServiceException(400, "Anlamsal eşleştirme için beceri veya hedef bilgisi gerekli.");
            profileText = AiPrivacy.Redact(profileText[..Math.Min(12000, profileText.Length)]);
            var candidates = jobs.Take(30).ToList();
            var model = provider.Id + ":" + provider.EmbeddingModel;
            if (model.Length > 160) throw new AiServiceException(503, "Embedding modeli adı çok uzun.");
            var ids = candidates.Select(j => j.Id).ToArray();
            var cached = await db.JobEmbeddings.Where(e => ids.Contains(e.JobId) && e.Model == model).ToDictionaryAsync(e => e.JobId, ct);
            var missing = candidates.Where(j => !cached.TryGetValue(j.Id, out var e) || e.ContentHash != Hash(JobText(j))).ToList();
            var texts = new List<string> { profileText }; texts.AddRange(missing.Select(JobText));
            var embedded = await gateway.Run(user, "career_matching", "matching_embedding", () => provider.EmbedAsync(texts, ct), ct);
            for (var i = 0; i < missing.Count; i++)
            {
                var j = missing[i];
                if (!cached.TryGetValue(j.Id, out var entry))
                { entry = new JobEmbedding { JobId = j.Id, Model = model }; db.JobEmbeddings.Add(entry); cached[j.Id] = entry; }
                entry.ContentHash = Hash(JobText(j)); entry.Vector = embedded[i + 1];
            }
            foreach (var j in candidates)
                if (HybridMatcher.Cosine(embedded[0], cached[j.Id].Vector) is double similarity) vectors[j.Id] = similarity;
        }
        var existing = await db.JobMatches.Where(m => m.UserId == user).ToDictionaryAsync(m => m.JobId, ct);
        foreach (var job in jobs)
        {
            if (!existing.Remove(job.Id, out var match)) { match = new JobMatch { UserId = user, JobId = job.Id }; db.JobMatches.Add(match); }
            var result = HybridMatcher.Evaluate(profile, job, weights, vectors.TryGetValue(job.Id, out var score) ? score : null);
            match.Score = result.Score; match.Coverage = result.Coverage; match.Details = JsonSerializer.Serialize(result);
            match.WeightVersion = weights.Version; match.CalculatedAt = now;
        }
        db.JobMatches.RemoveRange(existing.Values);
        await db.SaveChangesAsync(ct);
        return jobs.Count;
    }
}
