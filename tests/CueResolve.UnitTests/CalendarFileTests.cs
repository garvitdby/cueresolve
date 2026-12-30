using System.Text;
using CueResolve.Domain.Scheduling;

namespace CueResolve.UnitTests;

public class CalendarFileTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
    private static readonly CalendarFileEvent Rehearsal = new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"), "Hamlet: rehearsal",
        DateTimeOffset.Parse("2027-01-12T18:00:00+05:30"), DateTimeOffset.Parse("2027-01-12T21:00:00+05:30"), null, null, false);

    private static string Write(CalendarFileEvent e) => CalendarFile.Write("Asmita", [e], Now);

    /// <summary>What a calendar app reads after joining continued lines.</summary>
    private static string[] Lines(string file) => file.Replace("\r\n ", "").Split("\r\n");

    [Fact]
    public void An_event_is_written_in_utc() =>
        Assert.Equal(
            [
                "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//CueResolve//Calendar//EN", "METHOD:PUBLISH", "X-WR-CALNAME:Asmita",
                "BEGIN:VEVENT", "UID:11111111-1111-1111-1111-111111111111@cueresolve", "DTSTAMP:20270101T000000Z",
                "DTSTART:20270112T123000Z", "DTEND:20270112T153000Z", "SUMMARY:Hamlet: rehearsal", "END:VEVENT", "END:VCALENDAR", "",
            ], Lines(Write(Rehearsal)));

    [Fact]
    public void An_event_across_a_clock_change_keeps_its_real_length()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        Assert.True(WallClock.TryToMoment(new(2027, 3, 14, 1, 0, 0), zone, out var start));
        Assert.True(WallClock.TryToMoment(new(2027, 3, 14, 4, 0, 0), zone, out var end));
        var lines = Lines(Write(Rehearsal with { StartsAt = start, EndsAt = end }));
        Assert.Contains("DTSTART:20270314T060000Z", lines);
        Assert.Contains("DTEND:20270314T080000Z", lines);
    }

    [Fact]
    public void A_cancelled_event_stays_visible_and_leaves_the_time_free()
    {
        var file = Write(Rehearsal with { IsCancelled = true });
        Assert.Contains("SUMMARY:Cancelled: Hamlet: rehearsal", Lines(file));
        Assert.Contains("TRANSP:TRANSPARENT", Lines(file));
        Assert.DoesNotContain("STATUS", file);
    }

    [Fact]
    public void Text_cannot_break_out_of_its_line()
    {
        var lines = Lines(Write(Rehearsal with { Location = "Hall 2; Baroda, \\ back", Note = "Bring\r\nEND:VEVENT\n\u0007x\u2028y" }));
        Assert.Contains(@"LOCATION:Hall 2\; Baroda\, \\ back", lines);
        Assert.Contains(@"DESCRIPTION:Bring\nEND:VEVENT\nx\ny", lines);
        Assert.Single(lines, "END:VEVENT");
    }

    [Theory]
    [InlineData("अंधा युग ")]
    [InlineData("🎭")]
    [InlineData("a")]
    public void Long_lines_are_folded_between_characters(string text)
    {
        var note = string.Concat(Enumerable.Repeat(text, 60));
        var file = Write(Rehearsal with { Note = note });
        Assert.All(file.Split("\r\n"), line => Assert.True(Encoding.UTF8.GetByteCount(line) <= 75));
        Assert.Contains($"DESCRIPTION:{note}", Lines(file));
        // A cut inside a character would come back damaged from the bytes that are sent.
        Assert.Equal(file, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(file)));
    }
}
