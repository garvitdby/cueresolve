using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

// Stored by name in the database, so renaming a value needs a data migration.
public enum CallReply
{
    Confirmed,
    Declined,
}

// Stored by name in the database, so renaming a value needs a data migration.
public enum Attendance
{
    Present,
    Late,
    Absent,
    Excused,
}

/// <summary>One person who is asked to come to an event.</summary>
public class EventCall : ITenantOwned
{
    /// <summary>How long before the start someone can be called, such as for make-up.</summary>
    public const int MaxMinutesEarly = 240;

    public const int MaxMinutesLate = 600;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid EventId { get; init; }
    public required Guid ContactId { get; set; }
    /// <summary>Minutes on the clock from the event's start to when they are called, so moving the event moves it too. Null at the start.</summary>
    public int? CallOffset { get; set; }
    /// <summary>Whether they said they come. Null until they answer, and again once what they agreed to changes.</summary>
    public CallReply? Reply { get; private set; }
    public DateTimeOffset? RepliedAt { get; private set; }

    public void Answer(CallReply? reply, DateTimeOffset now) => (Reply, RepliedAt) = (reply, reply is null ? null : now);

    /// <summary>Whether they came. Only for people who manage reports. Null until someone records it.</summary>
    public Attendance? Attendance { get; private set; }
    /// <summary>Null when they were not late, or nobody noted how much.</summary>
    public int? MinutesLate { get; private set; }

    private bool WasThere => Attendance is Scheduling.Attendance.Present or Scheduling.Attendance.Late;

    public void Attend(Attendance? attendance, int? minutesLate) =>
        (Attendance, MinutesLate) = (attendance, attendance == Scheduling.Attendance.Late ? minutesLate : null);

    /// <summary>Takes over another call of the same person to the same event: its time if that is earlier, and the answer to the time that stays.</summary>
    /// <param name="isOver">Answers to an event that is over are a record, so none is dropped.</param>
    public void Absorb(EventCall other, bool isOver)
    {
        var difference = (other.CallOffset ?? 0) - (CallOffset ?? 0);
        if (difference < 0) CallOffset = other.CallOffset;
        // Who was seen under either name was there.
        if (Attendance is null || (!WasThere && other.WasThere)) Attend(other.Attendance, other.MinutesLate);
        if (isOver || difference == 0 ? Reply is null : difference < 0) (Reply, RepliedAt) = (other.Reply, other.RepliedAt);
    }

    public static DateTimeOffset StartsAt(DateTimeOffset eventStartsAt, int? offset, TimeZoneInfo zone) =>
        offset is { } minutes ? WallClock.Add(eventStartsAt, minutes, zone) : eventStartsAt;
}
