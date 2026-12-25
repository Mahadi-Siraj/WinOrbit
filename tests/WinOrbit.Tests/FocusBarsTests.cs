using System.Globalization;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public sealed class FocusBarsTests
{
    private static readonly DateTime Today = new(2026, 3, 11, 9, 30, 0);      // a Wednesday
    private static FocusSession On(int daysAgo, int hour, int minutes) => new() { Start = Today.Date.AddDays(-daysAgo).AddHours(hour), Minutes = minutes };

    [Fact]
    public void Seven_days_with_today_last()
    {
        var m = FocusBars.Count([On(0, 0, 25), On(0, 8, 25), On(1, 23, 50), On(6, 0, 10), On(7, 23, 99), On(-1, 1, 99)], Today);
        Assert.Equal([10, 0, 0, 0, 0, 50, 50], m);
        Assert.Equal(new int[7], FocusBars.Count([], Today));
    }

    [Fact]
    public void A_broken_length_cannot_bend_the_week() =>
        Assert.Equal([0, 0, 0, 0, 0, 0, 1440], FocusBars.Count([On(0, 1, int.MaxValue), On(0, 2, -30)], Today));

    [Theory]
    [InlineData(0, 0, 0.0)]
    [InlineData(25, 25, 25 / 60.0)]
    [InlineData(60, 120, 0.5)]
    [InlineData(120, 120, 1)]
    public void A_short_block_alone_is_no_full_bar(int minutes, int most, double full) => Assert.Equal(full, FocusBars.Full(minutes, most), 6);

    [Fact]
    public void The_words_say_the_week_only_when_there_is_more_than_today()
    {
        Assert.Equal("No focus blocks completed today yet", IslandWindow.FocusWords(0, new int[7]));
        Assert.DoesNotContain("seven", IslandWindow.FocusWords(1, [0, 0, 0, 0, 0, 0, 25]));
        Assert.EndsWith("in seven days", IslandWindow.FocusWords(0, [0, 0, 0, 0, 0, 50, 0]));
        Assert.StartsWith("2 focus blocks", IslandWindow.FocusWords(2, [0, 0, 0, 0, 0, 50, 50]));
    }

    [Fact]
    public void Every_day_is_named()
    {
        var lines = FocusBars.Words([0, 0, 0, 0, 0, 75, 25], Today, CultureInfo.GetCultureInfo("en-US")).Split('\n');
        Assert.Equal(7, lines.Length);
        Assert.Equal("Thursday: none", lines[0]);
        Assert.StartsWith("Tuesday: 1", lines[5]);
        Assert.StartsWith("Today: 25", lines[6]);
    }
}
