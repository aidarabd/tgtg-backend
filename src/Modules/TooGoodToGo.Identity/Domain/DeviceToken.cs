namespace TooGoodToGo.Identity.Domain;

public enum DevicePlatform
{
    Android = 0,
    Ios = 1,
}

/// <summary>A device registered for push notifications.</summary>
public class DeviceToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public DevicePlatform Platform { get; set; }

    /// <summary>FCM token.</summary>
    public required string PushToken { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
