using CueResolve.Domain.Scheduling;

namespace CueResolve.UnitTests;

public class UnavailabilityTests
{
    // 12 January 2027 is a Tuesday.
    private static readonly DateOnly Tuesday = new(2027, 1, 12);

    private static bool Clashes(Unavailability away, string start, string end) =>
        away.Overlapping(DateTime.Parse(start), DateTime.Parse(end)).Any();

    [Theory]
    [InlineData("2027-01-11T21:00", "2027-01-12T00:00", false)] // Ends as the first day starts.
    [InlineData("2027-01-11T21:00", "2027-01-12T00:01", true)]
    [InlineData("2027-01-13T23:59", "2027-01-14T01:00", true)]
    [InlineData("2027-01-14T00:00", "2027-01-14T01:00", false)] // Starts as the last day ends.
    public void Whole_days_run_from_midnight_to_midnight(string start, string end, bool clashes) =>
        Assert.Equal(clashes, Clashes(new() { ContactId = default, FirstDay = Tuesday, LastDay = Tuesday.AddDays(1) }, start, end));

    [Theory]
    [InlineData("2027-01-12T08:00", "2027-01-12T10:00", false)]
    [InlineData("2027-01-12T08:00", "2027-01-12T10:01", true)]
    [InlineData("2027-01-12T11:00", "2027-01-12T12:00", true)]
    [InlineData("2027-01-12T16:00", "2027-01-12T18:00", false)]
    [InlineData("2027-01-13T11:00", "2027-01-13T12:00", false)]
    public void Part_of_a_day_leaves_the_rest_free(string start, string end, bool clashes) =>
        Assert.Equal(clashes, Clashes(
            new() { ContactId = default, FirstDay = Tuesday, LastDay = Tuesday, StartTime = new(10, 0), EndTime = new(16, 0) }, start, end));

    [Theory]
    [InlineData("2027-01-05T18:00", "2027-01-05T21:00", false)] // A Tuesday before it starts.
    [InlineData("2027-01-12T18:00", "2027-01-12T21:00", true)]
    [InlineData("2027-01-13T18:00", "2027-01-13T21:00", false)]
    [InlineData("2027-01-14T18:00", "2027-01-14T21:00", true)] // Thursday.
    [InlineData("2027-01-11T23:00", "2027-01-12T01:00", true)] // Monday night, into Tuesday.
    [InlineData("2027-01-26T18:00", "2027-01-26T21:00", true)] // The last day counts.
    [InlineData("2027-01-28T18:00", "2027-01-28T21:00", false)]
    public void Weekly_ones_repeat_between_their_first_and_last_day(string start, string end, bool clashes) =>
        Assert.Equal(clashes, Clashes(new()
        {
            ContactId = default,
            FirstDay = Tuesday,
            LastDay = new(2027, 1, 26),
            Weekdays = [DayOfWeek.Tuesday, DayOfWeek.Thursday],
        }, start, end));

    [Fact]
    public void A_weekly_one_can_go_on_without_end()
    {
        var away = new Unavailability
        {
            ContactId = default,
            FirstDay = Tuesday,
            Weekdays = [DayOfWeek.Tuesday],
            StartTime = new(10, 0),
            EndTime = new(16, 0),
        };
        Assert.Equal([(new DateTime(2035, 1, 9, 10, 0, 0), new DateTime(2035, 1, 9, 16, 0, 0))],
            away.Overlapping(new(2035, 1, 9, 9, 0, 0), new(2035, 1, 9, 11, 0, 0)));
    }
}
