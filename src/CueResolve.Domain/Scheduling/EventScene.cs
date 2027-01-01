using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

/// <summary>A scene of the script that an event is about.</summary>
public class EventScene : ITenantOwned
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid EventId { get; init; }
    /// <summary>The order in the script.</summary>
    public required int Position { get; set; }
    /// <summary>The scene's heading, which may be in an older version of the script. Null when it was deleted.</summary>
    public Guid? LineId { get; set; }
    /// <summary>Copies, so the event still says what it was about when the script no longer has the scene.</summary>
    public string? Act { get; set; }
    public required string Title { get; set; }
    /// <summary>Minutes on the clock from the event's start, so moving the event moves it too. Null without a time of its own.</summary>
    public int? StartOffset { get; set; }
}
