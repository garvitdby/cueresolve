using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Inventory;

/// <summary>Pieces a production needs on certain days. Every member can read it.</summary>
public class ItemReservation : ITenantOwned
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ItemId { get; init; }
    public required Guid ProductionId { get; init; }
    public required int Count { get; init; }
    public required DateOnly FromDay { get; init; }
    /// <summary>The last day, included.</summary>
    public required DateOnly ToDay { get; init; }
}
