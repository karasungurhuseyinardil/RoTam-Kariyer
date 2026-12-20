namespace RoTam.Domain;

public sealed class WhatsAppAccount
{
    public Guid UserId { get; set; }
    public string? PhoneHash { get; set; }
    public byte[]? Phone { get; set; }
    public string? ChallengeHash { get; set; }
    public DateTime? ChallengeExpiresAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public bool OptedIn { get; set; }
}

public enum InboxStatus { Pending, Processing, Ready, Sending, Sent, Failed, Uncertain, Skipped }
public sealed class WhatsAppMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string MetaId { get; set; } = "";
    public Guid UserId { get; set; }
    public byte[] Content { get; set; } = [];
    public byte[]? Reply { get; set; }
    public bool IsLinkConfirmation { get; set; }
    public bool IsAiReply { get; set; }
    public DateTime ReceivedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LeaseUntil { get; set; }
    public Guid? LeaseId { get; set; }
    public InboxStatus Status { get; set; }
    public int Attempts { get; set; }
}

public sealed class NotificationPreference
{
    public Guid UserId { get; set; }
    public bool JobAlerts { get; set; }
}
public sealed class UserNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Kind { get; set; } = "";
    public Guid ReferenceId { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}
