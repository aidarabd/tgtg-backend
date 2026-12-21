namespace TooGoodToGo.Partners.Domain;

/// <summary>
/// The seller's business: one application reviewed by an admin, any number of stores (US-038, US-050, US-051).
/// The application's fields are an assumption until the business says what it must contain.
/// </summary>
public class Partner
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The user (role Seller) who applied and manages the partner. One partner per owner.</summary>
    public Guid OwnerUserId { get; set; }

    public required string LegalName { get; set; }
    public string? TaxId { get; set; }

    public PartnerStatus Status { get; set; } = PartnerStatus.Pending;

    /// <summary>The admin's reason for the last rejection or block; cleared on approval.</summary>
    public string? StatusReason { get; set; }

    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<Store> Stores { get; set; } = [];
}

public enum PartnerStatus
{
    /// <summary>Waiting for an admin; also after the owner fixes a rejected application.</summary>
    Pending = 0,
    /// <summary>May sell: its active stores are visible to buyers.</summary>
    Approved = 1,
    /// <summary>The owner may fix the application and send it again.</summary>
    Rejected = 2,
    /// <summary>Stopped by an admin after approval; stores are hidden, nothing can be changed.</summary>
    Blocked = 3,
}
