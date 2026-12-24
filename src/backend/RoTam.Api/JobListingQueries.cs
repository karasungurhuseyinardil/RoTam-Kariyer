using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed record JobSearchParams(string? Q, string? Company, string? City, string? District, string? Category, string? Source, string? WorkModel,
    string? EmploymentType, string? Seniority, string? Skill, decimal? MinSalary, decimal? MaxSalary, bool? InTurkey,
    int? PublishedWithinDays, string? Sort, bool? Past, int? Page, int? Size)
{
    public JobSearchCriteria Criteria() => new JobSearchCriteria(Q, Company, City, District, Category, Source, WorkModel, EmploymentType, Seniority,
        Skill, MinSalary, MaxSalary, InTurkey, PublishedWithinDays).Clean();
}

public static class JobListingQueries
{
    public static async Task<IResult> List(JobSearchParams input, CareerDbContext db, CancellationToken ct)
    {
        var criteria = input.Criteria();
        if (!criteria.IsValid || input.Page is < 1 or > 100000 || input.Size is < 1 or > 100 || input.Sort is not (null or "" or "newest" or "oldest"))
            return Results.BadRequest(new { error = "Arama ve sayfalama değerlerini kontrol edin." });
        int page = input.Page ?? 1, size = input.Size ?? 20;
        var now = DateTime.UtcNow;
        var query = (input.Past == true ? db.PastJobs(now) : db.OpenJobs(now)).Search(db, criteria, now);
        var total = await query.CountAsync(ct);
        var ordered = input.Sort == "oldest" ? query.OrderBy(j => j.PublishedAt) : query.OrderByDescending(j => j.PublishedAt);
        var items = await ordered.ThenBy(j => j.Id).Skip((page - 1) * size).Take(size).Select(j => new
        {
            j.Id, j.Title, j.Company, j.CompanyLogoUrl, j.IsVerified, j.Location, j.City, j.District, j.WorkModel, j.EmploymentType, j.Seniority,
            j.SalaryRange, RequiredSkills = j.RequiredSkills.Take(8), j.PublishedAt, j.ApplicationDeadline, j.LastVerifiedAt, j.OriginalUrl,
            Source = db.JobSources.Where(s => s.Id == j.SourceId).Select(s => s.Name).First(),
            SourceCount = db.JobSourceLinks.Count(l => l.JobId == j.Id && l.IsActive)
        }).ToListAsync(ct);
        if (page == 1 && input.Past != true && JobSearchCriteria.StatTerm(criteria.Q) is { } term) await CountTerm(db, term, ct);
        return Results.Ok(new { items, total, page, size });
    }

    private static Task CountTerm(CareerDbContext db, string term, CancellationToken ct)
    {
        var day = PlanLimits.Today();
        return db.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO ""SearchStats"" (""Day"", ""Term"", ""Count"") VALUES ({day}, {term}, 1)
            ON CONFLICT (""Day"", ""Term"") DO UPDATE SET ""Count"" = ""SearchStats"".""Count"" + 1", ct);
    }

    public static async Task<List<TermCount>> TopTerms(CareerDbContext db, int days, int minimum, int take, CancellationToken ct)
    {
        var from = PlanLimits.Today().AddDays(-days);
        var rows = await db.SearchStats.Where(s => s.Day > from).GroupBy(s => s.Term).Select(g => new { g.Key, Count = g.Sum(x => x.Count) })
            .Where(x => x.Count >= minimum).OrderByDescending(x => x.Count).ThenBy(x => x.Key).Take(take).ToListAsync(ct);
        return rows.Select(r => new TermCount(r.Key, r.Count)).ToList();
    }

    /// <summary>Ana sayfa özeti. İlan içeriği taşımaz; yalnızca sayılar döner, bu yüzden üyelik gerekmez.</summary>
    public static async Task<IResult> Overview(CareerDbContext db, IDistributedCache cache, CancellationToken ct)
    {
        const string key = "public:job-overview";
        if (await cache.GetStringAsync(key, ct) is { Length: > 0 } cached) return Results.Content(cached, "application/json");
        var now = DateTime.UtcNow;
        var open = db.OpenJobs(now);
        var today = PlanLimits.StartOfTodayUtc();
        var categories = await open.Where(j => j.InTurkey && j.Category != null).GroupBy(j => j.Category!).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var primary = await open.GroupBy(j => j.SourceId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var names = await db.JobSources.AsNoTracking().ToDictionaryAsync(s => s.Id, s => new { s.Code, s.Name }, ct);
        var activeJobs = await open.CountAsync(ct);
        var result = new
        {
            activeJobs,
            turkeyJobs = await open.CountAsync(j => j.InTurkey, ct),
            newToday = await open.CountAsync(j => j.FirstSeenAt >= today, ct),
            publicJobs = await db.PublicJobs.CountAsync(j => j.IsActive && !j.IsHidden && j.ApplicationDeadline > now, ct),
            categories = JobCategories.Private.Where(c => categories.ContainsKey(c.Code)).Select(c => new { c.Code, c.Name, count = categories[c.Code] }).OrderByDescending(c => c.count),
            companies = (await open.Where(j => j.InTurkey && j.Company != JobQueries.UnknownCompany).GroupBy(j => j.Company)
                .Select(g => new { Name = g.Key, LogoUrl = g.Max(j => j.CompanyLogoUrl), Count = g.Count() }).OrderByDescending(g => g.Count).ThenBy(g => g.Name).Take(8).ToListAsync(ct)),
            sources = primary.Select(p => new { names[p.Key].Code, names[p.Key].Name, count = p.Count }).OrderByDescending(p => p.count),
            popularSearches = (await TopTerms(db, 30, 3, 8, ct)).Select(t => t.Term)
        };
        var json = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        // İlk eşitlemeden önceki boş özet saklanmaz; ilanlar gelir gelmez görünsün.
        if (activeJobs > 0) await cache.SetStringAsync(key, json, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) }, ct);
        return Results.Content(json, "application/json");
    }
}

public sealed record TermCount(string Term, int Count);
