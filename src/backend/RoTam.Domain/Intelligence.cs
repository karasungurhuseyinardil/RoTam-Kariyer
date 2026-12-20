namespace RoTam.Domain;

public sealed class CvDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Format { get; set; } = "";
    public long Size { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public byte[]? Analysis { get; set; }
    public DateTime? AnalyzedAt { get; set; }
}
public sealed class AiConsent
{
    public Guid UserId { get; set; }
    public string Provider { get; set; } = "";
    public bool Granted { get; set; }
    public DateTime UpdatedAt { get; set; }
}
public sealed class AiUsageCounter
{
    public Guid UserId { get; set; }
    public string Period { get; set; } = "";
    public int Count { get; set; }
}
public sealed class AiUsageLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Operation { get; set; } = "";
    public string Feature { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
public sealed class ProfileAnalysis
{
    public Guid UserId { get; set; }
    public byte[] Content { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}
public sealed class CareerConversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<CareerMessage> Messages { get; set; } = [];
}
public sealed class CareerMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public string Role { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
public sealed class MatchingConfiguration
{
    public int Id { get; set; } = 1;
    public int Version { get; set; } = 1;
    public int Skills { get; set; } = 30;
    public int Experience { get; set; } = 20;
    public int Description { get; set; } = 20;
    public int Location { get; set; } = 10;
    public int Sector { get; set; } = 10;
    public int Expectations { get; set; } = 10;
}
public sealed class JobEmbedding
{
    public Guid JobId { get; set; }
    public string Model { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public float[] Vector { get; set; } = [];
}
public sealed class JobMatch
{
    public Guid UserId { get; set; }
    public Guid JobId { get; set; }
    public double Score { get; set; }
    public double Coverage { get; set; }
    public string Details { get; set; } = "";
    public int WeightVersion { get; set; }
    public DateTime CalculatedAt { get; set; }
}
