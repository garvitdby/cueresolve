using System.Globalization;
using System.Text;

namespace CueResolve.Domain.Scheduling;

public record CalendarFileEvent(
    Guid Id, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Location, string? Note, bool IsCancelled);

/// <summary>Writes the iCalendar format (RFC 5545) that phone calendars read.</summary>
public static class CalendarFile
{
    private const int MaxLineBytes = 75;

    public static string Write(string name, IEnumerable<CalendarFileEvent> events, DateTimeOffset now)
    {
        var file = new StringBuilder();
        void Line(string property, string value) => AppendFolded(file, $"{property}:{value}");
        void Text(string property, string value) => Line(property, Escape(value));

        Line("BEGIN", "VCALENDAR");
        Line("VERSION", "2.0");
        Line("PRODID", "-//CueResolve//Calendar//EN");
        Line("METHOD", "PUBLISH");
        Text("X-WR-CALNAME", name);
        foreach (var e in events)
        {
            Line("BEGIN", "VEVENT");
            Line("UID", $"{e.Id}@cueresolve");
            Line("DTSTAMP", Moment(now));
            Line("DTSTART", Moment(e.StartsAt));
            Line("DTEND", Moment(e.EndsAt));
            // Not STATUS:CANCELLED, because calendars hide those and nobody would see that it is off.
            Text("SUMMARY", e.IsCancelled ? $"Cancelled: {e.Title}" : e.Title);
            if (e.IsCancelled) Line("TRANSP", "TRANSPARENT");
            if (e.Location is not null) Text("LOCATION", e.Location);
            if (e.Note is not null) Text("DESCRIPTION", e.Note);
            Line("END", "VEVENT");
        }
        Line("END", "VCALENDAR");
        return file.ToString();
    }

    private static string Moment(DateTimeOffset moment) =>
        moment.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static string Escape(string text)
    {
        var escaped = text.ReplaceLineEndings("\n").Replace(@"\", @"\\").Replace(";", @"\;").Replace(",", @"\,").Replace("\n", @"\n");
        return string.Concat(escaped.Where(c => !char.IsControl(c)));
    }

    /// <summary>Continues a long line on the next one, which starts with a space. Never cuts through a character.</summary>
    private static void AppendFolded(StringBuilder file, string line)
    {
        var used = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (used + rune.Utf8SequenceLength > MaxLineBytes)
            {
                file.Append("\r\n ");
                used = 1;
            }
            file.Append(rune.ToString());
            used += rune.Utf8SequenceLength;
        }
        file.Append("\r\n");
    }
}
