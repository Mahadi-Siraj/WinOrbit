using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Design;
using WinOrbit.Shell;
using WinOrbit.Shell.Pages;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

public class SpatialSurfaceTests
{
    [Fact]
    public void Motion_requires_both_app_and_Windows_permission()
    {
        Assert.Equal(0, SurfaceTokens.MotionLevel(1, true, true, false));
        Assert.Equal(0, SurfaceTokens.MotionLevel(1, false, false, false));
        Assert.Equal(0, SurfaceTokens.MotionLevel(1, false, true, true));
        Assert.Equal(0, SurfaceTokens.MotionLevel(double.NaN, false, true, false));
        Assert.Equal(1.6, SurfaceTokens.MotionLevel(12, false, true, false));
        Assert.Equal(0.8, SurfaceTokens.MotionLevel(0.8, false, true, false));
    }

    [Fact]
    public void Attraction_is_bounded_and_centred_even_during_capture()
    {
        Assert.Equal(0, SurfaceTokens.Attraction(20, 40, 3));
        Assert.Equal(0, SurfaceTokens.Attraction(10, 0, 3));
        Assert.Equal(0, SurfaceTokens.Attraction(double.NaN, 40, 3));
        Assert.Equal(-1.6, SurfaceTokens.Attraction(-900, 40, 3));
        Assert.Equal(2.4, SurfaceTokens.Attraction(900, 120, 2.4));
        Assert.True(SurfaceTokens.Depth(34, true) > SurfaceTokens.Depth(160, true));
        Assert.InRange(SurfaceTokens.Depth(0, false), 0, 0.075);
    }

    [Fact]
    public void Accent_label_contrast_is_at_least_4_5_on_the_base_fill()
    {
        for (int r = 0; r <= 255; r += 17)
            for (int g = 0; g <= 255; g += 17)
                for (int b = 0; b <= 255; b += 17)
                {
                    var colour = Color.FromRgb((byte)r, (byte)g, (byte)b);
                    Assert.True(ColorMath.Contrast(colour, SurfaceTokens.OnAccent(colour)) >= 4.5);
                }
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(144)]
    public void Release_has_one_visible_bounce_and_settles_within_a_second(int hz)
    {
        var feel = SurfaceTokens.Release;
        double x = 0, v = 0, peak = 0;
        for (int i = 0; i < hz; i++)
        {
            Springs.Advance(ref x, ref v, 1, 2 * Math.PI / feel.Period, feel.Damping, 1.0 / hz);
            peak = Math.Max(peak, x);
        }
        Assert.InRange(peak, 1.09, 1.12);
        Assert.InRange(x, 0.999, 1.001);
        Assert.InRange(Math.Abs(v), 0, 0.001);
    }

    private static void Layout(FrameworkElement root, double width)
    {
        root.Measure(new Size(width, double.PositiveInfinity));
        root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
        root.UpdateLayout();
    }

    [Fact]
    public void Highlight_follows_unequal_segments_and_replacement_without_changing_measurement() => WpfTest.Run(() =>
    {
        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        var track = new SelectionTrack { Children = { strip } };
        var first = new RadioButton { Width = 80, Height = 32, IsChecked = true };
        var second = new RadioButton { Width = 120, Height = 32 };
        strip.Children.Add(first);
        strip.Children.Add(second);
        Layout(track, 300);
        var pane = Assert.IsType<Border>(Assert.IsType<Canvas>(track.Children[0]).Children[0]);
        var shift = Assert.IsType<TranslateTransform>(pane.RenderTransform);
        Assert.Equal(76, pane.Width);
        Assert.Equal(2, shift.X);
        second.IsChecked = true;
        Layout(track, 300);
        Assert.Equal(116, pane.Width);
        Assert.Equal(82, shift.X);
        Assert.Equal(200, track.DesiredSize.Width);
        Assert.False(pane.IsHitTestVisible);
        strip.Children.Clear();
        strip.Children.Add(new RadioButton { Width = 60, Height = 32, IsChecked = true });
        Layout(track, 300);
        Assert.Equal(56, pane.Width);
        Assert.Equal(2, shift.X);
    });

