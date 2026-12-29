using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Rainmeter;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using Microsoft.Win32;

namespace WinOrbit.Shell.Pages;

/// <summary>
/// A miniature of the desktop: the real wallpaper with glass surfaces whose backdrop is the matching slice
/// of the blurred wallpaper, so previews show exactly how the material will look on screen.
/// </summary>
public sealed class PreviewStage : Grid
{
    private readonly Image _wall = new() { Stretch = Stretch.UniformToFill };
    private readonly Canvas _layer = new();

    public PreviewStage()
    {
        ClipToBounds = true;
        Children.Add(new Border { Background = Brushes.Black });
        Children.Add(_wall);
        Children.Add(_layer);
        Loaded += (_, _) => { Hub.Wallpaper.BackdropsChanged += Refresh; Hub.Theme.Applied += Layout_; Refresh(); };
        Unloaded += (_, _) => { Hub.Wallpaper.BackdropsChanged -= Refresh; Hub.Theme.Applied -= Layout_; };
        SizeChanged += (_, _) => Layout_();
    }

    /// <summary>Add a glass surface at a relative position (0..1) and size within the stage.</summary>
    public GlassSurface AddGlass(double rx, double ry, double rw, double rh, UIElement? content = null, double radius = -1)
    {
        var g = new GlassSurface { Content = content, Tag = new Rect(rx, ry, rw, rh), ShadowSize = 18 };
        if (radius >= 0) g.CornerRadius = new CornerRadius(radius);
        _layer.Children.Add(g);
        Layout_();
        return g;
    }

    private void Refresh()
    {
        _wall.Source = Hub.Wallpaper.Preview(Monitors.Primary.Device);
        Layout_();
    }

    private void Layout_()
    {
        if (ActualWidth < 2 || ActualHeight < 2) return;
        var blurred = Hub.Wallpaper.Backdrop(Monitors.Primary.Device);
        // The wallpaper image is shown UniformToFill; work out which part of it is visible.
        double imgAspect = blurred is null ? 16 / 9.0 : (double)blurred.PixelWidth / blurred.PixelHeight, stageAspect = ActualWidth / ActualHeight;
        double vx = 0, vy = 0, vw = 1, vh = 1;
        if (imgAspect > stageAspect) { vw = stageAspect / imgAspect; vx = (1 - vw) / 2; } else { vh = imgAspect / stageAspect; vy = (1 - vh) / 2; }
        var refraction = TryFindResource("G.Refraction") as double? ?? 0;
        foreach (var g in _layer.Children.OfType<GlassSurface>())
        {
            var r = (Rect)g.Tag;
            g.Width = r.Width * ActualWidth; g.Height = r.Height * ActualHeight;
            Canvas.SetLeft(g, r.X * ActualWidth); Canvas.SetTop(g, r.Y * ActualHeight);
            if (blurred is null) { g.Backdrop = null; continue; }
            var box = new Rect(vx + r.X * vw, vy + r.Y * vh, r.Width * vw, r.Height * vh);
            box = new Rect(box.X + box.Width * refraction / 2, box.Y + box.Height * refraction / 2, box.Width * (1 - refraction), box.Height * (1 - refraction));
            g.Backdrop = new ImageBrush(blurred) { Viewbox = box, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
        }
    }
}

// =================================================================================================
public sealed class HomePage : PageBase
{
    public override string Title => Widgets.ClockWidget.Greeting(DateTime.Now);
    public override string Subtitle => Fmt.On(DateTime.Now, "dddd, d MMMM");
    private readonly Dictionary<string, TextBlock> _stats = new();
    private Sparkline? _cpuSpark;
    private readonly Dictionary<string, ProgressBar> _meters = new();
    private TextBlock? _time, _day, _pillText;
    private Button? _play;
    private DateTime _minute;

    private void UpdateTime()
    {
        var now = DateTime.Now;
        if (_time is null || _day is null || _minute.Date == now.Date && _minute.Hour == now.Hour && _minute.Minute == now.Minute) return;
        _minute = now;
        _time.Text = now.ToString("HH:mm");
        _day.Text = Fmt.On(now, "ddd, d MMM");
    }

    private void RefreshHome()
    {
        Leave();
        Rebuild();
        Enter();
    }

    private TextBlock? _mediaTitle, _mediaArtist;
    private Action? _refreshFocus;

    /// <summary>True while the first-start flow fills the page instead of the dashboard.</summary>
    private bool _welcome;

