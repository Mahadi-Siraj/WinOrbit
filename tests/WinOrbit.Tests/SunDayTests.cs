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
public class SunDayTests
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static SunDay InLondon(DateTime d) => SunDay.Of(d, 51.507, -0.128, London);
    private static string H24(DateTime t) => t.ToString("HH:mm");

    // Published almanac times.
    [Theory]
    [InlineData("2026-06-21", "04:43", "21:21")]
    [InlineData("2026-12-21", "08:04", "15:53")]
    [InlineData("2026-03-20", "06:05", "18:14")]
    public void Sunrise_and_sunset_in_London(string date, string rise, string set)
    {
        var day = InLondon(DateTime.Parse(date));
        Assert.InRange((day.Rise!.Value - DateTime.Parse($"{date} {rise}")).TotalMinutes, -2, 2);
        Assert.InRange((day.Set!.Value - DateTime.Parse($"{date} {set}")).TotalMinutes, -2, 2);
    }

    [Fact]
    public void Near_the_pole_the_sun_stays_up_or_down()
    {
        var tromso = TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo");
        SunDay summer = SunDay.Of(new(2026, 6, 21), 69.65, 18.96, tromso), winter = SunDay.Of(new(2026, 12, 21), 69.65, 18.96, tromso);
        Assert.Equal((null, null, TimeSpan.FromDays(1), "The sun doesn't set today"), (summer.Rise, summer.Set, summer.Light, summer.Still));
        Assert.Equal((null, null, TimeSpan.Zero, "The sun doesn't rise today"), (winter.Rise, winter.Set, winter.Light, winter.Still));
        Assert.Empty(winter.Golden);
        Assert.Null(SunDay.Next(new(2026, 6, 21, 12, 0, 0), d => SunDay.Of(d, 69.65, 18.96, tromso)));
        Assert.Contains("doesn't set tomorrow", SunCommand.Say(SunCommand.Ask.Set, true, new(2026, 6, 21), d => SunDay.Of(d, 69.65, 18.96, tromso), H24).Title);
    }

    [Theory]
    [InlineData(-13.8, -171.8, "Pacific/Apia")]
    [InlineData(1.87, -157.4, "Pacific/Kiritimati")]
    [InlineData(-33.87, 151.2, "Australia/Sydney")]
    [InlineData(35.78, -78.64, "America/New_York")]
    public void A_day_is_the_clocks_own_day(double lat, double lon, string zone)
    {
        var date = new DateTime(2026, 5, 4);
        var day = SunDay.Of(date, lat, lon, TimeZoneInfo.FindSystemTimeZoneById(zone));
        Assert.Equal(date, day.Date);
        Assert.Equal(date, day.Rise!.Value.Date);
        Assert.True(day.Rise < day.Noon && day.Noon < day.Set);
    }

    [Fact]
    public void What_comes_next_goes_round()
    {
        var day = new DateTime(2026, 12, 21);
        Assert.True(SunDay.Next(day.AddHours(3), InLondon)!.Value.Rise);
        Assert.False(SunDay.Next(day.AddHours(12), InLondon)!.Value.Rise);
        var late = SunDay.Next(day.AddHours(20), InLondon)!.Value;
        Assert.Equal((true, day.AddDays(1)), (late.Rise, late.At.Date));
    }

    [Fact]
    public void A_sunset_after_midnight_still_comes_next()
    {
        // Reykjavík in June: the clock runs far ahead of the sun.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Atlantic/Reykjavik");
        SunDay On(DateTime d) => SunDay.Of(d, 64.15, -21.94, zone);
        var set = On(new(2026, 6, 21)).Set!.Value;
        Assert.Equal(new DateTime(2026, 6, 22), set.Date);
        Assert.Equal((false, set), SunDay.Next(new(2026, 6, 22, 0, 1, 0), On)!.Value);
    }

    [Fact]
    public void Golden_hours_lie_inside_the_day()
    {
        foreach (var d in Enumerable.Range(0, 365).Select(n => new DateTime(2026, 1, 1).AddDays(n)))
        {
            var day = InLondon(d);
            Assert.Collection(day.Golden,
                g => Assert.True(g.From == day.Rise && g.To > g.From && g.To <= day.Noon),
                g => Assert.True(g.To == day.Set && g.From < g.To && g.From >= day.Noon));
        }
    }

    [Theory]
    [InlineData(0, "as long as yesterday")]
    [InlineData(3, "as long as yesterday")]
    [InlineData(20, "20 s longer than yesterday")]
    [InlineData(-108, "1 min 48 s shorter than yesterday")]
    [InlineData(120, "2 min longer than yesterday")]
    [InlineData(700, "11 min longer than yesterday")]
    public void The_change_in_words(int seconds, string said) => Assert.Equal(said, SunDay.Change(TimeSpan.FromHours(9) + TimeSpan.FromSeconds(seconds), TimeSpan.FromHours(9)));

    [Theory]
    [InlineData(0, "0 min")]
    [InlineData(45, "45 min")]
    [InlineData(60, "1 h")]
    [InlineData(514, "8 h 34 min")]
    [InlineData(1440, "24 h")]
    public void Lengths_in_words(int minutes, string said) => Assert.Equal(said, SunDay.Length(TimeSpan.FromMinutes(minutes)));

    [Theory]
    [InlineData("sunset", "Set", false)]
    [InlineData("When is sunset?", "Set", false)]
    [InlineData("when's the next sunrise", "Rise", false)]
    [InlineData("sunrise tomorrow", "Rise", true)]
    [InlineData("golden hour", "Gold", false)]
    [InlineData("golden hour today", "Gold", false)]
    [InlineData("sun", "Next", false)]
    [InlineData("daylight", "Light", false)]
    [InlineData("how long is the day tomorrow", "Light", true)]
    public void The_launcher_understands(string typed, string ask, bool tomorrow) => Assert.Equal((Enum.Parse<SunCommand.Ask>(ask), tomorrow), SunCommand.Read(typed));

    [Theory]
    [InlineData("sunday")]
    [InlineData("sunset overdrive")]
    [InlineData("golden")]
    [InlineData("day")]
    [InlineData("when is")]
    public void Other_words_stay_searches(string typed) => Assert.Null(SunCommand.Read(typed));

    [Fact]
    public void The_launcher_answers()
    {
        string Say(string typed, int hour)
        {
            var (ask, tomorrow) = SunCommand.Read(typed)!.Value;
            var (title, under) = SunCommand.Say(ask, tomorrow, new DateTime(2026, 12, 21, hour, 0, 0), InLondon, H24);
            return $"{title} | {under}";
        }
        Assert.Matches(@"^Sunset 15:5\d, in 3 h 5\d min \| Sunrise 08:0\d · 7 h (49|50) min of light, ", Say("sunset", 12));
        Assert.StartsWith("Sunset tomorrow 15:5", Say("sunset", 20));
        Assert.StartsWith("Sunrise tomorrow 08:0", Say("sun", 20));
        Assert.StartsWith("Sunrise 08:0", Say("sun", 3));
        Assert.StartsWith("Sunset 15:5", Say("sun", 12));
        Assert.EndsWith("than today", Say("sunrise tomorrow", 12).Replace("as long as today", "than today"));
        Assert.StartsWith("Golden hour now, until 15:5", Say("golden hour", 15));
        Assert.StartsWith("Golden hour tomorrow 08:0", Say("golden hour", 20));
        Assert.Matches(@"^7 h (49|50) min of light today \| Sunrise 08:0\d · sunset 15:5\d · ", Say("daylight", 12));
    }

    [Fact]
    public void The_year_is_dark_at_midnight_bright_at_noon_and_longest_in_summer()
    {
        var pixels = YearOfLight.Paint(2026, 51.5, 0, Utc);
        Assert.Equal(365 * YearOfLight.Rows, pixels.Length);
        int At(int day, double hour) => pixels[(int)(hour / 24 * YearOfLight.Rows) * 365 + day];
        int night = SkyRgb(-60), day = SkyRgb(55);
        Assert.Equal(night, At(0, 0.1));
        Assert.Equal(night, At(354, 23.9));
        Assert.NotEqual(night, At(171, 21));
        Assert.True((At(171, 12) & 0xFF) > 0xE0 && At(171, 12) != night, $"{At(171, 12):X} {day:X}");
        Assert.Equal(366 * YearOfLight.Rows, YearOfLight.Paint(2028, 51.5, 0, Utc).Length);

        static int SkyRgb(double height) { var c = SkyStrip.Sky(height); return c.R << 16 | c.G << 8 | c.B; }
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(150, 182)]
    [InlineData(300, 364)]
    [InlineData(400, 364)]
    public void The_pointer_finds_its_day(double x, int day) => Assert.Equal(day, YearOfLight.DayAt(x, 300, 365));

    [Theory]
    [InlineData(336, 160)]
    [InlineData(336, 336)]
    [InlineData(160, 160)]
    [InlineData(120, 110)]
    public void Pointing_at_a_day_says_it_and_letting_go_comes_back(double width, double height) => SettingsDesk.Run(() =>
    {
        var (lat, lon) = (Hub.Settings.Prayer.Lat, Hub.Settings.Prayer.Lon);
        (Hub.Settings.Prayer.Lat, Hub.Settings.Prayer.Lon) = (51.5, 0);
        var w = new SunWidget(new WidgetInstance { Kind = "sun", Width = width, Height = height });
        foreach (var key in new[] { "T.Text", "T.Text2", "T.Text3", "T.Accent" }) w.Resources[key] = new SolidColorBrush(Colors.White);
        w.Start();
        try
        {
            w.Measure(new Size(width, height));
            w.Arrange(new Rect(0, 0, width, height));
            w.UpdateLayout();
            var now = AutomationProperties.GetName(w);
            Assert.StartsWith("Sun. Today: Sunrise ", now);
            w.Look(171);
            Assert.Contains("21", AutomationProperties.GetName(w));
            Assert.Contains("16 h 3", AutomationProperties.GetName(w));
            w.Look(-1);
            Assert.Equal(now, AutomationProperties.GetName(w));
        }
        finally { w.Stop(); (Hub.Settings.Prayer.Lat, Hub.Settings.Prayer.Lon) = (lat, lon); }
    });

    [Fact]
    public void Without_a_place_it_says_where_to_choose_one() => SettingsDesk.Run(() =>
    {
        var (lat, place) = (Hub.Settings.Prayer.Lat, Hub.Settings.Privacy.WeatherPlace);
        (Hub.Settings.Prayer.Lat, Hub.Settings.Privacy.WeatherPlace) = (null, "");
        try
        {
            var w = new SunWidget(new WidgetInstance { Kind = "sun", Width = 336, Height = 160 });
            Assert.Contains("Choose a place", AutomationProperties.GetName(w));
            w.Look(12);     // nothing to point at, and nothing breaks
        }
        finally { (Hub.Settings.Prayer.Lat, Hub.Settings.Privacy.WeatherPlace) = (lat, place); }
    });
}
