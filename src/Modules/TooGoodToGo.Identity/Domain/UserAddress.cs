namespace TooGoodToGo.Identity.Domain;

public class UserAddress
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public Guid? LabelId { get; set; }
    public AddressLabel? Label { get; set; }

    /// <summary>Own title, used when the "Other" label is chosen.</summary>
    public string? CustomLabel { get; set; }

    public required string AddressLine { get; set; }
    public decimal? Lat { get; set; }
    public decimal? Lng { get; set; }

    /// <summary>Comment for the courier (entrance, floor, intercom).</summary>
    public string? EntranceComment { get; set; }

    public bool IsDefault { get; set; }
}
