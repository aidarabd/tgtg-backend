using TooGoodToGo.Identity.Domain;

namespace TooGoodToGo.Identity.Contracts;

// Auth
public record RequestOtpDto(string? Phone);
/// <param name="Role">The role of the app logging in: Buyer, Seller or Courier (by name or number).</param>
public record VerifyOtpDto(string? Phone, string? Code, UserRole? Role, string? DeviceId, string? DeviceName);
public record RefreshDto(string? RefreshToken);

/// <param name="Role">Buyer, Seller or Courier; by name ("Courier") or by number (4).</param>
public record RegisterDto(
    string? Phone, string? Code, UserRole? Role,
    string? FirstName, string? LastName, string? Email,
    string? DeviceId, string? DeviceName);

// Profile
public record ProfileDto(
    Guid Id, string Phone, IReadOnlyList<UserRole> Roles, string? FirstName, string? LastName, string? Email);
public record UpdateProfileDto(string? FirstName, string? LastName, string? Email);

// Push devices
public record RegisterDeviceDto(DevicePlatform Platform, string? PushToken);
public record UnregisterDeviceDto(string? PushToken);

// Addresses
public record AddressLabelDto(Guid Id, string Code, string Name);

public record AddressDto(
    Guid Id, Guid? LabelId, string? LabelCode, string? CustomLabel, string AddressLine,
    decimal? Lat, decimal? Lng, string? EntranceComment, bool IsDefault);

public record SaveAddressDto(
    Guid? LabelId, string? CustomLabel, string? AddressLine,
    decimal? Lat, decimal? Lng, string? EntranceComment, bool IsDefault);
