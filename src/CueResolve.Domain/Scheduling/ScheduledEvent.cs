using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

// Stored by name in the database, so renaming a value needs a data migration.
public enum EventType
{
    Rehearsal,
    Performance,
    WorkCall,
}

/// <summary>Something a production does at a set time. The database refuses two at once in one venue.</summary>
public class ScheduledEvent : ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int NoteMaxLength = 2000;
    public const int OverrideReasonMaxLength = 500;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ProductionId { get; set; }
    public EventType Type { get; set; }
    public string? Title { get; set; }
    /// <summary>Null while the place is not decided.</summary>
    public Guid? VenueId { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    /// <summary>Every member can read it.</summary>
    public string? Note { get; set; }
    /// <summary>A cancelled event stays on the calendar but no longer holds its venue.</summary>
    public bool IsCancelled { get; set; }
    /// <summary>Why it was saved although someone called cannot come. Only for people who manage the schedule.</summary>
    public string? OverrideReason { get; set; }
    /// <summary>The conflicts that reason was given for, so it never seems to cover one that came later.</summary>
    public List<string>? OverriddenConflicts { get; set; }
}
