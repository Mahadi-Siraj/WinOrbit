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
/// The first start, in four short steps: pick a look (a desktop set, or keep the starter widgets), choose black
/// or glass, dark or light and how much WinOrbit may ask of the PC, dress the island, then a few switches. Compare looks in the preview before applying one.
/// </summary>
public sealed class WelcomeFlow : Border
{
    private const string Keep = "";

    private readonly Func<MainWindow?> _owner;
    private readonly Action _done;
    private readonly StackPanel _body = new();
    private readonly List<WidgetView> _previews = new();

    /// <summary>
    /// How far the setup is. Every visit to Home makes a new flow, and it goes on where the last one was: a new start would
    /// take the look just applied for the one that was there before.
    /// </summary>
    private sealed class Progress
    {
        public required AppSettings For;
        public required Original Original;
        public required DesktopSet Starter;
        public int Step;
        public string Chosen = Keep, Applied = Keep;
        public bool Startup = WindowsIntegration.Startup.Enabled;
    }

    private static Progress? _kept;
    private readonly Progress _at;

    public WelcomeFlow(Func<MainWindow?> owner, Action done)
    {
        _owner = owner;
        _done = done;
        var s = Hub.Settings;
        if (_kept?.For != s) _kept = new() { For = s, Original = new Original(s), Starter = DesktopSets.Capture("") };
        _at = _kept;
        _at.Starter.Id = Keep;
        _at.Starter.Name = Lang.T("Keep it simple");   // again each time: the language can have been changed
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
        top.Children.Add(Ui.Text(Lang.F($"WELCOME TO WINORBIT  ·  STEP {_at.Step + 1} OF {Steps}"), "Text.Label", 10));
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < Steps; i++)
        {
            var d = new Border { Width = i == _at.Step ? 22 : 7, Height = 7, CornerRadius = new CornerRadius(3.5), Margin = new Thickness(5, 0, 0, 0) };
            d.SetResourceReference(BackgroundProperty, i <= _at.Step ? "T.Accent" : "T.Track");
            dots.Children.Add(d);
        }
        top.Children.Add(dots.At(0, 1));
        _body.Children.Add(top);

