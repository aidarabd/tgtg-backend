using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Identity.Contracts;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Persistence;

namespace TooGoodToGo.Identity.Controllers;

[Route("api/users/me/addresses")]
[Authorize]
public class AddressesController(IdentityDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var userId = CurrentUserId;
        var list = await db.UserAddresses.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.IsDefault).ThenBy(x => x.AddressLine)
            .Select(x => new AddressDto(x.Id, x.LabelId, x.Label!.Code, x.CustomLabel, x.AddressLine,
                x.Lat, x.Lng, x.EntranceComment, x.IsDefault))
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpPost]
    public async Task<IActionResult> Create(SaveAddressDto dto, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (await Validate(dto, ct) is { } error) return error;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var hasAny = await db.UserAddresses.AnyAsync(x => x.UserId == userId, ct);
        var makeDefault = dto.IsDefault || !hasAny; // the first address is always the default
        if (makeDefault) await ClearDefault(userId, null, ct);

        var a = new UserAddress { UserId = userId, AddressLine = Clean(dto.AddressLine)!, IsDefault = makeDefault };
        Apply(a, dto);
        db.UserAddresses.Add(a);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Created($"/api/users/me/addresses/{a.Id}", await Load(a.Id, ct));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, SaveAddressDto dto, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (await Validate(dto, ct) is { } error) return error;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var a = await db.UserAddresses.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
        if (a is null) return NotFound();

        if (dto.IsDefault && !a.IsDefault) await ClearDefault(userId, a.Id, ct);
        // the only way to lose the default is to make another address the default
        a.IsDefault = dto.IsDefault || a.IsDefault;
        a.AddressLine = Clean(dto.AddressLine)!;
        Apply(a, dto);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(await Load(a.Id, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var userId = CurrentUserId;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var a = await db.UserAddresses.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
        if (a is null) return NotFound();

        db.UserAddresses.Remove(a);
        await db.SaveChangesAsync(ct);

        if (a.IsDefault)
        {
            // promote another address so the user still has a default
            var next = await db.UserAddresses.Where(x => x.UserId == userId).OrderBy(x => x.AddressLine).FirstOrDefaultAsync(ct);
            if (next is not null)
            {
                next.IsDefault = true;
                await db.SaveChangesAsync(ct);
            }
        }
        await tx.CommitAsync(ct);
        return NoContent();
    }

    private static void Apply(UserAddress a, SaveAddressDto dto)
    {
        a.LabelId = dto.LabelId;
        a.CustomLabel = Clean(dto.CustomLabel);
        a.Lat = dto.Lat;
        a.Lng = dto.Lng;
        a.EntranceComment = Clean(dto.EntranceComment);
    }

    private Task ClearDefault(Guid userId, Guid? except, CancellationToken ct) =>
        db.UserAddresses.Where(x => x.UserId == userId && x.IsDefault && x.Id != except)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDefault, false), ct);

    private Task<AddressDto> Load(Guid id, CancellationToken ct) =>
        db.UserAddresses.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new AddressDto(x.Id, x.LabelId, x.Label!.Code, x.CustomLabel, x.AddressLine,
                x.Lat, x.Lng, x.EntranceComment, x.IsDefault))
            .FirstAsync(ct);

    private async Task<IActionResult?> Validate(SaveAddressDto dto, CancellationToken ct)
    {
        var line = Clean(dto.AddressLine);
        if (line is null || line.Length > 512)
            return Fail(400, "invalid_address", "Address is required (max 512 characters)");
        if (Clean(dto.CustomLabel) is { Length: > 64 })
            return Fail(400, "invalid_label", "Custom label is longer than 64 characters");
        if (Clean(dto.EntranceComment) is { Length: > 512 })
            return Fail(400, "invalid_comment", "Comment is longer than 512 characters");
        if (dto.Lat is < -90 or > 90 || dto.Lng is < -180 or > 180 || (dto.Lat is null) != (dto.Lng is null))
            return Fail(400, "invalid_coordinates", "Lat/lng must be given together and be valid");
        if (dto.LabelId is { } labelId && !await db.AddressLabels.AnyAsync(x => x.Id == labelId && x.IsActive, ct))
            return Fail(400, "invalid_label", "Unknown address label");
        return null;
    }
}
