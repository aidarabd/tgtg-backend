using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Identity;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Users;
using TooGoodToGo.Partners.Contracts;
using TooGoodToGo.Partners.Domain;
using TooGoodToGo.Partners.Persistence;

namespace TooGoodToGo.Partners.Application;

/// <summary>
/// Stores of a partner, their opening hours and staff (US-039, US-050, US-018).
/// Only the partner's owner changes them. Stores can be set up while the application is still pending:
/// buyers see a store only once the partner is approved and the store is active.
/// </summary>
public sealed partial class StoreService(PartnersDbContext db, UserAccounts users, TimeProvider clock)
{
    public const int MaxRetentionMinutes = 7 * 24 * 60;
    public const int MaxIntervalsPerDay = 4;

    // ---- owner: stores

    public async Task<Result<IReadOnlyList<StoreDto>>> ListAsync(Guid ownerId, CancellationToken ct = default)
    {
        var partner = await OwnPartnerAsync(ownerId, forChange: false, ct);
        if (!partner.IsOk) return partner.Error!;

        var stores = await db.Stores.AsNoTracking().Include(x => x.WorkingHours)
            .Where(x => x.PartnerId == partner.Value!.Id)
            .OrderBy(x => x.Name)
            .ToListAsync(ct);
        return stores.Select(ToDto).ToList();
    }

    public async Task<Result<StoreDto>> GetAsync(Guid ownerId, Guid storeId, CancellationToken ct = default)
    {
        var store = await OwnStoreAsync(ownerId, storeId, forChange: false, ct);
        return store.IsOk ? ToDto(store.Value!) : store.Error!;
    }

    public async Task<Result<StoreDto>> CreateAsync(Guid ownerId, SaveStoreDto dto, CancellationToken ct = default)
    {
        var partner = await OwnPartnerAsync(ownerId, forChange: true, ct);
        if (!partner.IsOk) return partner.Error!;
        if (Validate(dto) is { } error) return error;

        var now = clock.GetUtcNow();
        var store = new Store
        {
            PartnerId = partner.Value!.Id, Name = "", Address = "", City = "", IsActive = dto.IsActive ?? true,
            CreatedAt = now, UpdatedAt = now,
        };
        Apply(store, dto);
        db.Stores.Add(store);
        await db.SaveChangesAsync(ct);
        return ToDto(store);
    }

    public async Task<Result<StoreDto>> UpdateAsync(Guid ownerId, Guid storeId, SaveStoreDto dto, CancellationToken ct = default)
    {
        var store = await OwnStoreAsync(ownerId, storeId, forChange: true, ct);
        if (!store.IsOk) return store.Error!;
        if (Validate(dto) is { } error) return error;

        var s = store.Value!;
        Apply(s, dto);
        if (dto.IsActive is { } active) s.IsActive = active;
        s.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return ToDto(s);
    }

    /// <summary>Replaces the whole week. An empty list means no hours are published.</summary>
    public async Task<Result<StoreDto>> SetWorkingHoursAsync(
        Guid ownerId, Guid storeId, IReadOnlyList<WorkingHoursDto>? hours, CancellationToken ct = default)
    {
        var store = await OwnStoreAsync(ownerId, storeId, forChange: true, ct);
        if (!store.IsOk) return store.Error!;
        hours ??= [];
        if (ValidateHours(hours) is { } error) return error;

        var s = store.Value!;
        db.StoreWorkingHours.RemoveRange(s.WorkingHours);
        var week = hours
            .Select(h => new StoreWorkingHours { StoreId = s.Id, Weekday = h.Weekday, Open = h.Open, Close = h.Close })
            .ToList();
        // Added explicitly: their ids are set in code, so found through the navigation EF would take them for existing rows.
        db.StoreWorkingHours.AddRange(week);
        s.WorkingHours = week;
        s.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return ToDto(s);
    }

    // ---- owner: staff

    public async Task<Result<IReadOnlyList<StaffDto>>> ListStaffAsync(Guid ownerId, Guid storeId, CancellationToken ct = default)
    {
        var store = await OwnStoreAsync(ownerId, storeId, forChange: false, ct);
        if (!store.IsOk) return store.Error!;

        var rows = await db.StoreStaff.AsNoTracking().Where(x => x.StoreId == storeId).OrderBy(x => x.CreatedAt).ToListAsync(ct);
        var people = await users.GetAsync(rows.Select(r => r.UserId).ToList(), ct);
        return rows.Select(r => ToStaffDto(r, people)).ToList();
    }

