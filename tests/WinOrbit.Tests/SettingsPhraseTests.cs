using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WinOrbit.Core;
using WinOrbit.Launcher;
using WinOrbit.Shell;
using WinOrbit.Shell.Pages;
using Xunit;
using Xunit.Abstractions;

namespace WinOrbit.Tests;

/// <summary>Describe it, flip it: a sentence in the launcher or the settings search finds the setting it means.</summary>
[Collection(DataFolderTests.Name)]
public sealed class SettingsPhraseTests(ITestOutputHelper output)
{
    /// <summary>What people type, and the row it has to bring up in the first three.</summary>
    private static readonly (string Phrase, string Page, string Label)[] Phrases =
    [
        ("make the island smaller", "island", "Size"),
        ("make the island bigger", "island", "Size"),
        ("island too big", "island", "Size"),
        ("stop the glow", "island", "Screen glow"),
        ("turn off the screen glow", "island", "Screen glow"),
        ("disable the light around the screen", "island", "Screen glow"),
        ("a dot round the screen while i focus", "island", "One Lap"),
        ("make the glow weaker", "island", "Intensity"),
        ("hide the island", "island", "Show the Dynamic Island"),
        ("turn off the island", "island", "Show the Dynamic Island"),
        ("hide the island in games", "island", "Hide during fullscreen apps and games"),
        ("hide the island automatically", "island", "Auto-hide"),
        ("move the island to the bottom", "island", "Screen edge"),
        ("put the island on the left", "island", "Screen edge"),
        ("island in the middle", "island", "Centre the island"),
        ("center the island", "island", "Centre the island"),
        ("open the island when I hover", "island", "Expand on hover"),
        ("start with windows", "settings", "Start with Windows"),
        ("open at startup", "settings", "Start with Windows"),
        ("don't start when I log in", "settings", "Start with Windows"),
        ("make the glass see-through", "appearance", "Liquid glass"),
        ("island more transparent", "master", "Opacity"),
        ("show windows behind the glass", "appearance", "Live glass"),
        ("less animation please", "appearance", "Reduce motion"),
        ("stop the animations", "appearance", "Reduce motion"),
        ("turn off motion", "appearance", "Reduce motion"),
        ("make animations faster", "appearance", "Animation intensity"),
        ("change the font", "appearance", "Typeface"),
        ("make the text bigger", "appearance", "Text size"),
        ("bigger letters", "appearance", "Text size"),
        ("round the corners more", "appearance", "Corner radius"),
        ("dark mode", "appearance", "Colour mode"),
        ("how do I change the theme", "appearance", "Themes"),
        ("change accent color", "appearance", "Accent colour"),
        ("match my wallpaper colors", "appearance", "Match my wallpaper"),
        ("24 hour time", "settings", "24-hour clock"),
        ("show the date on the island", "island", "Date"),
        ("hide the clock on the island", "island", "Time"),
        ("show song lyrics", "settings", "Synced lyrics"),
        ("lyrics too early", "island", "Words for every song"),
        ("stop showing new songs", "island", "Announce track changes"),
        ("album art colours", "island", "Album colours"),
        ("skip songs by swiping", "island", "Swipe to skip tracks"),
        ("hide the volume popup", "island", "Volume and brightness meter"),
        ("turn off caps lock message", "island", "Caps Lock, Num Lock and Scroll Lock"),
        ("no bluetooth alerts", "island", "Bluetooth devices"),
        ("stop usb messages", "island", "USB devices"),
        ("charging animation on the screen", "island", "Charging on the screen"),
        ("change the charging animation", "island", "Charging animation"),
        ("show my notifications", "island", "Notifications on the island"),
        ("clipboard history", "island", "Clipboard history"),
        ("remember what I copied", "island", "Clipboard history"),
        ("hide widgets", "widgets", "Show widgets"),
        ("stop widgets from moving", "widgets", "Lock layout"),
        ("lock my widgets", "widgets", "Lock layout"),
        ("line up the widgets", "widgets", "Tidy up"),
        ("show cpu in games", "widgets", "Show in full-screen games"),
        ("use less memory", "settings", "Low memory mode"),
        ("check for updates", "settings", "Check for updates now"),
        ("turn on weather", "settings", "Weather widget"),
        ("use fahrenheit", "settings", "Temperature unit"),
        ("go offline", "settings", "Allow optional internet features"),
        ("change the island shortcut", "settings", "Open the Dynamic Island"),
        ("back up my settings", "settings", "Back up everything"),
        ("reset everything", "settings", "Reset WinOrbit"),
        ("save screenshots to a folder", "settings", "Keep screenshots"),
        ("record computer sound", "settings", "Record sound"),
        ("hide the taskbar", "tweaks", "Automatically hide the taskbar"),
        ("stop the battery warning", "island", "Charging on the island"),
        ("show cpu usage on the island", "island", "CPU and memory"),
        ("island on second monitor", "island", "Display"),
        ("don't move the widgets", "widgets", "Lock layout"),
        ("make winorbit faster", "settings", "Fit to this PC"),
        ("record without the mouse", "settings", "Show the pointer in recordings"),
        ("stop asking for updates", "settings", "Tell me about updates"),
        ("12 hour clock", "settings", "24-hour clock"),
        ("black island", "appearance", "Surface"),
        ("use 24 hour format", "settings", "24-hour clock"),
        ("stop using the internet", "settings", "Allow optional internet features"),
        ("hide island when watching a movie", "island", "Hide during fullscreen apps and games"),
        ("switch profile when I play games", "profiles", "When a fullscreen app or game is running"),
    ];