    protected override void Build()
    {
        // First start: the three-step look picker takes the whole page until Finish or Skip setup.
        _welcome = !Hub.Settings.General.WelcomeDone;
        if (_welcome)
        {
            Children.Add(new WelcomeFlow(() => Owner, RefreshHome));
            return;
        }

        // ---------- updates: a new version, or the one-time question ----------
        Children.Add(_updates);
        ShowUpdates();
        ShowStar();

        // ---------- hero ----------
        var hero = Ui.Grid("2*,16,*", "auto");
        hero.Margin = new Thickness(0, 0, 0, 16);
        hero.ColumnDefinitions[2].MinWidth = 236;   // narrow windows: the preview gives way, so labels don't break mid-word

        var stage = new PreviewStage { MinHeight = 300 };
        var pill = Ui.Grid("auto,*");
        pill.Margin = new Thickness(10, 0, 10, 0);
        pill.VerticalAlignment = VerticalAlignment.Center;
        pill.Children.Add(Ui.Icon(Glyph.Music, 11, "T.Accent").With(t => t.Margin = new Thickness(0, 0, 6, 0)));
        _pillText = Ui.Text("", "Text.Body", 11, FontWeights.SemiBold);
        _pillText.TextWrapping = TextWrapping.NoWrap;
        _pillText.TextTrimming = TextTrimming.CharacterEllipsis;
        pill.Children.Add(_pillText.At(0, 1));
        stage.AddGlass(0.31, 0.04, 0.38, 0.095, pill, 20);

        var clock = new StackPanel { Margin = new Thickness(18, 8, 18, 8), VerticalAlignment = VerticalAlignment.Center };
        _time = Ui.Text("", "Text.Display", 44, FontWeights.Light);
        System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
        _day = Ui.Text("", "Text.Caption", 13);
        _minute = default;
        UpdateTime();
        clock.Children.Add(_time);
        clock.Children.Add(_day);
        stage.AddGlass(0.055, 0.59, 0.4, 0.34, new Viewbox { Child = clock, StretchDirection = System.Windows.Controls.StretchDirection.DownOnly }, 22);

        var bars = new StackPanel { Margin = new Thickness(14, 10, 14, 6), VerticalAlignment = VerticalAlignment.Center };
        foreach (var (id, label) in new[] { ("cpu", "CPU"), ("ram", "RAM"), ("gpu", "GPU") })
        {
            bars.Children.Add(Ui.Text(label, "Text.Caption", 10));
            _meters[id] = new ProgressBar { Margin = new Thickness(0, 3, 0, 6), Height = 4 };
            System.Windows.Automation.AutomationProperties.SetName(_meters[id], label);
            bars.Children.Add(_meters[id]);
        }
        stage.AddGlass(0.65, 0.21, 0.29, 0.38, bars, 20);
        var heroCard = new Border { CornerRadius = new CornerRadius(22), Child = stage, BorderThickness = new Thickness(1) };
        heroCard.SetResourceReference(Border.BorderBrushProperty, "T.Rim");
        heroCard.SizeChanged += (_, e) => heroCard.Clip = new RectangleGeometry(new Rect(e.NewSize), 22, 22);
        hero.Children.Add(heroCard);

        // quick controls
        var quick = new StackPanel();
        quick.Children.Add(Ui.Text(Lang.T("Quick controls"), "Text.Sub").With(t => t.Margin = new Thickness(0, 0, 0, 6)));
        quick.Children.Add(Kit.ToggleRow("Dynamic Island", null, Hub.Settings.Island.Enabled, v => { Hub.Settings.Island.Enabled = v; Hub.Store.Save(); Hub.Island.Apply(); }, false, Glyph.More));
        quick.Children.Add(Kit.ToggleRow("Desktop widgets", null, Hub.Settings.Layout.WidgetsVisible, v => { Hub.Settings.Layout.WidgetsVisible = v; Hub.Store.Save(); Hub.Widgets.Apply(); }, true, Glyph.Tiles));
        quick.Children.Add(Kit.ToggleRow("Wallpaper colours", null, Hub.Settings.WallpaperAutoExtract, v => { Hub.Settings.WallpaperAutoExtract = v; Hub.Store.Save(); Hub.Theme.Apply(); }, true, Glyph.Color));
        var modes = new[] { ThemeMode.Auto, ThemeMode.Dark, ThemeMode.Light };
        quick.Children.Add(Ui.Text(Lang.T("MODE"), "Text.Label").With(t => t.Margin = new Thickness(0, 14, 0, 8)));
        quick.Children.Add(Kit.Segmented(new[] { "Auto", "Dark", "Light" }, Math.Max(0, Array.IndexOf(modes, Hub.Theme.Current.Mode)), i => ThemeSpread.Change(() => Hub.Theme.Edit(t => t.Mode = modes[i])), "Theme mode"));
        quick.Children.Add(Ui.Text(Lang.T("PALETTE"), "Text.Label").With(t => t.Margin = new Thickness(0, 16, 0, 8)));
        quick.Children.Add(PaletteStrip(26));
        hero.Children.Add(Kit.Card(quick, new Thickness(20, 16, 20, 18)).At(0, 2));
        Children.Add(hero);

        // ---------- the day, full screen ----------
        Children.Add(Kit.Card(Kit.Row("Dashboard", "Your day over the whole screen: time, water, tasks, calendar and music.",
            Kit.Btn("Open", Day.Dashboard.Open, tooltip: "Open the dashboard"), false, Island.IslandWindow.GlyphDay), new Thickness(20, 6, 20, 6)).With(c => c.Margin = new Thickness(0, 0, 0, 16)));

        _refreshFocus = null;
        // ---------- live row ----------
        var row = Ui.Grid("*,16,*,16,*", "auto");
        row.Margin = new Thickness(0, 0, 0, 16);

        var sys = new StackPanel();
        sys.Children.Add(Header(Glyph.Chip, Lang.T("System"), () => Owner?.Navigate("widgets")));
        var sg = Ui.Grid("*,*,*", "auto");
        int col = 0;
        foreach (var (id, label) in new[] { ("cpu", "CPU"), ("ram", Lang.T("MEMORY")), ("gpu", "GPU") })
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(label, "Text.Label", 10));
            var v = Ui.Text("—", "Text.Title", 22);
            System.Windows.Documents.Typography.SetNumeralAlignment(v, FontNumeralAlignment.Tabular);
            _stats[id] = v;
            sp.Children.Add(v);
            sg.Children.Add(sp.At(0, col++));
        }
        sys.Children.Add(sg);
        _cpuSpark = new Sparkline { Height = 38, Margin = new Thickness(0, 10, 0, 0) };
        sys.Children.Add(_cpuSpark);
        row.Children.Add(Kit.Card(sys, new Thickness(20, 16, 20, 16)));