    /// <summary>
    /// Adds an employee by phone. A phone with no account gets one; the employee logs in with the SMS code
    /// and role SellerStaff.
    /// </summary>
    public async Task<Result<StaffDto>> AddStaffAsync(Guid ownerId, Guid storeId, string? phone, CancellationToken ct = default)
    {
        if (!PhoneNumber.TryNormalize(phone, out var normalized))
            return Error.Invalid("invalid_phone", "Phone must be a Kyrgyz mobile number, e.g. +996555123456");

        var store = await OwnStoreAsync(ownerId, storeId, forChange: true, ct);
        if (!store.IsOk) return store.Error!;

        var owner = (await users.GetAsync([ownerId], ct)).GetValueOrDefault(ownerId);
        if (owner?.Phone == normalized)
            return Error.Invalid("owner_not_staff", "The owner already manages every store and is not added as staff");

        var user = await users.EnsureWithRoleAsync(normalized, UserRole.SellerStaff, ct);
        if (await db.StoreStaff.AnyAsync(x => x.StoreId == storeId && x.UserId == user.Id, ct))
            return Error.Conflict("already_staff", "This person already works at this store");

        var row = new StoreStaff { StoreId = storeId, UserId = user.Id, CreatedAt = clock.GetUtcNow() };
        db.StoreStaff.Add(row);
        await db.SaveChangesAsync(ct);
        return ToStaffDto(row, new Dictionary<Guid, UserSummary> { [user.Id] = user });
    }

    /// <summary>Removes the employee from the store; the SellerStaff role goes with their last store.</summary>
    public async Task<Result<Done>> RemoveStaffAsync(Guid ownerId, Guid storeId, Guid userId, CancellationToken ct = default)
    {
        var store = await OwnStoreAsync(ownerId, storeId, forChange: true, ct);
        if (!store.IsOk) return store.Error!;

        var row = await db.StoreStaff.FirstOrDefaultAsync(x => x.StoreId == storeId && x.UserId == userId, ct);
        if (row is null) return Error.NotFound("staff_not_found", "This person does not work at this store");

        db.StoreStaff.Remove(row);
        await db.SaveChangesAsync(ct);
        if (!await db.StoreStaff.AnyAsync(x => x.UserId == userId, ct))
            await users.RemoveRoleAsync(userId, UserRole.SellerStaff, ct);
        return new Done();
    }

    // ---- any signed-in user

    /// <summary>Stores the user owns or works at: what the seller web app and the staff app open.</summary>
    public async Task<IReadOnlyList<MyStoreDto>> MyStoresAsync(Guid userId, CancellationToken ct = default)
    {
        var stores = await db.Stores.AsNoTracking()
            .Include(x => x.WorkingHours).Include(x => x.Partner)
            .Where(x => x.Partner.OwnerUserId == userId || x.Staff.Any(s => s.UserId == userId))
            .OrderBy(x => x.Partner.LegalName).ThenBy(x => x.Name)
            .ToListAsync(ct);
        return stores.Select(s => new MyStoreDto(ToDto(s), s.Partner.LegalName, s.Partner.Status,
            s.Partner.OwnerUserId == userId ? StoreRelation.Owner : StoreRelation.Staff)).ToList();
    }

    /// <summary>Owner or staff of the store. For other modules (orders, handout by QR).</summary>
    public Task<bool> CanWorkAtAsync(Guid userId, Guid storeId, CancellationToken ct = default) =>
        db.Stores.AnyAsync(x => x.Id == storeId
            && (x.Partner.OwnerUserId == userId || x.Staff.Any(s => s.UserId == userId)), ct);

    // ---- buyers

    /// <summary>An active store of an approved partner (US-018); anything else looks like it does not exist.</summary>
    public async Task<Result<PublicStoreDto>> GetPublicAsync(Guid storeId, CancellationToken ct = default)
    {
        var s = await db.Stores.AsNoTracking().Include(x => x.WorkingHours)
            .FirstOrDefaultAsync(x => x.Id == storeId && x.IsActive && x.Partner.Status == PartnerStatus.Approved, ct);
        if (s is null) return StoreNotFound;
        return new PublicStoreDto(s.Id, s.Name, s.Description, s.Address, s.City, s.District, s.Lat, s.Lng, s.Phone,
            Hours(s));
    }

    // ---- helpers

    private async Task<Result<Partner>> OwnPartnerAsync(Guid ownerId, bool forChange, CancellationToken ct)
    {
        var p = await db.Partners.FirstOrDefaultAsync(x => x.OwnerUserId == ownerId, ct);
        if (p is null) return Error.NotFound("partner_not_found", "No partner application yet: apply first");
        if (forChange && p.Status == PartnerStatus.Blocked)
            return Error.Forbidden("partner_blocked", "The partner is blocked by the platform");
        return p;
    }

