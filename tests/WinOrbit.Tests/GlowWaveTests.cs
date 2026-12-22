using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class GlowWaveTests
{
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    [InlineData(3440, 1440)]
    [InlineData(800, 800)]
    public void Both_fronts_travel_equal_distances_and_join_at_the_far_midpoint(int width, int height)
    {
        foreach (var origin in Enum.GetValues<GlowEdge>())
        {
            var edges = Enum.GetValues<GlowEdge>().Select(s => GlowPath.For(s, origin, width, height)).ToArray();
            double Fold(double s) => Math.Abs(Math.IEEERemainder(s, 2));
            foreach (var edge in Enum.GetValues<GlowEdge>())
            {
                var path = edges[(int)edge];
                double mid = path.Offset + path.Span / 2;
                Assert.Equal(0.5, path.Along(mid), 10);
                double target = edge == origin ? 0 : Math.Abs((int)edge - (int)origin) == 2 ? 1 : 0.5;
                Assert.Equal(target, Fold(mid), 10);
                double end = path.Offset + path.Span;
                Assert.Equal(Fold(end), Fold(edges[((int)edge + 1) % 4].Offset), 10);
                double pixels = edge is GlowEdge.Top or GlowEdge.Bottom ? width : height;
                Assert.Equal(pixels, path.Span * (width + height), 8);
            }
        }
    }

    [Fact]
    public void Launch_meeting_recoil_and_settling_are_distinct_and_bounded()
    {
        Assert.Equal(0, GlowWave.At(0).Opacity);
        Assert.Equal(0, GlowWave.At(GlowWave.Seconds).Opacity);
        Assert.InRange(GlowWave.At(0.16).Front, 0.04, 0.09);
        Assert.Equal(1, GlowWave.At(GlowWave.Arrival).Front);
        var peak = GlowWave.At(0.95);
        var rebound = GlowWave.At(1.19);
        var settled = GlowWave.At(1.87);
        Assert.True(peak.Front > 1.05 && peak.Depth > 0.94);
        Assert.True(rebound.Front < 0.98 && rebound.Depth < 0.5);
        Assert.InRange(settled.Depth, 0.59, 0.65);
        Assert.Equal(0, settled.Crest);
        for (double t = 0; t <= GlowWave.Seconds; t += 1 / 144d)
        {
            var w = GlowWave.At(t);
            Assert.InRange(w.Opacity, 0, 1);
            Assert.InRange(w.Depth, 0, 1);
            Assert.InRange(w.Front, 0, 1.09);
        }
    }

    [Fact]
    public void Old_or_unrecognised_settings_launch_from_the_bottom()
    {
        Assert.Equal("Bottom", new FeedbackSettings().Origin);
        Assert.Equal(GlowEdge.Bottom, GlowWave.Origin("??", "Left"));
        Assert.Equal(GlowEdge.Bottom, GlowWave.Origin(null, "Left"));
        foreach (var edge in Enum.GetValues<GlowEdge>())
        {
            Assert.Equal(edge, GlowWave.Origin("Island edge", edge.ToString()));
            Assert.Equal(edge, GlowWave.Origin(edge.ToString(), "Right"));
        }
    }
}
