namespace TooGoodToGo.Partners.Domain;

/// <summary>A pickup address of a partner (US-039, US-018). One order holds products of one store (BR-024).</summary>
public class Store
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid PartnerId { get; set; }
    public Partner Partner { get; set; } = null!;

    public required string Name { get; set; }
    public string? Description { get; set; }

    public required string Address { get; set; }
    public required string City { get; set; }
    public string? District { get; set; }
    public decimal Lat { get; set; }
    public decimal Lng { get; set; }

    public string? Phone { get; set; }

    /// <summary>How long a pickup order waits for the buyer (BR-021). Min/max are an open business question.</summary>
    public int? PickupRetentionMinutes { get; set; }

    /// <summary>Hidden from buyers when false; the owner switches it.</summary>
    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<StoreWorkingHours> WorkingHours { get; set; } = [];
    public List<StoreStaff> Staff { get; set; } = [];
}

/// <summary>
/// One opening interval. A day may have several (a lunch break). Open is before Close:
/// a night that crosses midnight is two intervals, e.g. Fri 18:00–23:59 and Sat 00:00–02:00.
/// </summary>
public class StoreWorkingHours
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoreId { get; set; }

    /// <summary>ISO weekday: 1 = Monday … 7 = Sunday.</summary>
    public short Weekday { get; set; }
    public TimeOnly Open { get; set; }
    public TimeOnly Close { get; set; }
}

/// <summary>An employee of a store (role SellerStaff): confirms orders and hands them out (US-046). The owner is not listed here.</summary>
public class StoreStaff
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public Guid UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