    /// <summary>Goes online, changes Windows, takes pictures, records, listens, asks something, or reads what is personal: only ever opened.</summary>
    private static readonly (string Page, string Label)[] Never =
    [
        ("appearance", "Live glass"), ("appearance", "Liquid glass"), ("appearance", "Match my wallpaper"),
        ("wallpaper", "Extract colours from my wallpaper"), ("wallpaper", "Match live wallpapers"), ("wallpaper", "Generate from wallpaper"),
        ("island", "Keep centred"), ("island", "Charging on the screen"), ("island", "Ripple"), ("island", "Music Mode"), ("island", "Screenshots"),
        ("island", "Download activity"), ("island", "Clipboard history"), ("island", "Rain soon"), ("island", "Privacy dots"),
        ("island", "Microphone pill"), ("island", "Lyrics in the capsule"), ("island", "Cards from your scripts and apps"),
        ("island", "Live activities from your scripts and apps"), ("island", "Coding agents"), ("island", "Usage tab"), ("island", "AI chat"),
        ("island", "Notifications on the island"), ("island", "Show message text"), ("island", "Send to › WinOrbit shelf"),
        ("widgets", "Show in screenshots, recordings and streams"),
        ("tweaks", "Transparency effects"), ("tweaks", "Animation effects"), ("tweaks", "Automatically hide the taskbar"), ("tweaks", "Task view button"),
        ("tweaks", "Accent on Start and taskbar"), ("tweaks", "Accent on title bars and borders"),
        ("profiles", "Switch profiles automatically"), ("profiles", "When a fullscreen app or game is running"),
        ("settings", "Start with Windows"), ("settings", "Low memory mode"), ("settings", "Software rendering for this window"),
        ("settings", "Keep screenshots"), ("settings", "Record sound"), ("settings", "Show the pointer in recordings"), ("settings", "Count down before recording"),
        ("settings", "Allow optional internet features"), ("settings", "Weather widget"), ("settings", "Synced lyrics"),
        ("settings", "Line lyrics up by ear"), ("settings", "Tell me about updates")
    ];

    private static void Learn() { while (!SettingsSearch.LearnPage()) { } }

    [Fact]
    public void Everyday_phrases_find_their_setting_in_the_first_three() => SettingsDesk.Run(() =>
    {
        Learn();
        var missed = new List<string>();
        foreach (var (phrase, page, label) in Phrases)
        {
            var top = SettingsSearch.Phrase(phrase, 3);
            if (!top.Any(h => h.PageId == page && h.Label == label))
                missed.Add($"“{phrase}” wants {label}, got {string.Join(" | ", SettingsSearch.Phrase(phrase, 6).Select(h => $"{h.PageId}/{h.Label} {h.Score:0}"))}");
        }
        Assert.True(Phrases.Length >= 60);
        Assert.True(missed.Count == 0, string.Join("\n", missed));
        // The settings search box takes the same sentences, and what it found before still comes first.
        Assert.Contains(SettingsSearch.Find("make the island smaller"), h => h is { PageId: "island", Label: "Size" });
        Assert.Equal("Hover delay", SettingsSearch.Find("hover delay")[0].Label);
    });

