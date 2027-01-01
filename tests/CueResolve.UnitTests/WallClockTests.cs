using CueResolve.Domain.Scheduling;

namespace CueResolve.UnitTests;

public class WallClockTests
{
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Theory]
    [InlineData("2027-01-12T18:00:00", "2027-01-12T12:30:00Z")]
    [InlineData("2027-01-12T02:00:00", "2027-01-11T20:30:00Z")]
    public void Times_convert_both_ways(string wall, string moment)
    {
        Assert.True(WallClock.TryToMoment(DateTime.Parse(wall), India, out var result));
        Assert.Equal(DateTimeOffset.Parse(moment), result);
        Assert.Equal(TimeSpan.Zero, result.Offset); // Postgres accepts nothing else.
        Assert.Equal(DateTime.Parse(wall), WallClock.FromMoment(result, India));
    }

    [Theory]
    [InlineData("2027-03-14T01:59:00", true)]
    [InlineData("2027-03-14T02:30:00", false)] // The clocks jump from 2 to 3.
    [InlineData("2027-03-14T03:00:00", true)]
    [InlineData("2027-11-07T01:30:00", true)] // Happens twice.
    public void A_skipped_time_is_refused(string wall, bool exists) =>
        Assert.Equal(exists, WallClock.TryToMoment(DateTime.Parse(wall), NewYork, out _));

    [Theory]
    [InlineData("2027-03-13T22:00:00", 330, "2027-03-14T03:30:00")] // The clocks jump from 2 to 3.
    [InlineData("2027-03-13T22:00:00", 270, "2027-03-14T03:00:00")]
    [InlineData("2027-03-14T04:00:00", -180, "2027-03-14T01:00:00")]
    [InlineData("2027-01-12T18:00:00", 90, "2027-01-12T19:30:00")]
    public void Minutes_are_counted_on_the_clock(string wall, int minutes, string expected)
    {
        Assert.True(WallClock.TryToMoment(DateTime.Parse(wall), NewYork, out var moment));
        Assert.Equal(DateTime.Parse(expected), WallClock.FromMoment(WallClock.Add(moment, minutes, NewYork), NewYork));
    }

    [Fact]
    public void A_time_with_an_offset_is_refused() =>
        Assert.False(WallClock.TryToMoment(new DateTime(2027, 1, 12, 18, 0, 0, DateTimeKind.Utc), India, out _));

    [Fact]
    public void A_day_starts_later_when_midnight_is_skipped()
    {
        Assert.Equal(DateTimeOffset.Parse("2027-01-11T18:30:00Z"), WallClock.StartOfDay(new(2027, 1, 12), India));
        // Made up here, because Windows and Linux describe the real zones that do this differently.
        var summer = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new(2020, 1, 1), new(2030, 12, 31), TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new(1, 1, 1), 3, 14),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new(1, 1, 1), 11, 7));
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(-5), "Test", "Test", "Test summer", [summer]);
        Assert.Equal(DateTimeOffset.Parse("2027-03-14T05:00:00Z"), WallClock.StartOfDay(new(2027, 3, 14), zone));
        Assert.Equal(new DateTime(2027, 3, 14, 1, 0, 0), WallClock.FromMoment(DateTimeOffset.Parse("2027-03-14T05:00:00Z"), zone));
    }
}
