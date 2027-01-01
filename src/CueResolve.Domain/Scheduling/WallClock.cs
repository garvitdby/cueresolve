namespace CueResolve.Domain.Scheduling;

/// <summary>
/// Turns the times people read on a clock in the organization's time zone into moments, and back.
/// Only the server does this, so a device set to another time zone still shows the right times.
/// </summary>
public static class WallClock
{
    /// <summary>False for a time the clocks skip. A time that happens twice means the later one.</summary>
    public static bool TryToMoment(DateTime wall, TimeZoneInfo zone, out DateTimeOffset moment)
    {
        moment = default;
        if (wall.Kind != DateTimeKind.Unspecified || zone.IsInvalidTime(wall)) return false;
        moment = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(wall, zone), TimeSpan.Zero);
        return true;
    }

    public static DateTime FromMoment(DateTimeOffset moment, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(moment, zone).DateTime;

    /// <summary>When a clock shows that many minutes more, or the next time it shows when the clocks skip that one.</summary>
    public static DateTimeOffset Add(DateTimeOffset moment, int minutes, TimeZoneInfo zone)
    {
        var wall = FromMoment(moment, zone).AddMinutes(minutes);
        DateTimeOffset result;
        while (!TryToMoment(wall, zone, out result)) wall = wall.AddMinutes(1);
        return result;
    }

    public static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        var wall = day.ToDateTime(TimeOnly.MinValue);
        DateTimeOffset moment;
        // Some places change their clocks at midnight, so the day starts a little later.
        while (!TryToMoment(wall, zone, out moment)) wall = wall.AddMinutes(30);
        return moment;
    }
}
