using CueResolve.Domain.Organizations;

namespace CueResolve.Domain.Scheduling;

/// <summary>
/// When someone cannot come: a run of days, part of one day, or the same weekdays every week.
/// Kept as days and clock times, not moments, so "every Monday at 10" survives a change of the clocks.
/// </summary>
public class Unavailability : ITenantOwned
{
    public const int ReasonMaxLength = 200;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrganizationId { get; set; }
    public required Guid ContactId { get; set; }
    public required DateOnly FirstDay { get; init; }
    /// <summary>Included. Null only for a weekly one that has no end.</summary>
    public DateOnly? LastDay { get; init; }
    /// <summary>Null, like the end time, when it is the whole day.</summary>
    public TimeOnly? StartTime { get; init; }
    public TimeOnly? EndTime { get; init; }
    /// <summary>Empty when it does not repeat every week.</summary>
    public List<DayOfWeek> Weekdays { get; init; } = [];
    /// <summary>Private: only the person themselves may see it, not even an admin.</summary>
    public string? Reason { get; init; }

    public bool IsAllDay => StartTime is null;

    public bool Covers(DateOnly day) =>
        day >= FirstDay && (LastDay is null || day <= LastDay)
        && (Weekdays.Count == 0 || Weekdays.Contains(day.DayOfWeek));

    /// <summary>The stretches, one per day, that overlap these clock times. Touching ends do not overlap.</summary>
    public IEnumerable<(DateTime Start, DateTime End)> Overlapping(DateTime start, DateTime end)
    {
        for (var day = DateOnly.FromDateTime(start); day.ToDateTime(TimeOnly.MinValue) < end; day = day.AddDays(1))
        {
            if (!Covers(day)) continue;
            var midnight = day.ToDateTime(TimeOnly.MinValue);
            var from = midnight + (StartTime?.ToTimeSpan() ?? TimeSpan.Zero);
            var to = midnight + (EndTime?.ToTimeSpan() ?? TimeSpan.FromDays(1));
            if (from < end && to > start) yield return (from, to);
        }
    }
}