    [Fact]
    public void One_word_filler_and_things_that_are_not_settings_find_nothing() => SettingsDesk.Run(() =>
    {
        Learn();
        foreach (var phrase in new[] { "glow", "", "  ", "the my please", "turn off", "visual studio", "google chrome", "how to make pancakes", "holiday photos 2024", "need for speed", "need for speed most wanted", "file explorer", "microsoft edge", "epic games launcher", "disk cleanup", "windows terminal", "remote desktop", "open spotify" })
            Assert.True(SettingsSearch.Phrase(phrase, 3).Count == 0, $"{phrase}: {string.Join(", ", SettingsSearch.Phrase(phrase, 3).Select(h => h.Label))}");
    });

    [Fact]
    public void Launcher_puts_at_most_three_under_everything_it_found_before() => SettingsDesk.Run(() =>
    {
        LauncherItem Item(string title, ItemKind kind = ItemKind.App) => new() { Kind = kind, Key = title, Title = title };
        var snapshot = new[] { Item("Glow Island Studio"), Item("Hide the glow, the game"), Item("Night light", ItemKind.Setting), Item("Dynamic Island", ItemKind.WinOrbit), Item("Spotify") };
        string[] queries = ["spotify", "hide the glow", "night light", "dynamic island", "glow island", "stop the glow", "screen glow", "12*7", "timer 5 min"];
        var before = queries.Select(q => Titles(q)).ToArray();   // nothing learned yet, so exactly the old results
        Learn();
        for (var i = 0; i < queries.Length; i++)
        {
            var now = LauncherIndex.Search(queries[i], snapshot);
            Assert.Equal(before[i], now.Where(r => r.Kind != ItemKind.Option).Select(r => r.Title));
            var options = now.Select((r, at) => (r, at)).Where(x => x.r.Kind == ItemKind.Option).ToArray();
            Assert.InRange(options.Length, 0, 3);
            if (options.Length == 0) continue;
            // Under every app and title, and above only the web search.
            Assert.All(now.Skip(options[0].at + options.Length), r => Assert.Equal(ItemKind.Web, r.Kind));
        }
        Assert.Contains(LauncherIndex.Search("stop the glow", snapshot), r => r is { Kind: ItemKind.Option, Title: "Screen glow", Switch: not null });
        Assert.DoesNotContain(LauncherIndex.Search("glow", snapshot), r => r.Kind == ItemKind.Option);
        // A full list of apps leaves no room.
        var full = Enumerable.Range(1, 9).Select(i => Item($"Hide the glow {i}")).ToArray();
        Assert.DoesNotContain(LauncherIndex.Search("hide the glow", full), r => r.Kind == ItemKind.Option);

        string[] Titles(string q) => [.. LauncherIndex.Search(q, snapshot).Select(r => r.Title)];
    });

    [Fact]
    public void Every_plain_switch_exists_once_flips_through_its_own_page_and_undoes() => SettingsDesk.Run(() =>
    {
        var pages = MainWindow.SearchablePages().ToDictionary(p => p.Id, p => p.Create);
        foreach (var plain in PlainSwitches.All)
        {
            var name = $"{plain.PageId}/{plain.Label}";
            var page = pages[plain.PageId]();
            page.EnsureBuilt();
            var row = Assert.Single(SettingsSearch.Walk(page).OfType<Grid>(), g => g.Tag is Kit.SearchTag t && t.Label == plain.Label && g.Children.OfType<ToggleButton>().Any());
            var was = plain.IsOn(Hub.Settings);
            Assert.True(Kit.SwitchOf(row).IsChecked == was, name + " shows something else than it reads");

            Assert.True(PlainSwitches.Set(plain, !was, null), name);
            Assert.True(plain.IsOn(Hub.Settings) == !was, name + " did not flip");
            Assert.True(PlainSwitches.Set(plain, was, null), name);
            Assert.True(plain.IsOn(Hub.Settings) == was, name + " did not undo");
        }
    });

