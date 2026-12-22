using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class LauncherClipTests
{
    [Theory]
    [InlineData("clip", "")]
    [InlineData("clip invoice", "invoice")]
    [InlineData("  Clipboard  my address ", "my address")]
    [InlineData("clipchamp", null)]
    [InlineData("chrome", null)]
    public void Clip_prefix_starts_a_clipboard_search(string query, string? term) => Assert.Equal(term, ClipSearch.Term(query));

    [Fact]
    public void Clipboard_search_matches_every_word_newest_first()
    {
        var items = new[]
        {
            new ClipItem { Kind = ClipKind.Text, Text = "Invoice 2026-114 for Acme" },
            new ClipItem { Kind = ClipKind.Link, Text = "https://example.com/invoice" },
            new ClipItem { Kind = ClipKind.Files, Files = new[] { @"C:\Users\a\Documents\invoice-march.pdf" } },
            new ClipItem { Kind = ClipKind.Image },
            new ClipItem { Kind = ClipKind.Text, Text = "something else" },
        };
        Assert.Equal(3, ClipSearch.Find(items, "invoice").Count);
        Assert.Single(ClipSearch.Find(items, "INVOICE acme"));
        Assert.Single(ClipSearch.Find(items, "screenshot"));          // images answer to "image" / "screenshot"
        Assert.Equal(5, ClipSearch.Find(items, "").Count);
        Assert.Equal(2, ClipSearch.Find(items, "", max: 2).Count);
        Assert.Empty(ClipSearch.Find(items, "nothing like this"));
    }

    private static List<LauncherItem> Ask(string query, int copies, int opened = 0, int max = 8)
    {
        LauncherItem[] all =
        [
            new() { Kind = ItemKind.App, Key = "app:csp", Title = "Clip Studio Paint" }, new() { Kind = ItemKind.App, Key = "app:champ", Title = "Clipchamp" },
            new() { Kind = ItemKind.App, Key = "app:edge", Title = "Microsoft Edge" }, new() { Kind = ItemKind.Setting, Key = "ms:clipboard", Title = "Clipboard", Keywords = "win+v history settings" },
            new() { Kind = ItemKind.Action, Key = "act:record", Title = "Record the screen", Keywords = "record screen video film clip mp4" }
        ];
        List<LauncherItem> clips = copies == 0 ? [new() { Kind = ItemKind.Clip, Key = "clip-none", Title = "Nothing copied" }]
            : Enumerable.Range(0, copies).Select(i => new LauncherItem { Kind = ItemKind.Clip, Key = "clip", Title = "Copy " + i, Score = 10_000 - i }).ToList();
        var now = DateTime.UtcNow;
        var matches = LauncherIndex.Matches(query, all, new Dictionary<string, int> { ["app:csp"] = opened }, new Dictionary<string, DateTime> { ["app:csp"] = now }, now);
        return ClipSearch.Combine(ClipSearch.Term(query)!, clips, matches, max);
    }

    [Fact]
    public void An_app_whose_name_was_typed_comes_before_copied_text()
    {
        var found = Ask("clip studio", 6);
        Assert.Equal("Clip Studio Paint", found[0].Title);
        Assert.Equal(["Copy 0", "Copy 1", "Copy 2", "Copy 3", "Copy 4", "Copy 5"], found.Skip(1).Select(i => i.Title));
        Assert.Equal(["Clip Studio Paint", "Nothing copied"], Ask("clip studio", 0).Select(i => i.Title));
        Assert.All(Ask("clip invoice", 2), i => Assert.Equal(ItemKind.Clip, i.Kind));
    }

    [Theory]
    [InlineData("clip", "Clipchamp")]
    [InlineData("clipboard", "Clipboard")]
    public void The_bare_command_lists_copies_first_and_still_shows_apps_and_settings(string query, string also)
    {
        var found = Ask(query, 6);
        Assert.Equal("Copy 0", found[0].Title);
        Assert.Contains(found, i => i.Title == also);
        Assert.InRange(found.Count, 7, 8);
        Assert.DoesNotContain(found, i => i.Kind == ItemKind.Web);
    }

    [Fact]
    public void An_app_you_open_often_wins_even_for_the_bare_command() =>
        Assert.Equal("Clip Studio Paint", Ask("clip", 6, opened: 8)[0].Title);

    [Fact]
    public void Results_show_one_tidy_line()
    {
        Assert.Equal("Dear Sam,", ClipSearch.Line(new ClipItem { Kind = ClipKind.Text, Text = "\n\n  Dear Sam,\nThanks for…" }));
        Assert.Equal(90, ClipSearch.Line(new ClipItem { Kind = ClipKind.Text, Text = new string('a', 200) }).Length);
        Assert.Equal("report.pdf", ClipSearch.Line(new ClipItem { Kind = ClipKind.Files, Files = new[] { @"C:\x\report.pdf" } }));
        var now = new DateTime(2026, 11, 19, 12, 0, 0);
        Assert.Equal("just now", ClipSearch.Ago(now.AddSeconds(-20), now));
        Assert.Equal("5 min ago", ClipSearch.Ago(now.AddMinutes(-5), now));
        Assert.Equal("3 h ago", ClipSearch.Ago(now.AddHours(-3), now));
    }
}
