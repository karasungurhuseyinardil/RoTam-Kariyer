namespace RoTam.Domain;

public enum PaymentStatus { Pending, Succeeded, Failed, Refunded, Cancelled }

public sealed class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? SubscriptionId { get; set; }
    public Guid PlanPriceId { get; set; }
    public string Provider { get; set; } = "";
    public string ExternalPaymentId { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "TRY";
    public PaymentStatus Status { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class PaymentTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PaymentId { get; set; }
    public string Provider { get; set; } = "";
    public string ExternalEventId { get; set; } = "";
    public string EventType { get; set; } = "";
    public PaymentStatus Status { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "TRY";
    public string PayloadHash { get; set; } = "";
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}

public sealed class SubscriptionEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SubscriptionId { get; set; }
    public string EventType { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}

public enum JobKind { Private, Public }

public sealed class JobReference
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public JobKind Kind { get; set; }
    public Guid? PrivateJobId { get; set; }
    public Guid? PublicJobId { get; set; }
}

public sealed class SavedJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid JobReferenceId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum ApplicationStatus { Draft, Applied, Interview, Offer, Rejected, Withdrawn }

public sealed class JobApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid JobReferenceId { get; set; }
    public ApplicationStatus Status { get; set; } = ApplicationStatus.Draft;
    public string? Notes { get; set; }
    public DateTime? AppliedAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public enum PushPlatform { Android, Ios }

public sealed class PushDevice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public PushPlatform Platform { get; set; }
    public string TokenHash { get; set; } = "";
    public byte[] EncryptedToken { get; set; } = [];
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
