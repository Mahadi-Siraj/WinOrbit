using System.Windows;
using WinOrbit.Design;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class ChargeWaveTests
{
    [Fact]
    public void The_ball_fills_to_the_level_holds_the_figure_and_is_gone_at_the_end()
    {
        var first = ChargeWave.At(0);
        Assert.Equal((0d, 0d, 0d, 0d), (first.Radius, first.Show, first.Filled, first.Figure));
        for (double t = 1.4; t <= ChargeWave.Parts - 0.1; t += 0.05)   // time to read it
        {
            var now = ChargeWave.At(t);
            Assert.Equal((1d, 1d, 1d), (now.Show, now.Filled, now.Figure));
            Assert.InRange(now.Radius, ChargeWave.Rest * 0.97, ChargeWave.Rest * 1.03);
        }
        var last = ChargeWave.At(ChargeWave.Seconds);
        Assert.Equal((0d, 0d), (last.Radius, last.Figure));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Every_bubble_is_finite_only_rises_and_has_left_by_the_end(bool island)
    {
        const double aspect = 16 / 9d;
        Point? mouth = island ? new Point(0.2, -0.48) : null;
        for (var i = 0; i < GlowChargeEffect.BubbleCount; i++)
        {
            double y = double.MaxValue, x = 0;
            for (double t = 0; t < ChargeWave.Seconds; t += 1 / 240d)
            {
                var b = ChargeWave.Bubble(i, t, aspect, mouth);
                Assert.True(double.IsFinite(b.X) && double.IsFinite(b.Y) && b.Radius is >= 0 and < 0.05 && b.Neck > 0);
                if (b.Radius == 0) continue;
                Assert.True(b.Y <= y, $"bubble {i} sinks at {t:0.00}");
                (x, y) = (b.X, b.Y);
            }
            if (island) Assert.True(Math.Abs(x - 0.2) < 0.01 && Math.Abs(y + 0.48) < 0.02, $"bubble {i} ends at {x:0.00}, {y:0.00}");
            else Assert.True(y < -0.5, $"bubble {i} stops on the screen at {y:0.00}");
            Assert.Equal(0, ChargeWave.Bubble(i, ChargeWave.Seconds, aspect, mouth).Radius);
        }
    }

    [Fact]
    public void An_island_on_the_second_screen_takes_the_bubbles_in_where_it_is()
    {
        var second = new Int32Rect(1920, 0, 2000, 1000);
        var at = EdgeLight.Mouth(second, new Interop.Native.RECT { Left = 3120, Right = 3320, Top = 10, Bottom = 60 });
        Assert.Equal(0.3, at.X, 6);
        Assert.Equal(-0.468, at.Y, 6);
    }
}