        var (title, text) = _at.Step switch
        {
            0 => (Lang.T("Make this desktop yours"), Lang.T("Try a layout on your wallpaper. Your desktop stays as it is until you choose Apply and continue.")),
            1 => (Lang.T("Pick your colours"), Lang.T("Solid black is the lightest and suits any wallpaper. Glass shows the wallpaper through it. Changes appear on your desktop right away.")),
            2 => (Lang.T("Meet your island"), Lang.T("It sits at the edge of your screen and grows when something happens. Pick a look; the real one follows.")),
            _ => (Lang.T("Last few switches"), Lang.T("Each one can be changed later in Settings.")),
        };
        _body.Children.Add(Ui.Text(title, "Text.Title", 24).With(t => t.Margin = new Thickness(0, 10, 0, 4)));
        _body.Children.Add(Ui.Text(text, "Text.Muted").With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 16); t.MaxWidth = 760; t.HorizontalAlignment = HorizontalAlignment.Left; }));

        _body.Children.Add(_at.Step switch { 0 => LookStep(), 1 => GlassStep(), 2 => IslandStep(), _ => SettingsStep() });

        var nav = Ui.Grid("auto,*,auto,auto");
        nav.Margin = new Thickness(0, 18, 0, 2);
        nav.Children.Add(Kit.Btn("Skip setup", Leave).With(b => b.ToolTip = Lang.T("Keep everything as it is now")));
        if (_at.Step > 0) nav.Children.Add(Kit.Btn("Back", () => { _at.Step = Move(_at.Step, false); Render(); _owner()?.ToTop(); }, Glyph.Left).At(0, 2).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        else nav.Children.Add(SettingsPage.LanguageBox("home").At(0, 1).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(12, 0, 0, 0); }));
        var last = _at.Step == Steps - 1;
        nav.Children.Add(Kit.Btn(last ? "Finish|be done" : _at.Step == 0 ? "Apply and continue" : "Next", () =>
        {
            if (last) { Finish(); return; }
            if (_at.Step == 0) ApplyLook();
            _at.Step = Move(_at.Step, true);
            Render();
            _owner()?.ToTop();
        }, last ? Glyph.Check : Glyph.Right, true).At(0, 3));
        _body.Children.Add(nav);
        if (IsLoaded) foreach (var p in _previews) p.Start();
    }

    // ----- step 1: the look -----

    private UIElement LookStep()
    {
        var root = new StackPanel();
        var stage = CreateGallery(DesktopSets.Starters.Append(_at.Starter).ToList(), _at.Chosen, set =>
        {
            foreach (var previous in _previews) previous.Stop();
            _previews.Clear();
            _at.Chosen = set.Id;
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
            song.Children.Add(Ui.Text(Lang.T("Golden Hour"), "Text.Body", 14, FontWeights.SemiBold));
            song.Children.Add(Ui.Text(Lang.T("Preview a song on your island. No sound plays."), "Text.Caption", 12).With(t => t.TextWrapping = TextWrapping.Wrap));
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
                System.Windows.Automation.AutomationProperties.SetName(button, name + (selected ? Lang.T(", selected") : ""));
            }
        }

        foreach (var set in sets)
        {
            var (icon, caption) = set.Id switch
            {
                "set-orbit" => (Glyph.Music, Lang.T("Music and motion")),
                "set-poster" => (Glyph.Calendar, Lang.T("Bold type and quotes")),
                "set-terminal" => (Glyph.System, Lang.T("Live system stats")),
                _ => (Glyph.Tiles, Lang.T("Your starting layout"))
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
        if (_at.Chosen == _at.Applied) return;
        if (_at.Chosen != Keep && DesktopSets.Find(_at.Chosen) is { } set) DesktopSets.Apply(set);
        else
        {
            _at.Original.Restore(Hub.Settings);
            Hub.Store.Save();
            Hub.ApplyAll();
            Hub.Profiles.NotifyChanged();
        }
        _at.Applied = _at.Chosen;
    }

    // ----- step 2: glass and colour -----

    private UIElement GlassStep()
    {
        var root = new StackPanel();
        var sample = new PreviewStage { Height = 230 };
        var pill = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        pill.Children.Add(Ui.Icon(Glyph.Music, 10, "T.Accent").With(t => t.Margin = new Thickness(0, 0, 6, 0)));
        pill.Children.Add(Ui.Text(Fmt.Clock(DateTime.Now), "Text.Body", 10.5, FontWeights.SemiBold));
        var island = sample.AddGlass(0.38, 0.05, 0.24, 0.12, pill, 14);
        var clock = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        clock.Children.Add(Ui.Text(Fmt.Clock(DateTime.Now), "Text.Display", 34));
        clock.Children.Add(Ui.Text(Fmt.On(DateTime.Now, "dddd d MMMM"), "Text.Caption", 11));
        var clockCard = sample.AddGlass(0.06, 0.3, 0.34, 0.5, clock, 18);
        var music = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        music.Children.Add(Ui.Text(Lang.T("NOW PLAYING"), "Text.Label", 9.5));
        music.Children.Add(Ui.Text(Lang.T("Your music"), "Text.Body", 13, FontWeights.SemiBold).With(t => t.Margin = new Thickness(0, 6, 0, 2)));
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
        var noGpu = Ui.Text(Lang.T("This window is being drawn without the graphics card, so the sample can't show the lens. The island and widgets show it whenever the graphics card draws them."), "Text.Caption", 11.5)
            .With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(2, -6, 0, 12); t.Visibility = Visibility.Collapsed; });
        sample.Loaded += (_, _) => noGpu.Visibility = LiquidGlassEffect.Usable(sample) ? Visibility.Collapsed : Visibility.Visible;
        root.Children.Add(noGpu);

        var liquid = Hub.Theme.LiquidShowing;
        var solid = Hub.Theme.Glass.TintOpacity >= 1;
        var choices = Ui.Grid("*,8,*,8,*");
        choices.Children.Add(Choice(Option(Glyph.Moon, Hub.Theme.IsDark ? Lang.T("Black") : Lang.T("White"), Lang.T("One solid colour. Easy to read, and the lightest on your PC.")),
            solid, "Solid black or white", () => Wear(() => Hub.Theme.Use(ThemeEngine.FirstLook))));
        choices.Children.Add(Choice(Option(Glyph.Drop, Lang.T("Liquid glass"), Lang.T("Edges bend and magnify your wallpaper like a real lens.")),
            liquid, "Liquid glass", () => Wear(() => Hub.Theme.SetLiquidGlass(true))).At(0, 2));
        choices.Children.Add(Choice(Option(Glyph.Picture, Lang.T("Frosted glass"), Lang.T("Soft and see-through, with no lens.")),
            !liquid && !solid, "Frosted glass", () => Wear(() =>
            {
                if (Hub.Theme.Glass.TintOpacity >= 1) Hub.Theme.Use(ThemeEngine.LiquidFallback);
                Hub.Theme.SetLiquidGlass(false);
            })).At(0, 4));
        root.Children.Add(choices.With(g => g.Margin = new Thickness(0, 0, 0, 6)));

        var modes = new[] { ThemeMode.Dark, ThemeMode.Light, ThemeMode.Auto };
        root.Children.Add(Kit.Row("Dark or light", "Auto follows Windows.",
            Kit.Segmented(new[] { "Dark", "Light", "Auto" }, Math.Max(0, Array.IndexOf(modes, Hub.Theme.Current.Mode)), i => ThemeSpread.Change(() => { Hub.Theme.Edit(t => t.Mode = modes[i]); Render(); }), "Dark or light"), false, Glyph.Moon));
        root.Children.Add(SettingsPage.EffortRow());
        if (!solid && PcFit.Level != Effort.Light) root.Children.Add(AppearancePage.LiveGlassRow());
        return root;
    }

    /// <summary>Puts a look on and keeps dark or light as it was.</summary>
    private void Wear(Action change) => ThemeSpread.Change(() =>
    {
        var mode = Hub.Theme.Current.Mode;
        change();
        if (Hub.Theme.Current.Mode != mode) Hub.Theme.Edit(t => t.Mode = mode);
        Render();
    });

    /// <summary>Show the sample in the surface picked (Glass keeps the stage's own wallpaper slice).</summary>
    private static void Dress(GlassSurface g, string material)
    {
        var m = GlassSurface.Material(material);
        if (m == "Glass") return;
        g.UseMaterial(m);
        if (m == "Black") WidgetWindow.PutInk(g.Resources, true);
    }

    // ----- step 3: the island -----

    private static UIElement IslandStep()
    {
        var root = new StackPanel();
        root.Children.Add(LookDesk.Stage(out _));
        root.Children.Add(MasterPage.ReadyLooks());
        root.Children.Add(Kit.Row("Screen edge", "You can also drag the island to any edge.", Kit.Segmented(Island.IslandWindow.Edges, Math.Max(0, Array.IndexOf(Island.IslandWindow.Edges, Hub.Settings.Island.Edge)), i =>
        {
            var island = Hub.Settings.Island;
            island.Edge = Island.IslandWindow.Edges[i]; island.OffsetX = 0; island.PerMonitorOffset.Clear();
            LookDesk.Moved();
        }, "Screen edge"), false, Glyph.Monitor));
        return root;
    }

    // ----- step 4: a few switches -----

    private UIElement SettingsStep()
    {
        var root = new StackPanel();
        var s = Hub.Settings;
        root.Children.Add(Kit.ToggleRow("Start with Windows", "WinOrbit is there when you sign in, quietly, without opening this window.", _at.Startup, v => _at.Startup = v, false, Glyph.Launch));
        root.Children.Add(FeedbackSection.Switch());
        root.Children.Add(Kit.ToggleRow("Clipboard history", "Recent copies in the island. Memory only; private copies are skipped.", s.Island.ClipboardHistory,
            v => { s.Island.ClipboardHistory = v; Hub.Store.Save(); Hub.Clipboard.Apply(); }, false, Glyph.Copy));
        root.Children.Add(Kit.ToggleRow("Synced lyrics", "Uses the internet (LRCLIB) to fetch lyrics for the song that's playing. If internet access is off, this turns it on for lyrics only.", s.Privacy.LyricsEnabled && s.Privacy.NetworkAllowed,
            v => Hub.AcceptOnline(a => a.AcceptLyrics(v)), true, Glyph.Music));
        root.Children.Add(Kit.ToggleRow("Tell me about updates", Updates.FromStore
                ? "5 minutes after it starts and every 48 hours, WinOrbit asks the Microsoft Store whether there's a newer version, and a card lets you update through the Store. If internet access is off, this turns it on for updates only."
                : "Every 48 hours WinOrbit asks GitHub for the latest version number, and a card links you straight to the download when there's a new one. Nothing is installed by itself. If internet access is off, this turns it on for updates only.",
            s.Privacy.UpdateCheck && s.Privacy.NetworkAllowed, v => Updates.SetAutomatic(v), true, Glyph.Download));
        root.Children.Add(Ui.Text(Lang.F($"Press {s.General.HotkeyLauncher} anywhere to search apps and settings."), "Text.Caption", 12).With(t => t.Margin = new Thickness(2, 10, 0, 0)));
        return root;
    }

    private void Finish()
    {
        if (_at.Startup != WindowsIntegration.Startup.Enabled) SetStartup(_at.Startup);
        var window = _owner();
        Leave();
        window?.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, window.ShowAround);
    }

    /// <summary>The Store build asks Windows, which can say no; the switch in Settings shows how it ended.</summary>
    private static async void SetStartup(bool on)
    {
        string? problem;
        try { problem = await WindowsIntegration.Startup.SetAsync(on); }
        catch (Exception ex) { problem = ex.Message; }
        Hub.Settings.General.RunAtStartup = WindowsIntegration.Startup.Enabled;
        Hub.Store.Save();
        if (problem is not null) Dialogs.Message("Start with Windows", problem);
    }

    private void Leave()
    {
        _kept = null;
        Hub.Settings.General.WelcomeDone = true;
        Hub.Store.Save();
        if (_owner() is { } window) Kit.SetAdvanced(Hub.Settings.General.Advanced, window);   // relists the pages and redraws Home
        else _done();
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
