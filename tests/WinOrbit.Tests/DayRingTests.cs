using System.Windows;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;


[Collection(DataFolderTests.Name)]
public class DayRingTests
{
    private static readonly Size Pill = new(200, 38), Side = new(38, 200), Panel = new(460, 290);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5.9, 0)]
    [InlineData(6, 0)]
    [InlineData(15, 0.5)]
    [InlineData(24, 1)]
    public void The_day_runs_from_six_to_midnight(double hour, double share) => Assert.Equal(share, DayRing.Share(TimeSpan.FromHours(hour)), 6);

    [Fact]
    public void A_running_timer_comes_before_the_day_and_a_stopwatch_does_not() => SettingsDesk.Run(() =>
    {
        var now = TimeSpan.FromHours(15);
        var timer = Hub.Timers;
        Assert.Equal((0.5, false), DayRing.Tells(now, timer));
        timer.SetMode(TimerMode.Countdown, 10, remember: false);
        timer.Start();
        var (share, told) = DayRing.Tells(now, timer);
        Assert.True(told);
        Assert.InRange(share, 0, 0.05);
        timer.SetMode(TimerMode.Stopwatch, remember: false);
        timer.Start();
        Assert.Equal((0.5, false), DayRing.Tells(now, timer));
        timer.Reset();
    });

    [Fact]
    public void Every_shape_on_every_edge_gets_one_unbroken_line_inside_the_glass()
    {
        foreach (var edge in IslandWindow.Edges)
            foreach (var shape in IslandWindow.Shapes)
                foreach (var size in new[] { edge is "Left" or "Right" ? Side : Pill, Panel })
                {
                    var flush = shape == "Notch";
                    var (way, _) = DayRing.Path(size, 3, IslandWindow.ShapeCorners(shape, 19, edge), edge, flush);
                    for (var i = 1; i < way.Count; i++) Assert.True((way[i].From - way[i - 1].To).Length < 0.001, $"{shape} {edge}: broken at {i}");
                    foreach (var p in way)
                    {
                        Assert.True((p.At(0) - p.From).Length < 0.001 && (p.At(p.Length) - p.To).Length < 0.001, $"{shape} {edge}: {p}");
                        var middle = p.At(p.Length / 2);
                        Assert.InRange(middle.X, 0, size.Width);
                        Assert.InRange(middle.Y, 0, size.Height);
                    }
                    if (flush) Assert.True((way[0].From - way[^1].To).Length > 30, $"{edge}: the side at the screen's edge stays free");
                    else Assert.True((way[0].From - way[^1].To).Length < 0.001, $"{shape} {edge}: not closed");
                }
    }

    [Fact]
    public void It_starts_at_the_top_and_goes_like_a_clock()
    {
        var (way, back) = DayRing.Path(Pill, 3, new CornerRadius(19), "Bottom", false);
        var all = DayRing.Length(way);
        Assert.False(back);
        Assert.Equal(new Point(100, 3), DayRing.At(way, 0));
        Assert.True(DayRing.At(way, all / 4).X > 190);
        Assert.Equal(new Point(100, 35), Round(DayRing.At(way, all / 2)));
        Assert.True(DayRing.At(way, all * 3 / 4).X < 10);
        static Point Round(Point p) => new(Math.Round(p.X, 3), Math.Round(p.Y, 3));
    }

    [Theory]   // where the day begins and ends on a notch: left to right, or top to bottom
    [InlineData("Top", 3, 0, 197, 0)]
    [InlineData("Bottom", 3, 38, 197, 38)]
    [InlineData("Left", 0, 3, 0, 197)]
    [InlineData("Right", 38, 3, 38, 197)]
    public void On_a_notch_it_reads_from_edge_to_edge(string edge, double x1, double y1, double x2, double y2)
    {
        var (way, back) = DayRing.Path(edge is "Left" or "Right" ? Side : Pill, 3, IslandWindow.ShapeCorners("Notch", 19, edge), edge, true);
        Point first = way[0].From, last = way[^1].To;
        Assert.Equal((new Point(x1, y1), new Point(x2, y2)), back ? (last, first) : (first, last));
    }

    [Fact]
    public void Too_small_to_draw_is_no_line_at_all()
    {
        Assert.Empty(DayRing.Path(new Size(4, 4), 3, new CornerRadius(2), "Top", false).Way);
        Assert.Empty(DayRing.Path(default, 3, default, "Left", true).Way);
        Assert.Equal(default, DayRing.At([], 5));
    }
}
