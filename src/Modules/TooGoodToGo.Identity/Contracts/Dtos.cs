using TooGoodToGo.Identity.Domain;

namespace TooGoodToGo.Identity.Contracts;

// Auth
public record RequestOtpDto(string? Phone);
public record VerifyOtpDto(string? Phone, string? Code, string? DeviceId, string? DeviceName);
public record RefreshDto(string? RefreshToken);

// Profile
public record ProfileDto(Guid Id, string Phone, UserRole Role, string? FirstName, string? LastName, string? Email);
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
