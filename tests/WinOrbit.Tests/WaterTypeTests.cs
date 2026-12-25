using WinOrbit.Design;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

public class WaterTypeTests
{
    private static (double[] Height, double[] Speed) Pool() => (new double[WaterType.Columns], new double[WaterType.Columns]);

    [Theory]
    [InlineData("stir")]
    [InlineData("splash")]
    [InlineData("slosh")]
    public void Whatever_moves_it_the_water_comes_to_rest_and_none_is_made(string how)
    {
        var (h, v) = Pool();
        if (how == "stir") WaterType.Stroke(v, 0.5, 8);
        if (how == "splash") WaterType.Splash(v, 0.88);
        if (how == "slosh") WaterType.Slosh(v, 12);
        Assert.InRange(v.Sum(), -1e-6, 1e-6);
        var (frames, peak) = (0, 0.0);
        while (WaterType.Step(h, v, 1 / 60.0))
        {
            peak = Math.Max(peak, h.Max(Math.Abs));
            Assert.InRange(h.Average(), -0.5, 0.5);
            Assert.True(++frames < 60 * 12, "still moving after 12 seconds");
        }
        Assert.InRange(peak, 1, WaterType.Highest);   // enough to see
        Assert.All(h, x => Assert.Equal(0, x));
    }

    [Fact]
    public void Wild_stirring_and_long_hitches_never_throw_it_out()
    {
        var (h, v) = Pool();
        for (var i = 0; i < 400; i++)
        {
            WaterType.Stroke(v, i % 7 / 6.0, i % 2 == 0 ? 500 : -500);
            WaterType.Slosh(v, 900);
            WaterType.Step(h, v, i % 5 == 0 ? 3 : 0.016);
            Assert.All(h, x => Assert.InRange(x, -WaterType.Highest, WaterType.Highest));
            Assert.All(v, x => Assert.True(double.IsFinite(x)));
        }
    }

    [Fact]
    public void The_same_ripple_at_30_and_at_100_frames_a_second()
    {
        var (h1, v1) = Pool(); var (h2, v2) = Pool();
        WaterType.Splash(v1, 0.5); WaterType.Splash(v2, 0.5);
        for (var i = 0; i < 15; i++) WaterType.Step(h1, v1, 1 / 30.0);
        for (var i = 0; i < 50; i++) WaterType.Step(h2, v2, 1 / 100.0);
        Assert.True(h1.Zip(h2, (a, b) => Math.Abs(a - b)).Max() < 0.8);
    }

    [Theory]
    [InlineData(0, 0.06)]
    [InlineData(59, 0.94)]
    public void It_fills_with_the_hour(int minute, double level) => Assert.Equal(level, ClockWidget.HourGone(new DateTime(2026, 1, 1, 9, minute, 0)), 3);
}