        var media = new StackPanel();
        media.Children.Add(Header(Glyph.Music, Lang.T("Now playing"), null));
        _mediaTitle = Ui.Text("", "Text.Sub", 15).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; });
        _mediaArtist = Ui.Text("", "Text.Caption", 12.5).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; });
        media.Children.Add(_mediaTitle);
        media.Children.Add(_mediaArtist);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 10, 0, 0) };
        controls.Children.Add(Ui.IconButton(Glyph.Previous, "Previous", () => Hub.Media.Previous()));
        controls.Children.Add(_play = Ui.IconButton(Glyph.Play, "Play or pause", () => Hub.Media.PlayPause(), 36, "Button.IconAccent").With(b => b.Margin = new Thickness(4, 0, 4, 0)));
        controls.Children.Add(Ui.IconButton(Glyph.Next, "Next", () => Hub.Media.Next()));
        media.Children.Add(controls);
        row.Children.Add(Kit.Card(media, new Thickness(20, 16, 20, 16)).At(0, 2));

        // Third card: Rainmeter for people who use it, otherwise a focus card.
        var r = Hub.Rainmeter;
        var third = new StackPanel();
        if (r.PageWanted() && r.Installed)
        {
            third.Children.Add(Header(Glyph.Diagnostic, Lang.T("Rainmeter"), () => Owner?.Navigate("rainmeter")));
            if (r.Skins.Count == 0) r.Scan();
            third.Children.Add(Ui.Text((r.Skins.Count(s => s.Active) == 1 ? Lang.F($"{r.Skins.Count(s => s.Active)} active skin") : Lang.F($"{r.Skins.Count(s => s.Active)} active skins")), "Text.Sub", 15));
            third.Children.Add(Ui.Text(Lang.F($"{r.Skins.Count} installed · version {r.Version}"), "Text.Caption", 12.5));
            third.Children.Add(Kit.Chip(RainmeterService.IsRunning ? "Running" : "Not running", RainmeterService.IsRunning ? "T.Good" : "T.Warn").With(c => c.Margin = new Thickness(0, 12, 0, 0)));
        }
        else
        {
            var timers = Hub.Timers;
            third.Children.Add(Header(Glyph.Stopwatch, Lang.T("Focus"), () => Owner?.Navigate("island")));
            var headline = Ui.Text("", "Text.Sub", 15);
            var detail = Ui.Text("", "Text.Caption", 12.5);
            var button = new Button().With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); });
            button.SetResourceReference(StyleProperty, "Button.Accent");
            void Refresh()
            {
                var focusing = timers.Running && timers.Mode == TimerMode.Focus;
                headline.Text = focusing ? Lang.F($"{timers.Display} left") : Lang.F($"{timers.MinutesToday} min today");
                detail.Text = focusing ? Lang.T("Focus block running — the island shows the countdown.") : (timers.CompletedToday == 1 ? Lang.F($"{timers.CompletedToday} focus block completed today") : Lang.F($"{timers.CompletedToday} focus blocks completed today"));
                button.Content = focusing ? Lang.T("Stop") : Lang.F($"Start {timers.FocusMinutes}-min focus");
            }
            button.Click += (_, _) =>
            {
                if (timers.Running && timers.Mode == TimerMode.Focus) timers.Stop();
                else { timers.SetMode(TimerMode.Focus); timers.Start(); }
                Refresh();
            };
            _refreshFocus = Refresh;
            third.Children.Add(headline);
            third.Children.Add(detail);
            third.Children.Add(button);
        }
        row.Children.Add(Kit.Card(third, new Thickness(20, 16, 20, 16)).At(0, 4));
        Children.Add(row);

        // ---------- profiles ----------
        var profiles = new WrapPanel();
        foreach (var p in Hub.Profiles.All)
        {
            var active = p.Id == Hub.Settings.ActiveProfileId;
            var b = new Button { Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(14, 9, 16, 9) };
            System.Windows.Automation.AutomationProperties.SetName(b, active ? Lang.F($"{p.Name} (current profile)") : p.Name);
            if (active) b.SetResourceReference(StyleProperty, "Button.Accent");
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = p.Glyph, FontFamily = (FontFamily)FindResource("F.Icons"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) });
            sp.Children.Add(new TextBlock { Text = p.Name, VerticalAlignment = VerticalAlignment.Center });
            b.Content = sp;
            b.ToolTip = p.Description;
            b.Click += (_, _) => { Hub.Profiles.Apply(p); RefreshHome(); };
            profiles.Children.Add(b);
        }
        Children.Add(Kit.Section("Profiles", "Switch your whole desktop — theme, island, widgets and motion — in one click.", profiles));

        // ---------- privacy ----------
        var net = Hub.Settings.Privacy.NetworkAllowed;
        Children.Add(Kit.Notice(Glyph.Shield, net ? "Optional internet features are enabled" : "Private by design",
            net ? Lang.F($"Only the features you enabled may connect. {Hub.Net.RequestCount} request(s) this session — every one is listed under About & Diagnostics.")
                : "No telemetry, no analytics, no accounts. Network access is off, so WinOrbit makes no internet connections at all.",
            net ? "T.Warn" : "T.Good", Kit.Btn("Review", () => Owner?.Navigate("about"))));
    }

    private readonly StackPanel _updates = new();

    private void ShowUpdates()
    {
        _updates.Children.Clear();
        var p = Hub.Settings.Privacy;
        if (Updates.Available is { } v)
        {
            var n = v.ToString(3);
            var have = Updates.Norm(Updates.Current).ToString(3);
            _updates.Children.Add(Kit.Notice(Glyph.Download, Lang.F($"WinOrbit {n} is out"),
                Updates.FromStore ? Lang.F($"You have {have}. The Microsoft Store downloads and installs it; your settings are kept.")
                : Paths.Portable ? Lang.F($"You have {have}. Download the new portable zip, close WinOrbit and unzip it over this copy; your settings are kept.")
                : Lang.F($"You have {have}. Download the installer and run it; your settings are kept."),
                "T.Accent", Kit.Buttons(
                    Kit.Btn("Skip this version", () => { Updates.Skip(); ShowUpdates(); }),
                    Kit.Btn("What's new", () => Island.IslandWindow.OpenUri(Updates.ReleasesUrl)),
                    Updates.FromStore ? Kit.Btn("Update", Updates.UpdateFromStore, Glyph.Download, true)
                                      : Kit.Btn("Download", () => Island.IslandWindow.OpenUri(Updates.DownloadUrl(v, Paths.Portable)), Glyph.Download, true))));
        }
        else if (!p.UpdateAsked)
        {
            _updates.Children.Add(Kit.Notice(Glyph.Download, "Get told when there's an update?",
                Lang.F($"{Updates.AutomaticText}{(p.NetworkAllowed ? "" : Lang.T(" This turns on internet access for updates only."))} Change it any time in Settings › Privacy & network."),
                "T.Accent", Kit.Buttons(
                    Kit.Btn("No thanks", () => { Updates.SetAutomatic(false); ShowUpdates(); }),
                    Kit.Btn("Yes, tell me", () => { Updates.SetAutomatic(true); ShowUpdates(); }, Glyph.Check, true))));
        }
        _updates.Margin = _updates.Children.Count > 0 ? new Thickness(0, 0, 0, 16) : new Thickness(0);
    }

    /// <summary>Asks for a star on GitHub, once ever. News about an update goes first; then this waits for another day.</summary>
    private void ShowStar()
    {
        if (_updates.Children.Count > 0 || !StarAsk.Due(Hub.Settings.General, DateTime.Now)) return;
        var g = Ui.Grid("auto,*,auto");
        g.Children.Add(new StarMark { Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Ui.Text(Lang.T("Enjoying WinOrbit?"), "Text.Body", 15, FontWeights.SemiBold));
        words.Children.Add(Ui.Text(Lang.T("A star on GitHub helps others find it. Needs a free account. Asked only once."), "Text.Caption", 12.5)
            .With(t => t.Margin = new Thickness(0, 3, 0, 0)));
        g.Children.Add(words.At(0, 1));
        var card = Kit.Card(g, new Thickness(18, 12, 18, 12)).With(c => c.Margin = new Thickness(0, 0, 0, 16));
        static void Asked()
        {
            if (Hub.Settings.General.StarAsked) return;
            Hub.Settings.General.StarAsked = true;
            Hub.Store.Save();
        }
        void Close()
        {
            Asked();
            Motion.To(card, OpacityProperty, 0, 160, null, () => Children.Remove(card));
        }
        g.Children.Add(Kit.Buttons(
            Kit.Btn("No thanks", Close),
            Kit.Btn("Star on GitHub", () => { Island.IslandWindow.OpenUri(AppInfo.Repository); Close(); }, Glyph.StarFill, true))
            .With(b => { b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(18, 0, 0, 0); }).At(0, 2));
        // Seen, not just made: the search builds pages out of sight, and a window the graphics card doesn't draw is replaced
        // by another within a second.
        var seen = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(StarAsk.SeenAfter) };
        seen.Tick += (_, _) => { seen.Stop(); Asked(); };
        card.IsVisibleChanged += (_, _) => { if (card.IsVisible) seen.Start(); else seen.Stop(); };
        Children.Add(card);
    }

    private Grid Header(string glyph, string title, Action? more)
    {
        var g = Ui.Grid("auto,*,auto");
        g.Margin = new Thickness(0, 0, 0, 10);
        g.Children.Add(Ui.Icon(glyph, 14, "T.Accent").With(t => t.Margin = new Thickness(0, 0, 9, 0)));
        g.Children.Add(Ui.Text(title, "Text.Body", 13.5, FontWeights.SemiBold).At(0, 1));
        if (more is not null) g.Children.Add(Ui.IconButton(Glyph.Right, Lang.F($"Open {title}"), more, 26).At(0, 2).With(b => b.Margin = new Thickness(0, -4, -6, -4)));
        return g;
    }

    public static WrapPanel PaletteStrip(double size, Action<Color>? click = null)
    {
        var wrap = new WrapPanel();
        var p = Hub.Wallpaper.Palette;
        foreach (var c in new[] { p.Accent, p.Secondary, p.Complement }.Concat(p.Swatches).Distinct().Take(7))
        {
            var b = click is null ? new Border() : new Press();
            (b.Width, b.Height, b.CornerRadius, b.Background, b.Margin, b.ToolTip, b.BorderThickness) = (size, size, new CornerRadius(size * 0.3), new SolidColorBrush(c), new Thickness(0, 0, 6, 6), ColorMath.Hex(c), new Thickness(1));
            b.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
            if (b is Press press) { press.Pressed += () => click!(c); System.Windows.Automation.AutomationProperties.SetName(press, ColorMath.Hex(c)); }
            wrap.Children.Add(b);
        }
        return wrap;
    }

    protected override void OnEnter()
    {
        if (_welcome) return;
        if (_refreshFocus is { } refresh)
        {
            refresh();
            Live(() => Hub.Timers.Changed += refresh, () => Hub.Timers.Changed -= refresh);
        }
        Live(Hub.Monitor.Subscribe(s =>
        {
            UpdateTime();
            _meters["cpu"].Value = s.Cpu;
            _meters["ram"].Value = s.Ram;
            _meters["gpu"].Value = s.Gpu ?? 0;
            _meters["gpu"].Opacity = s.Gpu.HasValue ? 1 : 0.35;
            _stats["cpu"].Text = $"{s.Cpu:0}%";
            _stats["ram"].Text = $"{s.Ram:0}%";
            _stats["gpu"].Text = s.Gpu is { } g ? $"{g:0}%" : "n/a";
            _cpuSpark?.Update(Hub.Monitor.CpuHistory);
        }));
        void Media()
        {
            var m = Hub.Media;
            var has = m.HasTrack;
            if (_mediaTitle is null || _mediaArtist is null) return;
            if (_pillText is not null) _pillText.Text = has ? m.DisplayTitle : Lang.T("Nothing playing");
            if (_play is not null) _play.Content = m.IsPlaying ? Glyph.Pause : Glyph.Play;
            _mediaTitle.Text = has ? m.DisplayTitle : Lang.T("Nothing playing");
            _mediaArtist.Text = has ? $"{m.Artist}{(m.Source.Length > 0 ? " · " + m.Source : "")}" : Lang.T("Media from any app appears here");
        }
        Media();
        Live(() => Hub.Media.Changed += Media, () => Hub.Media.Changed -= Media);
        Live(() => Updates.AvailableChanged += ShowUpdates, () => Updates.AvailableChanged -= ShowUpdates);
    }
}