    [Fact]
    public void An_open_page_shows_the_new_value_and_its_side_effects() => SettingsDesk.Run(() =>
    {
        var glow = PlainSwitches.Find("island", "Screen glow")!;
        var page = new IslandPage();
        page.EnsureBuilt();
        Assert.True(PlainSwitches.Set(glow, true, page));
        Assert.True(Hub.Settings.Feedback.Glow);
        Assert.True(Kit.SwitchOf(Row("Screen glow")).IsChecked);
        Assert.True(Kit.SwitchOf(Row("Charging on the screen")).IsChecked);   // it follows the glow, and says so
        Assert.True(PlainSwitches.Set(glow, false, page));
        Assert.False(Kit.SwitchOf(Row("Screen glow")).IsChecked);
        Assert.False(Kit.SwitchOf(Row("Charging on the screen")).IsChecked);

        // Changed from somewhere else while the page was open: its switch already shows what is asked for.
        Hub.Settings.Feedback.Glow = true;
        Assert.False(Kit.SwitchOf(Row("Screen glow")).IsChecked);
        Assert.True(PlainSwitches.Set(glow, false, page));
        Assert.False(Hub.Settings.Feedback.Glow);

        // Live glass switched on after the row was listed: nothing moves.
        Hub.Settings.General.LiveGlass = true;
        Assert.False(PlainSwitches.Set(glow, true, page));
        Assert.False(Hub.Settings.Feedback.Glow);

        Grid Row(string label) => SettingsSearch.Walk(page).OfType<Grid>().First(g => g.Tag is Kit.SearchTag t && t.Label == label);
    });

    [Fact]
    public void The_offset_sliders_move_islands_that_have_a_place_of_their_own() => SettingsDesk.Run(() =>
    {
        var s = Hub.Settings.Island;
        s.Monitor = "all";
        foreach (var m in WinOrbit.Services.Monitors.All()) s.PerMonitorOffset[m.Device] = [40, 12];
        s.PerMonitorOffset["not connected"] = [-300, 60];
        var page = new IslandPage();
        page.EnsureBuilt();
        var texts = SettingsSearch.Walk(page).OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("It's 40 px right of centre.", texts);
        Assert.DoesNotContain("It's exactly centred now.", texts);

        var along = Bar("Horizontal offset");
        Assert.Equal(40, along.Value);
        along.Value = 100;
        Assert.All(s.PerMonitorOffset.Values, o => Assert.Equal(100, o[0]));
        Assert.Equal(60, s.PerMonitorOffset["not connected"][1]);   // the other direction stays
        Assert.Equal(12, Bar("Distance from top").Value);
        Bar("Distance from top").Value = 30;
        Assert.All(s.PerMonitorOffset.Values, o => Assert.Equal(new double[] { 100, 30 }, o));

        Slider Bar(string name) => SettingsSearch.Walk(page).OfType<Slider>().First(x => System.Windows.Automation.AutomationProperties.GetName(x) == name);
    });

