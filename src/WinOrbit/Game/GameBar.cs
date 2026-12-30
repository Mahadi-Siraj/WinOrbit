using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Game;

/// <summary>
/// One reading on the game bar. Extra is a quieter second value (the GPU's temperature). Fraction is 0..1 for the small
/// meter under it, or -1 for none (the clock).
/// </summary>
internal readonly record struct GameStat(string Key, string Label, string Value, double Fraction, int Level, string Extra = "", int ExtraLevel = 0);

/// <summary>
/// The game bar: CPU, GPU and RAM load (and the GPU's temperature when its driver says) in a small pill in a corner
/// of the screen. It lets every click through and never takes focus, so a game can't lose input to it. It shows by
/// itself while a game fills the screen (if the user turns that on) or with its shortcut, and samples only while it
/// is showing. There is no frame rate: counting a game's frames needs a driver or a hook inside the game, which
/// WinOrbit never does.
/// </summary>
public sealed class GameBar
{
    private GameBarWindow? _window;
    private bool? _manual;          // null: follow the automatic rule; true/false: the shortcut's choice
    private bool _wasFullscreen;

    public bool Showing => _window is { IsVisible: true };

    public void Start()
    {
        Hub.Foreground.FullscreenChanged += Evaluate;
        Hub.Foreground.ForegroundChanged += Evaluate;
        Hub.Power.ScreenChanged += OnScreen;
        Hub.Shell.DisplayChanged += OnDisplay;
    }

    // A new resolution or scale raises neither foreground event, and the bar would keep its old place.
    private void OnDisplay() => Application.Current?.Dispatcher.BeginInvoke(() => { if (Showing) Evaluate(); });

    /// <summary>The shortcut: show it if it isn't showing, hide it if it is.</summary>
    public void Toggle()
    {
        _manual = !Showing;
        Evaluate();
    }

    /// <summary>Settings changed (corner, what it shows, the automatic switch).</summary>
    public void Apply()
    {
        _window?.Rebuild();
        Evaluate();
    }

    public void Stop()
    {
        Hub.Foreground.FullscreenChanged -= Evaluate;
        Hub.Foreground.ForegroundChanged -= Evaluate;
        Hub.Power.ScreenChanged -= OnScreen;
        Hub.Shell.DisplayChanged -= OnDisplay;
        _window?.Close();
        _window = null;
    }

    private void OnScreen() => Application.Current?.Dispatcher.BeginInvoke(() => _window?.OnScreen());

    private void Evaluate()
    {
        var fg = Hub.Foreground;
        _manual = AfterFullscreenChange(_manual, _wasFullscreen, fg.IsFullscreen);
        _wasFullscreen = fg.IsFullscreen;
        var show = ShouldShow(Hub.Settings.GameBar.AutoInGames, fg.IsFullscreen, fg.ProcessName, _manual);
        if (show)
        {
            _window ??= new GameBarWindow();
            _window.ShowOn(Monitors.Find(fg.IsFullscreen ? fg.FullscreenDevice : fg.ForegroundDevice));
        }
        else _window?.FadeOut();
    }

    // ----- decisions (unit tested) -----

    /// <summary>Whether the bar shows: the shortcut's choice when there is one, otherwise "in a full-screen game" if that's on.</summary>
    internal static bool ShouldShow(bool auto, bool fullscreen, string process, bool? manual) =>
        manual ?? (auto && fullscreen && LooksLikeGame(process));

    /// <summary>
    /// The shortcut's choice after the screen changes: hiding it in a game lasts until that game leaves full screen, so
    /// the next game shows it again, as after hiding it on the desktop. Showing it by hand lasts until it's hidden by hand.
    /// </summary>
    internal static bool? AfterFullscreenChange(bool? manual, bool wasFullscreen, bool fullscreen) =>
        manual == false && wasFullscreen != fullscreen ? null : manual;