// =================================================================================================
public sealed class AppearancePage : PageBase
{
    public override string Title => "Appearance";
    public override string Subtitle => Lang.T("Choose a theme, set dark and light behaviour, accent colours, typography and motion. Changes apply instantly.");

    private static readonly string[] Fonts = { "Segoe UI Variable Display", "Segoe UI Variable Text", "Segoe UI", "Bahnschrift", "Cascadia Code", "Inter", "Aptos", "Selawik" };

    protected override void Build()
    {
        Children.Add(Kit.Open(Kit.Fold(Glyph.Color, "Themes", "The whole look in one click.", "Built-in themes are tuned for both dark and light. Editing one makes your own copy, so the originals are always available.", Kit.FoldState.None, ThemeGallery(palettes: false))));
        Children.Add(Kit.Fold(Glyph.Education, "Colour palettes", "The ones people know from code editors.", "Each has its own background, text and accent. Most switch to their light flavour with Windows.", Kit.FoldState.None, ThemeGallery(palettes: true)));

        var t = Hub.Theme.Current;
        var modes = new[] { ThemeMode.Auto, ThemeMode.Dark, ThemeMode.Light, ThemeMode.Scheduled };
        var schedule = Kit.Buttons(
            Ui.Text(Lang.T("Light at"), "Text.Caption").With(x => x.VerticalAlignment = VerticalAlignment.Center),
            TimeBox(t.LightAt, v => Hub.Theme.Edit(x => x.LightAt = v)),
            Ui.Text(Lang.T("Dark at"), "Text.Caption").With(x => { x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new Thickness(14, 0, 0, 0); }),
            TimeBox(t.DarkAt, v => Hub.Theme.Edit(x => x.DarkAt = v)));
        var scheduleRow = Kit.Row("Schedule", "Switch at fixed times each day.", schedule);
        scheduleRow.Visibility = t.Mode == ThemeMode.Scheduled ? Visibility.Visible : Visibility.Collapsed;
        Children.Add(Kit.Open(Kit.Fold(Glyph.Moon, "Mode", "Dark, light or by the clock.", null, Kit.FoldState.None,
            Kit.Row("Colour mode", "Auto follows Windows' app mode and updates the moment you change it.",
                Kit.Segmented(new[] { "Auto", "Dark", "Light", "Scheduled" }, Math.Max(0, Array.IndexOf(modes, t.Mode)), i =>
                {
                    ThemeSpread.Change(() => Hub.Theme.Edit(x => x.Mode = modes[i]));
                    scheduleRow.Visibility = modes[i] == ThemeMode.Scheduled ? Visibility.Visible : Visibility.Collapsed;
                }, "Colour mode"), false),
            scheduleRow)));

        var darkAccent = new ColorField(ColorMath.Parse(t.AccentDark), Lang.T("Dark mode accent"));
        darkAccent.Changed += c => Hub.Theme.Edit(x => { x.AccentDark = ColorMath.Hex(c); x.AccentFromWallpaper = false; });
        var lightAccent = new ColorField(ColorMath.Parse(t.AccentLight), Lang.T("Light mode accent"));
        lightAccent.Changed += c => Hub.Theme.Edit(x => { x.AccentLight = ColorMath.Hex(c); x.AccentFromWallpaper = false; });
        var custom = new StackPanel { Visibility = t.AccentFromWallpaper ? Visibility.Collapsed : Visibility.Visible };
        custom.Children.Add(Kit.Row("Dark mode accent", null, darkAccent));
        custom.Children.Add(Kit.Row("Light mode accent", null, lightAccent));
        var presets = new WrapPanel();
        foreach (var preset in AccentPresets.All)
        {
            var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1), Background = new SolidColorBrush(ColorMath.Parse(Hub.Theme.IsDark ? preset.Dark : preset.Light)) };
            dot.SetResourceReference(Border.BorderBrushProperty, "T.StrokeStrong");
            var pick = new Button { Content = dot, ToolTip = Lang.T(preset.Name), Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(3) };
            pick.SetResourceReference(StyleProperty, "Button.Icon");
            System.Windows.Automation.AutomationProperties.SetName(pick, Lang.F($"{Lang.T(preset.Name)} accent"));
            var chosen = preset;
            pick.Click += (_, _) => ThemeSpread.Change(() => Hub.Theme.Edit(x =>
            {
                x.AccentFromWallpaper = false; x.AccentDark = chosen.Dark; x.AccentLight = chosen.Light;
                darkAccent.Color = ColorMath.Parse(chosen.Dark); lightAccent.Color = ColorMath.Parse(chosen.Light); custom.Visibility = Visibility.Visible;
            }));
            presets.Children.Add(pick);
        }
        Children.Add(Kit.Open(Kit.Fold(Glyph.Personalize, "Accent colour", "Controls, progress and the glow in glass.", null, Kit.FoldState.None,
            Kit.Row("Colour", "White gives a clean white island and Control Centre, like a phone's liquid glass; this window then keeps its green switches.", presets),
            Kit.ToggleRow("Things in their own colour", "Sound is green, a timer orange, a download blue, and Control Centre switches light up like a phone's. Off uses your accent. Master mode changes each colour.", Hub.Settings.Island.ColourfulControls, v =>
            {
                Hub.Settings.Island.ColourfulControls = v; Hub.Store.Save(); Hub.Theme.Apply();
            }, false),
            Kit.ToggleRow("White Control Centre switches", "A switch that is on turns white, with its icon in colour, and the sliders fill white. Off fills them with your accent or their own colours.", Hub.Settings.Island.WhiteControls, v =>
            {
                Hub.Settings.Island.WhiteControls = v; Hub.Store.Save(); Hub.Theme.Apply();
            }, false),
            Kit.ToggleRow("Names on Control Centre switches", "Show each switch's name and state. Off gives clean round icon buttons, like a phone; hover one to see its name.", Hub.Settings.Island.ControlLabels, v =>
            {
                Hub.Settings.Island.ControlLabels = v; Hub.Store.Save(); Hub.Island.Apply();
            }, false),
            Kit.ToggleRow("Match my wallpaper", "Pick the accent from the wallpaper automatically and update it when the wallpaper changes.", t.AccentFromWallpaper, v =>
            {
                Hub.Theme.Edit(x => x.AccentFromWallpaper = v);
                custom.Visibility = v ? Visibility.Collapsed : Visibility.Visible;
            }, false),
            custom,
            Kit.Row("Use a wallpaper colour", "Click a swatch to make it your accent.", HomePage.PaletteStrip(24, c => ThemeSpread.Change(() => Hub.Theme.Edit(x =>
            {
                x.AccentFromWallpaper = false; x.AccentDark = ColorMath.Hex(ColorMath.ForMode(c, true)); x.AccentLight = ColorMath.Hex(ColorMath.ForMode(c, false));
                darkAccent.Color = ColorMath.Parse(x.AccentDark); lightAccent.Color = ColorMath.Parse(x.AccentLight); custom.Visibility = Visibility.Visible;
            })))))));

        var fontIndex = Math.Max(0, Array.FindIndex(Fonts, f => f == t.FontFamily));
        var installed = new HashSet<string>(System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source), StringComparer.OrdinalIgnoreCase);
        var available = Fonts.Where(f => installed.Contains(f) || f.StartsWith("Segoe UI")).ToList();
        Children.Add(Kit.Adv(Kit.Fold(Glyph.Edit, "Typography & shape", "Font, text size and roundness.", null, Kit.FoldState.None,
            Kit.Row("Typeface", "Fonts installed on this PC.", Kit.Combo(available, Math.Max(0, available.IndexOf(t.FontFamily)), i => Hub.Theme.Edit(x => x.FontFamily = available[i])), false),
            Kit.SliderRow("Text size", null, 0.85, 1.3, t.FontScale, v => Hub.Theme.Edit(x => x.FontScale = v), v => $"{v * 100:0}%"),
            Kit.SliderRow("Corner radius", "Roundness of cards, widgets and panels.", 0, 36, t.CornerRadius, v => Hub.Theme.Edit(x => x.CornerRadius = Math.Round(v)), v => $"{v:0} px"))));

        Children.Add(Kit.Fold(Glyph.Play, "Motion", "Less movement, or none.", null, Kit.FoldState.None,
            Kit.ToggleRow("Reduce motion", "Removes movement everywhere in WinOrbit (the island, widgets and this window) without changing the look.", Hub.Settings.General.ReducedMotion, v =>
            {
                Hub.Settings.General.ReducedMotion = v; Hub.Store.Save(); Hub.Theme.Apply();
            }, false),
            Kit.Adv(Kit.SliderRow("Animation intensity", "How lively transitions feel: higher is quicker with a bit more bounce, lower is slower and softer. 0 turns animations off.", 0, 1.5, t.Animation, v => Hub.Theme.Edit(x => x.Animation = v), v => v < 0.05 ? Lang.T("Off") : $"{v * 100:0}%"))));

        var materials = new[] { "acrylic", "mica", "glass" };
        var lens = HasLiquidLook(t);
        Children.Add(Kit.Fold(Glyph.Drop, "Glass", "How clear, how curved, and what shows through.", null, Kit.FoldState.None,
            Kit.ToggleRow("Liquid glass", !Hub.Settings.General.CurvedGlass
                    ? "Off because Curved glass edges is off. Turning liquid glass on turns curved edges back on."
                    : lens ?"A thick, rounded rim that bends your wallpaper round the edges of the island, widgets and launcher, and moves when the glass does. Off keeps a thin, calm frosted edge."
                    : Lang.F($"This look has a thin, calm edge. Turning liquid glass on switches to {Hub.Theme.Find(ThemeEngine.LiquidFallback)?.Name ?? Lang.T("a liquid look")}, with a thick rim that bends your wallpaper."),
                Hub.Theme.LiquidShowing, v => { Hub.Theme.SetLiquidGlass(v); Rebuild(); }, false, Glyph.Drop),
            Kit.Adv(Kit.ToggleRow("Curved glass edges", "The wallpaper bends round the rim of the island, widgets and launcher like thick glass, and the edge catches the light under the pointer. Uses the graphics card; turns itself off if WinOrbit falls back to software rendering.",
                Hub.Settings.General.CurvedGlass, v => { Hub.Settings.General.CurvedGlass = v; Hub.Store.Save(); Hub.Theme.Apply(); Rebuild(); })),
            Kit.Row("Surface", "What the island and widgets are made of. Gradient fades your accent into the wallpaper's colours; Smoked, Solid and Black are calmer. Set them apart under Dynamic Island and Widgets.",
                SurfacePicker(), true, Glyph.Color),
            LiveGlassRow()));
        Children.Add(Kit.Adv(Kit.Fold(Glyph.Tiles, "Window material", "What is behind this settings window.", null, Kit.FoldState.None,
            Kit.Row("Backdrop", "Acrylic blurs what is behind the window, Mica tints from the wallpaper, Glass uses WinOrbit's own frosted wallpaper.",
                Kit.Segmented(new[] { "Acrylic", "Mica", "Glass" }, Math.Max(0, Array.IndexOf(materials, Hub.Settings.General.WindowMaterial)), i =>
                {
                    Hub.Settings.General.WindowMaterial = materials[i]; Hub.Store.Save(); Owner?.RefreshBackdrop();
                }), false))));
    }

    /// <summary>Whether the look on now shows the liquid lens when liquid glass is on.</summary>
    private static bool HasLiquidLook(Theme t) => ThemeEngine.HasLiquid(t);

    /// <summary>One surface for the island and the widgets together (each can still be set on its own page).</summary>
    internal static FrameworkElement SurfacePicker()
    {
        var m = GlassSurface.Materials;
        return Kit.Segmented(m, Math.Max(0, Array.IndexOf(m, GlassSurface.Material(Hub.Settings.Island.Material))), i => SetSurface(m[i]), "Surface");
    }

    internal static void SetSurface(string material)
    {
        Hub.Settings.Island.Material = material;
        Hub.Settings.Layout.WidgetMaterial = material;
        Hub.Store.Save();
        Hub.Island.Apply();
        Hub.Widgets.Apply();
    }

    /// <summary>The Live glass switch, here and on the first start.</summary>
    internal static FrameworkElement LiveGlassRow() =>
        Kit.ToggleRow("Live glass", LiveGlass.Supported
                ? Lang.F($"Glass shows the windows behind it, not just your wallpaper. Uses Windows' screen capture only while glass is showing and something changes; the small blurred picture stays in memory, never saved or sent. The Screen glow's ripple uses it too, with one sharp picture each time. Screenshots include WinOrbit: the glass holds still for a moment while you take one. Screen recordings and screen sharing leave WinOrbit out, or the glass would capture itself. Glass surface only. Off by default.{(Hub.LiveGlass?.Problem is { } problem ? Lang.F($" Currently off: {problem}") : "")}")
                : "Needs Windows 11: earlier versions mark a captured screen with a yellow frame.",
            Hub.Settings.General.LiveGlass, v => { Hub.Settings.General.LiveGlass = v; Hub.Store.Save(); Hub.LiveGlass?.Apply(); }, true, Glyph.View)
            .With(r => r.IsEnabled = LiveGlass.Supported);

    private static TextBox TimeBox(string value, Action<string> changed)
    {
        var tb = new TextBox { Text = value, Width = 70, TextAlignment = TextAlignment.Center };
        tb.LostFocus += (_, _) =>
        {
            if (TimeSpan.TryParse(tb.Text, CultureInfo.InvariantCulture, out var ts) && ts < TimeSpan.FromDays(1)) { tb.Text = $"{ts.Hours:00}:{ts.Minutes:00}"; changed(tb.Text); }
            else tb.Text = value;
        };
        return tb;
    }

    private WrapPanel ThemeGallery(bool palettes)
    {
        var wrap = Kit.Gallery();
        foreach (var theme in Hub.Theme.Offered.Where(t => (t.BuiltIn && Presets.Palettes.Contains(t.Id)) == palettes))
        {
            var active = theme.Id == Hub.Theme.Current.Id;
            var card = new Border { Width = 214, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(active ? 2 : 1), Cursor = Cursors.Hand, Padding = new Thickness(0) };
            card.SetResourceReference(Border.BorderBrushProperty, active ? "T.Accent" : "T.Rim");
            card.SetResourceReference(Border.BackgroundProperty, "T.CardGlass");
            var sp = new StackPanel();
            sp.Children.Add(Swatch(theme));
            var text = new StackPanel { Margin = new Thickness(14, 10, 14, 12) };
            var title = Ui.Grid("*,auto");
            title.Children.Add(Ui.Text(theme.Shown, "Text.Body", 13.5, FontWeights.SemiBold).With(x => x.TextTrimming = TextTrimming.CharacterEllipsis));
            if (active) title.Children.Add(Ui.Icon(Glyph.Check, 12, "T.Accent").At(0, 1));
            text.Children.Add(title);
            text.Children.Add(Ui.Text(theme.BuiltIn ? Lang.T(theme.Description) : (theme.BasedOn.Length > 0 ? Lang.F($"Your theme · based on {(Presets.All.FirstOrDefault(p => p.Id == theme.BasedOn)?.Name ?? Lang.T("a preset"))}") : Lang.T("Your theme")), "Text.Caption", 11.5)
                .With(x => { x.MaxHeight = 34; x.TextTrimming = TextTrimming.CharacterEllipsis; x.Margin = new Thickness(0, 3, 0, 0); }));
            sp.Children.Add(text);
            card.Child = sp;
            var pick = new Button { Content = card, Margin = new Thickness(6), Tag = theme.Id };
            pick.SetResourceReference(StyleProperty, "Button.Preview");
            pick.Click += (_, _) =>
            {
                var keyboard = pick.IsKeyboardFocusWithin;
                ThemeSpread.Change(() => { Hub.Theme.Use(theme.Id); Rebuild(); });
                if (keyboard)
                    SettingsSearch.Walk(this).OfType<Button>().FirstOrDefault(b => Equals(b.Tag, theme.Id))?.Focus();
            };
            card.MouseEnter += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "T.CardHover");
            card.MouseLeave += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "T.CardGlass");
            System.Windows.Automation.AutomationProperties.SetName(pick, (active ? Lang.F($"Theme {theme.Name}, selected") : Lang.F($"Theme {theme.Name}")));
            wrap.Children.Add(pick);
        }
        return wrap;
    }

    /// <summary>
    /// How a theme's glass is drawn on its small card: the frost scaled to the card (a full-screen blur of 44 is about
    /// 5 px on a 214 px card), the tint as strong as the theme's (with a floor so the lines stay readable), and a thick
    /// rim for liquid looks.
    /// </summary>
    internal static (double Blur, double Tint, double Rim) SwatchLook(GlassParams p) =>
        (Math.Clamp(p.Blur * 0.12, 0, 8), Math.Clamp(p.TintOpacity, 0.14, 1), p.Liquid > 0 ? 2.5 : 1);

    /// <summary>A small rendering of a theme: its gradient over the wallpaper, and a chip of its glass.</summary>
    private static Grid Swatch(Theme t)
    {
        var g = new Grid { Height = 96 };
        var clip = new RectangleGeometry(new Rect(0, 0, 214, 96), 15, 15);
        g.Clip = new CombinedGeometry(GeometryCombineMode.Intersect, clip, new RectangleGeometry(new Rect(0, 0, 214, 200)));
        var wall = Hub.Wallpaper.Backdrop(Monitors.Primary.Device);
        if (wall is not null) g.Children.Add(new Image { Source = wall, Stretch = Stretch.UniformToFill });
        var stops = t.Gradient.FromWallpaper || t.Gradient.Stops.Count < 2 ? Hub.Wallpaper.Palette.ToGradientStops() : t.Gradient.Stops;
        g.Children.Add(new Border { Background = ThemeEngine.BuildGradient(t.Gradient, stops, Math.Min(1, t.Gradient.Opacity + 0.25)) });
        var dark = t.Mode != ThemeMode.Light;
        var p = dark ? t.Dark : t.Light;
        var look = SwatchLook(p);
        var radius = Math.Min(16, t.CornerRadius * 0.6);
        var chip = new Border { Width = 110, Height = 46, CornerRadius = new CornerRadius(radius), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 0, 0, 14), BorderThickness = new Thickness(look.Rim) };
        chip.BorderBrush = look.Rim > 1
            ? new LinearGradientBrush(Colors.White.Alpha(0.85), Colors.White.Alpha(0.12), 70)   // the liquid looks' thick, lit rim
            : new SolidColorBrush(Colors.White.Alpha(0.25 + p.BorderIntensity * 0.35));
        // The glass itself: the wallpaper behind the chip, frosted as much as the theme frosts it, under its real tint.
        var body = new Grid { ClipToBounds = true };
        body.Clip = new RectangleGeometry(new Rect(0, 0, 110 - 2 * look.Rim, 46 - 2 * look.Rim), Math.Max(0, radius - look.Rim), Math.Max(0, radius - look.Rim));
        if (wall is not null)
        {
            var behind = new Image { Source = wall, Stretch = Stretch.UniformToFill, Width = 214, Height = 96, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-14 - look.Rim, -36 - look.Rim, 0, 0) };
            if (look.Blur > 0.5) behind.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = look.Blur, KernelType = System.Windows.Media.Effects.KernelType.Gaussian };
            body.Children.Add(new Canvas { ClipToBounds = false, Children = { behind } });
        }
        body.Children.Add(new Border { Background = new SolidColorBrush(ColorMath.Parse(p.Tint).Alpha(look.Tint)) });
        var accent = t.AccentFromWallpaper ? ColorMath.ForMode(Hub.Wallpaper.Palette.Accent, dark) : ColorMath.Parse(dark ? t.AccentDark : t.AccentLight);
        var inner = new StackPanel { Margin = new Thickness(10, 9, 10, 0) };
        var line = ThemeEngine.TextColour(dark ? t.TextDark : t.TextLight, dark, ColorMath.Parse(p.Tint), out var own);
        inner.Children.Add(new Border { Height = 5, Width = 54, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(own ? line : (dark ? Colors.White : Colors.Black).Alpha(0.7)), HorizontalAlignment = HorizontalAlignment.Left });
        inner.Children.Add(new Border { Height = 5, Width = 76, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(accent), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) });
        body.Children.Add(inner);
        chip.Child = body;
        g.Children.Add(chip);
        g.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(accent), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 14, 14) });
        return g;
    }
}