    [Fact]
    public void Picking_an_accent_switches_matching_the_wallpaper_off_for_all_to_see() => SettingsDesk.Run(() =>
    {
        Hub.Theme.Edit(t => t.AccentFromWallpaper = true);
        var page = new AppearancePage();
        page.EnsureBuilt();
        var match = Kit.SwitchOf(SettingsSearch.Walk(page).OfType<Grid>().First(g => g.Tag is Kit.SearchTag { Label: "Match my wallpaper" }));
        Assert.True(match.IsChecked);
        SettingsSearch.Walk(page).OfType<Button>().First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "White accent").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(Hub.Theme.Current.AccentFromWallpaper);
        Assert.False(match.IsChecked);
        match.IsChecked = true;   // one press is enough to have it back
        Assert.True(Hub.Theme.Current.AccentFromWallpaper);
    });

    [Fact]
    public void What_is_not_plain_is_never_offered_a_switch() => SettingsDesk.Run(() =>
    {
        Learn();
        foreach (var (page, label) in Never)
        {
            Assert.True(SettingsSearch.Has(page, label), $"{page}/{label} is gone: update this list");
            Assert.Null(PlainSwitches.Find(page, label));
        }
        Assert.DoesNotContain(PlainSwitches.All, p => p.PageId is "tweaks" or "profiles" or "about" or "rainmeter");
        // Words kept for a row that has another name now would find nothing.
        Assert.All(PlainWords.Named, name => Assert.True(name.Split('/', 2) is [var p, var l] && SettingsSearch.Has(p, l), name + " is gone"));
        // A new switch, or one that only shares a name with a listed row somewhere else, starts without.
        Assert.Null(PlainSwitches.Find("island", "Something new"));
        Assert.Null(PlainSwitches.Find("settings", "Screen glow"));
        Assert.Contains(SettingsSearch.Phrase("start with windows", 3), h => h.Label == "Start with Windows" && h.Switch is null);
    });

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, true, false)]    // over Live glass, a ripple starts with a picture of the screen
    [InlineData(false, true, false, false)]   // and so does the charging animation
    [InlineData(true, true, true, false)]     // off takes none, but undoing it would
    public void The_glow_is_not_switched_on_from_the_launcher_when_that_takes_a_picture_of_the_screen(bool on, bool live, bool ripple, bool offered)
    {
        var s = new AppSettings();
        s.Feedback.Glow = on;
        s.General.LiveGlass = live;
        s.Feedback.Ripple = ripple;
        Assert.Equal(offered, PlainSwitches.Find("island", "Screen glow")!.Offered(s));
    }

    [Fact]
    public void Launcher_flips_and_undoes_from_the_keyboard_without_opening_anything() => SettingsDesk.Run(() =>
    {
        Learn();
        var launcher = new LauncherWindow();
        try
        {
            launcher.Type("stop the glow");
            Assert.Equal("Screen glow", launcher.Selected?.Title);
            Assert.Contains("Ctrl+Enter  Turn on", launcher.Hint);
            Assert.False(launcher.UndoOffered);

            launcher.FlipSelected();
            Assert.True(Hub.Settings.Feedback.Glow);
            Assert.True(launcher.UndoOffered);
            Assert.Contains("Ctrl+Enter  Turn off", launcher.Hint);
            Assert.Contains("Ctrl+Z  Undo", launcher.Hint);
            Assert.InRange(LauncherWindow.UndoTime.TotalSeconds, 5, 7);

            launcher.Type("make the island smaller");   // still there after typing on
            Assert.True(launcher.UndoOffered);
            launcher.UndoFlip();
            Assert.False(Hub.Settings.Feedback.Glow);
            Assert.False(launcher.UndoOffered);
            Assert.DoesNotContain("Undo", launcher.Hint);

            launcher.Type("stop the glow");
            launcher.FlipSelected();
            launcher.EndUndoOffer();   // what the timer does
            launcher.UndoFlip();
            Assert.True(Hub.Settings.Feedback.Glow);
            Assert.DoesNotContain("Undo", launcher.Hint);

            // The mouse: the switch in the row, then the Undo button.
            launcher.Type("stop the glow");
            var row = SettingsSearch.Walk((FrameworkElement)launcher.Content).OfType<ToggleButton>().First();
            Assert.Equal(true, row.IsChecked);
            row.IsChecked = false;
            Assert.False(Hub.Settings.Feedback.Glow);
            Assert.Equal("Screen glow, off, 1 of 3.", LauncherWindow.Announcement(launcher.Selected!, 0, 3, false));
            var undo = SettingsSearch.Walk((FrameworkElement)launcher.Content).OfType<Button>().Single(b => Equals(b.Content, "Undo"));
            Assert.Equal(Visibility.Visible, undo.Visibility);
            undo.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(Hub.Settings.Feedback.Glow);
            Assert.Equal(true, row.IsChecked);
            Assert.Equal(Visibility.Collapsed, undo.Visibility);

            launcher.Type("start with windows");
            Assert.Equal("Start with Windows", launcher.Selected?.Title);
            Assert.DoesNotContain("Ctrl+Enter", launcher.Hint);
            Assert.False(launcher.FlipSelected());
        }
        finally { launcher.Close(); }
    });

    [Fact]
    public void Learning_goes_page_by_page_and_a_key_press_costs_next_to_nothing() => SettingsDesk.Run(() =>
    {
        Assert.Empty(SettingsSearch.Phrase("stop the glow", 3));   // never built inside a key press
        var steps = new List<double>();
        for (var done = false; !done;)
        {
            var w = Stopwatch.StartNew();
            done = SettingsSearch.LearnPage();
            steps.Add(w.Elapsed.TotalMilliseconds);
        }
        var keys = Phrases.SelectMany(p => Enumerable.Range(1, p.Phrase.Length).Select(n => p.Phrase[..n])).ToArray();
        foreach (var k in keys.Take(50)) SettingsSearch.Phrase(k, 3);
        var times = keys.Select(k => { var w = Stopwatch.StartNew(); SettingsSearch.Phrase(k, 3); return w.Elapsed.TotalMilliseconds; }).Order().ToArray();
        output.WriteLine($"Learning: {steps.Count} steps, {steps.Sum():0} ms in all, longest {steps.Max():0} ms. Key press: {times.Average():0.00} ms on average, 95% under {times[(int)(times.Length * .95)]:0.00} ms, worst {times[^1]:0.00} ms, over {times.Length} key presses.");
        Assert.True(steps.Count > 8);
        Assert.InRange(times[times.Length / 2], 0, 8);   // half a frame, on a busy test machine too
    });
}
