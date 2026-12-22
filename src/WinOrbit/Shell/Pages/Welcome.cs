using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;
using static WinOrbit.Shell.Pages.WelcomeLayout;

namespace WinOrbit.Shell.Pages;

/// <summary>
/// The first start, in three short steps: pick a look (a desktop set, or keep the starter widgets), choose liquid or
/// classic glass and the colour mode, then simple or all settings. Compare looks in the preview before applying one.
/// </summary>
public sealed class WelcomeFlow : Border
{
    private const string Keep = "";

    private readonly Func<MainWindow?> _owner;
    private readonly Action _done;
    private readonly StackPanel _body = new();
    private readonly List<WidgetView> _previews = new();

    private readonly Original _original;
    private readonly DesktopSet _starter;

    private int _step;
    private string _chosen = Keep, _applied = Keep;
    private bool _simple;

    public WelcomeFlow(Func<MainWindow?> owner, Action done)
    {
        _owner = owner;
        _done = done;
        var s = Hub.Settings;
        _original = new Original(s);
        _starter = DesktopSets.Capture("Keep it simple");
        _starter.Id = Keep;
        _simple = !s.General.Advanced;
        SetResourceReference(StyleProperty, "Card");
        Padding = new Thickness(28, 22, 28, 18);
        Margin = new Thickness(0, 0, 0, 16);
        Child = _body;
        Loaded += (_, _) => { foreach (var p in _previews) p.Start(); };
        Unloaded += (_, _) => { foreach (var p in _previews) p.Stop(); };
        Render();
    }

    private void Render()
    {
        foreach (var p in _previews) p.Stop();
        _previews.Clear();
        _body.Children.Clear();

        var top = Ui.Grid("*,auto");
        top.Children.Add(Ui.Text($"WELCOME TO WINORBIT  ·  STEP {_step + 1} OF {Steps}", "Text.Label", 10));
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < Steps; i++)
        {
            var d = new Border { Width = i == _step ? 22 : 7, Height = 7, CornerRadius = new CornerRadius(3.5), Margin = new Thickness(5, 0, 0, 0) };
            d.SetResourceReference(BackgroundProperty, i <= _step ? "T.Accent" : "T.Track");
            dots.Children.Add(d);
        }
        top.Children.Add(dots.At(0, 1));
        _body.Children.Add(top);

