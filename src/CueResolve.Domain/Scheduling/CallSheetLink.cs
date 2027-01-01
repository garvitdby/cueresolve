using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

/// <summary>A private link that lets anyone who has it read the call sheet of one event, until a day after the event.</summary>
public class CallSheetLink : ITenantOwned
{
    public static readonly TimeSpan WorksAfterEnd = TimeSpan.FromHours(24);

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid EventId { get; init; }
    public required string TokenHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
