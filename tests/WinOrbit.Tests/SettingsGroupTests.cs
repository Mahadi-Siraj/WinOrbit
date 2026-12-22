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

    public SettingsGroupTests() => Paths.OverrideRoot(_root);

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
        Assert.True(SettingsSearch.Walk(on).OfType<Expander>().Single().IsExpanded);
    });

    [Fact]
    public void Glow_and_greetings_start_closed_and_search_still_finds_every_row() => WpfTest.Run(() => WithSettings(f =>
    {
        foreach (var (card, rows) in new[]
        {
            (FeedbackSection.Light(), new[] { "Screen glow", "Start from", "Intensity", "Try a colour", "Charging and battery", "Wi-Fi and Bluetooth",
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
}
