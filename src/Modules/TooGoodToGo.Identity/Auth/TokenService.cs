using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TooGoodToGo.Identity.Configuration;
using TooGoodToGo.Identity.Domain;

namespace TooGoodToGo.Identity.Auth;

public sealed class TokenService(IOptions<JwtOptions> options, TimeProvider clock)
{
    private readonly JwtOptions _o = options.Value;

    public (string Token, DateTimeOffset ExpiresAt) CreateAccessToken(User user)
    {
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(_o.AccessMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _o.Issuer,
            Audience = _o.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            // One "role" claim per role (an array in the JWT); needs user.Roles loaded.
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim("phone", user.Phone),
                ..user.RoleList().Select(r => new Claim("role", r.ToString())),
            ]),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_o.Secret)),
                SecurityAlgorithms.HmacSha256),
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }

    /// <summary>Creates an opaque refresh token. Only its hash is stored.</summary>
    public (string Plain, RefreshToken Entity) CreateRefreshToken(User user, string? deviceId, string? deviceName)
    {
        var now = clock.GetUtcNow();
        var plain = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

        var entity = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashRefreshToken(plain),
            DeviceId = deviceId,
            DeviceName = deviceName,
            CreatedAt = now,
            ExpiresAt = now.AddDays(_o.RefreshDays),
        };
        return (plain, entity);
    }

    public static string HashRefreshToken(string plain) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plain)));
}
