using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;

namespace CueResolve.Domain.Scheduling;

/// <summary>What happened at an event. Only for people who manage reports, because it can mention injuries.</summary>
public class RehearsalReport : ITenantOwned
{
    public const int TextMaxLength = 5000;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid EventId { get; init; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? WorkDone { get; set; }
    public string? Notes { get; set; }
    /// <summary>Injuries and accidents.</summary>
    public string? Incidents { get; set; }

    public bool IsEmpty => (StartedAt, EndedAt, WorkDone, Notes, Incidents) is (null, null, null, null, null);
}

/// <summary>Something a department should know after an event. It can exist before the rest of the report.</summary>
public class ReportNote : ITenantOwned
{
    public const int TextMaxLength = 1000;

    // Time-ordered, so sorting by it gives the order they were written in.
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid EventId { get; init; }
    public Department Department { get; set; }
    public required string Text { get; set; }
    /// <summary>The task made from it. Every member can read that one.</summary>
    public Guid? TaskId { get; set; }
}