    [Fact]
    public void Settings_focus_finds_the_named_slider_without_adjusting_it() => WpfTest.Run(() =>
    {
        var changes = 0;
        var row = Kit.SliderRow("Glow strength", "Adjust the edge light", 0, 100, 40, _ => changes++);
        var slider = Assert.IsType<Slider>(SettingsSearch.FocusTarget(row));
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(slider);
        Assert.NotNull(peer);
        Assert.Equal("Glow strength", peer.GetName());
        Assert.Equal("Adjust the edge light", peer.GetHelpText());
        Assert.Equal(40, slider.Value);
        Assert.Equal(0, changes);
    });

    [Fact]
    public void Settings_focus_skips_hidden_groups_disabled_actions_and_non_tab_stops() => WpfTest.Run(() =>
    {
        var field = new TextBox();
        var group = new StackPanel
        {
            Children =
            {
                new Border { Visibility = Visibility.Collapsed, Child = new Button() },
                new Button { IsEnabled = false },
                new Button { IsTabStop = false },
                field
            }
        };
        Assert.Same(field, SettingsSearch.FocusTarget(group));
        field.IsEnabled = false;
        Assert.Null(SettingsSearch.FocusTarget(group));
    });

    private sealed class BrokenSubscriptionPage : PageBase
    {
        public override string Title => "Subscriptions";
        internal int Releases, Leaves;
        protected override void Build() { }
        protected override void OnEnter()
        {
            Live(() => { }, () => throw new InvalidOperationException("Test unsubscribe"));
            Live(() => { }, () => Releases++);
        }
        protected override void OnLeave() => Leaves++;
    }

    [Fact]
    public void Broken_subscription_does_not_skip_later_releases_or_accumulate_on_reentry() => WpfTest.Run(() =>
    {
        var page = new BrokenSubscriptionPage();
        page.Enter();
        page.Leave();
        page.Enter();
        page.Leave();
        Assert.Equal(2, page.Releases);
        Assert.Equal(2, page.Leaves);
    });

    private sealed class TestPage : PageBase
    {
        internal int Subscriptions, Builds;
        public override string Title => "Test";
        protected override void Build() => Builds++;
        protected override void OnEnter() => Live(() => Subscriptions++, () => Subscriptions--);
    }

    [Fact]
    public void Showing_or_hiding_the_page_twice_does_not_duplicate_subscriptions() => WpfTest.Run(() =>
    {
        var page = new TestPage();
        page.EnsureBuilt();
        Assert.Equal(1, page.Builds);
        Assert.Equal(0, page.Subscriptions);
        page.Enter();
        page.Enter();
        Assert.Equal(1, page.Subscriptions);
        page.Leave();
        page.Leave();
        Assert.Equal(0, page.Subscriptions);
        page.Enter();
        Assert.Equal(1, page.Subscriptions);
        Assert.Equal(1, page.Builds);
        page.Leave();
    });

    [Fact]
    public void Offscreen_equalizer_never_starts_its_own_animation() => WpfTest.Run(() =>
    {
        var equalizer = new Equalizer();
        equalizer.Set(true);
        Assert.False(equalizer.Moves);
        equalizer.Set(false);
    });

    [Fact]
    public void Search_reveal_does_not_replace_the_sections_theme_or_change_its_size() => WpfTest.Run(() =>
    {
        var page = new StackPanel();
        var section = new Border { BorderThickness = new Thickness(1), BorderBrush = Brushes.Orange, Tag = new Kit.SearchTag("Motion","") };
        page.Children.Add(section);
        var host = new System.Windows.Documents.AdornerDecorator { Child = page };
        Layout(host, 320);
        WinOrbit.Shell.SettingsSearch.Reveal(page, "Motion");
        Assert.Same(Brushes.Orange, section.BorderBrush);
        Assert.Equal(new Thickness(1), section.BorderThickness);
        Assert.False(Assert.Single(host.AdornerLayer.GetAdorners(section)!).IsHitTestVisible);
    });

