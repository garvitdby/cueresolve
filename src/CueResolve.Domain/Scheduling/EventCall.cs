using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

/// <summary>One person who is asked to come to an event.</summary>
public class EventCall : ITenantOwned
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid EventId { get; init; }
    public required Guid ContactId { get; set; }
}
