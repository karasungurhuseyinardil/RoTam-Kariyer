namespace RoTam.Domain;

public enum EducationLevel { Secondary, Associate, Bachelor, Graduate }
public enum JobSourceMode { Manual, AuthorizedApi }

public sealed class JobSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string AllowedHost { get; set; } = "";
    public string? FeedUrl { get; set; }
    public JobKind TargetKind { get; set; } = JobKind.Private;
    public JobSourceMode Mode { get; set; }
    public bool IsEnabled { get; set; }
    public DateTime? LastSyncAt { get; set; }
    public string? LastSyncStatus { get; set; }
    /// <summary>Kaynağı ilan servisi (src/jobhub) toplar. Servis yapılandırılmışsa bu API aynı kaynağı ayrıca çekmez.</summary>
    public bool HubManaged { get; set; }
}

public sealed class JobListing
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SourceId { get; set; }
    public string ExternalId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Company { get; set; } = "";
    public string Description { get; set; } = "";
    public string Location { get; set; } = "";
    public string? SalaryRange { get; set; }
    public string EmploymentType { get; set; } = "";
    public string WorkModel { get; set; } = "";
    public string? ExperienceLevel { get; set; }
    public int? MinimumExperienceMonths { get; set; }
    public string? Sector { get; set; }
    public string? Category { get; set; }
    /// <summary>Kategoriyi yönetici seçti; eşitleme değiştirmez.</summary>
    public bool CategoryLocked { get; set; }
    public bool InTurkey { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    /// <summary>entry, junior, mid, senior veya lead.</summary>
    public string? Seniority { get; set; }
    public EducationLevel? EducationLevel { get; set; }
    public string? Currency { get; set; }
    public string? CompanyLogoUrl { get; set; }
    public bool IsVerified { get; set; }
    /// <summary>RoTam'a ilk eklendiği an; bildirimler ve "yeni ilan" sayıları bunu kullanır.</summary>
    public DateTime FirstSeenAt { get; set; } = DateTime.UtcNow;
    /// <summary>İlan servisindeki karşılığı ve en son uygulanan değişiklik numarası.</summary>
    public Guid? HubJobId { get; set; }
    public long HubRevision { get; set; }
    public Guid? MergedIntoId { get; set; }
    /// <summary>Yönetici sildi. Kullanıcı kayıtları bağlı olabildiği için satır tutulur, hiçbir yerde gösterilmez.</summary>
    public bool IsDeleted { get; set; }
    public decimal? MinimumSalary { get; set; }
    public decimal? MaximumSalary { get; set; }
    public string[] RequiredSkills { get; set; } = [];
    public string[] PreferredSkills { get; set; } = [];
    public string OriginalUrl { get; set; } = "";
    /// <summary>İşverenin doğrudan verdiği ilanda adayın başvuracağı telefon veya e-posta.</summary>
    public string? ApplyContact { get; set; }
    public DateTime PublishedAt { get; set; }
    public DateTime? ApplicationDeadline { get; set; }
    public DateTime LastVerifiedAt { get; set; }
    public bool IsActive { get; set; }
    /// <summary>Yönetici gizledi; eşitleme yeniden yayınlamaz ve geçmişte görünmez.</summary>
    public bool IsHidden { get; set; }
}

/// <summary>İlanın yayınlandığı platformlardan biri. Aynı ilan birden fazla kaynakta olabilir.</summary>
public sealed class JobSourceLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobId { get; set; }
    public string SourceCode { get; set; } = "";
    public string SourceName { get; set; } = "";
    public string Url { get; set; } = "";
    public bool IsActive { get; set; }
}

public enum EmailFrequency { None, Instant, Daily, Weekly }

public sealed class SavedSearch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>JobSearchCriteria'nın JSON hali.</summary>
    public string Criteria { get; set; } = "{}";
    public EmailFrequency EmailFrequency { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastCheckedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Bir ilanın bir kullanıcıya bildirildiğini tutar; aynı ilan ikinci kez bildirilmez.</summary>
public sealed class JobAlert
{
    public Guid UserId { get; set; }
    public Guid JobId { get; set; }
    public Guid? SavedSearchId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EmailedAt { get; set; }
}

/// <summary>Günlük ilan görüntüleme sınırı için sayaç. 30 gün sonra silinir.</summary>
public sealed class JobView
{
    public Guid UserId { get; set; }
    public DateOnly Day { get; set; }
    public Guid JobId { get; set; }
}

/// <summary>Arama terimlerinin günlük toplamı. Kullanıcıyla ilişkilendirilmez.</summary>
public sealed class SearchStat
{
    public DateOnly Day { get; set; }
    public string Term { get; set; } = "";
    public int Count { get; set; }
}

public sealed class PublicJobAnnouncement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SourceId { get; set; }
    public string ExternalId { get; set; } = "";
    public string Institution { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Category { get; set; }
    public int? Quota { get; set; }
    public string City { get; set; } = "";
    public string? District { get; set; }
    public EducationLevel? EducationLevel { get; set; }
    public string? Department { get; set; }
    public string? ScoreType { get; set; }
    public int? ExamYear { get; set; }
    public decimal? MinimumScore { get; set; }
    public decimal? HistoricalBaseScore { get; set; }
    public string[] QualificationCodes { get; set; } = [];
    public string[] SpecialConditions { get; set; } = [];
    public bool RequirementsVerified { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime ApplicationDeadline { get; set; }
    public string OriginalUrl { get; set; } = "";
    public DateTime LastVerifiedAt { get; set; }
    public bool IsActive { get; set; }
    /// <summary>Yönetici gizledi; eşitleme yeniden yayınlamaz ve geçmişte görünmez.</summary>
    public bool IsHidden { get; set; }
}

public enum SubmissionStatus { Pending, Approved, Rejected }

/// <summary>İşverenin siteden gönderdiği, yönetici onayı bekleyen ilan.</summary>
public sealed class JobSubmission
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Company { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string City { get; set; } = "";
    public string Description { get; set; } = "";
    public string EmploymentType { get; set; } = "";
    public string WorkModel { get; set; } = "";
    public string? SalaryRange { get; set; }
    public string ApplyContact { get; set; } = "";
    public string SubmitterName { get; set; } = "";
    public string SubmitterEmail { get; set; } = "";
    public SubmissionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public sealed class KpssProfile
{
    public Guid UserId { get; set; }
    public EducationLevel? EducationLevel { get; set; }
    public string? Department { get; set; }
    public string[] QualificationCodes { get; set; } = [];
    public bool QualificationCodesComplete { get; set; }
    public string[] PreferredCities { get; set; } = [];
    public string[] PreferredInstitutions { get; set; } = [];
    public List<KpssExamScore> Scores { get; set; } = [];
}
public sealed class KpssExamScore
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string ScoreType { get; set; } = "";
    public int ExamYear { get; set; }
    public decimal Score { get; set; }
}
