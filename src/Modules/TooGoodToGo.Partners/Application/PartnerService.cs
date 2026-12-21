using Microsoft.EntityFrameworkCore;
using Npgsql;
using TooGoodToGo.Identity.Users;
using TooGoodToGo.Partners.Contracts;
using TooGoodToGo.Partners.Domain;
using TooGoodToGo.Partners.Persistence;

namespace TooGoodToGo.Partners.Application;

/// <summary>
/// Partner applications: the seller applies and fixes a rejected application (US-038);
/// the admin approves, rejects, blocks and unblocks (US-051, US-052).
/// </summary>
public sealed class PartnerService(PartnersDbContext db, UserAccounts users, TimeProvider clock)
{
    public const int MaxPageSize = 200;

    // ---- seller

    public async Task<Result<PartnerDto>> GetMineAsync(Guid ownerId, CancellationToken ct = default)
    {
        var p = await db.Partners.AsNoTracking().FirstOrDefaultAsync(x => x.OwnerUserId == ownerId, ct);
        return p is null ? NoPartner : await ToDtoAsync(p, ct);
    }

    public async Task<Result<PartnerDto>> ApplyAsync(Guid ownerId, SavePartnerDto dto, CancellationToken ct = default)
    {
        if (Validate(dto, out var legalName, out var taxId) is { } error) return error;
        if (await db.Partners.AnyAsync(x => x.OwnerUserId == ownerId, ct)) return AlreadyApplied;

        var now = clock.GetUtcNow();
        var p = new Partner { OwnerUserId = ownerId, LegalName = legalName, TaxId = taxId, CreatedAt = now, UpdatedAt = now };
        db.Partners.Add(p);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return AlreadyApplied; // a parallel request applied first
        }
        return await ToDtoAsync(p, ct);
    }

    /// <summary>Editable while pending or rejected; a rejected application goes back to the admin.</summary>
    public async Task<Result<PartnerDto>> UpdateMineAsync(Guid ownerId, SavePartnerDto dto, CancellationToken ct = default)
    {
        if (Validate(dto, out var legalName, out var taxId) is { } error) return error;

        var p = await db.Partners.FirstOrDefaultAsync(x => x.OwnerUserId == ownerId, ct);
        if (p is null) return NoPartner;
        if (p.Status is PartnerStatus.Approved or PartnerStatus.Blocked)
            return Error.Conflict("partner_locked", "An approved partner's details are changed through the platform admin");

        p.LegalName = legalName;
        p.TaxId = taxId;
        if (p.Status == PartnerStatus.Rejected)
        {
            p.Status = PartnerStatus.Pending; // sent for review again
            p.StatusReason = null;
        }
        p.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(p, ct);
    }

    // ---- admin

    public async Task<PageDto<AdminPartnerDto>> ListAsync(
        PartnerStatus? status, int skip, int take, CancellationToken ct = default)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, MaxPageSize);

        var query = db.Partners.AsNoTracking();
        if (status is not null) query = query.Where(x => x.Status == status);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderBy(x => x.CreatedAt) // oldest application first: a queue
            .Skip(skip).Take(take)
            .Select(x => new { Partner = x, StoreCount = x.Stores.Count })
            .ToListAsync(ct);

        var owners = await users.GetAsync(rows.Select(r => r.Partner.OwnerUserId).Distinct().ToList(), ct);
        return new PageDto<AdminPartnerDto>(
            rows.Select(r => ToAdminDto(r.Partner, r.StoreCount, owners)).ToList(), total);
    }

    public async Task<Result<AdminPartnerDto>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var p = await db.Partners.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return p is null ? NotFound : await ToAdminDtoAsync(p, ct);
    }

    public Task<Result<AdminPartnerDto>> ApproveAsync(Guid id, Guid adminId, CancellationToken ct = default) =>
        ReviewAsync(id, adminId, PartnerStatus.Pending, PartnerStatus.Approved, null, ct);

    public Task<Result<AdminPartnerDto>> RejectAsync(Guid id, Guid adminId, string? reason, CancellationToken ct = default) =>
        ReviewAsync(id, adminId, PartnerStatus.Pending, PartnerStatus.Rejected, reason, ct);

    public Task<Result<AdminPartnerDto>> BlockAsync(Guid id, Guid adminId, string? reason, CancellationToken ct = default) =>
        ReviewAsync(id, adminId, PartnerStatus.Approved, PartnerStatus.Blocked, reason, ct);

    public Task<Result<AdminPartnerDto>> UnblockAsync(Guid id, Guid adminId, CancellationToken ct = default) =>
        ReviewAsync(id, adminId, PartnerStatus.Blocked, PartnerStatus.Approved, null, ct);

    /// <param name="reason">Required when moving to Rejected or Blocked.</param>
    private async Task<Result<AdminPartnerDto>> ReviewAsync(
        Guid id, Guid adminId, PartnerStatus from, PartnerStatus to, string? reason, CancellationToken ct)
    {
        var needsReason = to is PartnerStatus.Rejected or PartnerStatus.Blocked;
        reason = Text.Clean(reason);
        if (needsReason && reason is null)
            return Error.Invalid("reason_required", "Give the reason: the seller sees it");
        if (reason is { Length: > 1000 })
            return Error.Invalid("invalid_reason", "Reason is longer than 1000 characters");

        var p = await db.Partners.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return NotFound;
        if (p.Status != from)
            return Error.Conflict("invalid_status", $"Partner is {p.Status}; this action needs {from}");

        var now = clock.GetUtcNow();
        p.Status = to;
        p.StatusReason = needsReason ? reason : null;
        p.ReviewedBy = adminId;
        p.ReviewedAt = now;
        p.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return await ToAdminDtoAsync(p, ct);
    }

    // ---- helpers

    private static Error? Validate(SavePartnerDto dto, out string legalName, out string? taxId)
    {
        legalName = Text.Clean(dto.LegalName) ?? "";
        taxId = Text.Clean(dto.TaxId);
        if (legalName.Length is 0 or > 256)
            return Error.Invalid("invalid_legal_name", "Legal name is required (max 256 characters)");
        if (taxId is { Length: > 64 })
            return Error.Invalid("invalid_tax_id", "Tax ID is longer than 64 characters");
        return null;
    }

    private async Task<PartnerDto> ToDtoAsync(Partner p, CancellationToken ct) =>
        new(p.Id, p.LegalName, p.TaxId, p.Status, p.StatusReason, p.ReviewedAt, p.CreatedAt,
            await db.Stores.CountAsync(s => s.PartnerId == p.Id, ct));

    private async Task<AdminPartnerDto> ToAdminDtoAsync(Partner p, CancellationToken ct)
    {
        var owners = await users.GetAsync([p.OwnerUserId], ct);
        return ToAdminDto(p, await db.Stores.CountAsync(s => s.PartnerId == p.Id, ct), owners);
    }

    private static AdminPartnerDto ToAdminDto(Partner p, int storeCount, IReadOnlyDictionary<Guid, UserSummary> owners)
    {
        owners.TryGetValue(p.OwnerUserId, out var o);
        return new(p.Id, p.LegalName, p.TaxId, p.Status, p.StatusReason, p.ReviewedBy, p.ReviewedAt, p.CreatedAt,
            storeCount, new OwnerDto(p.OwnerUserId, o?.Phone, o?.FirstName, o?.LastName));
    }

    private static Error NoPartner => Error.NotFound("partner_not_found", "No partner application yet: apply first");
    private static Error NotFound => Error.NotFound("partner_not_found", "Partner not found");
    private static Error AlreadyApplied => Error.Conflict("partner_exists", "This user already has a partner application");
}
