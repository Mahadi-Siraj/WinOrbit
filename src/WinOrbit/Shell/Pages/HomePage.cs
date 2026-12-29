using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Rainmeter;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Shell.Pages;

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
        _time.Text = Fmt.Clock(now);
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
