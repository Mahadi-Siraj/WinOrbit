using WinOrbit.Interop;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class WindowsInTheWayTests
{
    private static Native.RECT R(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };

    [Theory]
    [InlineData(0, 0, 1920, 1040, true)]        // maximised
    [InlineData(900, 30, 1400, 700, true)]      // reaches in from below
    [InlineData(0, 50, 1920, 1040, false)]      // just under it
    [InlineData(0, 48, 1920, 1040, false)]      // two pixels are nothing
    [InlineData(0, 0, 850, 1040, false)]        // the left half, beside it
    [InlineData(-1920, 0, 0, 1040, false)]      // on another screen
    public void A_window_counts_only_when_it_covers_the_island(int l, int t, int r, int b, bool covers) =>
        Assert.Equal(covers, WindowsInTheWay.Covers(R(l, t, r, b), R(860, 10, 1060, 50)));

    [Theory]
    [InlineData(0x00000100L, "Chrome_WidgetWin_1", true)]
    [InlineData(0x00000080L, "Tool", false)]
    [InlineData(0x08000000L, "Overlay", false)]
    [InlineData(0x00000020L, "ClickThrough", false)]
    [InlineData(0L, "Progman", false)]
    [InlineData(0L, "WorkerW", false)]
    [InlineData(0L, "Shell_TrayWnd", false)]
    public void The_desktop_and_overlays_are_never_in_the_way(long ex, string cls, bool counts) => Assert.Equal(counts, WindowsInTheWay.Counts(ex, cls));

    [Theory]
    [InlineData("Top", 860, 10, 1060, 50)]
    [InlineData("Bottom", 860, 990, 1060, 1030)]
    [InlineData("Left", 10, 520, 210, 560)]
    [InlineData("Right", 1710, 520, 1910, 560)]
    public void The_spot_follows_the_edge(string edge, int l, int t, int r, int b) =>
        Assert.Equal(R(l, t, r, b), Island.IslandWindow.SpotOf(edge, (0, 10), false, R(0, 0, 1920, 1080), R(0, 0, 1920, 1040), 1, 200, 40));
}