    /// <summary>Full-screen apps that aren't games: browsers, video players and slide shows.</summary>
    internal static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc", "librewolf", "waterfox", "iexplore",
        "vlc", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64", "mpv", "potplayer", "potplayermini", "potplayermini64", "wmplayer",
        "video.ui", "microsoft.media.player", "kodi", "plex", "stremio", "netflix", "spotify",
        "powerpnt", "pptview", "keynote", "explorer", "applicationframehost", "photos", "microsoft.photos",
    };

    internal static bool LooksLikeGame(string process) => process.Length > 0 && !NotGames.Contains(process);

    /// <summary>0 normal, 1 busy, 2 at the limit.</summary>
    internal static int Level(double value, double busy, double limit) => value >= limit ? 2 : value >= busy ? 1 : 0;

    internal static List<GameStat> Stats(SystemSample s, GameBarSettings o, DateTime now, bool use24h)
    {
        var list = new List<GameStat> { new("cpu", "CPU", $"{Math.Round(s.Cpu):0}%", s.Cpu / 100, Level(s.Cpu, 80, 95)) };
        if (o.ShowGpu && s.Gpu is { } gpu)
        {
            var hasTemp = s.GpuTemp is > 0;
            list.Add(new("gpu", "GPU", $"{Math.Round(gpu):0}%", gpu / 100, Level(gpu, 90, 99),
                hasTemp ? $"{Math.Round(s.GpuTemp!.Value):0}°" : "", hasTemp ? Level(s.GpuTemp!.Value, 80, 88) : 0));
        }
        if (o.ShowRam && s.RamTotalGb > 0) list.Add(new("ram", "RAM", $"{Math.Round(s.Ram):0}%", s.Ram / 100, Level(s.Ram, 85, 95)));
        if (o.ShowClock) list.Add(new("clock", "", Fmt.Time(now, use24h), -1, 0));
        return list;
    }

    /// <summary>Top-left corner of the bar, in the screen's pixels: inside the given corner, a margin in from both edges.</summary>
    internal static (int X, int Y) Place(string corner, Native.RECT screen, int width, int height, int margin)
    {
        var right = corner.EndsWith("right", StringComparison.OrdinalIgnoreCase);
        var bottom = corner.StartsWith("bottom", StringComparison.OrdinalIgnoreCase);
        return (right ? screen.Right - margin - width : screen.Left + margin, bottom ? screen.Bottom - margin - height : screen.Top + margin);
    }

    public static readonly string[] Corners = { "top-left", "top-right", "bottom-left", "bottom-right" };
}

/// <summary>The bar itself: a glass pill of readings that lets every click through.</summary>
internal sealed class GameBarWindow : Window
{
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    private readonly Border _pill;
    private readonly Dictionary<string, (TextBlock Value, TextBlock Extra, Border Meter, FrameworkElement Box)> _cells = new();
    private IDisposable? _feed;
    private MonitorInfo? _mon;
    private IntPtr _hwnd;
    private bool _closing;

