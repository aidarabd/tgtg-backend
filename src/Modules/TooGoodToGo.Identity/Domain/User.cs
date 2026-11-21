namespace TooGoodToGo.Identity.Domain;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Phone number in E.164 format, e.g. +77001234567.</summary>
    public required string Phone { get; set; }

    public UserRole Role { get; set; } = UserRole.Buyer;

    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }

    public bool IsBlocked { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }

    public List<RefreshToken> RefreshTokens { get; set; } = [];
    public List<UserAddress> Addresses { get; set; } = [];
    public List<DeviceToken> DeviceTokens { get; set; } = [];
}
