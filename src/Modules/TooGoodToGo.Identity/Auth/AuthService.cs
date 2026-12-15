using Microsoft.EntityFrameworkCore;
using Npgsql;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Persistence;

namespace TooGoodToGo.Identity.Auth;

public sealed record UserDto(
    Guid Id, string Phone, IReadOnlyList<UserRole> Roles, string? FirstName, string? LastName, string? Email);

public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    bool IsNewUser,
    UserDto User);

public enum VerifyStatus
{
    Success, Invalid, Expired, TooManyAttempts, Blocked,
    UserNotFound, RoleNotRegistered, AlreadyRegistered, RoleNotAllowed,
}

public sealed record VerifyOutcome(VerifyStatus Status, AuthResponse? Response = null);

/// <param name="Phone">Already normalized E.164 number.</param>
public sealed record RegisterRequest(
    string Phone, string Code, UserRole Role,
    string? FirstName, string? LastName, string? Email,
    string? DeviceId, string? DeviceName);

/// <summary>
/// One account per phone, with any number of roles. Each app logs in with its own role
/// (buyer app: Buyer, courier app: Courier, seller web: Seller); registering in another app adds that role.
/// </summary>
public sealed class AuthService(IdentityDbContext db, OtpService otp, TokenService tokens, TimeProvider clock)
{
    /// <summary>
    /// Roles a person can pick when signing up. SellerStaff is added by a seller, Admin by another admin.
    /// </summary>
    public static readonly IReadOnlySet<UserRole> SelfRegisterRoles =
        new HashSet<UserRole> { UserRole.Buyer, UserRole.Seller, UserRole.Courier };

    /// <summary>
    /// Logs in a user who has <paramref name="role"/>. When the phone has no account (UserNotFound) or not this role
    /// (RoleNotRegistered) the code stays valid, so the app can show sign-up and pass the same code to
    /// <see cref="RegisterAsync"/>.
    /// </summary>
    public async Task<VerifyOutcome> LoginAsync(
        string phone, string code, UserRole role, string? deviceId, string? deviceName, CancellationToken ct = default)
    {
        var user = await db.Users.Include(x => x.Roles).FirstOrDefaultAsync(x => x.Phone == phone, ct);
        var canLogIn = user is not null && user.HasRole(role);

        // The code is checked first, so whether a phone is registered cannot be learned without a valid code.
        var result = await otp.VerifyAsync(phone, code, consume: canLogIn, ct);
        if (result != OtpVerifyResult.Success) return new(ToStatus(result));

        if (user is null) return new(VerifyStatus.UserNotFound);
        if (user.IsBlocked) return new(VerifyStatus.Blocked);
        if (!canLogIn) return new(VerifyStatus.RoleNotRegistered);

        user.LastLoginAt = clock.GetUtcNow();
        return new(VerifyStatus.Success, await IssueAsync(user, false, deviceId, deviceName, ct));
    }

    /// <summary>
    /// Creates an account with the chosen role, or adds the role to the existing account of this phone
    /// (profile fields fill only what is still empty). Logs the user in.
    /// </summary>
    public async Task<VerifyOutcome> RegisterAsync(RegisterRequest req, CancellationToken ct = default)
    {
        if (!SelfRegisterRoles.Contains(req.Role)) return new(VerifyStatus.RoleNotAllowed);

        var user = await db.Users.Include(x => x.Roles).FirstOrDefaultAsync(x => x.Phone == req.Phone, ct);
        var hasRole = user is not null && user.HasRole(req.Role);

        // Already registered with this role: keep the code, the app will log in with it.
        var result = await otp.VerifyAsync(req.Phone, req.Code, consume: !hasRole, ct);
        if (result != OtpVerifyResult.Success) return new(ToStatus(result));
        if (hasRole) return new(VerifyStatus.AlreadyRegistered);
        if (user is { IsBlocked: true }) return new(VerifyStatus.Blocked);

        var now = clock.GetUtcNow();
        var isNew = user is null;
        if (user is null)
        {
            user = new User { Phone = req.Phone, CreatedAt = now };
            db.Users.Add(user);
        }

        user.FirstName ??= req.FirstName;
        user.LastName ??= req.LastName;
        user.Email ??= req.Email;
        user.LastLoginAt = now;
        user.Roles.Add(new UserRoleAssignment { UserId = user.Id, Role = req.Role, CreatedAt = now });

        try
        {
            return new(VerifyStatus.Success, await IssueAsync(user, isNew, req.DeviceId, req.DeviceName, ct));
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return new(VerifyStatus.AlreadyRegistered); // the same phone or role registered in a parallel request
        }
    }

    private static VerifyStatus ToStatus(OtpVerifyResult result) => result switch
    {
        OtpVerifyResult.Expired => VerifyStatus.Expired,
        OtpVerifyResult.TooManyAttempts => VerifyStatus.TooManyAttempts,
        _ => VerifyStatus.Invalid,
    };

    /// <summary>Rotates a refresh token. Returns null if it is unknown, expired, revoked or reused.</summary>
    public async Task<AuthResponse?> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var hash = TokenService.HashRefreshToken(refreshToken);

        var stored = await db.RefreshTokens.Include(x => x.User).ThenInclude(u => u.Roles).FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (stored is null) return null;

        if (stored.RevokedAt is not null)
        {
            // A rotated token was presented again: assume it leaked, end every session of this user.
            if (stored.ReplacedByTokenId is not null)
            {
                var active = await db.RefreshTokens
                    .Where(x => x.UserId == stored.UserId && x.RevokedAt == null).ToListAsync(ct);
                foreach (var t in active) t.RevokedAt = now;
                await db.SaveChangesAsync(ct);
            }
            return null;
        }

        if (!stored.IsActive(now) || stored.User.IsBlocked) return null;

        stored.RevokedAt = now;
        var response = await IssueAsync(stored.User, false, stored.DeviceId, stored.DeviceName, ct, replacing: stored);
        return response;
    }

    /// <summary>Revokes the given refresh token. Always succeeds (idempotent).</summary>
    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = TokenService.HashRefreshToken(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (stored is { RevokedAt: null })
        {
            stored.RevokedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<AuthResponse> IssueAsync(
        User user, bool isNew, string? deviceId, string? deviceName, CancellationToken ct, RefreshToken? replacing = null)
    {
        var (access, accessExpires) = tokens.CreateAccessToken(user);
        var (plain, entity) = tokens.CreateRefreshToken(user, deviceId, deviceName);
        db.RefreshTokens.Add(entity);
        if (replacing is not null) replacing.ReplacedByTokenId = entity.Id;
        await db.SaveChangesAsync(ct);

        return new AuthResponse(access, accessExpires, plain, entity.ExpiresAt, isNew,
            new UserDto(user.Id, user.Phone, user.RoleList(), user.FirstName, user.LastName, user.Email));
    }
}
