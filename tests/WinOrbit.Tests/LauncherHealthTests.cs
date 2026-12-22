using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

public sealed class LauncherHealthTests
{
    [Fact]
    public async Task Slow_shell_reads_share_one_background_STA_and_publish_only_on_completion()
    {
        using var release = new ManualResetEventSlim();
        int reads = 0;
        ApartmentState apartment = ApartmentState.Unknown;
        var catalog = new LauncherCatalog("test", TimeSpan.FromMinutes(1), () =>
        {
            Interlocked.Increment(ref reads);
            apartment = Thread.CurrentThread.GetApartmentState();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            return [new LauncherItem { Title = "Loaded" }];
        });
        var pending = catalog.Refresh();
        try
        {
            Assert.Same(pending, catalog.Refresh());
            Assert.Empty(catalog.Items);
        }
        finally { release.Set(); }
        await pending.WaitAsync(TimeSpan.FromSeconds(15));
        await catalog.Refresh();
        Assert.Equal(1, reads);
        Assert.Equal(ApartmentState.STA, apartment);
        Assert.Equal("Loaded", Assert.Single(catalog.Items).Title);
    }

    [Fact]
    public async Task A_failed_refresh_keeps_the_last_good_results()
    {
        var attempt = 0;
        var catalog = new LauncherCatalog("test", TimeSpan.Zero, () =>
            ++attempt == 1 ? [new LauncherItem { Title = "Available" }] : throw new InvalidOperationException());
        await catalog.Refresh();
        await catalog.Refresh();
        Assert.Equal(2, attempt);
        Assert.Equal("Available", Assert.Single(catalog.Items).Title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_a_scan_that_found_something_starts_the_lifetime(bool throws)
    {
        var attempt = 0;
        var catalog = new LauncherCatalog("test", TimeSpan.FromMinutes(5), () => ++attempt switch
        {
            1 when throws => throw new InvalidOperationException(),
            1 => [],
            _ => [new LauncherItem { Title = "Found" }]
        });
        await catalog.Refresh();
        Assert.Empty(catalog.Items);
        await catalog.Refresh();
        Assert.Equal("Found", Assert.Single(catalog.Items).Title);
        await catalog.Refresh();
        Assert.Equal(2, attempt);
    }

    [Theory]
    [InlineData("Wo", "Win Orbit", "", 560)]
    [InlineData("vsc", "Visual Studio Code", "", 560)]
    [InlineData("vscode", "Visual Studio Code", "", 220)]
    [InlineData("VC", "Visual Studio Code", "", 0)]
    [InlineData("åb", "Ångström.Browser", "", 560)]
    [InlineData("hel", "Orbit", "help HEL", 380)]
    [InlineData("hel", "Orbit", "help", 320)]
    [InlineData("ho", "Orbit", "home", 0)]
    [InlineData("VSC", "Visual Studio Code (VSC)", "", 638)]
    public void Words_initials_and_keyword_priority(string query, string title, string tags, double score) =>
        Assert.Equal(score, LauncherIndex.Match(query, title, tags));

    [Fact]
    public void Scoring_a_thousand_nonmatching_candidates_needs_no_per_item_allocations()
    {
        static double Match() => LauncherIndex.Match("missing", "Visual Studio Code", "tools editor");
        _ = Match();
        var start = GC.GetAllocatedBytesForCurrentThread();
        double score = 0;
        for (int i = 0; i < 1000; i++) score += Match();
        var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(0, score);
        Assert.InRange(bytes, 0, 256);
    }

    [Theory]
    [InlineData("  /task done draft", ItemKind.Checklist)]
    [InlineData(" CLIP hello", ItemKind.Clip)]
    [InlineData("Shelf notes", ItemKind.Shelf)]
    public void Local_queries_skip_background_reordering_and_announcement_text_is_private(string query, ItemKind kind)
    {
        Assert.True(LauncherWindow.LocalQuery(query));
        var item = new LauncherItem { Kind = kind, Title = "sensitive title", Subtitle = "sensitive description" };
        var text = LauncherWindow.Announcement(item, 1, 4, false);
        Assert.DoesNotContain("sensitive", text);
        Assert.Contains("2 of 4", text);
    }

    [Theory]
    [InlineData(ItemKind.Recent)]
    [InlineData(ItemKind.Web)]
    public void Announcements_avoid_reading_queries_or_file_names_aloud(ItemKind kind)
    {
        var result = new LauncherItem { Kind = kind, Title = "private" };
        Assert.DoesNotContain("private", LauncherWindow.Announcement(result, 0, 1, false));
    }

    [Fact]
    public void Ordinary_results_and_confirmation_have_distinct_accessible_messages()
    {
        Assert.False(LauncherWindow.LocalQuery("Clipchamp"));
        var item = new LauncherItem { Title = "Lock the PC" };
        Assert.Equal("Lock the PC, 1 of 3.", LauncherWindow.Announcement(item, 0, 3, false));
        Assert.Equal("Lock the PC. Select again to confirm.", LauncherWindow.Announcement(item, 0, 3, true));
    }
}
