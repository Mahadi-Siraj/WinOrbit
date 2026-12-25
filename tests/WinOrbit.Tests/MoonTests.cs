using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Launcher;
using WinOrbit.Services;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public class MoonTests
{
    private static DateTime Utc(int year, int month, int day, int hour = 0, int minute = 0) => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    // Published moments: solar eclipses fall at new moon, lunar eclipses at full moon.
    [Theory]
    [InlineData(2000, 1, 6, 18, 14, 0)]
    [InlineData(2024, 4, 8, 18, 21, 0)]
    [InlineData(2026, 8, 12, 17, 37, 0)]
    [InlineData(2025, 3, 14, 6, 55, 180)]
    public void New_and_full_moons_come_when_they_are_published(int y, int mo, int d, int h, int mi, double ahead)
    {
        var known = Utc(y, mo, d, h, mi);
        foreach (var before in new[] { 0.5, 3, 15, 27 })
            Assert.InRange((MoonMath.Next(known.AddDays(-before), ahead) - known).TotalMinutes, -15, 15);
    }

    [Fact]
    public void The_next_one_is_always_ahead_and_within_a_month()
    {
        for (var t = Utc(2026, 1, 1); t < Utc(2028, 1, 1); t = t.AddHours(37))
            foreach (var ahead in new[] { 0.0, 180 })
                Assert.InRange((MoonMath.Next(t, ahead) - t).TotalDays, 0, 29.95);
    }

    [Theory]
    [InlineData(0, MoonPhase.New)]
    [InlineData(358, MoonPhase.New)]
    [InlineData(45, MoonPhase.WaxingCrescent)]
    [InlineData(90, MoonPhase.FirstQuarter)]
    [InlineData(130, MoonPhase.WaxingGibbous)]
    [InlineData(177, MoonPhase.Full)]
    [InlineData(200, MoonPhase.WaningGibbous)]
    [InlineData(271, MoonPhase.LastQuarter)]
    [InlineData(310, MoonPhase.WaningCrescent)]
    public void Phases_have_their_names(double ahead, object phase) => Assert.Equal((MoonPhase)phase, MoonMath.Phase(ahead));

    [Fact]
    public void The_south_sees_it_the_other_way_up()
    {
        Assert.True(MoonMath.FromSouth(-33.9, "GMT Standard Time"));
        Assert.False(MoonMath.FromSouth(51.5, "AUS Eastern Standard Time"));   // the place wins over the clock
        Assert.True(MoonMath.FromSouth(null, "New Zealand Standard Time"));
        Assert.False(MoonMath.FromSouth(null, "Tokyo Standard Time"));
    }

    private static double Brightness(int[] p, bool right)
    {
        double sum = 0;
        for (var y = 0; y < MoonFace.Side; y++)
            for (var x = 0; x < MoonFace.Side; x++)
                if (x >= MoonFace.Side / 2 == right) sum += p[y * MoonFace.Side + x] >> 8 & 255;
        return sum;
    }

    [Fact]
    public void Light_falls_from_the_side_the_phase_says()
    {
        var p = new int[MoonFace.Side * MoonFace.Side];
        MoonFace.Light(p, 90, false);
        Assert.True(Brightness(p, true) > 5 * Brightness(p, false));       // first quarter, seen from the north: right half
        Assert.Equal(0, p[0]);                                             // nothing outside the disc
        MoonFace.Light(p, 90, true);
        Assert.True(Brightness(p, false) > 5 * Brightness(p, true));
        MoonFace.Light(p, 180, false);
        var full = Brightness(p, true) + Brightness(p, false);
        MoonFace.Light(p, 0, false);
        Assert.True(full > 6 * (Brightness(p, true) + Brightness(p, false)));
        foreach (var v in p)       // premultiplied: no colour above its alpha
            Assert.True((v >>> 24) >= (v >> 16 & 255) && (v >>> 24) >= (v >> 8 & 255) && (v >>> 24) >= (v & 255));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(90)]
    [InlineData(150)]
    [InlineData(215)]
    [InlineData(300)]
    public void Small_moons_are_lit_as_much_as_the_real_one(double ahead)
    {
        var shape = MoonRow.Shape(new Point(50, 50), 20, ahead, false);
        Assert.InRange(shape.GetArea() / (Math.PI * 400) - MoonMath.Lit(ahead), -0.01, 0.01);
        var middle = shape.Bounds.Left + shape.Bounds.Width / 2;
        if (MoonMath.Lit(ahead) < 0.6) Assert.Equal(ahead < 180, middle > 50);
        Assert.Equal(shape.GetArea(), MoonRow.Shape(new Point(50, 50), 20, ahead, true).GetArea(), 1);
    }

    [Theory]
    [InlineData("moon", null)]
    [InlineData("Moon phase", null)]
    [InlineData("moon tonight", null)]
    [InlineData("full moon", 180.0)]
    [InlineData("when is the next full moon?", 180.0)]
    [InlineData("next new moon", 0.0)]
    public void The_launcher_understands(string typed, double? ahead) => Assert.Equal((true, ahead), MoonCommand.Read(typed));

    [Theory]
    [InlineData("moonlight")]
    [InlineData("new moon trailer")]
    [InlineData("full")]
    [InlineData("next")]
    public void Other_words_stay_searches(string typed) => Assert.False(MoonCommand.Read(typed).Is);

    [Fact]
    public void Moon_alone_comes_after_names_that_start_with_it_and_before_loose_matches()
    {
        Assert.Equal(10_000, MoonCommand.Score("full moon"));
        Assert.InRange(MoonCommand.Score("moon"), LauncherIndex.Match("moon", "Windows Movie Maker 2012 on the Web") + 1, LauncherIndex.Match("moon", "Moonlight Game Streaming") - 1);
    }

    [Fact]
    public void The_launcher_says_the_day_and_how_far_it_is()
    {
        var (title, under) = MoonCommand.Say(180, Utc(2025, 3, 1, 12), true);
        Assert.StartsWith("Full moon ", title);
        Assert.Matches("(am|pm)$", MoonCommand.Say(180, Utc(2025, 3, 1, 12), false).Title);
        Assert.Contains("In 13 days", under);
        Assert.Contains("now waxing crescent", under);
    }

    [Theory]
    [InlineData(336, 160)]
    [InlineData(336, 336)]
    [InlineData(160, 160)]
    [InlineData(230, 110)]
    public void Looking_ahead_says_the_day_and_letting_go_comes_back(double width, double height) => SettingsDesk.Run(() =>
    {
        var w = new MoonWidget(new WidgetInstance { Kind = "moon", Width = width, Height = height });
        foreach (var key in new[] { "T.Text", "T.Text2", "T.Text3", "T.Accent" }) w.Resources[key] = new SolidColorBrush(Colors.White);
        w.Start();
        try
        {
            w.Measure(new Size(width, height));
            w.Arrange(new Rect(0, 0, width, height));
            w.UpdateLayout();
            var now = AutomationProperties.GetName(w);
            Assert.Contains("moon ", now);
            w.Look(9);
            Assert.Contains(" lit on ", AutomationProperties.GetName(w));
            w.Look(-1);
            Assert.Equal(now, AutomationProperties.GetName(w));
        }
        finally { w.Stop(); }
    });

    [Fact]
    public void The_row_never_shows_more_than_a_moon_a_night()
    {
        Assert.Equal(30, MoonRow.Count(2000));
        Assert.Equal(17, MoonRow.Count(304));
        Assert.Equal(2, MoonRow.Count(10));
    }
}
