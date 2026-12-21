using TooGoodToGo.Partners.Domain;

namespace TooGoodToGo.Partners.Contracts;

// Partner application (seller)
public record SavePartnerDto(string? LegalName, string? TaxId);

public record PartnerDto(
    Guid Id, string LegalName, string? TaxId, PartnerStatus Status, string? StatusReason,
    DateTimeOffset? ReviewedAt, DateTimeOffset CreatedAt, int StoreCount);

// Admin
public record OwnerDto(Guid Id, string? Phone, string? FirstName, string? LastName);

public record AdminPartnerDto(
    Guid Id, string LegalName, string? TaxId, PartnerStatus Status, string? StatusReason,
    Guid? ReviewedBy, DateTimeOffset? ReviewedAt, DateTimeOffset CreatedAt, int StoreCount, OwnerDto Owner);

public record ReasonDto(string? Reason);

public record PageDto<T>(IReadOnlyList<T> Items, int Total);

// Stores
/// <param name="IsActive">Null: active for a new store, unchanged for an existing one.</param>
public record SaveStoreDto(
    string? Name, string? Description, string? Address, string? City, string? District,
    decimal? Lat, decimal? Lng, string? Phone, int? PickupRetentionMinutes, bool? IsActive);

/// <param name="Weekday">1 = Monday … 7 = Sunday.</param>
/// <param name="Open">"09:00:00"; before Close.</param>
public record WorkingHoursDto(short Weekday, TimeOnly Open, TimeOnly Close);

public record StoreDto(
    Guid Id, Guid PartnerId, string Name, string? Description, string Address, string City, string? District,
    decimal Lat, decimal Lng, string? Phone, int? PickupRetentionMinutes, bool IsActive,
    IReadOnlyList<WorkingHoursDto> WorkingHours);

/// <summary>What buyers see of a store (US-018).</summary>
public record PublicStoreDto(
    Guid Id, string Name, string? Description, string Address, string City, string? District,
    decimal Lat, decimal Lng, string? Phone, IReadOnlyList<WorkingHoursDto> WorkingHours);

public enum StoreRelation { Owner, Staff }

public record MyStoreDto(StoreDto Store, string PartnerName, PartnerStatus PartnerStatus, StoreRelation Relation);

// Staff
public record AddStaffDto(string? Phone);

public record StaffDto(Guid UserId, string? Phone, string? FirstName, string? LastName, DateTimeOffset AddedAt);
