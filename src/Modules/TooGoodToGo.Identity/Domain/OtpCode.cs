namespace TooGoodToGo.Identity.Domain;

public class OtpCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Phone { get; set; }

    /// <summary>Hash of the code; the plain code is never stored.</summary>
    public required string CodeHash { get; set; }

    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
}
