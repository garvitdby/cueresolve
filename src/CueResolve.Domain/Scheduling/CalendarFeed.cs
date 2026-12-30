using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

/// <summary>A private link that lets a phone calendar read what one member is called to. It ends with the membership.</summary>
public class CalendarFeed : ITenantOwned
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid MemberId { get; init; }
    public required string TokenHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
