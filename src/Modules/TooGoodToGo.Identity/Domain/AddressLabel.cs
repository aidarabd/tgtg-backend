namespace TooGoodToGo.Identity.Domain;

/// <summary>Reference list of delivery address labels (Home, Work, Other).</summary>
public class AddressLabel
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>HOME, WORK, OTHER.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
