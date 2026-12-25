using WinOrbit.Core;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>The launcher before you type: what counts as "now", and what you usually open at this time of day.</summary>
[Collection(DataFolderTests.Name)]
public sealed class RightNowTests
{
    private static readonly DateTime Now = new(2026, 3, 4, 10, 30, 0);
    private static CalendarEvent At(string title, int minutes) => new() { Title = title, Date = Now.AddMinutes(minutes).Date, Time = Now.AddMinutes(minutes).TimeOfDay };

    [Fact]
    public void The_next_event_is_the_first_one_soon()
    {
        CalendarEvent[] all = [At("Later", 90), At("Maths", 25), At("Over", -5), At("Tonight", 600), new() { Title = "All day", Date = Now.Date }, At(" ", 5)];
        Assert.Equal("Maths", RightNow.Next(all, Now)?.Title);
        Assert.Null(RightNow.Next([At("Tonight", 121)], Now));
        Assert.Equal("Early", RightNow.Next([At("Early", 120)], Now)?.Title);
        var night = Now.Date.AddHours(23.5);
        Assert.Equal("New day", RightNow.Next([new() { Title = "New day", Date = night.Date.AddDays(1), Time = TimeSpan.FromMinutes(15) }], night)?.Title);
    }

    [Theory]
    [InlineData(30, "In a minute")]
    [InlineData(90, "In 2 min")]
    [InlineData(25 * 60, "In 25 min")]
    [InlineData(95 * 60, "In 1 h 35 min")]
    public void Time_ahead_is_said_in_whole_minutes(int seconds, string said) => Assert.Equal(said, RightNow.In(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void New_things_stay_new_for_a_while()
    {
        Assert.True(RightNow.Fresh(Now.AddMinutes(-5), Now, RightNow.FreshLink));
        Assert.False(RightNow.Fresh(Now.AddMinutes(-6), Now, RightNow.FreshLink));
        Assert.False(RightNow.Fresh(Now.AddHours(1), Now, RightNow.FreshLink));   // the clock was put back
    }

    [Theory]
    [InlineData("https://www.example.com/reset?token=secret", "example.com")]
    [InlineData("http://docs.example.org:8080/a", "docs.example.org")]
    [InlineData("file:///C:/secret.txt", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("hello there", null)]
    public void A_copied_link_shows_only_its_site(string link, string? site) => Assert.Equal(site, RightNow.Site(link));

    [Fact]
    public void The_day_has_eight_parts()
    {
        Assert.Equal(0, RightNow.Part(Now.Date));
        Assert.Equal(3, RightNow.Part(Now));
        Assert.Equal(7, RightNow.Part(Now.Date.AddDays(1).AddSeconds(-1)));
    }

    [Fact]
    public void A_habit_needs_a_few_times_and_the_same_time()
    {
        int[]? parts = null;
        for (var i = 0; i < 3; i++) parts = RightNow.Opened(parts, 3);
        Assert.Equal(0, RightNow.Habit(parts, 3));
        parts = RightNow.Opened(parts, 3);
        Assert.Equal(1, RightNow.Habit(parts, 3));
        Assert.Equal(0.5, RightNow.Habit(parts, 4));
        Assert.Equal(0, RightNow.Habit(parts, 7));
        Assert.True(RightNow.Habit([1, 1, 1, 1, 1, 1, 1, 1], 3) < RightNow.HabitCounts);   // open it all day and it is no habit of the hour
        Assert.Equal(1, RightNow.Habit([2, 0, 0, 0, 0, 0, 0, 4], 7) + 1 / 6.0, 6);   // midnight is next to late evening
    }

    [Fact]
    public void Old_habits_fade_and_broken_data_starts_again()
    {
        int[]? parts = null;
        for (var i = 0; i < 60; i++) parts = RightNow.Opened(parts, 2);
        for (var i = 0; i < 30; i++) parts = RightNow.Opened(parts, 6);
        Assert.True(RightNow.Habit(parts, 6) > RightNow.Habit(parts, 2));
        Assert.True(parts!.Sum() <= 40);
        Assert.Equal(1, RightNow.Opened([1, 2], 5)[5]);
        Assert.Equal(0, RightNow.Habit([9, 9], 0));
        Assert.Equal(0, RightNow.Habit([-5, 0, 0, 0, 0, 0, 0, 0], 0));
    }

    [Fact]
    public void Everything_offered_to_try_is_understood() => SettingsDesk.Run(() =>
    {
        foreach (var line in RightNow.ToTry.Where(l => l != "skylight"))     // a command of the running app, not an answer
        {
            var first = LauncherIndex.Search(line, [])[0];
            Assert.True(first.Kind != ItemKind.Web, line + " only finds the web");
        }
    });

    [Fact]
    public void Three_to_try_are_different_and_change()
    {
        foreach (var of in new[] { RightNow.All, RightNow.Silent })
        {
            foreach (var n in new[] { 0, 1, 2, 3, int.MaxValue, -4 }) Assert.Equal(3, RightNow.Three(n, of).Distinct().Count());
            Assert.NotEqual(RightNow.Three(1, of), RightNow.Three(2, of));
        }
        Assert.Equal(RightNow.All.Length - 1, RightNow.Silent.Length);     // a PC without speakers isn't offered a volume
    }

    [Fact]
    public void What_you_open_around_now_comes_first_and_says_so() => SettingsDesk.Run(() =>
    {
        var data = Hub.Store.Data;
        int part = RightNow.Part(DateTime.Now), other = (part + 4) % RightNow.Parts;
        LauncherItem Thing(string key) => new() { Kind = ItemKind.App, Key = key, Title = key, Subtitle = "App" };
        foreach (var (key, at) in new[] { ("other", other), ("mine", part) })
        {
            data.LaunchCounts[key] = 6;
            data.LaunchedAt[key] = DateTime.UtcNow;
            data.LaunchParts[key] = [.. Enumerable.Range(0, RightNow.Parts).Select(i => i == at ? 6 : 0)];
        }
        var found = LauncherIndex.Search("", [Thing("other"), Thing("mine")]).Where(i => i.Kind == ItemKind.App).ToList();
        Assert.Equal(["mine", "other"], found.Select(i => i.Key));
        Assert.Equal(["You often open this around now", "App"], found.Select(i => i.Subtitle));
        LauncherIndex.Forget(found[0]);
        Assert.False(data.LaunchParts.ContainsKey("mine"));
    });
}