    [Fact]
    public void Menus_show_underscores_and_wear_the_themes_divider() => WpfTest.Run(() =>
    {
        var resources = new ResourceDictionary { Source = new Uri("/WinOrbit;component/Design/Controls.xaml", UriKind.Relative) };
        // WPF gives a menu's dividers the style under this key, whatever the style for every Separator says.
        Assert.Equal(typeof(Separator), Assert.IsType<Style>(resources[MenuItem.SeparatorStyleKey]).TargetType);
        var item = new MenuItem { Header = "my_song_final", Style = (Style)resources[typeof(MenuItem)] };
        var root = new StackPanel { Resources = resources, Children = { item } };
        root.Measure(new Size(400, 200));
        root.Arrange(new Rect(0, 0, 400, 200));
        root.UpdateLayout();
        Assert.Contains("my_song_final", Texts(item));
        static IEnumerable<string> Texts(DependencyObject at)
        {
            if (at is TextBlock t) yield return t.Text;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
                foreach (var text in Texts(VisualTreeHelper.GetChild(at, i))) yield return text;
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Compiled_templates_render_and_the_dock_icons_parse(bool dark) => WpfTest.Run(() =>
    {
        var resources = new ResourceDictionary
        {
            Source = new Uri("/WinOrbit;component/Design/Controls.xaml", UriKind.Relative)
        };
        var accent = Colors.CornflowerBlue;
        var tint = dark ? Colors.MidnightBlue : Colors.AliceBlue;
        SurfaceTokens.Apply(resources, dark, tint, accent, 0.7, 0.6);
        foreach (var key in new[] { "T.Dock", "T.Rim", "T.Selection", "T.SelectionRim", "G.Glint", "G.Border" })
            Assert.True(Assert.IsAssignableFrom<Brush>(resources[key]).IsFrozen);
        resources["T.Accent"] = Brushes.CornflowerBlue;
        resources["T.Text"] = dark ? Brushes.White : Brushes.Black;
        resources["T.OnAccent"] = new SolidColorBrush(SurfaceTokens.OnAccent(accent));
        resources["R.Control"] = new CornerRadius(12);
        resources["R.Small"] = new CornerRadius(8);
        var root = new StackPanel { Resources = resources, Background = (Brush)resources["T.Dock"] };
        var nav = new ListBox { ItemContainerStyle = (Style)resources["NavItem"] };
        foreach (var field in typeof(DockIcons).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static))
            if (field.IsLiteral && field.GetRawConstantValue() is string path)
                nav.Items.Add(new ListBoxItem { Content = DockIcons.Label(path, field.Name) });
        Assert.Equal(12, nav.Items.Count);
        var rail = new SelectionTrack { Children = { nav } };
        root.Children.Add(rail);
        nav.SelectedIndex = 2;
        var primary = new Button { Style = (Style)resources["Button.Accent"], Content = "Start focus" };
        root.Children.Add(primary);
        var preview = new Button { Style = (Style)resources["Button.Preview"], Content = new Border { Height = 18 } };
        root.Children.Add(preview);
        root.Children.Add(Kit.Segmented(["Calm", "Lively"], 1, _ => { }));
        Layout(root, 240);
        Assert.IsType<ActionSurface>(VisualTreeHelper.GetChild(primary, 0));
        Assert.True(Assert.IsType<ActionSurface>(VisualTreeHelper.GetChild(preview, 0)).Primary);
        Assert.InRange(primary.ActualHeight, 20, 60);
        Assert.True(nav.ActualHeight >= 11 * 44);
        var bitmap = new RenderTargetBitmap(240, (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var pixels = new int[bitmap.PixelWidth * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, 4 * bitmap.PixelWidth, 0);
        Assert.True(pixels.Distinct().Take(100).Count() >= 100);
    });
}
