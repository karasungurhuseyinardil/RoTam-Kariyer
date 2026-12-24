using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;

namespace RoTam.Infrastructure;

public static class JobQueries
{
    private static string Pattern(string value) => "%" + value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    /// <summary>Kaynağın şirket adını vermediği ilanlarda görünen metin.</summary>
    public const string UnknownCompany = "Şirket belirtilmedi";

    /// <summary>Kapanan hub ilanı bu kadar gün sonra silinir. İlan servisindeki closed_retention_days ile aynıdır.</summary>
    public const int ClosedRetentionDays = 30;

    /// <summary>Puanlanacak havuz: şirketi ve ayrıntısı belli ilanlar, yalnızca özet veren kaynaklardan önce gelir.</summary>
    public static IOrderedQueryable<JobListing> BestFirst(this IQueryable<JobListing> jobs) => jobs
        .OrderByDescending(j => j.InTurkey).ThenBy(j => j.Company == UnknownCompany).ThenByDescending(j => j.PublishedAt).ThenBy(j => j.Id);

    /// <summary>Kaynağı açık, gizlenmemiş ve silinmemiş ilanlar.</summary>
    public static IQueryable<JobListing> VisibleJobs(this CareerDbContext db) => db.Jobs.AsNoTracking()
        .Where(j => !j.IsHidden && !j.IsDeleted && j.MergedIntoId == null && db.JobSources.Any(s => s.Id == j.SourceId && s.IsEnabled));

    public static IQueryable<JobListing> OpenJobs(this CareerDbContext db, DateTime now) => db.VisibleJobs()
        .Where(j => j.IsActive && (j.ApplicationDeadline == null || j.ApplicationDeadline > now));

    public static IQueryable<JobListing> PastJobs(this CareerDbContext db, DateTime now) => db.VisibleJobs()
        .Where(j => !j.IsActive || j.ApplicationDeadline <= now);

    public static IQueryable<JobListing> Search(this IQueryable<JobListing> jobs, CareerDbContext db, JobSearchCriteria c, DateTime now)
    {
        if (c.Q is not null) { var p = Pattern(c.Q); jobs = jobs.Where(j => EF.Functions.ILike(j.Title, p, "\\") || EF.Functions.ILike(j.Company, p, "\\")); }
        if (c.Company is not null) { var p = Pattern(c.Company); jobs = jobs.Where(j => EF.Functions.ILike(j.Company, p, "\\")); }
        if (c.City is not null)
        {
            // "istanbul", "ISTANBUL" ve "İstanbul" aynı ile gider; tanınmayan metin konumda aranır.
            var p = Pattern(c.City); var province = TurkishPlaces.FindProvince(c.City);
            jobs = jobs.Where(j => EF.Functions.ILike(j.Location, p, "\\") || (province != null && j.City == province));
        }
        if (c.District is not null) { var p = Pattern(c.District); jobs = jobs.Where(j => EF.Functions.ILike(j.Location, p, "\\") || (j.District != null && EF.Functions.ILike(j.District, p, "\\"))); }
        if (c.Category is not null) jobs = jobs.Where(j => j.Category == c.Category);
        if (c.Source is not null)
            jobs = jobs.Where(j => db.JobSources.Any(s => s.Id == j.SourceId && s.Code == c.Source)
                || db.JobSourceLinks.Any(l => l.JobId == j.Id && l.IsActive && l.SourceCode == c.Source));
        if (c.WorkModel is not null) { var p = Pattern(c.WorkModel); jobs = jobs.Where(j => EF.Functions.ILike(j.WorkModel, p, "\\")); }
        if (c.EmploymentType is not null) { var p = Pattern(c.EmploymentType); jobs = jobs.Where(j => EF.Functions.ILike(j.EmploymentType, p, "\\")); }
        if (c.Seniority == "entry") jobs = jobs.Where(j => j.Seniority == "entry" || j.MinimumExperienceMonths == 0);
        else if (c.Seniority is not null) jobs = jobs.Where(j => j.Seniority == c.Seniority);
        if (c.Skill is not null)
        {
            var skill = c.Skill.ToLowerInvariant();
            jobs = jobs.Where(j => j.RequiredSkills.Any(s => s.ToLower() == skill) || j.PreferredSkills.Any(s => s.ToLower() == skill));
        }
        // Maaş filtresi TL içindir. Maaşı yazmayan ilan, filtreyle bütünüyle kaybolmasın diye listede kalır.
        if (c.MinSalary is not null) jobs = jobs.Where(j => (j.MinimumSalary == null && j.MaximumSalary == null) || ((j.Currency == null || j.Currency == "TRY") && (j.MaximumSalary ?? j.MinimumSalary) >= c.MinSalary));
        if (c.MaxSalary is not null) jobs = jobs.Where(j => (j.MinimumSalary == null && j.MaximumSalary == null) || ((j.Currency == null || j.Currency == "TRY") && (j.MinimumSalary ?? j.MaximumSalary) <= c.MaxSalary));
        if (c.InTurkey is not null) jobs = jobs.Where(j => j.InTurkey == c.InTurkey);
        if (c.PublishedWithinDays is { } days) { var from = now.AddDays(-days); jobs = jobs.Where(j => j.PublishedAt >= from); }
        return jobs;
    }

    /// <summary>Birleştirilmiş ilanın güncel kaydına gider.</summary>
    public static async Task<Guid> CanonicalJobId(this CareerDbContext db, Guid id, CancellationToken ct)
    {
        for (var i = 0; i < 5; i++)
        {
            var next = await db.Jobs.Where(j => j.Id == id).Select(j => j.MergedIntoId).SingleOrDefaultAsync(ct);
            if (next is null) break;
            id = next.Value;
        }
        return id;
    }
}
