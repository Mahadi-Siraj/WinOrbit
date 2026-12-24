using System.Windows;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>Snow and rain in the closed island's glass.</summary>
public class GlassWeatherTests
{
    public static TheoryData<double, double, double, double> Glasses => new()
    {
        { 220, 38, 19, 19 },   // a capsule
        { 120, 32, 0, 10 },    // a notch: flat on top
        { 40, 150, 20, 20 },   // upright
        { 340, 64, 26, 26 },   // with a card
    };

    private static Bowl Of(double w, double h, double top, double bottom) => Bowl.Of(new Size(w, h), new CornerRadius(top, top, bottom, bottom));
    private static void Until(Func<bool> done, Action step) { for (var i = 0; i < 4000 && !done(); i++) step(); Assert.True(done()); }

    [Fact]
    public void The_bottom_curves_up_at_the_ends()
    {
        var bowl = Of(220, 38, 19, 19);
        Assert.Equal(38, bowl.Floor(110));
        Assert.Equal(19, bowl.Floor(0), 6);
        Assert.Equal(19, bowl.Floor(220), 6);
        Assert.Equal(0, bowl.Ceiling(110));
        Assert.True(bowl.Holds(110, 19, 5));
        Assert.False(bowl.Holds(2, 2, 0));
    }

    [Theory, MemberData(nameof(Glasses))]
    public void Snow_comes_to_rest_inside_the_glass(double w, double h, double top, double bottom)
    {
        var bowl = Of(w, h, top, bottom);
        var globe = new SnowGlobe(bowl, new Random(4));
        Until(() => globe.InTheAir == 0, () => globe.Step(1 / 60.0));
        Assert.All(globe.Flakes, f => { Assert.InRange(f.X, 0, w); Assert.InRange(f.Y, 0, bowl.Floor(f.X)); });
        // It lies along the bottom, so the time above it stays readable.
        Assert.True(globe.Flakes.Count(f => bowl.Floor(f.X) - f.Y < 9) > SnowGlobe.Most * 0.9);
    }

    [Fact]
    public void Carrying_the_globe_whirls_the_snow_up_and_it_settles_again()
    {
        var globe = new SnowGlobe(Of(220, 38, 19, 19), new Random(4));
        Until(() => globe.InTheAir == 0, () => globe.Step(1 / 60.0));
        Assert.InRange(globe.Depth(110), 0.5, 9);
        globe.Push(3, 0);
        Assert.Equal(0, globe.InTheAir);   // a tremble is nothing
        globe.Push(500, 0);
        Assert.Equal(SnowGlobe.Most, globe.InTheAir);
        Assert.Equal(0, globe.Depth(110));
        Assert.All(globe.Flakes, f => Assert.True(f.Vx < 0));   // left behind
        Until(() => globe.InTheAir == 0, () => globe.Step(1 / 60.0));
    }

    [Fact]
    public void Even_a_wild_shake_keeps_the_snow_in_the_glass()
    {
        var globe = new SnowGlobe(Of(220, 38, 19, 19), new Random(9));
        for (var i = 0; i < 600; i++)
        {
            globe.Push(i % 2 == 0 ? 4000 : -4000, i % 3 == 0 ? 3000 : -3000);
            globe.Step(0.1);
            Assert.All(globe.Flakes, f => { Assert.InRange(f.X, 0, 220); Assert.True(f.Y <= 39 && double.IsFinite(f.Y)); });
        }
    }

    [Fact]
    public void Snow_spreads_when_the_glass_grows()
    {
        var globe = new SnowGlobe(Of(120, 38, 19, 19), new Random(4));
        Until(() => globe.InTheAir == 0, () => globe.Step(1 / 60.0));
        globe.Resize(Of(300, 38, 19, 19));
        Assert.Equal(0, globe.InTheAir);
        Assert.True(globe.Flakes.Max(f => f.X) > 200);
    }

