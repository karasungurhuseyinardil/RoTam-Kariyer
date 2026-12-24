namespace RoTam.Domain;

public sealed class UserProfile
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = "";
    public string? City { get; set; }
    public string? Phone { get; set; }
    public string? EducationLevel { get; set; }
    public string? University { get; set; }
    public string? Department { get; set; }
    public int? GraduationYear { get; set; }
    public int? ExperienceMonths { get; set; }
    public string? CareerGoal { get; set; }
    public string? WorkPreference { get; set; }
    public decimal? SalaryExpectation { get; set; }
    public string? Skills { get; set; }
    public string? Languages { get; set; }
    public string? WorkHistory { get; set; }
    public string? SectorExperience { get; set; }
    public string? Occupation { get; set; }
    public string? Certifications { get; set; }
    public string? EmploymentPreference { get; set; }
    public string? PreferredSectors { get; set; }
}

public sealed class SubscriptionPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; }
    public List<PlanPrice> Prices { get; set; } = [];
    public List<PlanFeature> Features { get; set; } = [];
}

public sealed class PlanPrice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PlanId { get; set; }
    public string Period { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "TRY";
    public bool IsActive { get; set; }
}

public sealed class PlanFeature
{
    public Guid PlanId { get; set; }
    public string Feature { get; set; } = "";
    public int? MonthlyQuota { get; set; }
}

public enum SubscriptionStatus { Pending, Active, PastDue, Cancelled, Expired, Refunded }

public sealed class Subscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid PlanId { get; set; }
    public SubscriptionStatus Status { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime? RenewalDate { get; set; }
    public string PaymentProvider { get; set; } = "";
    public string? ExternalSubscriptionId { get; set; }
    public bool AutoRenew { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool HasAccess(DateTime utcNow) =>
        (Status == SubscriptionStatus.Active || Status == SubscriptionStatus.Cancelled)
        && StartDate <= utcNow && utcNow < EndDate;
}

public sealed class RefreshSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = "";
    public Guid FamilyId { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