// =================================================================================================
public sealed class StudioPage : PageBase
{
    public override string Title => Lang.T("Liquid Glass Editor");
    public override string Subtitle => Lang.T("Shape the glass material itself. The preview uses your real wallpaper; the island and widgets update live as you drag.");

    private bool _editDark = Hub.Theme.IsDark;
    private StackPanel? _sliders;
    private Button? _undo, _redo;
    private TextBlock? _name;

    protected override void Build()
    {
        var layout = Ui.Grid("*,18,360", "auto");

        // ----- preview -----
        var left = new StackPanel();
        var stage = new PreviewStage { Height = 380 };
        var island = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var eq = new Equalizer { Margin = new Thickness(0, 0, 7, 0) };
        var status = Ui.Text(Lang.T("Focus"), "Text.Body", 12, FontWeights.SemiBold);
        island.Children.Add(eq);
        island.Children.Add(status);
        var pill = stage.AddGlass(0.32, 0.05, 0.36, 0.095, island, 19);
        var panel = new StackPanel { Margin = new Thickness(15), Width = 165 };
        panel.Children.Add(Ui.Text(Lang.T("Motion preview"), "Text.Title", 17));
        var message = Ui.Text(Lang.T("Try a focus session here."), "Text.Caption", 12);
        message.Margin = new Thickness(0, 4, 0, 12);
        panel.Children.Add(message);
        var progress = new ProgressBar { Maximum = 1, Height = 5 };
        System.Windows.Automation.AutomationProperties.SetName(progress, Lang.T("Preview progress"));
        panel.Children.Add(progress);
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var advance = new Button { FontSize = 12, Padding = new Thickness(12, 6, 12, 6) };
        advance.SetResourceReference(StyleProperty, "Button.Accent");
        var reset = new Button { Content = Lang.T("Reset"), FontSize = 12, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(8, 0, 0, 0) };
        chips.Children.Add(advance);
        chips.Children.Add(reset);
        panel.Children.Add(chips);
        var pane = stage.AddGlass(0.055, 0.24, 0.5, 0.51, new Viewbox { Child = panel, StretchDirection = StretchDirection.DownOnly });
        var widget = new StackPanel { Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center };
        var now = DateTime.Now;
        widget.Children.Add(Ui.Text(now.ToString("HH:mm"), "Text.Display", 34).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        widget.Children.Add(Ui.Text(Fmt.On(now, "ddd, d MMM"), "Text.Caption", 12).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        stage.AddGlass(0.6, 0.24, 0.34, 0.27, new Viewbox { Child = widget, StretchDirection = StretchDirection.DownOnly });
        var ring = new Grid { Margin = new Thickness(8) };
        var arc = new Ring { Thickness = 4 };
        var time = Ui.Text("", "Text.Sub", 13);
        System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        ring.Children.Add(arc);
        ring.Children.Add(new Viewbox { Margin = new Thickness(8), StretchDirection = StretchDirection.DownOnly, Child = time });
        var dial = stage.AddGlass(0.6, 0.56, 0.16, 0.26, ring);
        var step = Ui.IconButton(Glyph.Play, "Advance focus preview", () => advance.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), 32);
        stage.AddGlass(0.78, 0.56, 0.16, 0.26, step);
        // An isolated, interactive sample. Never start a real timer, change a profile or request audio.
        int phase = 0;
        void Preview(int next, bool animate = true)
        {
            phase = next;
            var running = next == 1;
            var done = next == 2;
            double value = done ? 1 : running ? 0.6 : 0;
            status.Text = done ? Lang.T("Complete") : running ? Lang.T("Focusing") : Lang.T("Focus");
            message.Text = done ? Lang.T("Session complete.") : running ? Lang.T("10 minutes left.") : Lang.T("Try a focus session here.");
            advance.Content = done ? Lang.T("Replay") : running ? Lang.T("Finish|be done") : Lang.T("Start");
            reset.IsEnabled = next != 0;
            step.Content = running ? Glyph.Check : Glyph.Play;
            time.Text = done ? "00:00" : running ? "10:00" : "25:00";
            eq.Set(running);
            var period = animate ? SurfaceTokens.Lift.Period : 0;
            Springs.To(arc, Ring.ValueProperty, value, period, Springs.Smooth);
            Springs.To(progress, ProgressBar.ValueProperty, value, period, Springs.Smooth);
            if (!animate) return;
            pill.Flare();
            pane.Flare();
            dial.Flare();
            Motion.Enter(status, 4, 220);
        }
        advance.Click += (_, _) => Preview(phase == 1 ? 2 : 1);
        reset.Click += (_, _) => Preview(0);
        Preview(0, false);
        var stageCard = new Border { CornerRadius = new CornerRadius(20), Child = stage, BorderThickness = new Thickness(1) };
        stageCard.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        stageCard.SizeChanged += (_, _) => stageCard.Clip = new RectangleGeometry(new Rect(0, 0, stageCard.ActualWidth, stageCard.ActualHeight), 20, 20);
        left.Children.Add(stageCard);

        // toolbar under the preview
        var bar = Ui.Grid("*,auto", "auto");
        bar.Margin = new Thickness(0, 14, 0, 0);
        var nameSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        nameSp.Children.Add(Ui.Text(Lang.T("EDITING"), "Text.Label"));
        _name = Ui.Text(Hub.Theme.Current.Shown, "Text.Sub", 15);
        nameSp.Children.Add(_name);
        bar.Children.Add(nameSp);
        _undo = Ui.IconButton(Glyph.Undo, "Undo (Ctrl+Z)", Undo);
        _redo = Ui.IconButton(Glyph.Redo, "Redo (Ctrl+Y)", Redo);
        var tools = Kit.Buttons(_undo, _redo,
            Kit.Btn("Reset", () => { if (Dialogs.Confirm("Reset to default?", "This returns the glass, colours and shape to the original built-in values. You can undo it.", "Reset")) { Hub.Theme.ResetToBase(); RefreshAll(); } }, Glyph.Refresh),
            Kit.Btn("Save as…", SaveAs, Glyph.Save),
            Kit.Btn("More", ShowMore, Glyph.More));
        bar.Children.Add(tools.At(0, 1));
        left.Children.Add(bar);
        left.Children.Add(Kit.Notice(Glyph.Info, "Edits are saved automatically",
            "Built-in themes are never changed — your first edit creates a custom copy you can rename, export or delete.", "T.Accent").With(n => n.Margin = new Thickness(0, 16, 0, 0)));
        layout.Children.Add(left);

        // ----- controls -----
        var right = new StackPanel();
        right.Children.Add(Kit.Segmented(new[] { Lang.T("Dark glass"), Lang.T("Light glass") }, _editDark ? 0 : 1, i => { _editDark = i == 0; BuildSliders(); }, "Edit dark or light glass")
            .With(s => s.Margin = new Thickness(0, 0, 0, 12)));
        _sliders = new StackPanel();
        right.Children.Add(_sliders);
        layout.Children.Add(right.At(0, 2));
        Children.Add(layout);
        BuildSliders();
    }

    private void BuildSliders()
    {
        if (_sliders is null) return;
        _sliders.Children.Clear();
        var g = _editDark ? Hub.Theme.Current.Dark : Hub.Theme.Current.Light;
        void E(Action<GlassParams> a) => Hub.Theme.Edit(t => a(_editDark ? t.Dark : t.Light));
        StackPanel S(string label, string hint, double min, double max, double val, Action<double> set, Func<double, string> fmt)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var head = Ui.Grid("*,auto");
            head.Children.Add(Ui.Text(Lang.T(label), "Text.Body", 13.5));
            sp.Children.Add(head);
            var slider = Kit.Slider(min, max, val, set, fmt, 260);
            Kit.NameFromLabel(slider, label, hint);
            sp.Children.Add(slider);
            sp.ToolTip = Lang.T(hint);
            return sp;
        }
        var tint = new ColorField(ColorMath.Parse(g.Tint), Lang.T("Glass tint"));
        tint.Changed += c => E(p => p.Tint = ColorMath.Hex(c));
        var material = new StackPanel();
        material.Children.Add(Kit.Row("Tint colour", null, tint, false));
        material.Children.Add(S("Tint strength", "How much colour fills the glass. Higher is more opaque and more readable.", 0.05, 1, g.TintOpacity, v => E(p => p.TintOpacity = v), v => $"{v * 100:0}%"));
        material.Children.Add(S("Blur", "How strongly the wallpaper behind the glass is diffused.", 0, 90, g.Blur, v => E(p => p.Blur = v), v => $"{v:0}"));
        material.Children.Add(S("Backdrop saturation", "Colour intensity of what shows through the glass.", 0.5, 2, g.BackdropSaturation, v => E(p => p.BackdropSaturation = v), v => $"{v * 100:0}%"));
        material.Children.Add(S("Refraction", "A subtle lens magnification of the backdrop.", 0, 0.2, g.Refraction, v => E(p => p.Refraction = v), v => $"{v * 100:0}%"));
        material.Children.Add(S("Liquid lens", "A thick, rounded rim that bends the wallpaper round the glass's edges and moves when the glass does. Off (0%) keeps the classic thin curved edge. Needs Curved glass edges on and a graphics card with pixel shader 3.0.", 0, 1, g.Liquid, v => E(p => p.Liquid = v), v => v < 0.01 ? Lang.T("Off") : $"{v * 100:0}%"));
        _sliders.Children.Add(Kit.Section("Material", null, material));

        var light = new StackPanel();
        light.Children.Add(S("Rim light", "The thin illuminated border around every glass edge.", 0, 1.2, g.BorderIntensity, v => E(p => p.BorderIntensity = v), v => $"{v * 100:0}%"));
        light.Children.Add(S("Specular highlight", "Soft light falling across the top of the glass.", 0, 1.2, g.HighlightIntensity, v => E(p => p.HighlightIntensity = v), v => $"{v * 100:0}%"));
        light.Children.Add(S("Accent glow", "A breath of accent colour pooled at the bottom of surfaces.", 0, 1, g.Glow, v => E(p => p.Glow = v), v => $"{v * 100:0}%"));
        light.Children.Add(S("Shadow depth", "How far surfaces float above the desktop.", 0, 1, g.ShadowIntensity, v => E(p => p.ShadowIntensity = v), v => $"{v * 100:0}%"));
        _sliders.Children.Add(Kit.Section("Light & depth", null, light));

        var t = Hub.Theme.Current;
        var shape = new StackPanel();
        shape.Children.Add(S("Corner radius", "", 0, 36, t.CornerRadius, v => Hub.Theme.Edit(x => x.CornerRadius = Math.Round(v)), v => $"{v:0} px"));
        shape.Children.Add(S("Wallpaper wash", "Strength of the wallpaper-coloured gradient inside glass.", 0, 1, t.Gradient.Opacity, v => Hub.Theme.Edit(x => x.Gradient.Opacity = v), v => $"{v * 100:0}%"));
        _sliders.Children.Add(Kit.Section("Shape & colour", null, shape));
        UpdateHistory();
    }