    private async Task<Result<Store>> OwnStoreAsync(Guid ownerId, Guid storeId, bool forChange, CancellationToken ct)
    {
        var partner = await OwnPartnerAsync(ownerId, forChange, ct);
        if (!partner.IsOk) return partner.Error!;

        var s = await db.Stores.Include(x => x.WorkingHours)
            .FirstOrDefaultAsync(x => x.Id == storeId && x.PartnerId == partner.Value!.Id, ct);
        return s is null ? StoreNotFound : s;
    }

    private static Error StoreNotFound => Error.NotFound("store_not_found", "Store not found");

    private static void Apply(Store s, SaveStoreDto dto)
    {
        s.Name = Text.Clean(dto.Name)!;
        s.Description = Text.Clean(dto.Description);
        s.Address = Text.Clean(dto.Address)!;
        s.City = Text.Clean(dto.City)!;
        s.District = Text.Clean(dto.District);
        s.Lat = dto.Lat!.Value;
        s.Lng = dto.Lng!.Value;
        s.Phone = Text.Clean(dto.Phone);
        s.PickupRetentionMinutes = dto.PickupRetentionMinutes;
    }

    private static Error? Validate(SaveStoreDto dto)
    {
        if (Text.Clean(dto.Name) is not { Length: <= 256 })
            return Error.Invalid("invalid_name", "Store name is required (max 256 characters)");
        if (Text.Clean(dto.Description) is { Length: > 2000 })
            return Error.Invalid("invalid_description", "Description is longer than 2000 characters");
        if (Text.Clean(dto.Address) is not { Length: <= 512 })
            return Error.Invalid("invalid_address", "Address is required (max 512 characters)");
        if (Text.Clean(dto.City) is not { Length: <= 128 })
            return Error.Invalid("invalid_city", "City is required (max 128 characters)");
        if (Text.Clean(dto.District) is { Length: > 128 })
            return Error.Invalid("invalid_district", "District is longer than 128 characters");
        if (dto.Lat is not (>= -90 and <= 90) || dto.Lng is not (>= -180 and <= 180))
            return Error.Invalid("invalid_location", "Lat (-90..90) and lng (-180..180) are required");
        if (Text.Clean(dto.Phone) is { } phone && !StorePhone().IsMatch(phone))
            return Error.Invalid("invalid_phone", "Store phone: digits, spaces, + ( ) -, up to 32 characters");
        if (dto.PickupRetentionMinutes is < 1 or > MaxRetentionMinutes)
            return Error.Invalid("invalid_retention", $"Pickup hold time is 1..{MaxRetentionMinutes} minutes");
        return null;
    }

    private static Error? ValidateHours(IReadOnlyList<WorkingHoursDto> hours)
    {
        foreach (var day in hours.GroupBy(h => h.Weekday))
        {
            if (day.Key is < 1 or > 7)
                return Error.Invalid("invalid_hours", "Weekday is 1 (Monday) .. 7 (Sunday)");
            if (day.Count() > MaxIntervalsPerDay)
                return Error.Invalid("invalid_hours", $"At most {MaxIntervalsPerDay} intervals a day");

            var sorted = day.OrderBy(h => h.Open).ToList();
            if (sorted.Any(h => h.Open >= h.Close))
                return Error.Invalid("invalid_hours",
                    "Open must be before close; a night past midnight is two intervals, e.g. 18:00–23:59 and 00:00–02:00 the next day");
            for (var i = 1; i < sorted.Count; i++)
                if (sorted[i].Open < sorted[i - 1].Close)
                    return Error.Invalid("invalid_hours", $"Intervals overlap on weekday {day.Key}");
        }
        return null;
    }

    private static List<WorkingHoursDto> Hours(Store s) => s.WorkingHours
        .OrderBy(h => h.Weekday).ThenBy(h => h.Open)
        .Select(h => new WorkingHoursDto(h.Weekday, h.Open, h.Close)).ToList();

    private static StoreDto ToDto(Store s) => new(
        s.Id, s.PartnerId, s.Name, s.Description, s.Address, s.City, s.District, s.Lat, s.Lng, s.Phone,
        s.PickupRetentionMinutes, s.IsActive, Hours(s));

    private static StaffDto ToStaffDto(StoreStaff r, IReadOnlyDictionary<Guid, UserSummary> people)
    {
        people.TryGetValue(r.UserId, out var u);
        return new StaffDto(r.UserId, u?.Phone, u?.FirstName, u?.LastName, r.CreatedAt);
    }

    [GeneratedRegex(@"^\+?[\d\s()\-]{5,31}$")]
    private static partial Regex StorePhone();
}
