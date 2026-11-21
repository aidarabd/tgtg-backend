using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Persistence;

namespace TooGoodToGo.Identity.Auth;

public sealed record UserDto(Guid Id, string Phone, string Role, string? FirstName, string? LastName, string? Email);

public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    bool IsNewUser,
    UserDto User);

public enum VerifyStatus { Success, Invalid, Expired, TooManyAttempts, Blocked }

public sealed record VerifyOutcome(VerifyStatus Status, AuthResponse? Response = null);

public sealed class AuthService(IdentityDbContext db, OtpService otp, TokenService tokens, TimeProvider clock)
{
    public async Task<VerifyOutcome> VerifyOtpAsync(
        string phone, string code, string? deviceId, string? deviceName, CancellationToken ct = default)
    {
        var result = await otp.VerifyAsync(phone, code, ct);
        if (result != OtpVerifyResult.Success)
        {
            return new(result switch
            {
                OtpVerifyResult.Expired => VerifyStatus.Expired,
                OtpVerifyResult.TooManyAttempts => VerifyStatus.TooManyAttempts,
                _ => VerifyStatus.Invalid,
            });
        }

        var now = clock.GetUtcNow();
        var user = await db.Users.FirstOrDefaultAsync(x => x.Phone == phone, ct);
        var isNew = user is null;

        if (user is null)
        {
            user = new User { Phone = phone, CreatedAt = now };
            db.Users.Add(user);
        }
        else if (user.IsBlocked)
        {
            return new(VerifyStatus.Blocked);
        }

        user.LastLoginAt = now;
        var response = await IssueAsync(user, isNew, deviceId, deviceName, ct);
        return new(VerifyStatus.Success, response);
    }

    /// <summary>Rotates a refresh token. Returns null if it is unknown, expired, revoked or reused.</summary>
    public async Task<AuthResponse?> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var hash = TokenService.HashRefreshToken(refreshToken);

        var stored = await db.RefreshTokens.Include(x => x.User).FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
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
            new UserDto(user.Id, user.Phone, user.Role.ToString(), user.FirstName, user.LastName, user.Email));
    }
}
