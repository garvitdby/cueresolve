using CueResolve.Domain.Organizations;
using CueResolve.Domain.Scheduling;

namespace CueResolve.Domain.Activity;

// Stored by name in the database, so renaming a value needs a data migration.
public enum ActivityAction
{
    OrganizationCreated,
    MemberJoined,
    MemberLeft,
    MemberRemoved,
    RoleChanged,
    InviteCreated,
    InviteRevoked,
    ContactAdded,
    ContactChanged,
    ContactDeleted,
    ContactsMerged,
    ContactsImported,
    ProductionCreated,
    ProductionChanged,
    ProductionDeleted,
    TeamMemberAdded,
    TeamMemberChanged,
    TeamMemberRemoved,
    VenueAdded,
    VenueChanged,
    VenueDeleted,
    EventScheduled,
    EventsScheduled,
    EventChanged,
    EventCancelled,
    EventRestored,
    EventDeleted,
    UnavailabilityAdded,
    UnavailabilityRemoved,
    TaskAdded,
    TaskChanged,
    TaskFinished,
    TaskReopened,
    TaskDeleted,
    ScriptImported,
    ScriptPublished,
    ScriptCorrected,
    ScriptDraftDeleted,
    PersonCast,
    PersonUncast,
    CastingChanged,
    CuesChanged,
    ScriptRestored,
    CallSheetShared,
    CallSheetSharingStopped,
    CallAnswered,
    ReportChanged,
    InventoryChanged,
    ItemRetired,
    ItemRestored,
    ItemDeleted,
    ItemsImported,
    ItemsLent,
    ItemsTakenBack,
    ItemsWrittenOff,
    ReservationsChanged,
    StockCheckStarted,
    StockCheckAccepted,
    StockCheckDeleted,
}

/// <summary>One thing a member did. It must never hold a phone number, email, private note or invite token,
/// nor when or why someone is unavailable or was absent, nor text from a report, a script or its cues.</summary>
public class ActivityEntry : ITenantOwned
{
    public const int YearsKept = 1;

    // Time-ordered, so sorting by it gives the order things happened in.
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public DateTimeOffset At { get; init; }
    public required Guid ActorUserId { get; init; }
    public required ActivityAction Action { get; init; }
    /// <summary>The name of the person, venue, task or item it was done to, copied because a deleted one cannot be looked up.</summary>
    public string? Subject { get; init; }
    /// <summary>The production it was about, copied for the same reason.</summary>
    public string? ProductionTitle { get; init; }
    public EventType? EventType { get; init; }
    /// <summary>The day the event, or the first of several, starts, in the organization's time zone.</summary>
    public DateOnly? EventDate { get; init; }
    public OrganizationRole? PreviousRole { get; init; }
    public OrganizationRole? Role { get; init; }
    public int? Count { get; init; }
}
