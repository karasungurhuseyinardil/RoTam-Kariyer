using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;

namespace RoTam.Infrastructure;

// IsFullSnapshot: kaynak tüm açık ilanlarını döndürür; listede olmayan eski kayıtlar yayından kaldırılır.
public sealed record SourceBatch(IReadOnlyList<JobInput> Jobs, IReadOnlyList<PublicJobInput> PublicJobs, bool IsFullSnapshot = false);

// Yalnızca erişimi ve kullanım izni doğrulanmış adaptörler DI üzerinden kaydedilir.
public interface IJobSourceProvider
{
    string Code { get; }
    Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct);
}

public sealed class JobIngestion(CareerDbContext db)
{
    private static bool Text(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max;
    private static bool Strings(string[]? values, int maxCount, int maxLength) =>
        values is not null && values.Length <= maxCount && values.All(v => Text(v, maxLength));
    private static void CheckSource(JobSource source, Guid id, string url, DateTimeOffset verified)
    {
        if (!source.IsEnabled || source.Id != id || !JobRules.IsAllowedUrl(url, source.AllowedHost)
            || verified.UtcDateTime > DateTime.UtcNow || verified.Year < 2000)
            throw new ArgumentException("Kaynak, bağlantı veya doğrulama tarihi geçersiz.");
    }

    public async Task Upsert(JobSource source, JobInput input, CancellationToken ct)
    {
        CheckSource(source, input.SourceId, input.OriginalUrl, input.LastVerifiedAt);
        if (!Text(input.ExternalId, 200) || !Text(input.Title, 250) || !Text(input.Company, 250)
            || !Text(input.Description, 50000) || !Text(input.Location, 250) || !Text(input.EmploymentType, 80)
            || !Text(input.WorkModel, 80) || !Strings(input.RequiredSkills, 100, 100)
            || !Strings(input.PreferredSkills, 100, 100) || input.PublishedAt > input.LastVerifiedAt
            || input.ApplicationDeadline <= input.PublishedAt || input.MinimumExperienceMonths is < 0 or > 1200
            || input.MinimumSalary is < 0 || input.MaximumSalary is < 0 || input.MinimumSalary > input.MaximumSalary
            || input.Sector?.Length > 100
            || (input.Category is not null && !JobCategories.IsKnown(JobKind.Private, input.Category)))
            throw new ArgumentException("İlan alanlarını ve tarihlerini kontrol edin.");
        var job = await db.Jobs.SingleOrDefaultAsync(x => x.SourceId == source.Id && x.ExternalId == input.ExternalId, ct);
        if (job is null) { job = new JobListing { SourceId = source.Id, ExternalId = input.ExternalId }; db.Jobs.Add(job); }
        job.Title = input.Title; job.Company = input.Company; job.Description = input.Description;
        job.Location = ProviderText.Cut(JobRules.CleanLocation(input.Location), 250); job.SalaryRange = input.SalaryRange; job.EmploymentType = input.EmploymentType;
        job.WorkModel = input.WorkModel; job.ExperienceLevel = input.ExperienceLevel;
        job.MinimumExperienceMonths = input.MinimumExperienceMonths; job.Sector = input.Sector;
        job.MinimumSalary = input.MinimumSalary; job.MaximumSalary = input.MaximumSalary;
        job.RequiredSkills = input.RequiredSkills; job.PreferredSkills = input.PreferredSkills;
        job.OriginalUrl = input.OriginalUrl; job.PublishedAt = input.PublishedAt.UtcDateTime;
        job.ApplicationDeadline = input.ApplicationDeadline?.UtcDateTime; job.LastVerifiedAt = input.LastVerifiedAt.UtcDateTime;
        job.IsActive = input.IsActive && !job.IsHidden && !job.IsDeleted && job.MergedIntoId is null;
        if (!job.CategoryLocked) job.Category = JobCategories.Classify(JobKind.Private, input.Title) ?? input.Category;
        job.InTurkey = input.InTurkey ?? TurkishPlaces.IsInTurkey(input.Location);
        job.City = job.InTurkey ? TurkishPlaces.FindProvince(input.Location) : null;
        job.Seniority = JobLabels.SeniorityFromTitle(input.Title);
    }

    public async Task Upsert(JobSource source, PublicJobInput input, CancellationToken ct)
    {
        CheckSource(source, input.SourceId, input.OriginalUrl, input.LastVerifiedAt);
        if (!Text(input.ExternalId, 200) || !Text(input.Institution, 250) || !Text(input.Title, 250)
            || !Text(input.City, 100) || input.Quota is < 1 || input.MinimumScore is < 0 or > 100
            || input.HistoricalBaseScore is < 0 or > 100 || input.ExamYear is < 2000 or > 2100
            || input.StartDate >= input.ApplicationDeadline || !Strings(input.QualificationCodes, 100, 20)
            || !Strings(input.SpecialConditions, 100, 1000)
            || (input.EducationLevel is not null && !Enum.IsDefined(input.EducationLevel.Value))
            || (input.MinimumScore is not null && string.IsNullOrWhiteSpace(input.ScoreType)))
            throw new ArgumentException("Kamu ilanı alanlarını ve şartlarını kontrol edin.");
        var job = await db.PublicJobs.SingleOrDefaultAsync(x => x.SourceId == source.Id && x.ExternalId == input.ExternalId, ct);
        if (job is null) { job = new PublicJobAnnouncement { SourceId = source.Id, ExternalId = input.ExternalId }; db.PublicJobs.Add(job); }
        job.Institution = input.Institution; job.Title = input.Title; job.Quota = input.Quota; job.City = input.City;
        job.District = input.District; job.EducationLevel = input.EducationLevel; job.Department = input.Department;
        job.ScoreType = input.ScoreType; job.ExamYear = input.ExamYear; job.MinimumScore = input.MinimumScore;
        job.HistoricalBaseScore = input.HistoricalBaseScore; job.QualificationCodes = input.QualificationCodes;
        job.SpecialConditions = input.SpecialConditions; job.RequirementsVerified = input.RequirementsVerified;
        job.StartDate = input.StartDate.UtcDateTime; job.ApplicationDeadline = input.ApplicationDeadline.UtcDateTime;
        job.OriginalUrl = input.OriginalUrl; job.LastVerifiedAt = input.LastVerifiedAt.UtcDateTime; job.IsActive = input.IsActive && !job.IsHidden;
        job.Category = JobCategories.Classify(JobKind.Public, input.Title);
    }
}
