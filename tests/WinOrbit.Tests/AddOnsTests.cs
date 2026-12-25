using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Launcher;
using WinOrbit.Services;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public sealed class AddOnsTests
{
    [Fact]
    public void Nothing_of_an_add_on_shows_until_somebody_wants_it()
    {
        var s = JsonSerializer.Deserialize<AppSettings>("{}")!;
        Assert.Empty(s.AddOns);
        foreach (var a in AddOns.All)
        {
            Assert.All(a.Widgets, w => { Assert.NotNull(WidgetCatalog.Find(w)); Assert.False(AddOns.ShowsWidget(w, s.AddOns)); Assert.True(AddOns.ShowsWidget(w, [a.Id])); });
            Assert.All(a.Glances, g => { Assert.False(AddOns.ShowsGlance(g, s.AddOns)); Assert.True(AddOns.ShowsGlance(g, [a.Id])); });
        }
        Assert.True(AddOns.ShowsWidget("clock", []));
        Assert.True(AddOns.ShowsGlance("eyes", []));
    }

    [Fact]
    public void The_launcher_only_says_where_it_is_while_it_is_off() => SettingsDesk.Run(() =>
    {
        Assert.Null(PrayerCommand.Item("pray"));
        Assert.Contains("add-on", PrayerCommand.Item("next prayer")!.Subtitle);
        Hub.Settings.AddOns.Add(AddOns.Prayer);
        try { Assert.DoesNotContain("add-on", PrayerCommand.Item("next prayer")!.Subtitle); }
        finally { Hub.Settings.AddOns.Clear(); }
    });

    [Fact]
    public void A_place_is_a_known_city_or_two_numbers()
    {
        Assert.Equal((51.51, -0.13, "London"), Here.Read(" london "));
        Assert.Equal((-33.87, 151.21, ""), Here.Read("-33.87, 151.21"));
        Assert.Null(Here.Read("Nowhere at all"));
        Assert.Null(Here.Read(null));
    }

    [Theory]
    [InlineData("easter", 2027, 3, 28)]
    [InlineData("good friday", 2027, 3, 26)]
    [InlineData("lunar new year", 2027, 2, 6)]
    [InlineData("thanksgiving", 2027, 11, 25)]
    [InlineData("diwali", 2027, 10, 29)]
    [InlineData("passover", 2027, 4, 22)]
    [InlineData("rosh hashanah", 2027, 10, 2)]
    [InlineData("yom kippur", 2027, 10, 11)]
    [InlineData("hanukkah", 2027, 12, 25)]
    public void Holidays_of_many_people_by_name(string name, int y, int m, int d) =>
        Assert.Equal(new DateTime(y, m, d), PlanCommand.Feast(name, new(2027, 1, 1))!.Value.Date);

    [Fact]
    public void A_holiday_that_is_over_is_next_years()
    {
        Assert.Equal(new DateTime(2028, 4, 16), PlanCommand.Feast("easter", new(2027, 3, 29))!.Value.Date);
        Assert.Equal(new DateTime(2027, 3, 28), PlanCommand.Feast("easter", new(2027, 3, 28))!.Value.Date);
        Assert.Null(PlanCommand.Feast("diwali", new(2050, 1, 1)));
        Assert.Null(PlanCommand.Feast("hanukkah", new(2400, 1, 1)));
    }

    [Fact]
    public void Easter_matches_the_churchs_tables() =>
        Assert.Equal([new(1961, 4, 2), new(2000, 4, 23), new(2011, 4, 24), new(2026, 4, 5), new(2038, 4, 25)], new[] { 1961, 2000, 2011, 2026, 2038 }.Select(PlanCommand.Easter));
}
