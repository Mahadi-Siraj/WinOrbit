using System.Windows;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class FinishTests
{
    [Theory]
    [InlineData(@"C:\d\a.crdownload", @"C:\d\a.pdf", null, @"C:\d\a.pdf")]
    [InlineData(@"C:\d\Unconfirmed 1.crdownload", @"C:\d\a.zip.crdownload", @"C:\d\a.zip.crdownload", null)]
    [InlineData(@"C:\d\a.part", null, null, null)]
    [InlineData(@"C:\d\notes.txt", @"C:\d\notes2.txt", null, null)]
    public void A_rename_moves_or_completes_a_download(string from, string? to, string? moved, string? completed) =>
        Assert.Equal((moved, completed), DownloadWatcher.Renamed(from, to));

    [Theory]
    [InlineData("9", "10", 1)]
    [InlineData("0:10", "0:09", -1)]
    [InlineData("40%", "42%", 1)]
    [InlineData("", "5", 1)]
    [InlineData("99999999999999999999999999", "1", -1)]
    public void Digits_roll_up_when_a_number_grows_and_down_when_it_shrinks(string from, string to, int way) => Assert.Equal(way, RollingText.Way(from, to));

    [Fact]
    public void Only_the_digits_that_changed_roll_counted_from_the_right()
    {
        static string Moves(string from, string to) => string.Concat(Enumerable.Range(0, to.Length).Select(i => RollingText.Leaving(from, to, i) ?? '.'));
        Assert.Equal("..10", Moves("0:10", "0:09"));
        Assert.Equal(".9.", Moves("9%", "10%"));
        Assert.Equal("..", Moves("Muted", "5%"));
        Assert.Equal("....", Moves("0:09", "0:09"));
    }

    [Fact]
    public void Every_number_takes_the_same_width_and_reads_as_its_text() => WpfTest.Run(() =>
    {
        double Width(string t) { var r = new RollingText { Text = t, FontSize = 13 }; r.Measure(new Size(500, 500)); return r.DesiredSize.Width; }
        Assert.Equal(Width("1:11"), Width("8:88"));
        Assert.True(Width("10:00") > Width("9:59"));
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(new RollingText { Text = "42%" });
        Assert.Equal("42%", peer.GetName());
    });

    [Fact]
    public void Late_endings_are_news_for_ten_minutes()
    {
        Assert.True(IslandWindow.StillNews(TimeSpan.FromMinutes(9)));
        Assert.False(IslandWindow.StillNews(TimeSpan.FromMinutes(11)));
        Assert.False(IslandWindow.StillNews(TimeSpan.FromMinutes(-1)));   // the clock was set back
    }

    [Fact]
    public void The_closed_countdown_rolls_only_at_the_end()
    {
        Assert.True(IslandWindow.FinalSeconds(TimerMode.Countdown, TimeSpan.FromSeconds(10)));
        Assert.False(IslandWindow.FinalSeconds(TimerMode.Focus, TimeSpan.FromSeconds(11)));
        Assert.False(IslandWindow.FinalSeconds(TimerMode.Stopwatch, TimeSpan.Zero));
    }

    [Fact]
    public void The_cover_flies_only_when_both_ends_show_it()
    {
        Assert.True(IslandWindow.CoverFlies("media", true, true, true, 1));
        Assert.False(IslandWindow.CoverFlies("shelf", true, true, true, 1));
        Assert.False(IslandWindow.CoverFlies("media", false, true, true, 1));
        Assert.False(IslandWindow.CoverFlies("media", true, false, true, 1));
        Assert.False(IslandWindow.CoverFlies("media", true, true, true, 0));   // Reduced Motion
        Rect a = new(10, 8, 22, 22), b = new(14, 60, 96, 96);
        Assert.Equal((a, b), (IslandWindow.Between(a, b, 0), IslandWindow.Between(a, b, 1)));
        Assert.True(IslandWindow.Between(a, b, -0.5).Width >= 1);
    }

    [Fact]
    public void The_download_on_show_stays_until_it_is_over()
    {
        var at = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        var active = new Dictionary<string, DateTime> { ["a.part"] = at, ["b.part"] = at.AddSeconds(1) };
        Assert.Equal("a.part", DownloadWatcher.Shown("a.part", active));   // b was written to later: a stays
        Assert.Equal("b.part", DownloadWatcher.Shown(null, active));
        Assert.Equal("b.part", DownloadWatcher.Shown("done.part", active));
    }
}