        var (title, text) = _step switch
        {
            0 => ("Make this desktop yours", "Try a layout on your wallpaper. Your desktop stays as it is until you choose Apply and continue."),
            1 => ("Find your light", "Try the lens effect of Liquid glass, a softer frost or a solid surface. Changes appear on your desktop right away."),
            _ => ("Make it work for you", "Start with the essentials or show every setting. You can switch anytime in Settings."),
        };
        _body.Children.Add(Ui.Text(title, "Text.Title", 24).With(t => t.Margin = new Thickness(0, 10, 0, 4)));
        _body.Children.Add(Ui.Text(text, "Text.Muted").With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 16); t.MaxWidth = 760; t.HorizontalAlignment = HorizontalAlignment.Left; }));

        _body.Children.Add(_step switch { 0 => LookStep(), 1 => GlassStep(), _ => SettingsStep() });

        var nav = Ui.Grid("auto,*,auto,auto");
        nav.Margin = new Thickness(0, 18, 0, 2);
        nav.Children.Add(Kit.Btn("Skip setup", Finish).With(b => b.ToolTip = "Keep everything as it is now"));
        if (_step > 0) nav.Children.Add(Kit.Btn("Back", () => { _step = Move(_step, false); Render(); }, Glyph.Left).At(0, 2).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        var last = _step == Steps - 1;
        nav.Children.Add(Kit.Btn(last ? "Finish" : _step == 0 ? "Apply and continue" : "Next", () =>
        {
            if (last) { Finish(); return; }
            if (_step == 0) ApplyLook();
            _step = Move(_step, true);
            Render();
        }, last ? Glyph.Check : Glyph.Right, true).At(0, 3));
        _body.Children.Add(nav);
        if (IsLoaded) foreach (var p in _previews) p.Start();
    }

    // ----- step 1: the look -----

    private UIElement LookStep()
    {
        var root = new StackPanel();
        var stage = CreateGallery(DesktopSets.Starters.Append(_starter).ToList(), _chosen, set =>
        {
            foreach (var previous in _previews) previous.Stop();
            _previews.Clear();
            _chosen = set.Id;
            var view = WidgetsPage.SetPreview(set, 760, _previews);
            if (IsLoaded) foreach (var widget in _previews) widget.Start();
            return view;
        });
        root.Children.Add(stage);

        if (Hub.Island.Showing)
        {
            var row = Ui.Grid("auto,*,auto");
            row.Margin = new Thickness(2, 16, 2, 0);
            var cover = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(11),
                Background = new ImageBrush(Island.IslandWindow.SampleCover().Art), Child = Ui.Icon(Glyph.Music, 17, "T.OnAccent") };
            row.Children.Add(cover);
            var song = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            song.Children.Add(Ui.Text("Golden Hour", "Text.Body", 14, FontWeights.SemiBold));
            song.Children.Add(Ui.Text("Preview a song on your island. No sound plays.", "Text.Caption", 12).With(t => t.TextWrapping = TextWrapping.Wrap));
            row.Children.Add(song.At(0, 1));
            row.Children.Add(Kit.Btn("Try the island", () => Hub.Island.Demo("welcome-song"), Glyph.Music).At(0, 2));
            root.Children.Add(row);
        }
        return root;
    }

    // The same control can be arranged with synthetic previews without opening the desktop.
    internal static Grid CreateGallery(IReadOnlyList<DesktopSet> sets, string initial, Func<DesktopSet, UIElement> makePreview)
    {
        var stage = Ui.Grid("*,224", "auto,auto");
        var choices = new System.Windows.Controls.Primitives.UniformGrid { Columns = 1 };
        var preview = new Viewbox { Stretch = Stretch.Uniform, MaxHeight = 328, IsHitTestVisible = false };
        var frame = new Border
        {
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(6),
            VerticalAlignment = VerticalAlignment.Center, Child = preview
        };
        frame.SetResourceReference(BackgroundProperty, "T.CardGlass");
        frame.SetResourceReference(BorderBrushProperty, "T.Rim");
        stage.Children.Add(frame);
        stage.Children.Add(choices);

        void ArrangeLooks(double width)
        {
            var stacked = WelcomeLayout.Stacked(width);
            stage.ColumnDefinitions[1].Width = new GridLength(stacked ? 0 : 224);
            Grid.SetColumn(choices, stacked ? 0 : 1);
            Grid.SetRow(choices, stacked ? 1 : 0);
            choices.Columns = stacked ? 2 : 1;
            choices.Margin = stacked ? new Thickness(-4, 8, -4, 0) : new Thickness(12, -4, -4, -4);
            preview.MaxHeight = stacked ? 224 : 328;
        }
        ArrangeLooks(0);
        stage.SizeChanged += (_, e) => { if (e.WidthChanged) ArrangeLooks(e.NewSize.Width); };

        var buttons = new List<(string Id, Button Button, UIElement Tick, string Name)>();
        var current = initial;
        void Preview(DesktopSet set)
        {
            current = set.Id;
            preview.Child = makePreview(set);
            foreach (var (id, button, tick, name) in buttons)
            {
                var selected = current == id;
                tick.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
                button.SetResourceReference(BorderBrushProperty, selected ? "T.Accent" : "T.Rim");
                button.SetResourceReference(BackgroundProperty, selected ? "T.WashStrong" : "T.CardGlass");
                System.Windows.Automation.AutomationProperties.SetName(button, name + (selected ? ", selected" : ""));
            }
        }

        foreach (var set in sets)
        {
            var (icon, caption) = set.Id switch
            {
                "set-orbit" => (Glyph.Music, "Music and motion"),
                "set-poster" => (Glyph.Calendar, "Bold type and quotes"),
                "set-terminal" => (Glyph.System, "Live system stats"),
                _ => (Glyph.Tiles, "Your starting layout")
            };
            var line = Ui.Grid("auto,*,auto");
            line.Children.Add(Ui.Icon(icon, 16, "T.Accent").With(t => t.Margin = new Thickness(0, 0, 10, 0)));
            var labels = new StackPanel();
            labels.Children.Add(Ui.Text(set.Name, "Text.Body", 14, FontWeights.SemiBold));
            labels.Children.Add(Ui.Text(caption, "Text.Caption", 11.5).With(t => { t.Margin = new Thickness(0, 2, 0, 0); t.TextWrapping = TextWrapping.Wrap; }));
            line.Children.Add(labels.At(0, 1));
            var tick = Ui.Icon(Glyph.Check, 13, "T.Accent");
            line.Children.Add(tick.At(0, 2));
            var button = new Button { Content = line, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(4), BorderThickness = new Thickness(1.5) };
            button.Click += (_, _) => { if (current != set.Id) Preview(set); };
            buttons.Add((set.Id, button, tick, $"{set.Name}, {caption}"));
            choices.Children.Add(button);
        }
        Preview(sets.FirstOrDefault(s => s.Id == initial) ?? sets[^1]);
        return stage;
    }

    private void ApplyLook()
    {
        if (_chosen == _applied) return;
        if (_chosen != Keep && DesktopSets.Find(_chosen) is { } set) DesktopSets.Apply(set);
        else
        {
            _original.Restore(Hub.Settings);
            Hub.Store.Save();
            Hub.ApplyAll();
            Hub.Profiles.NotifyChanged();
        }
        _applied = _chosen;
    }

    // ----- step 2: glass and colour -----

    private UIElement GlassStep()
    {
        var root = new StackPanel();
        var sample = new PreviewStage { Height = 230 };
        var pill = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        pill.Children.Add(Ui.Icon(Glyph.Music, 10, "T.Accent").With(t => t.Margin = new Thickness(0, 0, 6, 0)));
        pill.Children.Add(Ui.Text(DateTime.Now.ToString("HH:mm"), "Text.Body", 10.5, FontWeights.SemiBold));
        var island = sample.AddGlass(0.38, 0.05, 0.24, 0.12, pill, 14);
        var clock = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        clock.Children.Add(Ui.Text(DateTime.Now.ToString("HH:mm"), "Text.Display", 34));
        clock.Children.Add(Ui.Text(DateTime.Now.ToString("dddd d MMMM", CultureInfo.InvariantCulture), "Text.Caption", 11));
        var clockCard = sample.AddGlass(0.06, 0.3, 0.34, 0.5, clock, 18);
        var music = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        music.Children.Add(Ui.Text("NOW PLAYING", "Text.Label", 9.5));
        music.Children.Add(Ui.Text("Your music", "Text.Body", 13, FontWeights.SemiBold).With(t => t.Margin = new Thickness(0, 6, 0, 2)));
        music.Children.Add(new ProgressBar { Value = 42, Height = 3, Margin = new Thickness(0, 8, 0, 0) });
        var musicCard = sample.AddGlass(0.56, 0.36, 0.38, 0.4, music, 18);
        Dress(island, Hub.Settings.Island.Material);
        Dress(clockCard, Hub.Settings.Layout.WidgetMaterial);
        Dress(musicCard, Hub.Settings.Layout.WidgetMaterial);
        var frame = new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true, BorderThickness = new Thickness(1), Child = sample, Margin = new Thickness(0, 0, 0, 14) };
        frame.SetResourceReference(BorderBrushProperty, "T.Stroke");
        frame.SizeChanged += (_, _) => frame.Clip = new RectangleGeometry(new Rect(0, 0, frame.ActualWidth, frame.ActualHeight), 16, 16);
        root.Children.Add(frame);
        // Under software rendering no glass gets a lens, so say why the sample can't show the difference.
        var noGpu = Ui.Text("This window is being drawn without the graphics card, so the sample can't show the lens. The island and widgets show it whenever the graphics card draws them.", "Text.Caption", 11.5)
            .With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(2, -6, 0, 12); t.Visibility = Visibility.Collapsed; });
        sample.Loaded += (_, _) => noGpu.Visibility = LiquidGlassEffect.Usable(sample) ? Visibility.Collapsed : Visibility.Visible;
        root.Children.Add(noGpu);

        var liquid = Hub.Theme.LiquidShowing;
        var choices = Ui.Grid("*,12,*");
        choices.Children.Add(Choice(Option(Glyph.Drop, "Liquid glass", "Edges bend and magnify the wallpaper like a real lens. Looks without a lens switch to Liquid Frosted."),
            liquid, "Turn liquid glass on", () => { Hub.Theme.SetLiquidGlass(true); Render(); }));
        choices.Children.Add(Choice(Option(Glyph.Picture, "Classic glass", "Frosted glass with a gentle curve at the rim and no lens. Lighter work for older graphics cards."),
            !liquid, "Turn liquid glass off", () => { Hub.Theme.SetLiquidGlass(false); Render(); }).At(0, 2));
        root.Children.Add(choices.With(g => g.Margin = new Thickness(0, 0, 0, 6)));

        var m = GlassSurface.Materials;
        root.Children.Add(Kit.Row("Surface", "Not a glass person? Gradient fades from your accent colour into your wallpaper's colours, Smoked is a deep tint, Solid is one plain colour and Black is true black. For the island and widgets.",
            Kit.Segmented(m, Math.Max(0, Array.IndexOf(m, GlassSurface.Material(Hub.Settings.Island.Material))), i => { AppearancePage.SetSurface(m[i]); Render(); }, "Surface"), false, Glyph.Color));
        var modes = new[] { ThemeMode.Auto, ThemeMode.Dark, ThemeMode.Light };
        root.Children.Add(Kit.Row("Colour mode", "Auto follows Windows' own light or dark setting.",
            Kit.Segmented(new[] { "Auto", "Dark", "Light" }, Math.Max(0, Array.IndexOf(modes, Hub.Theme.Current.Mode)), i => Hub.Theme.Edit(t => t.Mode = modes[i]), "Colour mode"), true, Glyph.Moon));
        root.Children.Add(AppearancePage.LiveGlassRow());
        return root;
    }

    /// <summary>Show the sample in the surface picked (Glass keeps the stage's own wallpaper slice).</summary>
    private static void Dress(GlassSurface g, string material)
    {
        var m = GlassSurface.Material(material);
        if (m == "Glass") return;
        g.UseMaterial(m);
        if (m == "Black") WidgetWindow.PutInk(g.Resources, true);
    }

    // ----- step 3: settings -----

    private UIElement SettingsStep()
    {
        var root = new StackPanel();
        var choices = Ui.Grid("*,12,*");
        choices.Children.Add(Choice(Option(Glyph.Home, "Simple settings", "The settings most people change, and nothing to get lost in. Recommended."),
            _simple, "Use simple settings", () => { _simple = true; Render(); }));
        choices.Children.Add(Choice(Option(Glyph.Settings, "All settings", "Every option on every page, with the theme studio, wallpaper, tweaks and fine-tuning."),
            !_simple, "Show all settings", () => { _simple = false; Render(); }).At(0, 2));
        root.Children.Add(choices.With(g => g.Margin = new Thickness(0, 0, 0, 12)));
        var s = Hub.Settings;
        root.Children.Add(FeedbackSection.Switch());
        root.Children.Add(Kit.ToggleRow("Clipboard history", "Recent copies in the island. Memory only; private copies are skipped.", s.Island.ClipboardHistory,
            v => { s.Island.ClipboardHistory = v; Hub.Store.Save(); Hub.Clipboard.Apply(); }, false, Glyph.Copy));
        root.Children.Add(Kit.ToggleRow("Synced lyrics", "Uses the internet (LRCLIB) to fetch lyrics for the song that's playing. If internet access is off, this turns it on for lyrics only.", s.Privacy.LyricsEnabled && s.Privacy.NetworkAllowed,
            v => Hub.AcceptOnline(a => a.AcceptLyrics(v)), true, Glyph.Music));
        root.Children.Add(Kit.ToggleRow("Tell me about updates", Updates.FromStore
                ? "5 minutes after it starts and every 48 hours, WinOrbit asks the Microsoft Store whether there's a newer version, and a card lets you update through the Store. If internet access is off, this turns it on for updates only."
                : "Every 48 hours WinOrbit asks GitHub for the latest version number, and a card links you straight to the download when there's a new one. Nothing is installed by itself. If internet access is off, this turns it on for updates only.",
            s.Privacy.UpdateCheck && s.Privacy.NetworkAllowed, v => Updates.SetAutomatic(v), true, Glyph.Download));
        root.Children.Add(Ui.Text($"Press {s.General.HotkeyLauncher} anywhere to search apps and settings.", "Text.Caption", 12).With(t => t.Margin = new Thickness(2, 10, 0, 0)));
        return root;
    }

    private void Finish()
    {
        var s = Hub.Settings;
        s.General.WelcomeDone = true;
        Hub.Store.Save();
        if (_owner() is { } window) Kit.SetAdvanced(!_simple, window);   // saves, relists the pages and redraws Home
        else { s.General.ShowAdvanced = !_simple; Hub.Store.Save(); _done(); }
    }

    // ----- pieces -----

    private static StackPanel Option(string glyph, string title, string text)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.Icon(glyph, 18, "T.Accent").With(t => { t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(0, 0, 0, 10); }));
        sp.Children.Add(Ui.Text(title, "Text.Body", 14, FontWeights.SemiBold));
        sp.Children.Add(Ui.Text(text, "Text.Caption", 11.5).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 0); }));
        return sp;
    }

    /// <summary>A choice card: the content, with an accent ring and a tick when it's the one picked.</summary>
    private static Button Choice(UIElement content, bool selected, string name, Action pick, double width = double.NaN)
    {
        var grid = new Grid();
        grid.Children.Add(content);
        if (selected)
        {
            var tick = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0), Child = Ui.Icon(Glyph.Check, 11, "T.OnAccent") };
            tick.SetResourceReference(BackgroundProperty, "T.Accent");
            grid.Children.Add(tick);
        }
        var b = new Button { Margin = new Thickness(6), Padding = new Thickness(12), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, Content = grid, ToolTip = name };
        if (!double.IsNaN(width)) b.Width = width + 26;
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        if (selected)
        {
            b.SetResourceReference(BorderBrushProperty, "T.Accent");
            b.BorderThickness = new Thickness(2);
        }
        b.Click += (_, _) => pick();
        return b;
    }
}
