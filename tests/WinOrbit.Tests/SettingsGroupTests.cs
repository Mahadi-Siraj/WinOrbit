using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Shell;
using WinOrbit.Shell.Pages;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public sealed class SettingsGroupTests : IDisposable
{
    private readonly string _original = Paths.Root;
    private readonly string _root = Directory.CreateTempSubdirectory("winorbit-test-").FullName;

    public SettingsGroupTests()
    {
        Paths.OverrideRoot(_root);
        Kit.Opened.Clear();
    }

    public void Dispose()
    {
        Paths.OverrideRoot(_original);
        Directory.Delete(_root, true);
    }

    private static ResourceDictionary Styles() => new()
    {
        Source = new Uri("/WinOrbit;component/Design/Controls.xaml", UriKind.Relative)
    };

    private static void Layout(FrameworkElement e, double width)
    {
        e.Measure(new Size(width, double.PositiveInfinity));
        e.Arrange(new Rect(0, 0, width, Math.Max(1, e.DesiredSize.Height)));
        e.UpdateLayout();
    }

    /// <summary>Settings of their own, so a section can be built without the owner's files.</summary>
    private static void WithSettings(Action<FeedbackSettings> check)
    {
        var old = Hub.Store;
        Hub.Store = new Store();
        try { check(Hub.Settings.Feedback); }
        finally { Hub.Store = old; }
    }

    [Fact]
    public void Search_opens_every_closed_group_around_a_result() => WpfTest.Run(() =>
    {
        var row = Kit.ToggleRow("Daily checklist", "", false, _ => { });
        var inner = new Expander { Header = "Events", Content = new StackPanel { Children = { row } } };
        var outer = new Expander { Header = "Options", Content = new StackPanel { Children = { inner } } };
        var other = new Expander { Header = "Other", Content = Kit.ToggleRow("Something else", "", false, _ => { }) };
        var page = new StackPanel { Resources = Styles(), Children = { outer, other } };
        Layout(page, 400);
        Assert.Equal(0, row.ActualHeight);

        SettingsSearch.Reveal(page, "Daily checklist", focus: true);

        Assert.True(outer.IsExpanded && inner.IsExpanded);
        Assert.False(other.IsExpanded);
        Assert.True(row.ActualHeight >= 52);   // laid out, so scrolling and the highlight have somewhere to go
    });

    [Fact]
    public void A_group_shows_its_options_only_while_the_master_switch_is_on_or_it_is_opened() => WpfTest.Run(() =>
    {
        var master = Kit.ToggleRow("Screen glow", "", false, _ => { });
        var detail = Kit.ToggleRow("Music", "", false, _ => { });
        var card = Kit.Group(master, detail);
        card.Resources = Styles();
        Layout(card, 500);
        var closed = card.ActualHeight;
        Assert.Equal(0, detail.ActualHeight);
        Assert.Equal(Visibility.Visible, master.Visibility);

        Kit.SwitchOf(master).IsChecked = true;
        Layout(card, 500);
        Assert.True(detail.ActualHeight > 0 && card.ActualHeight > closed);

        Kit.SwitchOf(master).IsChecked = false;
        Layout(card, 500);
        Assert.Equal(closed, card.ActualHeight);

        var on = Kit.Group(Kit.ToggleRow("On", "", true, _ => { }), new Border());
        Assert.False(SettingsSearch.Walk(on).OfType<Expander>().Single().IsExpanded);   // a long page starts short
    });

    [Fact]
    public void A_fold_is_one_line_counts_its_switches_and_stays_as_it_was_left() => WpfTest.Run(() =>
    {
        static (Border Card, Expander Group, Grid Row) Make()
        {
            var row = Kit.ToggleRow("Bluetooth devices", "", true, _ => { });
            var inner = new Expander { Header = "More", Content = new Border() };
            var card = Kit.Fold(Glyph.Wifi, "Devices", "Wi-Fi and headphones.", "Longer text.", Kit.FoldState.Count, row, Kit.ToggleRow("USB", "", false, _ => { }), inner);
            card.Resources = Styles();
            Layout(card, 600);
            return (card, (Expander)card.Child, row);
        }
        static string[] Texts(Expander group) => SettingsSearch.Walk((Grid)group.Header).OfType<TextBlock>().Select(t => t.Text).ToArray();

        var (card, group, row) = Make();
        Assert.False(group.IsExpanded);
        Assert.InRange(card.ActualHeight, 40, 80);
        Assert.Contains("1 of 2 on", Texts(group));
        Kit.SwitchOf(row).IsChecked = false;
        Assert.Contains("All off", Texts(group));

        SettingsSearch.Reveal(card, "Bluetooth devices");
        Assert.True(group.IsExpanded);
        SettingsSearch.Walk(group).OfType<Expander>().Single().IsExpanded = true;
        SettingsSearch.Walk(group).OfType<Expander>().Single().IsExpanded = false;   // closing a group inside is not closing this one
        Assert.True(Make().Group.IsExpanded);
        group.IsExpanded = false;
        Assert.False(Make().Group.IsExpanded);
    });

    [Fact]
    public void Search_opens_a_fold_found_by_its_own_name() => WpfTest.Run(() =>
    {
        var card = Kit.Fold(Glyph.Wifi, "Devices", "", null, Kit.FoldState.None, new Border());
        SettingsSearch.Reveal(new StackPanel { Children = { card } }, "Devices");
        Assert.True(((Expander)card.Child).IsExpanded);
    });

    [Theory]
    [InlineData(0, 3, "All off")]
    [InlineData(2, 3, "2 of 3 on")]
    [InlineData(1, 1, "On")]
    [InlineData(0, 1, "Off")]
    [InlineData(0, 0, "")]
    public void A_fold_says_how_much_is_on(int on, int all, string text) => Assert.Equal(text, Kit.FoldText(on, all));

    [Fact]
    public void Charging_offers_both_places_and_five_animations() => WpfTest.Run(() => WithSettings(f =>
    {
        f.ChargeStyle = "Stars";
        var card = FeedbackSection.Charging(out var refresh);
        var island = Kit.SwitchOf(Row("Charging on the island"));
        var screen = Kit.SwitchOf(Row("Charging on the screen"));
        var tiles = SettingsSearch.Walk(card).OfType<ChargeTile>().ToArray();
        Assert.Equal(5, tiles.Length);
        Assert.Equal("Stars", System.Windows.Automation.AutomationProperties.GetName(Assert.Single(tiles, t => t.IsChecked == true)));
        Assert.True(island.IsChecked);
        Assert.False(screen.IsChecked);   // follows the screen glow, which is off
        Assert.True(tiles[0].IsEnabled);  // to look at and choose from before it is on

        f.Glow = true;
        refresh();
        Assert.True(screen.IsChecked);
        Assert.Null(f.ChargeScreen);      // still following

        Grid Row(string label) => SettingsSearch.Walk(card).OfType<Grid>().Single(g => g.Tag is Kit.SearchTag t && t.Label == label);
    }));

    [Fact]
    public void An_animation_chosen_without_a_click_is_kept() => WpfTest.Run(() =>
    {
        int chosen = 0, previews = 0;
        var tile = new ChargeTile(WinOrbit.Island.ChargeStyle.Tide, "Tide", "", false, () => chosen++, () => previews++);
        Assert.Equal(0, chosen);
        ((System.Windows.Automation.Provider.ISelectionItemProvider)new System.Windows.Automation.Peers.RadioButtonAutomationPeer(tile)).Select();   // as a screen reader does
        Assert.Equal((1, 0), (chosen, previews));
    });

    [Fact]
    public void A_fold_counts_a_row_that_search_shows_and_names_its_preview() => WpfTest.Run(() =>
    {
        var hidden = Kit.ToggleRow("USB", null, true, _ => { });
        hidden.Visibility = Visibility.Collapsed;   // as in Simple settings
        hidden.SetValue(Kit.AdvancedProperty, true);
        var card = Kit.Fold(Glyph.Wifi, "Devices", "", null, Kit.FoldState.Count, Kit.ToggleRow("Wi-Fi", null, true, _ => { }),
            Kit.ToggleRow("Bluetooth", null, false, _ => { }), hidden, Kit.WideRow("Preview", null, new Border()));
        card.Resources = Styles();
        var page = new StackPanel { Children = { card } };
        // Rows only say they came into view inside a window; this one is never shown.
        using var source = new System.Windows.Interop.HwndSource(new("test") { Width = 600, Height = 900, WindowStyle = 0 }) { RootVisual = page };
        Layout(page, 600);
        Assert.Contains("1 of 2 on", Texts());
        SettingsSearch.Reveal(page, "USB");
        Layout(page, 600);
        Assert.Contains("2 of 3 on", Texts());
        Kit.SwitchOf(hidden).IsChecked = false;
        Assert.Contains("1 of 3 on", Texts());
        Assert.Contains(SettingsSearch.Walk(page), e => e.Tag is Kit.SearchTag { Label: "Preview: Devices" });

        IEnumerable<string> Texts() => SettingsSearch.Walk(page).OfType<TextBlock>().Select(t => t.Text);
    });

    [Fact]
    public void Glow_and_greetings_start_closed_and_search_still_finds_every_row() => WpfTest.Run(() => WithSettings(f =>
    {
        foreach (var (card, rows) in new[]
        {
            (FeedbackSection.Light(), new[] { "Screen glow", "Start from", "Ripple", "Intensity", "Try a colour", "Charging and battery", "Wi-Fi and Bluetooth",
                "Music", "Tasks and AI", "Reminders and timers", "Daily checklist", "Check at" }),
            (FeedbackSection.Greetings(), new[] { "Island greetings", "When WinOrbit starts", "Startup message", "After sleep or hibernation", "Welcome back" })
        })
        {
            card.Resources = Styles();
            var page = new StackPanel { Children = { card } };
            Layout(page, 600);
            Assert.All(SettingsSearch.Walk(page).OfType<Expander>(), e => Assert.False(e.IsExpanded));
            Assert.InRange(card.ActualHeight, 60, 170);
            var found = SettingsSearch.Walk(page).Select(e => e.Tag).OfType<Kit.SearchTag>().Select(t => t.Label).ToArray();
            Assert.Equal(rows, found);
            foreach (var row in rows)
            {
                SettingsSearch.Reveal(page, row);
                Assert.True(SettingsSearch.Walk(page).First(e => e.Tag is Kit.SearchTag t && t.Label == row).ActualHeight > 0, row);
            }
        }
    }));

    [Fact]
    public void Greetings_switch_starts_from_the_saved_choice_and_controls_both_moments() => WpfTest.Run(() => WithSettings(f =>
    {
        f.OnWake = true;   // an existing settings file with only the wake greeting on
        var card = FeedbackSection.Greetings();
        Assert.True(Kit.SwitchOf(SettingsSearch.Walk(card).OfType<Grid>().First(g => g.Tag is Kit.SearchTag)).IsChecked);
        FeedbackSection.SetGreetings(f, true);
        Assert.False(f.OnStart);   // keeps the one that was chosen
        FeedbackSection.SetGreetings(f, false);
        Assert.False(f.OnStart || f.OnWake);
        FeedbackSection.SetGreetings(f, true);
        Assert.True(f.OnStart && f.OnWake);
    }));

    [Theory]
    [InlineData(880, 212)]
    [InlineData(999, 212)]
    [InlineData(1000, 248)]
    [InlineData(1920, 248)]
    public void Sidebar_always_has_room_for_names(double window, double expected) => Assert.Equal(expected, MainWindow.SideWidth(window));

    [Fact]
    public void Sidebar_names_fit_and_a_scrollbar_appears_only_when_the_list_does_not() => WpfTest.Run(() =>
    {
        var resources = Styles();
        resources["T.Text"] = resources["T.Text2"] = Brushes.Black;
        // The dock's list at the narrowest window: the column less its margin, padding and border.
        var width = MainWindow.SideWidth(880) - 14 - 16 - 2;
        var nav = new ListBox { Resources = resources, ItemContainerStyle = (Style)resources["NavItem"], FontFamily = new FontFamily("Segoe UI") };
        ScrollViewer.SetVerticalScrollBarVisibility(nav, ScrollBarVisibility.Auto);
        foreach (var name in new[] { "Wallpaper & Gradients", "About & Diagnostics", "Liquid Glass Editor", "Dynamic Island" })
            nav.Items.Add(new ListBoxItem { Content = DockIcons.Label(DockIcons.Home, name) });
        Layout(nav, width);
        var scroll = (ScrollViewer)VisualTreeHelper.GetChild(nav, 0);
        Assert.Equal(Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);
        for (var i = 0; i < nav.Items.Count; i++)
        {
            nav.SelectedIndex = i;   // the selected name is bolder, so wider
            Layout(nav, width);
            var label = ((Grid)((ListBoxItem)nav.Items[i]).Content).Children.OfType<TextBlock>().Single();
            var natural = new TextBlock { Text = label.Text, FontSize = label.FontSize, FontFamily = label.FontFamily, FontWeight = label.FontWeight };
            natural.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.Equal(FontWeights.SemiBold, label.FontWeight);
            Assert.True(label.ActualWidth >= natural.DesiredSize.Width - 0.5, $"{label.Text}: {label.ActualWidth} of {natural.DesiredSize.Width}");
        }

        nav.Measure(new Size(width, 100));
        nav.Arrange(new Rect(0, 0, width, 100));
        nav.UpdateLayout();
        Assert.Equal(Visibility.Visible, scroll.ComputedVerticalScrollBarVisibility);
    });

    [Theory]
    [InlineData("Short enough. Even with two sentences.", null)]
    [InlineData("Keeps the last items you copied in memory for the Clipboard tab. Pinned text is saved; everything else is forgotten when it quits.", "Keeps the last items you copied in memory for the Clipboard tab.")]
    [InlineData("Shows the line being sung in the island as it is sung. Uses a free service. Sends only the title, artist and length of the song when it starts. Results stay in memory.", "Shows the line being sung in the island as it is sung. Sends only the title, artist and length of the song when it starts.")]
    [InlineData("Restarts the taskbar so that the change shows straight away on this PC. It has been safe on every version so far.  Effect: open folders close.", "Restarts the taskbar so that the change shows straight away on this PC. Effect: open folders close.")]
    public void A_long_explanation_keeps_its_first_line_and_everything_about_going_online(string text, string? shown) => Assert.Equal(shown, Kit.Shortened(text));

    [Fact]
    public void More_shows_the_whole_explanation_and_less_takes_it_back() => WpfTest.Run(() =>
    {
        const string text = "Keeps the last items you copied in memory for the Clipboard tab. Pinned text is saved; everything else is forgotten when it quits.";
        var about = Kit.About("Clipboard history", text);
        var words = about.Inlines.OfType<System.Windows.Documents.Run>().Single();
        var link = about.Inlines.OfType<System.Windows.Documents.Hyperlink>().Single();
        Assert.DoesNotContain("Pinned", words.Text);
        Assert.Equal("More about Clipboard history", System.Windows.Automation.AutomationProperties.GetName(link));
        link.DoClick();
        Assert.Equal(text, words.Text.Trim());
        link.DoClick();
        Assert.DoesNotContain("Pinned", words.Text);
    });

    [Fact]
    public void A_fold_that_starts_open_stays_closed_once_closed() => WpfTest.Run(() =>
    {
        Border Card() => Kit.Open(Kit.Fold(Glyph.Wifi, "Devices", "", null, Kit.FoldState.None, new Border()));
        var fold = (Expander)Card().Child;
        Assert.True(fold.IsExpanded);
        fold.IsExpanded = false;
        Assert.False(((Expander)Card().Child).IsExpanded);
    });
}