    public GameBarWindow()
    {
        Title = "WinOrbit game bar";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        IsHitTestVisible = false;
        Focusable = false;
        SetResourceReference(FontFamilyProperty, "F.Family");
        _pill = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(10), BorderThickness = new Thickness(1),
            Child = _row,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.35, Color = Colors.Black },
        };
        // A fullscreen game stops the live glass, so the bar is the theme's smoked tint: readable over any frame.
        _pill.SetResourceReference(Border.BackgroundProperty, "G.TintSmoked");
        _pill.SetResourceReference(Border.BorderBrushProperty, "G.Border");
        Content = _pill;
        System.Windows.Automation.AutomationProperties.SetName(this, Lang.T("Game bar"));
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Native.AddExStyle(_hwnd, Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
            ApplyCaptureRule();
        };
        SizeChanged += (_, _) => Reposition();
        Rebuild();
    }

    /// <summary>Lay out the readings the settings ask for (the values fill in with the next sample).</summary>
    public void Rebuild()
    {
        LayOut(Read(Hub.Monitor.Latest));
        Update(Hub.Monitor.Latest);
    }

    private static List<GameStat> Read(SystemSample s) => GameBar.Stats(s, Hub.Settings.GameBar, DateTime.Now, Hub.Settings.General.Use24Hour);

    private void LayOut(List<GameStat> stats)
    {
        _row.Children.Clear();
        _cells.Clear();
        foreach (var stat in stats)
        {
            if (_row.Children.Count > 0)
            {
                var sep = new Border { Width = 1, Margin = new Thickness(10, 3, 10, 3) };
                sep.SetResourceReference(Border.BackgroundProperty, "T.Divider");
                _row.Children.Add(sep);
            }
            var value = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            value.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
            System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            if (stat.Label.Length > 0)
            {
                var label = new TextBlock { Text = stat.Label, FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                label.SetResourceReference(TextBlock.ForegroundProperty, "T.Text3");
                top.Children.Add(label);
            }
            top.Children.Add(value);
            var extra = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Documents.Typography.SetNumeralAlignment(extra, FontNumeralAlignment.Tabular);
            top.Children.Add(extra);
            var track = new Border { Height = 2.5, CornerRadius = new CornerRadius(1.25) };
            track.SetResourceReference(Border.BackgroundProperty, "T.Track");
            var meter = new Border { Height = 2.5, CornerRadius = new CornerRadius(1.25), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            var meterHost = new Grid { Margin = new Thickness(0, 4, 0, 0), Visibility = stat.Fraction < 0 ? Visibility.Collapsed : Visibility.Visible };
            meterHost.Children.Add(track);
            meterHost.Children.Add(meter);
            var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MinWidth = stat.Key == "clock" ? 0 : stat.Extra.Length > 0 ? 86 : 62 };
            box.Children.Add(top);
            box.Children.Add(meterHost);
            _row.Children.Add(box);
            _cells[stat.Key] = (value, extra, meter, box);
        }
    }

    private void Update(SystemSample s)
    {
        var stats = Read(s);
        // The first reading may come after the bar was laid out: memory and graphics are only known from then on.
        if (!_cells.Keys.ToHashSet().SetEquals(stats.Select(x => x.Key))) LayOut(stats);
        foreach (var stat in stats)
        {
            var cell = _cells[stat.Key];
            cell.Value.Text = stat.Value;
            var ink = stat.Level switch { 2 => "T.Danger", 1 => "T.Warn", _ => "T.Text" };
            cell.Value.SetResourceReference(TextBlock.ForegroundProperty, ink);
            cell.Extra.Text = stat.Extra;
            cell.Extra.SetResourceReference(TextBlock.ForegroundProperty, stat.ExtraLevel switch { 2 => "T.Danger", 1 => "T.Warn", _ => "T.Text2" });
            if (stat.Fraction >= 0)
            {
                cell.Meter.SetResourceReference(Border.BackgroundProperty, stat.Level == 0 ? "T.Accent" : ink);
                var width = Math.Max(0, cell.Box.ActualWidth > 0 ? cell.Box.ActualWidth : cell.Box.MinWidth) * Math.Clamp(stat.Fraction, 0, 1);
                Springs.To(cell.Meter, WidthProperty, width, IsVisible ? 0.4 : 0, Springs.Smooth);
            }
        }
        // Some games put themselves on top again; stay above them without taking focus.
        if (_hwnd != IntPtr.Zero) Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    public void ShowOn(MonitorInfo mon)
    {
        if (_closing && IsVisible) Motion.To(this, OpacityProperty, 1, 120);   // wanted back while it faded
        _closing = false;
        _mon = mon;
        ApplyCaptureRule();
        Feed(true);
        if (!IsVisible)
        {
            Opacity = 0;
            Show();
            Reposition();
            Motion.To(this, OpacityProperty, 1, 220);
            var slide = new TranslateTransform(0, Hub.Settings.GameBar.Corner.StartsWith("bottom") ? 8 : -8);
            _pill.RenderTransform = slide;
            Springs.To(slide, TranslateTransform.YProperty, 0, 0.32, Springs.Snappy);
        }
        else Reposition();
    }

    /// <summary>It samples over a game, where everything else rests, but not for a dark screen.</summary>
    private void Feed(bool on)
    {
        if (on && Hub.Power.IsScreenShowing) _feed ??= Hub.Monitor.Subscribe(Update, evenWhenPaused: true);
        else { _feed?.Dispose(); _feed = null; }
    }

    internal void OnScreen() => Feed(IsVisible && !_closing);

    public void FadeOut()
    {
        if (!IsVisible || _closing) return;
        _closing = true;
        Feed(false);
        Motion.To(this, OpacityProperty, 0, 150, done: () => { if (_closing) Hide(); });
    }

    protected override void OnClosed(EventArgs e)
    {
        _feed?.Dispose();
        _feed = null;
        base.OnClosed(e);
    }

    private void ApplyCaptureRule()
    {
        if (_hwnd != IntPtr.Zero) Native.SetWindowDisplayAffinity(_hwnd, Hub.Settings.GameBar.InCaptures ? Native.WDA_NONE : Native.WDA_EXCLUDEFROMCAPTURE);
    }

    private void Reposition()
    {
        if (_mon is null || _hwnd == IntPtr.Zero || ActualWidth <= 0) return;
        var scale = _mon.Scale <= 0 ? 1 : _mon.Scale;
        // The window carries a 10 px shadow margin; keep the pill itself 14 px from the screen's edges.
        var (x, y) = GameBar.Place(Hub.Settings.GameBar.Corner, _mon.Bounds, (int)Math.Ceiling(ActualWidth * scale), (int)Math.Ceiling(ActualHeight * scale), (int)Math.Round(4 * scale));
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }
}
