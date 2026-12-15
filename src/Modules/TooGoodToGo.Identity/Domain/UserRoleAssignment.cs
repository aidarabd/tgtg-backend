namespace TooGoodToGo.Identity.Domain;

/// <summary>A role the user has. A user has each role at most once.</summary>
public class UserRoleAssignment
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public UserRole Role { get; set; }

    /// <summary>When the user got the role (signed up as a courier, was approved as a seller...).</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
