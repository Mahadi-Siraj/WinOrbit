using WinOrbit.Core;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

[Collection("Local storage")]
public class ShelfSearchTests
{
    [Theory]
    [InlineData("shelf", "")]
    [InlineData("  SHELF   march invoice ", "march invoice")]
    [InlineData("shelf\tfile", "file")]
    [InlineData("shelflife", null)]
    [InlineData("shelf.exe", null)]
    [InlineData("a shelf", null)]
    public void Prefix_is_a_whole_word(string query, string? term) => Assert.Equal(term, ShelfSearch.Term(query));

    [Fact]
    public void Match_names_only_and_keep_drop_order_even_for_offline_items()
    {
        string[] paths = ["invoice/march.pdf", "offline/Invoice-March.pdf", "work/March invoices/", "work/Invoice March.doc"];
        var matches = ShelfSearch.Items(paths, "MARCH\tinvoice", true, 2);
        Assert.Equal(["Invoice-March.pdf", "March invoices"], matches.Select(i => i.Title));
        Assert.All(matches, i =>
        {
            Assert.Equal(ItemKind.Shelf, i.Kind);
            Assert.Equal("shelf", i.Key);
        });
        Assert.Empty(ShelfSearch.Items(paths, "", true, 0));
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "other")]
    public void Disabled_or_unmatched_returns_only_a_local_hint(bool enabled, string term)
    {
        var item = Assert.Single(ShelfSearch.Items(["private/report.pdf"], term, enabled, 8));
        Assert.Equal(ItemKind.Shelf, item.Kind);
        Assert.DoesNotContain("report", item.Title);
        Assert.DoesNotContain("private", item.Subtitle);
    }

    [Fact]
    public void Launcher_keeps_duplicate_names_distinct_and_never_ranks_or_web_searches_shelf_results()
    {
        using var storage = new LocalStorage();
        var previous = Hub.Store;
        Assert.Empty(Hub.Shelf.Paths);
        try
        {
            Hub.Store = new Store();
            var island = Hub.Settings.Island;
            island.Enabled = true;
            island.Modules = ["shelf"];
            Hub.Shelf.Add(["work/report.txt", "school/report.txt"]);
            var results = LauncherIndex.Search("shelf report", []);
            Assert.Equal(2, results.Count);
            Assert.Contains("work", results[0].Subtitle);
            Assert.Contains("school", results[1].Subtitle);
            Assert.All(results, item =>
            {
                Assert.Equal(ItemKind.Shelf, item.Kind);
                Assert.Equal("report.txt", item.Title);
                LauncherIndex.Used(item);
            });
            Assert.Empty(Hub.Store.Data.LaunchCounts);
            Assert.Equal("shelf-none", Assert.Single(LauncherIndex.Search("shelf absent", [])).Key);
            island.Modules.Clear();
            Assert.Equal("shelf-none", Assert.Single(LauncherIndex.Search("shelf", [])).Key);
            island.Modules.Add("shelf");
            island.Enabled = false;
            Assert.Equal("shelf-none", Assert.Single(LauncherIndex.Search("shelf", [])).Key);
        }
        finally
        {
            Hub.Shelf.Clear();
            Hub.Store = previous;
        }
    }
}
