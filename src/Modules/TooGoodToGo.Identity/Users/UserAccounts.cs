using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Persistence;

namespace TooGoodToGo.Identity.Users;

public sealed record UserSummary(Guid Id, string Phone, string? FirstName, string? LastName, bool IsBlocked);

/// <summary>
/// What other modules may do with user accounts: look users up and grant or take away roles.
/// They go through here instead of touching the identity tables.
/// A role change shows in the user's access token from their next login or token refresh.
/// </summary>
public sealed class UserAccounts(IdentityDbContext db, TimeProvider clock)
{
    /// <summary>Finds the user by phone or creates one, and makes sure they have the role.</summary>
    /// <param name="phone">Already normalized E.164 number.</param>
    public async Task<UserSummary> EnsureWithRoleAsync(string phone, UserRole role, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var user = await db.Users.Include(x => x.Roles).FirstOrDefaultAsync(x => x.Phone == phone, ct);
        if (user is null)
        {
            user = new User { Phone = phone, CreatedAt = now };
            db.Users.Add(user);
        }

        if (!user.HasRole(role))
            user.Roles.Add(new UserRoleAssignment { UserId = user.Id, Role = role, CreatedAt = now });

        await db.SaveChangesAsync(ct);
        return ToSummary(user);
    }

    /// <summary>Takes the role away. Does nothing when the user does not have it.</summary>
    public async Task RemoveRoleAsync(Guid userId, UserRole role, CancellationToken ct = default)
    {
        var assignment = await db.UserRoles.FirstOrDefaultAsync(x => x.UserId == userId && x.Role == role, ct);
        if (assignment is null) return;
        db.UserRoles.Remove(assignment);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return new Dictionary<Guid, UserSummary>();
        return await db.Users.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ToSummary, ct);
    }

    private static UserSummary ToSummary(User u) => new(u.Id, u.Phone, u.FirstName, u.LastName, u.IsBlocked);
}
