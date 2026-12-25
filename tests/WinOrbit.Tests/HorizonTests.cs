using Xunit;
using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Services;

namespace WinOrbit.Tests;

/// <summary>The sums behind the horizon: what hangs from it, where a click lands and how full the hills are.</summary>
public class HorizonTests
{
    private static readonly DateTime Day = new(2026, 3, 10);
    private static CalendarEvent At(string title, double hour) => new() { Date = Day, Time = TimeSpan.FromHours(hour), Title = title };
    private static readonly DayPiece Three = new(TimeSpan.FromHours(12), TimeSpan.FromHours(15), TimeSpan.FromHours(3), "work");
    private static string Titles(IEnumerable<CalendarEvent> events) => string.Join(' ', events.Select(e => e.Title));

    [Theory]
    [InlineData(6, 10, "a b c d e")]     // nothing over, all fit
    [InlineData(13, 10, "b c d e")]      // three over: the last two of them stay
    [InlineData(13, 3, "c d e")]         // no room: what is over goes first
    [InlineData(13, 2, "d e")]
    [InlineData(6, 2, "a b")]            // nothing over and no room: the latest go
    [InlineData(23, 10, "d e")]
    [InlineData(6, 0, "")]
    [InlineData(6, -1, "")]
    public void What_is_over_leaves_the_line_before_what_is_ahead(double now, int fit, string stays)
    {
        CalendarEvent[] events = [At("e", 20), At("a", 8), At("c", 12), At("b", 10), At("d", 15), new() { Date = Day, Title = "whole-day" }];
        Assert.Equal(stays, Titles(HorizonMath.Hung(events, Day.AddHours(now), fit)));
    }

    [Theory]
    [InlineData(0, 6, 0, "06:00")]
    [InlineData(0.5, 6, 0, "15:00")]
    [InlineData(0.505, 6, 0, "15:00")]   // to the nearest quarter
    [InlineData(0.51, 6, 0, "15:15")]
    [InlineData(1, 6, 0, "23:45")]       // never midnight, which is the next day
    [InlineData(7, 6, 0, "23:45")]
    [InlineData(-3, 6, 0, "06:00")]
    [InlineData(0, 6, 9.1, "09:15")]     // not before the time that is left
    [InlineData(0, 6, 9.25, "09:15")]
    [InlineData(0.5, 6, 9.1, "15:00")]
    public void A_place_on_the_line_is_a_quarter_of_an_hour(double along, double first, double soonest, string at) =>
        Assert.Equal(TimeSpan.Parse(at), HorizonMath.Quarter(along, first, TimeSpan.FromHours(soonest)));

    [Fact]
    public void Free_time_ends_with_the_last_thing_planned()
    {
        var gaps = HorizonMath.Free(TimeSpan.FromHours(9), [TimeSpan.FromHours(15), TimeSpan.FromHours(8), TimeSpan.FromHours(11), TimeSpan.FromHours(11.5)], TimeSpan.FromHours(1));
        Assert.Equal([(TimeSpan.FromHours(9), TimeSpan.FromHours(11)), (TimeSpan.FromHours(11.5), TimeSpan.FromHours(15))], gaps);
        Assert.Empty(HorizonMath.Free(TimeSpan.FromHours(9), [], TimeSpan.FromHours(1)));
    }

    [Fact]
    public void The_hills_stay_between_nothing_and_full_and_stand_where_the_time_was()
    {
        var hills = HorizonMath.Ridge([Three, Three], 0, 48);
        Assert.All(hills, h => Assert.InRange(h, 0, 1));
        Assert.Equal(0, hills[4]);
        Assert.InRange(Array.IndexOf(hills, hills.Max()), 24, 30);
        Assert.All(HorizonMath.Ridge([], 6, 36), h => Assert.Equal(0, h));
    }

    [Fact]
    public void The_sun_is_highest_at_noon_and_under_the_line_at_night()
    {
        var way = HorizonMath.Sun(new(2026, 6, 21), 0, 0.5, 51.5, -0.13, TimeZoneInfo.Utc);
        Assert.Equal(1, way.Max(w => w.Height), 6);
        Assert.InRange(way.MaxBy(w => w.Height).Hour, 11.5, 12.5);
        Assert.True(way[0].Height < 0);
        Assert.Equal(24, way[^1].Hour, 6);
    }
}
