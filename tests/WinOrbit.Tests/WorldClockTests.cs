using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Launcher;
using WinOrbit.Services;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public class WorldClockTests
{
    private static DateTime Utc(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    [Fact]
    public void Daylight_follows_the_real_sun_of_the_city()
    {
        var london = WorldClockWidget.Read("GMT Standard Time");
        Assert.Equal("London", london.Name);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(london.Id);
        Assert.True(WorldClockWidget.Sun(london, zone, Utc(6, 21, 19, 30)) > SunMath.Rise);     // still light at half past eight in June
        Assert.True(WorldClockWidget.Sun(london, zone, Utc(12, 21, 16, 30)) < SunMath.Rise);    // dark at half past four in December
        var sydney = WorldClockWidget.Read("AUS Eastern Standard Time");
        Assert.True(WorldClockWidget.Sun(sydney, TimeZoneInfo.FindSystemTimeZoneById(sydney.Id), Utc(6, 21, 2)) > 25);   // their noon
    }

    [Fact]
    public void A_typed_city_keeps_its_name_and_comes_back()
    {
        var dhaka = WorldClockWidget.Named("Bangladesh Standard Time", "Dhaka");
        Assert.Equal("Bangladesh Standard Time|Dhaka", dhaka.Kept);
        Assert.Equal(dhaka, WorldClockWidget.Read(dhaka.Kept));
        Assert.NotNull(dhaka.Lat);
        Assert.Equal("Tokyo Standard Time", WorldClockWidget.Named("Tokyo Standard Time", "tokyo").Kept);   // one of the list stays as it was always kept
        Assert.Equal("Tokyo Standard Time|Osaka", WorldClockWidget.Named("Tokyo Standard Time", "Osaka").Kept);
        Assert.Equal("UTC|a b c", WorldClockWidget.Named("UTC", "a;b|c").Kept);   // nothing that would split the list
        Assert.Null(WorldClockWidget.Read("UTC|Atlantis").Lat);
    }

    [Fact]
    public void Every_known_place_is_on_earth_and_in_the_zone_it_is_listed_under()
    {
        foreach (var (name, at) in WorldTime.AllSpots)
        {
            Assert.InRange(at.Lat, -60, 72);
            var zone = WorldTime.Zone(name);
            Assert.True(zone is not null, name);
            // A place more than about three and a half hours from its zone's time has a wrong sign or a slip in it.
            Assert.True(Math.Abs(zone.Value.Zone.BaseUtcOffset.TotalHours - at.Lon / 15) < 3.5, name);
        }
        Assert.All(WorldClockWidget.Cities.Where(c => c.Lat is not null), c => Assert.Equal((c.Lat!.Value, c.Lon!.Value), WorldTime.Where(c.Name)));
    }

    [Fact]
    public void Midnight_is_found_even_across_a_clock_change()
    {
        Assert.Equal(6 / 24.0, WorldClockWidget.Midnight(Utc(7, 1, 18), TimeZoneInfo.Utc), 3);
        // London, 24 October 2026, 13:00: the clocks go back that night, after midnight.
        Assert.Equal(11 / 24.0, WorldClockWidget.Midnight(Utc(10, 24, 12), TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time")), 3);
        Assert.InRange(WorldClockWidget.Midnight(Utc(7, 1, 0), TimeZoneInfo.Utc), 0.999, 1);
    }

    [Fact]
    public void Pointing_lands_on_quarters_of_an_hour()
    {
        var now = Utc(7, 1, 10, 7);
        Assert.Equal(now, WorldClockWidget.Moment(now, 0));
        Assert.Equal(Utc(7, 1, 22, 0), WorldClockWidget.Moment(now, 0.5));
        Assert.Equal(now, WorldClockWidget.Moment(now, 0.0001));      // never before now
        Assert.Equal(DateTimeKind.Utc, WorldClockWidget.Moment(now, 0.3).Kind);
    }

    [Fact]
    public void The_sky_goes_from_night_through_dawn_to_day_without_a_jump()
    {
        Color night = SkyStrip.Sky(-60), dawn = SkyStrip.Sky(0), day = SkyStrip.Sky(50);
        Assert.True(night.R < 60 && night.B > night.R);
        Assert.True(dawn.R > dawn.B);
        Assert.True(day.B > day.R + 60);
        for (var h = -20.0; h < 70; h += 0.25)
        {
            Color a = SkyStrip.Sky(h), b = SkyStrip.Sky(h + 0.25);
            Assert.True(Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 24, $"{h}");
        }
    }

    [Theory]
    [InlineData(336, 160)]
    [InlineData(336, 336)]
    [InlineData(200, 96)]
    public void Pointing_at_one_city_moves_them_all(double width, double height) => SettingsDesk.Run(() =>
    {
        var w = new WorldClockWidget(new WidgetInstance { Kind = "worldclock", Width = width, Height = height, Options = { ["zones"] = "GMT Standard Time;Bangladesh Standard Time|Dhaka;gone" } });
        foreach (var (key, c) in new[] { ("T.Text", Colors.White), ("T.Text2", Colors.LightGray), ("T.Text3", Colors.Gray), ("T.Accent", Colors.White), ("T.Divider", Colors.DimGray) })
            w.Resources[key] = new SolidColorBrush(c);
        w.Start();
        try
        {
            w.Measure(new Size(width, height));
            w.Arrange(new Rect(0, 0, width, height));
            w.UpdateLayout();
            var now = AutomationProperties.GetName(w);
            Assert.Contains("London", now);
            Assert.Contains("Dhaka", now);
            Assert.DoesNotContain("gone", now);
            w.Look(0, 0.4);
            var later = AutomationProperties.GetName(w);
            Assert.Contains(" here", later);
            Assert.NotEqual(now, later);
            w.Look(0, -1);
            Assert.DoesNotContain(" here", AutomationProperties.GetName(w));
        }
        finally { w.Stop(); }
    });
}