    [Theory, MemberData(nameof(Glasses))]
    public void Drops_gather_rest_and_run(double w, double h, double top, double bottom)
    {
        var bowl = Of(w, h, top, bottom);
        var pane = new RainPane(bowl, new Random(4));
        Until(() => !pane.Busy, () => pane.Step(1 / 60.0));   // then nothing is drawn any more
        Assert.All(pane.Drops, d => Assert.True(d.Y < 0 || bowl.Holds(d.X, d.Y, d.R)));
        Assert.True(pane.Drops.Count(d => d.Y > 0) > 8);
        pane.Run();
        Assert.Equal(1, pane.Drops.Count(d => d.Runs));
        Until(() => !pane.Busy, () => pane.Step(1 / 60.0));
        Assert.DoesNotContain(pane.Drops, d => d.Runs);
    }

    [Fact]
    public void Moving_the_glass_shakes_the_big_drops_off_and_it_calms_down()
    {
        var pane = new RainPane(Of(220, 38, 19, 19), new Random(4));
        Until(() => !pane.Busy, () => pane.Step(1 / 60.0));
        pane.Push(5, 5);
        Assert.False(pane.Busy);
        pane.Push(-300, 0);
        Assert.Contains(pane.Drops, d => d.Runs && d.Vx > 0);
        Until(() => !pane.Busy, () => pane.Step(1 / 60.0));
    }

    [Theory]
    [InlineData("Off", 75, Sky.None)]
    [InlineData("Snow", 0, Sky.Snow)]
    [InlineData("Rain", 0, Sky.Rain)]
    [InlineData("Weather", 0, Sky.None)]
    [InlineData("Weather", 3, Sky.None)]
    [InlineData("Weather", 61, Sky.Rain)]
    [InlineData("Weather", 81, Sky.Rain)]
    [InlineData("Weather", 95, Sky.Rain)]
    [InlineData("Weather", 73, Sky.Snow)]
    [InlineData("Weather", 86, Sky.Snow)]
    [InlineData("nonsense", 73, Sky.None)]
    public void What_falls_follows_the_setting(string setting, int code, object sky)
    {
        var now = new DateTime(2026, 12, 25, 12, 0, 0);
        Assert.Equal(sky, IslandWindow.SkyFor(setting, new WeatherReport { Code = code, Fetched = now.AddMinutes(-20) }, now));
    }

    [Fact]
    public void An_old_or_missing_forecast_shows_nothing()
    {
        var now = new DateTime(2026, 12, 25, 12, 0, 0);
        Assert.Equal(Sky.None, IslandWindow.SkyFor("Weather", null, now));
        Assert.Equal(Sky.None, IslandWindow.SkyFor("Weather", new WeatherReport { Code = 73, Fetched = now.AddHours(-3) }, now));
        Assert.Equal(Sky.Snow, IslandWindow.SkyFor("Snow", null, now));
    }

    [Theory]
    [InlineData("Top", 10, 3)]
    [InlineData("Bottom", 10, -3)]
    [InlineData("Left", 3, 10)]
    [InlineData("Right", -3, 10)]
    public void Speed_is_turned_with_the_edge(string edge, double x, double y) => Assert.Equal((x, y), IslandWindow.OnScreen(edge, 10, 3));

    [Fact]
    public void Drops_behind_the_words_stay_small()
    {
        for (var seed = 0; seed < 30; seed++)
            Assert.All(new RainPane(new Bowl(260, 40, 20, 20, 20, 20), new Random(seed)).Drops, d => Assert.True(d.R <= RainPane.MostAt(d.Y / 40)));
        Assert.True(RainPane.MostAt(0.5) < RainPane.MostAt(0.1));
        Assert.Equal(RainPane.MostAt(0.1), RainPane.MostAt(0.9));
    }

    [Fact]
    public void Out_of_sight_it_is_not_drawn_anew() => WpfTest.Run(() =>
    {
        var glass = new GlassWeather();
        glass.Show(Sky.Snow);
        void Size(double w) { glass.Measure(new System.Windows.Size(w, 40)); glass.Arrange(new System.Windows.Rect(0, 0, w, 40)); glass.UpdateLayout(); }
        Size(200);
        Assert.False(glass.Fits);
        glass.Live(true);
        Assert.True(glass.Fits);
        glass.Live(false);
        Size(400);
        Assert.False(glass.Fits);
        glass.Live(true);
        Assert.True(glass.Fits);
    });

    [Fact]
    public void It_is_off_until_chosen() => Assert.Equal("Off", new WinOrbit.Core.IslandSettings().WeatherInGlass);
}
