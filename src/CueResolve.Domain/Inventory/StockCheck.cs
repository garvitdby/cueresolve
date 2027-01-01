using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Inventory;

/// <summary>Counting what is really there. Nothing in the inventory changes until a manager accepts the result.</summary>
public class StockCheck : ITenantOwned
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    /// <summary>Null for everything.</summary>
    public string? Place { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    /// <summary>When the result was accepted. Null while people are counting.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    public bool Covers(InventoryItem item) =>
        !item.IsRetired && (Place is null || string.Equals(Place, item.Place, StringComparison.OrdinalIgnoreCase));
}

/// <summary>One item that was counted, and what the inventory said at that moment, so that lending can go on meanwhile.</summary>
public class StockCount : ITenantOwned
{
    public const int NoteMaxLength = 500;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid CheckId { get; init; }
    public required Guid ItemId { get; init; }
    public int Found { get; set; }
    public ItemCondition Condition { get; set; }
    public string? Note { get; set; }
    public int CountThen { get; set; }
    public int OutThen { get; set; }
    public ItemCondition ConditionThen { get; set; }
    /// <summary>Whether accepting the result changed the item.</summary>
    public bool IsTakenOver { get; set; }

    public int Expected => CountThen - OutThen;
    /// <summary>What the inventory should say: what was found, and what was lent at the time.</summary>
    public int NewCount => Found + OutThen;

    /// <summary>Whether the inventory changed since in a way that makes this count worthless. Lending alone does not.</summary>
    public bool IsOutdated(InventoryItem item, int outNow) => item.IsRetired || item.Count != CountThen || NewCount < outNow;
}