    private void RefreshAll()
    {
        if (_name is not null) _name.Text = Hub.Theme.Current.Shown;
        BuildSliders();
    }

    private void UpdateHistory()
    {
        if (_undo is not null) _undo.IsEnabled = Hub.Theme.CanUndo;
        if (_redo is not null) _redo.IsEnabled = Hub.Theme.CanRedo;
        if (_name is not null) _name.Text = Hub.Theme.Current.Shown;
    }

    protected override void OnEnter()
    {
        Live(() => Hub.Theme.HistoryChanged += UpdateHistory, () => Hub.Theme.HistoryChanged -= UpdateHistory);
        UpdateHistory();
    }

    private void Undo()
    {
        if (Hub.Theme.CanUndo) ThemeSpread.Change(() => { Hub.Theme.Undo(); RefreshAll(); }, closing: true);
    }

    private void Redo()
    {
        if (Hub.Theme.CanRedo) ThemeSpread.Change(() => { Hub.Theme.Redo(); RefreshAll(); });
    }

    public override void OnKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBox) return;
        if (e.Key == Key.Z) { Undo(); e.Handled = true; }
        else if (e.Key == Key.Y) { Redo(); e.Handled = true; }
    }

    private void SaveAs()
    {
        var name = Dialogs.Prompt("Save theme", "Name for the new theme.", Lang.F($"{Hub.Theme.Current.Name.Replace(" (custom)", "")} copy"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var t = Hub.Theme.SaveAsNew(Hub.Theme.Current, name);
        Hub.Theme.Use(t.Id);
        RefreshAll();
    }

    private void ShowMore()
    {
        var menu = new ContextMenu();
        MenuItem I(string h, Action a, bool enabled = true) { var m = new MenuItem { Header = h, IsEnabled = enabled }; m.Click += (_, _) => a(); return m; }
        var cur = Hub.Theme.Current;
        menu.Items.Add(I(Lang.T("Rename…"), () =>
        {
            if (Dialogs.Prompt("Rename theme", "New name.", cur.Name) is { Length: > 0 } n) { Hub.Theme.Edit(t => t.Name = n); RefreshAll(); }
        }, !cur.BuiltIn));
        menu.Items.Add(I(Lang.T("Duplicate"), () => { var t = Hub.Theme.SaveAsNew(cur, Lang.F($"{cur.Name.Replace(" (custom)", "")} copy")); Hub.Theme.Use(t.Id); RefreshAll(); }));
        menu.Items.Add(new Separator());
        menu.Items.Add(I(Lang.T("Export theme…"), () => ThemeIO.Export(cur)));
        menu.Items.Add(I(Lang.T("Import theme…"), () => { if (ThemeIO.Import() is { } t) { Hub.Theme.Use(t.Id); RefreshAll(); } }));
        menu.Items.Add(new Separator());
        menu.Items.Add(I(Lang.T("Delete this theme"), () =>
        {
            if (!Dialogs.Confirm("Delete theme?", Lang.F($"“{cur.Name}” will be removed. Built-in themes are not affected."), "Delete")) return;
            Hub.Theme.Delete(cur);
            Hub.Theme.Use(cur.BasedOn.Length > 0 ? cur.BasedOn : Presets.All[0].Id);
            RefreshAll();
        }, !cur.BuiltIn));
        menu.IsOpen = true;
    }
}

/// <summary>Theme import/export as plain JSON files (".glasstheme").</summary>
public static class ThemeIO
{
    public static void Export(Theme t)
    {
        var dlg = new SaveFileDialog { Title = Lang.T("Export theme"), FileName = string.Concat(t.Name.Split(Path.GetInvalidFileNameChars())) + ".glasstheme", Filter = Lang.T("WinOrbit theme") + "|*.glasstheme|JSON|*.json" };
        if (dlg.ShowDialog() != true) return;
        var copy = t.Clone();
        copy.BuiltIn = false;
        Json.WriteRequired(dlg.FileName, copy);
    }

    public static Theme? Import()
    {
        var dlg = new OpenFileDialog { Title = Lang.T("Import theme"), Filter = Lang.T("WinOrbit theme") + "|*.glasstheme;*.json" };
        if (dlg.ShowDialog() != true) return null;
        var t = Json.Import<Theme>(dlg.FileName);
        if (t is null || t.Dark is null || t.Light is null) { Dialogs.Message("Not a theme", "That file is not a valid WinOrbit theme."); return null; }
        // Sanitise: clamp every number, never trust imported values blindly.
        foreach (var g in new[] { t.Dark, t.Light })
        {
            g.TintOpacity = Math.Clamp(g.TintOpacity, 0.05, 1); g.Blur = Math.Clamp(g.Blur, 0, 90); g.BackdropSaturation = Math.Clamp(g.BackdropSaturation, 0.5, 2);
            g.BorderIntensity = Math.Clamp(g.BorderIntensity, 0, 1.2); g.HighlightIntensity = Math.Clamp(g.HighlightIntensity, 0, 1.2); g.Glow = Math.Clamp(g.Glow, 0, 1);
            g.ShadowIntensity = Math.Clamp(g.ShadowIntensity, 0, 1); g.Refraction = Math.Clamp(g.Refraction, 0, 0.2); g.Liquid = Math.Clamp(g.Liquid, 0, 1);
        }
        t.CornerRadius = Math.Clamp(t.CornerRadius, 0, 36); t.FontScale = Math.Clamp(t.FontScale, 0.85, 1.3); t.Animation = Math.Clamp(t.Animation, 0, 1.5);
        t.Gradient ??= new GradientDef();
        return Hub.Theme.SaveAsNew(t, string.IsNullOrWhiteSpace(t.Name) ? Lang.T("Imported theme") : t.Name);
    }
}
