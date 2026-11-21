using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Identity.Contracts;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Persistence;

namespace TooGoodToGo.Identity.Controllers;

[Route("api/users/me")]
[Authorize]
public class UsersController(IdentityDbContext db, TimeProvider clock) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetMe(CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == CurrentUserId, ct);
        return u is null ? Unauthorized() : Ok(ToDto(u));
    }

    [HttpPatch]
    public async Task<IActionResult> UpdateMe(UpdateProfileDto dto, CancellationToken ct)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == CurrentUserId, ct);
        if (u is null) return Unauthorized();

        var first = Clean(dto.FirstName);
        var last = Clean(dto.LastName);
        var email = Clean(dto.Email);
        if (first is { Length: > 100 } || last is { Length: > 100 })
            return Fail(400, "invalid_name", "Name is longer than 100 characters");
        if (email is not null && (email.Length > 256 || !IsEmail(email)))
            return Fail(400, "invalid_email", "Email is invalid");

        u.FirstName = first;
        u.LastName = last;
        u.Email = email;
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(u));
    }

    /// <summary>Registers (or moves to this user) a device for push notifications.</summary>
    [HttpPut("device-tokens")]
    public async Task<IActionResult> RegisterDevice(RegisterDeviceDto dto, CancellationToken ct)
    {
        var token = Clean(dto.PushToken);
        if (token is null || token.Length > 512)
            return Fail(400, "invalid_push_token", "Push token is required (max 512 characters)");

        var existing = await db.DeviceTokens.FirstOrDefaultAsync(x => x.PushToken == token, ct);
        if (existing is null)
            db.DeviceTokens.Add(new DeviceToken
            {
                UserId = CurrentUserId, Platform = dto.Platform, PushToken = token, CreatedAt = clock.GetUtcNow(),
            });
        else
        {
            // the same device after another user logged in on it
            existing.UserId = CurrentUserId;
            existing.Platform = dto.Platform;
        }
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("device-tokens")]
    public async Task<IActionResult> UnregisterDevice([FromBody] UnregisterDeviceDto dto, CancellationToken ct)
    {
        var token = Clean(dto.PushToken);
        if (token is null) return NoContent();
        var userId = CurrentUserId;
        await db.DeviceTokens.Where(x => x.PushToken == token && x.UserId == userId).ExecuteDeleteAsync(ct);
        return NoContent();
    }

    private static ProfileDto ToDto(User u) => new(u.Id, u.Phone, u.Role, u.FirstName, u.LastName, u.Email);

    private static bool IsEmail(string s) =>
        MailAddress.TryCreate(s, out var m) && m.Address == s && s.Contains('.', StringComparison.Ordinal);
}
