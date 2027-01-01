using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

/// <summary>One person who is asked to come to an event.</summary>
public class EventCall : ITenantOwned
{
    /// <summary>How long before the start someone can be called, such as for make-up.</summary>
    public const int MaxMinutesEarly = 240;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid EventId { get; init; }
    public required Guid ContactId { get; set; }
    /// <summary>Minutes on the clock from the event's start to when they are called, so moving the event moves it too. Null at the start.</summary>
    public int? CallOffset { get; set; }

    public static DateTimeOffset StartsAt(DateTimeOffset eventStartsAt, int? offset, TimeZoneInfo zone) =>
        offset is { } minutes ? WallClock.Add(eventStartsAt, minutes, zone) : eventStartsAt;
}
