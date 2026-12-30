using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The Dynamic Island: a topmost, non-activating layered window. The window itself never changes size;
/// the glass pill inside animates between its collapsed and expanded shapes, and fully transparent
/// pixels are click-through, so nothing outside the pill ever blocks the desktop.
/// </summary>
public partial class IslandWindow : Window
{
    /// <summary>The open island's size, from Settings › Dynamic Island › Size (kept within what every tab can lay out).</summary>
    private double ExpandedWidth => PanelSize(S.PanelWidth, S.PanelHeight).Width;
    private double ExpandedHeight => PanelSize(S.PanelWidth, S.PanelHeight).Height;
    private double ControlsHeight => ExpandedHeight + 76;   // a row of the Control Centre and its gap

    internal const double MinPanelWidth = 400, MaxPanelWidth = 720, MinPanelHeight = 250, MaxPanelHeight = 520;

    /// <summary>The chosen size kept in range (NaN or nonsense from an edited settings file falls back to standard).</summary>
    internal static (double Width, double Height) PanelSize(double width, double height) =>
        (double.IsFinite(width) ? Math.Clamp(Math.Round(width), MinPanelWidth, MaxPanelWidth) : 460,
         double.IsFinite(height) ? Math.Clamp(Math.Round(height), MinPanelHeight, MaxPanelHeight) : 290);

    /// <summary>The island window: big enough for the open panel (and Control Centre) plus room for its shadow and springs.</summary>
    internal static (double Width, double Height) WindowSize(double panelWidth, double panelHeight) =>
        (Math.Max(560, panelWidth + 100), Math.Max(420, panelHeight + 76 + 54));
    /// <summary>Capsule thickness (Island › Shape).</summary>
    private static double CollapsedHeight => IslandTuning.Get(S, "height");
    private static double CollapsedRadius => CollapsedHeight / 2;

    public static readonly string[] Shapes = { "Capsule", "Rounded", "Square", "Notch", "Drop" };
    public static readonly string[] Thicknesses = { "Slim", "Regular", "Tall" };

    /// <summary>
    /// The island's corners for a given "roundness" r (half the height for a capsule). Every shape keeps one
    /// number moving on the spring, so morphing between collapsed, card and panel works the same for all of them.
    /// </summary>
    internal static CornerRadius ShapeCorners(string shape, double r, string edge = "Top") => Orient(shape switch
    {
        "Rounded" => new CornerRadius(Math.Min(r, Math.Max(8, r * 0.5))),
        "Square" => new CornerRadius(Math.Min(r, Math.Max(5, r * 0.26))),
        "Notch" => new CornerRadius(0, 0, r * 0.8, r * 0.8),      // flush with the screen's edge, like a camera notch
        "Drop" => new CornerRadius(r * 0.36, r * 0.36, r, r),     // hangs like a drop: tighter at the edge, full round away from it
        _ => new CornerRadius(r),
    }, edge);

    /// <summary>The corners with Master mode's roundness, when that was moved.</summary>
    internal static CornerRadius CornersFor(IslandSettings s, double r, string edge)
    {
        if (!IslandTuning.Changed(s, "round")) return ShapeCorners(s.Shape, r, edge);
        r *= IslandTuning.Get(s, "round") / 100;
        return s.Shape is "Notch" or "Drop" ? ShapeCorners(s.Shape, r, edge) : new CornerRadius(r);
    }

    /// <summary>Corners are described for the top edge; turn them so the "edge side" faces the island's actual edge.</summary>
    internal static CornerRadius Orient(CornerRadius c, string edge) => edge switch
    {
        "Bottom" => new CornerRadius(c.BottomLeft, c.BottomRight, c.TopRight, c.TopLeft),   // flipped
        "Left" => new CornerRadius(c.TopRight, c.BottomRight, c.BottomLeft, c.TopLeft),     // turned a quarter anticlockwise
        "Right" => new CornerRadius(c.BottomLeft, c.TopLeft, c.TopRight, c.BottomRight),    // turned a quarter clockwise
        _ => c,
    };

    public static readonly string[] Edges = { "Top", "Bottom", "Left", "Right" };
    private static string Edge => Edges.Contains(S.Edge) ? S.Edge : "Top";
    private static bool SideEdge => Edge is "Left" or "Right";

    /// <summary>The direction pointing off the screen from the island's edge (used to tuck it away and drop it in).</summary>
    private static (int X, int Y) Outward => Edge switch { "Bottom" => (0, 1), "Left" => (-1, 0), "Right" => (1, 0), _ => (0, -1) };

    /// <summary>Where growth starts from: the middle of the side that touches the screen edge.</summary>
    private static Point EdgeOrigin => Edge switch { "Bottom" => new Point(0.5, 1), "Left" => new Point(0, 0.5), "Right" => new Point(1, 0.5), _ => new Point(0.5, 0) };

    internal static (HorizontalAlignment, VerticalAlignment) Seat(string edge) => edge switch
    {
        "Bottom" => (HorizontalAlignment.Center, VerticalAlignment.Bottom),
        "Left" => (HorizontalAlignment.Left, VerticalAlignment.Center),
        "Right" => (HorizontalAlignment.Right, VerticalAlignment.Center),
        _ => (HorizontalAlignment.Center, VerticalAlignment.Top),
    };

    /// <summary>Anchor the glass (and its glow) to the chosen edge, so it grows away from that edge.</summary>
    private void ApplyEdge()
    {
        var (h, v) = Seat(Edge);
        foreach (var el in new FrameworkElement[] { Pill, PillGlow }) { el.HorizontalAlignment = h; el.VerticalAlignment = v; el.RenderTransformOrigin = EdgeOrigin; }
        // The panel and cards stay put against the edge while the glass grows out from it, rather than sliding.
        Expanded.VerticalAlignment = v;
        Expanded.HorizontalAlignment = h;
        Card.HorizontalAlignment = h;
    }

    /// <summary>Move the glass off the screen edge by <paramref name="distance"/> (0 = home) on a spring or a timed ease.</summary>
    private void ShiftOut(double distance, bool spring, double response = 0.46, double damping = 0.62)
    {
        var (ux, uy) = Outward;
        if (spring)
        {
            Springs.To(PillShift, TranslateTransform.XProperty, ux * distance, response, damping);
            Springs.To(PillShift, TranslateTransform.YProperty, uy * distance, response, damping);
        }
        else
        {
            Motion.To(PillShift, TranslateTransform.XProperty, ux * distance, 300, Motion.EaseInOut);
            Motion.To(PillShift, TranslateTransform.YProperty, uy * distance, 300, Motion.EaseInOut);
        }
    }

    /// <summary>Start just off the edge, ready to drop in.</summary>
    private void PlaceOut(double distance)
    {
        var (ux, uy) = Outward;
        PillShift.X = ux * distance;
        PillShift.Y = uy * distance;
    }

    private void ApplyCorners()
    {
        var c = CornersFor(S, Math.Max(0, Radius), Edge);
        Pill.CornerRadius = c; PillRim.CornerRadius = c; PillGlow.CornerRadius = c;
        ArtWashA.CornerRadius = c; ArtWashB.CornerRadius = c; PillFrost.CornerRadius = c;
        if (PillDay.Child is DayRing day) day.Corners = c;
        if (PillWeather.Awake) PillWeather.Corners(c);
    }
    /// <summary>The motion chosen in settings (Calm or Lively); read fresh so a change applies to the next movement.</summary>
    private static IslandFeel Feel => IslandTuning.Feel(S);
    private static double Lift => 1 + IslandTuning.Get(S, "lift") / 100;

    /// <summary>
    /// A short blur on content that is coming or going is worth it on the graphics card; drawn on the CPU (Low memory
    /// mode, Remote Desktop, old cards) a blur over the whole panel costs more than it gives, so content only fades.
    /// </summary>
    private bool BlurAffordable => PcFit.Level != Effort.Light && RenderCapability.Tier >> 16 >= 2 && !LiquidGlassEffect.SoftwareRendered(this);

    /// <summary>
    /// The capsule's own motion, shared by every change of size so the island always moves the same way: grows
    /// with a hint of overshoot, shrinks without any (a capsule that dips below its size looks unsure of itself).
    /// </summary>
    internal static class Shape
    {
        // Close 0.9 rather than 1: a fully damped spring crawls over its last few pixels (half a second for the
        // panel), while 0.9 lands in about half the time with an overshoot under half a pixel.
        public const double Response = 0.4, Open = 0.8, Close = 0.9, Fit = 0.88, CloseResponse = 0.36;
    }

    /// <summary>The Day tab is taller, the Control Centre as tall as its rows; the others share one height.</summary>
    private double HeightFor(string tab) => tab switch
    {
        "controls" when !_editingControls && !_mixerOpen && !_editingTabs && _layout.Count > 0 => ControlsPanel(ControlsHeight, ExpandedWidth, ControlLayout.RowsUsed(_layout), S.ControlLabels),
        "controls" or "day" => ControlsHeight,
        _ => ExpandedHeight,
    };

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(double), typeof(IslandWindow),
        new PropertyMetadata(19.0, (d, _) => ((IslandWindow)d).ApplyCorners()));
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    public string Device { get; }

    private static IslandSettings S => Hub.Settings.Island;
    private IntPtr _hwnd;
    private bool _expanded, _pinned, _interactive, _autoHidden, _dragging, _pressed, _loadingUi, _closing;
    private string _tab = "media";
    private Point _pressPoint;
    private double _pressOffsetX, _pressOffsetY;
    private string _edgeAtPress = "Top";
    private IDisposable? _monitorSub;
    private readonly DispatcherTimer _clock, _collapseTimer, _mediaTick, _hoverPoll, _peekTimer, _hoverIntent;
    private DateTime _leftAt = DateTime.MinValue;
    private readonly Dictionary<string, (TextBlock Value, TextBlock Detail, Sparkline? Spark, ProgressBar? Bar)> _tiles = new();
    private readonly DownloadWatcher _downloads;

    public IslandWindow(string device, DownloadWatcher downloads)
    {
        Device = device;
        _downloads = downloads;
        InitializeComponent();
        // The window grows with Settings › Island layout › Open size: place it again once Windows has the new size.
        SizeChanged += (_, _) => Place();
        Pill.Height = CollapsedHeight;
        Compact.Height = CollapsedHeight;
        Radius = CollapsedRadius;
        ApplyCorners();
        foreach (var e in new UIElement[] { PillGlow, Bridge, Satellite }) e.IsVisibleChanged += (_, _) =>
        {
            Satellite.SomethingBehind = PillGlow.IsVisible || Bridge.IsVisible;
            Pill.SomethingBehind = Satellite.SomethingBehind || Satellite.IsVisible;   // the bubble's shadow reaches under it
        };

        _clock = new DispatcherTimer(DispatcherPriority.Background);
        _clock.Tick += (_, _) => { UpdateClock(); AlignClock(); };
        _collapseTimer = new DispatcherTimer();
        _collapseTimer.Tick += (_, _) => { _collapseTimer.Stop(); if (!BusyInside) Collapse(); else ArmCollapse(); };
        _mediaTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _mediaTick.Tick += (_, _) => UpdateMediaProgress();
        _hoverPoll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(220) };
        _hoverPoll.Tick += (_, _) => { PollAutoHide(); Pace.Keep(_hoverPoll, 220); };
        _peekTimer = new DispatcherTimer();
        _peekTimer.Tick += (_, _) => { _peekTimer.Stop(); CPeek.Visibility = Visibility.Collapsed; CNormal.Visibility = Visibility.Visible; Pop(CNormal, 0.9); RefreshCompact(); PayOwedSoon(); };
        _hoverIntent = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _hoverIntent.Tick += (_, _) => { _hoverIntent.Stop(); if (HoverOpens(S.ExpandOnHover, Pill.IsMouseOver && !CWait.IsMouseOver, _expanded, CardInteractive)) Expand(false); };

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        Deactivated += (_, _) => { if (_interactive && _expanded && !_pinned && _dayMenu is null && !_closing) Collapse(); };
        PreviewKeyDown += OnKey;

        Pill.MouseLeftButtonDown += OnPillDown;
        Pill.MouseMove += OnPillMove;
        Pill.MouseLeftButtonUp += OnPillUp;
        Pill.MouseEnter += (_, _) => { _collapseTimer.Stop(); if (S.ExpandOnHover && !_expanded) { _hoverIntent.Stop(); _hoverIntent.Start(); } };
        Pill.MouseLeave += (_, _) => { _leftAt = DateTime.UtcNow; ArmCollapse(true); };
        Pill.PreviewMouseMove += (_, e) =>
        {
            Poke();
            if (Pill.ActualWidth < 1) return;
            var p = e.GetPosition(Pill);
            var c = new Point(p.X / Pill.ActualWidth, p.Y / Pill.ActualHeight);
            PillSheenBrush.Center = c; PillSheenBrush.GradientOrigin = c;
            // Narrower light on the compact pill, a broader glow over the open panel.
            PillSheenBrush.RadiusX = _expanded ? 0.42 : 0.3; PillSheenBrush.RadiusY = _expanded ? 0.5 : 1.2;
        };
        Pill.MouseEnter += (_, _) => Motion.To(PillSheen, OpacityProperty, 1, 220);
        Pill.MouseLeave += (_, _) => Motion.To(PillSheen, OpacityProperty, 0, 320);
        // Liquid response to touch: the capsule lifts a little under the pointer, sinks a few pixels when pressed
        // (while the light under the finger tightens and brightens) and springs back past its size on release.
        // Only the compact pill reacts; the open panel stays still to be worked in.
        Pill.MouseEnter += (_, _) => { if (!_expanded) { SetPillScale(Lift, 0.32, 0.62); PillWeather.Stir(0.35); } };
        Pill.MouseLeave += (_, _) => { if (!_expanded) SetPillScale(1, 0.4, 0.6); };
        Pill.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (_expanded) return;
            SetPillScale(Physics.PressScale(SideEdge ? Pill.ActualHeight : Pill.ActualWidth, 5), 0.16, 1);
            PillSheenBrush.RadiusX = 0.22; PillSheenBrush.RadiusY = 0.9;
            Pill.Press(_glassPressed = true);
        };
        Pill.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (_glassPressed) Pill.Press(_glassPressed = false);
            PillSheenBrush.RadiusX = _expanded ? 0.42 : 0.3; PillSheenBrush.RadiusY = _expanded ? 0.5 : 1.2;
            if (!_expanded) SetPillScale(Pill.IsMouseOver ? Lift : 1, 0.36, Feel.TapDamping);
        };
        Pill.LostMouseCapture += OnHoldLost;
        Pill.LostMouseCapture += (_, _) => { if (_glassPressed) Pill.Press(_glassPressed = false); if (!_expanded && !Pill.IsMouseOver) SetPillScale(1); };
        Pill.PreviewMouseDown += (_, _) => Poke();
        Pill.PreviewMouseWheel += (_, _) => Poke();
        PreviewKeyDown += (_, _) => Poke();
        Pill.MouseWheel += OnWheel;
        Pill.MouseEnter += (_, _) => _wheelGuard.Arrive(Environment.TickCount64);
        Pill.MouseDown += OnMiddle;
        Pill.MouseRightButtonUp += (_, e) => { if (!_expanded) { ShowMenu(); e.Handled = true; } };
    }

    // ------------------------------------------------------------------ lifecycle
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        WindowFx.MakeOverlay(this);
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Never take focus on a click unless the user asked for keyboard interaction.
        if (msg == Native.WM_MOUSEACTIVATE && !_interactive) { handled = true; return new IntPtr(Native.MA_NOACTIVATE); }
        // WPF has no sideways-wheel event; the high word of wParam is the signed scroll amount.
        if (msg == Native.WM_MOUSEHWHEEL && OnSideScroll((short)((wParam.ToInt64() >> 16) & 0xFFFF))) { handled = true; return IntPtr.Zero; }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Once start-up has settled, draw the hidden panel and card for a single frame at zero opacity, so WPF builds
    /// their visuals now rather than during the first open (which otherwise stalls one frame for ~90 ms).
    /// </summary>
    private void WarmUp()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () =>
        {
            await Task.Delay(3500);   // after the entrance animation, never during it
            if (_expanded || _card || !IsLoaded) { SettleWaiting(); return; }
            Expanded.IsHitTestVisible = false;
            Expanded.Opacity = 0; Card.Opacity = 0;
            Expanded.Visibility = Visibility.Visible; Card.Visibility = Visibility.Visible;
            await Task.Delay(120);   // a few frames
            if (!_expanded) Expanded.Visibility = Visibility.Hidden;
            if (!_card) Card.Visibility = Visibility.Collapsed;
            Expanded.IsHitTestVisible = true;
            SettleWaiting();
        });
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        BuildSystemTiles();
        BuildShortcuts();
        BuildFocusModes();
        HookTabEdit();
        Hub.Media.Changed += OnMediaChanged;
        Hub.Media.TrackChanged += OnTrackChanged;
        Hub.Timers.Changed += OnTimerChanged;
        Hub.Timers.Completed += OnTimerCompleted;
        InitDay();
        InitWaiting();
        Hub.Foreground.FullscreenChanged += ApplyVisibility;
        MusicMode.CoveredChanged += ApplyVisibility;
        Hub.Foreground.ForegroundChanged += ApplyVisibility;
        Hub.Foreground.Looked += LookForWindows;
        Hub.Theme.Applied += OnThemeApplied;
        _downloads.Changed += OnDownloadsChanged;
        InitLive();
        InitCalendar();
        ApplySettings();
        UpdateClock();
        AlignClock();
        WarmUp();
        if (!Motion.Still)
        {
            Pill.Opacity = 0;
            PlaceOut(30);
            // Drop in once start-up work (widgets, wallpaper, devices) has finished, so the entrance runs on a free thread.
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                Springs.To(Pill, OpacityProperty, Math.Clamp(S.Opacity, 0.3, 1), 0.38, Springs.Smooth);
                if (_autoHidden) return;   // tucked away before it got to come in
                Springs.To(PillShift, TranslateTransform.XProperty, 0, Feel.OpenResponse, Feel.OpenDamping);
                Springs.To(PillShift, TranslateTransform.YProperty, 0, Feel.OpenResponse, Feel.OpenDamping);
            });
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closing = true;
        _expanded = false;
        _carry?.Run(false);
        _seat?.Close();
        _heldCard?.Close();
        UpdateUsageLife();
        foreach (var t in new[] { _clock, _collapseTimer, _mediaTick, _hoverPoll, _peekTimer, _hoverIntent }) t.Stop();
        _monitorSub?.Dispose();
        ReleaseWallpaperThumbs();
        _wpUndoTimer?.Stop();
        Hub.Media.Changed -= OnMediaChanged;
        Hub.Media.TrackChanged -= OnTrackChanged;
        Hub.Timers.Changed -= OnTimerChanged;
        Hub.Timers.Completed -= OnTimerCompleted;
        CleanupDay();
        Hub.Foreground.FullscreenChanged -= ApplyVisibility;
        MusicMode.CoveredChanged -= ApplyVisibility;
        Hub.Foreground.ForegroundChanged -= ApplyVisibility;
        Hub.Foreground.Looked -= LookForWindows;
        Hub.Theme.Applied -= OnThemeApplied;
        _downloads.Changed -= OnDownloadsChanged;
        CleanupLive();
    }

    private void OnThemeApplied() { ApplyMaterial(); UpdateSky(); RetintQuick(); TintFromArt(); UpdateArtWash(); UpdateEqualizerDrive(); }

    /// <summary>Re-read settings: scale, material, position, visible items, tabs.</summary>
    public void ApplySettings()
    {
        var scale = Math.Clamp(S.Scale, 0.8, 1.4);
        RootScale.ScaleX = RootScale.ScaleY = scale;
        var (ww, wh) = WindowSize(ExpandedWidth, ExpandedHeight);
        Width = ww * scale;
        Height = wh * scale;
        Expanded.Width = ExpandedWidth - 28;
        FitTabsToSize();
        var moved = !(_before ?? _layout).SequenceEqual(ControlLayout.Read(S.ControlLayout, S.ControlTiles));
        if (_builtLabels is { } built && (moved || built != S.ControlLabels || _builtSize != (ExpandedWidth, ControlsHeight)))
        {
            // Another profile, or Settings, laid it out anew: what could be undone here belongs to the old one.
            if (moved) { _undoControls.Clear(); CloseControlEdit(keep: false); }
            BuildShortcuts();
            if (_expanded && _tab == "controls") RefreshControls();
        }
        var was = _tab;
        BuildTabs();
        if (_expanded)
        {
            if (_tab != was && !_editingTabs) ShowTab(_tab);   // the open one was switched off
            // Resizing from Settings while the island is open: it grows or shrinks to the new size in place.
            Expanded.Height = HeightFor(_tab) - 24;
            Springs.To(Pill, WidthProperty, ExpandedWidth, Feel.FitResponse, Feel.FitDamping);
            Springs.To(Pill, HeightProperty, HeightFor(_tab), Feel.FitResponse, Feel.FitDamping);
            Springs.To(this, RadiusProperty, IslandTuning.PanelRadius(S), Feel.FitResponse, Feel.FitDamping);
        }
        ApplyShape();
        ApplyMaterial();
        RefreshCompact();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Place);
        LookForWindows();
        ArmAutoHide();
        _hoverIntent.Interval = TimeSpan.FromMilliseconds(Math.Clamp(S.HoverDelayMs, 0, 1500));
        UpdateMonitorSubscription();
        ApplyVisibility();
        UpdatePrivacyDot();
        UpdateSky();
    }

    /// <summary>Shape and thickness changes morph live on the same springs, so you see the new shape take form.</summary>
    private void ApplyShape()
    {
        EndSatellite(true);
        ApplyEdge();
        var m = S.Shape == "Notch" ? 0 : 1;   // a notch sits flush against its edge
        Pill.Margin = Edge switch { "Bottom" => new Thickness(0, 0, 0, m), "Left" => new Thickness(m, 0, 0, 0), "Right" => new Thickness(0, 0, m, 0), _ => new Thickness(0, m, 0, 0) };
        PillGlow.Margin = Pill.Margin;
        Compact.Height = CollapsedHeight;
        ApplyCorners();
        Pill.UpdateShadowClip();
        if (_expanded || _card) return;
        if (_autoHidden) Tuck(Pill.ActualWidth);   // the edge, the distance or the thickness may be new: hide behind the edge as it is now
        Springs.To(Pill, HeightProperty, CollapsedHeight, Feel.FitResponse, Feel.FitDamping);
        Springs.To(this, RadiusProperty, CollapsedRadius, Feel.FitResponse, Feel.FitDamping);
    }

    private void ApplyMaterial()
    {
        Springs.To(Pill, OpacityProperty, Math.Clamp(S.Opacity, 0.3, 1), 0);
        Pill.UseMaterial(S.Material);
        Pill.ShadowSize = IslandTuning.Get(S, "shadow");
        MatchLook(Pill);
        ApplyRim();
    }

    /// <summary>
    /// Black: true black with one fine light edge and nothing else (no wallpaper colour, glow or highlight), and
    /// always light text, in light mode too. The other materials keep the theme's own look.
    /// </summary>
    private void MatchLook(GlassSurface g)
    {
        var black = GlassSurface.Material(S.Material) == "Black";
        if (!ReferenceEquals(g, Pill)) g.UseMaterial(S.Material);
        var merged = g.Resources.MergedDictionaries;
        if (black && !merged.Contains(BlackInk)) merged.Add(BlackInk);
        else if (!black) merged.Remove(BlackInk);
    }

    /// <summary>The dark-mode colours for content on the Black material, whatever the app's own mode.</summary>
    private static readonly ResourceDictionary BlackInk = MakeBlackInk();

    private static ResourceDictionary MakeBlackInk()
    {
        var d = new ResourceDictionary();
        void B(string key, byte a, byte v = 0xFF) { var b = new SolidColorBrush(Color.FromArgb(a, v, v, v)); b.Freeze(); d[key] = b; }
        B("T.Text", 0xFF, 0xF5);
        B("T.Text2", 0xB3, 0xF5);
        B("T.Text3", 0x75, 0xF5);
        B("T.Card", 0x0E);
        B("T.CardHover", 0x18);
        B("T.Input", 0x12);
        B("T.Stroke", 0x17);
        B("T.StrokeStrong", 0x2E);
        B("T.Divider", 0x12);
        B("T.Track", 0x24);
        B("T.Cell", 0x1C);
        B("T.CellRim", 0x1A);
        B("T.CellText2", 0xB3, 0xF5);
        B("G.Border", 0x24);   // the one fine light edge
        B("G.Stroke", 0x00);   // no dark outline: black needs no extra contrast line
        return d;
    }

    /// <summary>Coloured rim presets. "Glass" keeps the material's own illuminated edge.</summary>
    public static readonly (string Id, string Name, string[] Colors)[] Rims =
    {
        ("Glass", "Glass", Array.Empty<string>()),
        ("Accent", "Accent", Array.Empty<string>()),
        ("Prism", "Prism", new[] { "#FFB340", "#FF4F8B", "#A35BFF", "#3E8BFF" }),
        ("Aurora", "Aurora", new[] { "#34D399", "#22D3EE", "#6366F1" }),
        ("Sunset", "Sunset", new[] { "#FB923C", "#F43F5E", "#C026D3" }),
        ("Ocean", "Ocean", new[] { "#22D3EE", "#3B82F6", "#1E40AF" }),
        ("Mono", "Mono", new[] { "#F4F4F5", "#71717A" }),
        ("Day", "Day", Array.Empty<string>()),       // a line round the island that fills as the day passes
        ("Album", "Album", Array.Empty<string>()),   // the playing song's artwork colours; the accent when nothing plays
    };

    private void ApplyRim()
    {
        BreatheRim(AgentsWaiting);
        if (AgentsWaiting || _agentDoneFlash)
        {
            // A coding session is waiting for your answer: an orange rim and glow until it moves on, whatever rim is
            // chosen. A session that just finished: green for a moment.
            var wait = new SolidColorBrush(AgentsWaiting ? AgentWaiting : AgentOk);
            wait.Freeze();
            PillRim.BorderBrush = PillGlow.BorderBrush = wait;
            PillGlow.Opacity = WaitGlow;   // whatever brightness the chosen rim's halo has
            PillRim.Visibility = Visibility.Visible;
            ShowHalo(true);
            PillDay.Visibility = Visibility.Collapsed;
            return;
        }
        var rim = Rims.FirstOrDefault(r => r.Id == S.Rim);
        PillDay.Visibility = rim.Id == "Day" ? Visibility.Visible : Visibility.Collapsed;
        if (rim.Id is null or "Glass") { PillRim.Visibility = Visibility.Collapsed; ShowHalo(false); return; }
        Color[] colors;
        if (rim.Id == "Album" && _artPalette is { } art)
            colors = new[] { WinOrbit.Wallpaper.ColorMath.ForMode(art.Accent, true), WinOrbit.Wallpaper.ColorMath.ForMode(art.Secondary, true), art.Dominant };
        else if (rim.Id is "Accent" or "Album" or "Day")
        {
            var accent = AccentColor();
            colors = new[] { WinOrbit.Wallpaper.ColorMath.Lerp(accent, Colors.White, 0.35), accent, WinOrbit.Wallpaper.ColorMath.Lerp(accent, Colors.Black, 0.25) };
        }
        else colors = rim.Colors.Select(c => (Color)ColorConverter.ConvertFromString(c)).ToArray();
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        for (var i = 0; i < colors.Length; i++) brush.GradientStops.Add(new GradientStop(colors[i], colors.Length == 1 ? 0 : (double)i / (colors.Length - 1)));
        brush.Freeze();
        PillRim.BorderBrush = brush;
        PillRim.BorderThickness = new Thickness(IslandTuning.Get(S, "rim"));
        PillRim.Visibility = rim.Id == "Day" ? Visibility.Collapsed : Visibility.Visible;
        if (rim.Id == "Day")
        {
            PillDay.Child ??= new DayRing();
            TellRing(DateTime.Now);
        }
        if (PillGlow.Effect is System.Windows.Media.Effects.BlurEffect halo) halo.Radius = IslandTuning.Get(S, "halo");
        PillGlow.Opacity = IslandTuning.Get(S, "haloLight") / 100;
        PillGlow.BorderBrush = brush;
        ShowHalo(S.RimGlow);
    }

    private void ShowHalo(bool on)
    {
        PillGlow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Rim › Day: the line follows the clock, or the timer while one runs.</summary>
    private void TellRing(DateTime now)
    {
        if (PillDay.Visibility != Visibility.Visible || PillDay.Child is not DayRing ring) return;
        var (share, timer) = DayRing.Tells(now.TimeOfDay, Hub.Timers);
        ring.Look(Edge, S.Shape == "Notch", IslandTuning.Get(S, "rim"), timer ? OwnColour("timer") : AccentColor());
        ring.Corners = Pill.CornerRadius;
        ring.Tell(share);
    }

    /// <summary>
    /// Place the window so the pill sits at the middle of its edge plus the user's offsets: along the edge from its
    /// centre, and away from the edge. The bottom edge and the sides keep clear of the taskbar.
    /// </summary>
    public void Place()
    {
        if (_hwnd == IntPtr.Zero) return;
        var mon = Monitors.Find(Device);
        if (!Native.GetWindowRect(_hwnd, out var r)) return;
        var (x, y) = WindowSpot(Edge, Where, S.Shape == "Notch", mon.Bounds, mon.Work, mon.Scale, r.Width, r.Height);
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        Pill.UpdateBackdrop();
    }

    /// <summary>Where the island window goes for an edge (pure, so every edge can be tested).</summary>
    internal static (int X, int Y) WindowSpot(string edge, (double Along, double Away) offset, bool flush, Native.RECT bounds, Native.RECT work, double scale, int width, int height)
    {
        var side = edge is "Left" or "Right";
        var half = AlongLimit(edge, bounds, scale) * scale;
        var along = (int)Math.Clamp(offset.Along * scale, -half, half);
        // A notch sits flush against its edge; the other shapes float at the chosen distance.
        // Slightly negative only while the island is pulled into its edge and springing back (see Carry).
        var away = flush ? 0 : (int)Math.Clamp(offset.Away * scale, -16 * scale, (side ? bounds.Width : bounds.Height) / 3.0);
        var cx = bounds.Left + (bounds.Width - width) / 2 + along;
        var cy = bounds.Top + (bounds.Height - height) / 2 + along;
        return edge switch
        {
            "Bottom" => (cx, work.Bottom - height - away),
            "Left" => (work.Left + away, cy),
            "Right" => (work.Right - width - away, cy),
            _ => (cx, bounds.Top + away),
        };
    }

    /// <summary>The capsule's place in screen pixels, wherever it is at the moment (width and height in pixels too).</summary>
    internal static Native.RECT SpotOf(string edge, (double Along, double Away) offset, bool flush, Native.RECT bounds, Native.RECT work, double scale, int width, int height)
    {
        var (x, y) = WindowSpot(edge, offset, flush, bounds, work, scale, width, height);
        return new Native.RECT { Left = x, Top = y, Right = x + width, Bottom = y + height };
    }

    internal bool IsOpen => _expanded;

    /// <summary>Where One Lap starts and ends: where this island belongs, also while it is still on its way there.</summary>
    internal LapStart LapFrom()
    {
        var mon = Monitors.Find(Device);
        return new(mon, LapPath.For(Edge, Offset(), S.Shape == "Notch", new Size(IslandTuning.Get(S, "width"), CollapsedHeight), Math.Clamp(S.Scale, 0.8, 1.4), mon.Bounds, mon.Work, mon.Scale), _hwnd);
    }

    private (double X, double Y) Offset() => OffsetOn(S, Device);

    /// <summary>The offsets in force on a display: with an island on every display, the ones it was dragged to there.</summary>
    internal static (double X, double Y) OffsetOn(IslandSettings s, string device)
        => s.Monitor == "all" && s.PerMonitorOffset.TryGetValue(device, out var o) && o is { Length: 2 } ? (o[0], o[1]) : (s.OffsetX, s.OffsetY);

    /// <summary>Sets one offset (or both) for every island there is. The one left out stays as it is on each display.</summary>
    internal static void OffsetAll(IslandSettings s, double? x = null, double? y = null)
    {
        s.OffsetX = x ?? s.OffsetX;
        s.OffsetY = y ?? s.OffsetY;
        if (s.Monitor != "all") return;
        foreach (var o in s.PerMonitorOffset.Values)
            if (o is { Length: 2 }) (o[0], o[1]) = (x ?? o[0], y ?? o[1]);
    }

    private void SetOffset(double x, double y)
    {
        if (S.Monitor == "all") S.PerMonitorOffset[Device] = new[] { x, y };
        else { S.OffsetX = x; S.OffsetY = y; }
    }

    /// <summary>A card that came by itself stays away while the island rests; each is counted once, by the first screen's island.</summary>
    private bool Held(string what, bool count = true) => Hub.Island.Rest.Holds(what, count && IsFirst && !(what == "notification" && _expanded && _tab == "notifications"));
    private bool Counts => !_expanded && IsFirst;
    private bool IsFirst => Hub.Island.Windows is [var first, ..] && first == this;

    internal void ApplyVisibility()
    {
        var fg = Hub.Foreground;
        var single = Monitors.All().Count == 1;
        var hide = Hub.Island.Rest.Away || ShouldHide(S, fg.ProcessName,
            fullscreenHere: fg.IsFullscreen && (fg.FullscreenDevice == Device || single) || MusicMode.CoveredDevice == Device,
            inFrontHere: !fg.DesktopForeground && (fg.ForegroundDevice == Device || single));
        if (hide && IsVisible) { if (_expanded) Collapse(true); EndSatellite(true); Hide(); UpdateEqualizerDrive(); }
        else if (!hide && !IsVisible && !_closing)
        {
            Show();
            Place();
            UpdatePrivacyDot();   // and with it everything else in the capsule: the side bubble went when it hid
            if (!Motion.Still && !_autoHidden)   // an auto-hidden island stays tucked away until the pointer calls it
            {
                // Comes back the way it first arrived: dropping in from its edge with a little bounce.
                Springs.To(Pill, OpacityProperty, 0, 0);
                PlaceOut(24);
                Springs.To(Pill, OpacityProperty, Math.Clamp(S.Opacity, 0.3, 1), 0.26, Springs.Smooth);
                ShiftOut(0, true, 0.42, 0.66);
            }
        }
    }

    /// <summary>
    /// Whether the island steps aside. Apps on the "keep showing" list win over fullscreen hiding; apps on the
    /// "always hide" list hide it whenever they're in front on its screen, fullscreen or not.
    /// </summary>
    internal static bool ShouldHide(IslandSettings s, string process, bool fullscreenHere, bool inFrontHere)
    {
        static string Norm(string p) => (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p[..^4] : p).Trim();
        bool On(List<string> list) => process.Length > 0 && list.Any(a => string.Equals(Norm(a), Norm(process), StringComparison.OrdinalIgnoreCase));
        if (inFrontHere && On(s.HideForApps)) return true;
        return s.HideInFullscreen && fullscreenHere && !On(s.ShowOverFullscreenApps);
    }

    // ------------------------------------------------------------------ collapsed content
    private void AlignClock()
    {
        // Wake exactly on the next minute boundary instead of ticking every second.
        _clock.Interval = UntilNextMinute(DateTime.Now);
        _clock.Start();
    }

    /// <summary>To just past the next minute; the small margin keeps a timer from firing before it.</summary>
    internal static TimeSpan UntilNextMinute(DateTime now) => TimeSpan.FromMilliseconds(60000 - now.Second * 1000 - now.Millisecond + 40);

    private void UpdateClock()
    {
        var now = DateTime.Now;
        CTime.Text = Fmt.Time(now, Hub.Settings.General.Use24Hour);
        CDate.Text = CapsuleDate(now);
        PillWeather.Again(7);
        TellRing(now);
        if (_expanded && _tab == "calendar") UpdateCalendar();
        if (!_expanded) { if (_leave is not null || LeaveNext() is not null || CWait.Visibility == Visibility.Visible) RefreshCompact(); else FitCompact(); }
        Hub.Island.Feedback.CheckTasks(now);
        CheckReminders(now);
        CheckPrayer(now);
    }

    public void RefreshCompact()
    {
        if (CPeek.Visibility == Visibility.Visible || CHud.Visibility == Visibility.Visible) { FitCompact(); return; }
        var media = Hub.Media;
        var timers = Hub.Timers;
        var showMedia = S.ShowMedia && media.HasTrack;
        var showRec = RecActive;
        var showCall = CallActive && !showRec;
        _leave = LeaveNext();
        var showLeave = _leave is not null && !showCall && !showRec;
        var showTimer = S.ShowTimer && timers.IsActive && !showLeave && !showCall && !showRec;
        var showDownload = S.WatchDownloads && _downloads.Active is not null && !showTimer && !showLeave && !showCall && !showRec;
        var apps = ActivityCount;
        var showApp = apps > 0 && !showDownload && !showTimer && !showLeave && !showCall && !showRec;

        var ahead = showApp || showDownload || showTimer || showLeave || showCall || showRec;
        var dayRuns = DayRunning;
        var showDay = !ahead && DayFirst(dayRuns, showMedia, media.IsPlaying);

        // One live activity in the capsule keeps it calm: recording > microphone > time to leave > timer > download > app activity > media,
        // and the day's running kind before a paused song or after a playing one.
        // The next one in line gets the side bubble (Split.cs).
        UpdateRec(showRec);
        UpdateCall(showCall);
        UpdateLeave(showLeave);
        CTimer.Visibility = showTimer ? Visibility.Visible : Visibility.Collapsed;
        CDownload.Visibility = showDownload ? Visibility.Visible : Visibility.Collapsed;
        UpdateAppActivity(showApp);
        UpdateDay(showDay);
        CMedia.Visibility = showMedia && !ahead && !showDay ? Visibility.Visible : Visibility.Collapsed;
        if (showTimer) { CTimerText.Rolls = FinalSeconds(timers.Mode, timers.Remaining); CTimerText.Text = timers.Display; }
        if (showDownload) CDownloadText.Text = _downloads.Active;
        if (CMedia.Visibility == Visibility.Visible)
        {
            CTitle.Text = CapsuleTitle();
            if (media.Art is not null) { CArt.Background = new ImageBrush(media.Art) { Stretch = Stretch.UniformToFill }; CArtGlyph.Visibility = Visibility.Collapsed; }
            else { CArt.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft"); CArtGlyph.Visibility = Visibility.Visible; }
        }
        UpdateEqualizerDrive();

        var activity = ahead || showDay || CMedia.Visibility == Visibility.Visible;
        var parts = GlanceParts(Glance, S.ShowTime, S.ShowDate, S.ShowSystem, activity);
        CTime.Visibility = parts.Time ? Visibility.Visible : Visibility.Collapsed;
        CDate.Visibility = parts.Date ? Visibility.Visible : Visibility.Collapsed;
        CSys.Visibility = parts.Cpu ? Visibility.Visible : Visibility.Collapsed;
        CSys.Margin = parts.Time || parts.Date ? new Thickness(0, 0, 10, 0) : new Thickness(0);
        if (parts.Cpu && CSys.Text.Length == 0) CSys.Text = Lang.T("CPU –  ·  RAM –");   // until the first sample arrives
        ApplyGlance(parts.Status, parts.Eyes);
        var trailing = parts.Time || parts.Date || parts.Cpu || parts.Status || parts.Eyes;
        CSep.Visibility = activity && trailing ? Visibility.Visible : Visibility.Collapsed;
        UpdateWaiting(activity || trailing);
        UpdateMonitorSubscription();
        FitCompact();
        UpdateArtWash();
        var (_, second) = Activities(showRec, CallActive, S.ShowTimer && timers.IsActive, S.WatchDownloads && _downloads.Active is not null, apps, showMedia, _leave is not null, dayRuns, media.IsPlaying);
        SetSecond(second);
        UpdateAppClock(ShownActivity());
    }

    private bool _refitQueued;

    private void FitCompact()
    {
        if (_expanded) return;
        // Children that just became visible may not have been measured yet; measure fresh, then re-check once layout settles.
        foreach (var fe in new FrameworkElement[] { CTitle, CMedia, CCallText, CCall, CRec, CRecText, CLeave, CLeaveText, CTimer, CWaitGlyph, CWaitCount, CWait, CDay, CDownload, CApp, CAppTitle, CAppValue, CSys, CTime, CDate, CNormal, CPeek, Compact }) fe.InvalidateMeasure();
        if (!_refitQueued)
        {
            _refitQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { _refitQueued = false; if (!_expanded) FitNow(); });
        }
        FitNow();
    }

    private void FitNow()
    {
        if (_card) return;   // a card owns the capsule's size until it ends
        Compact.Measure(new Size(double.PositiveInfinity, CollapsedHeight));
        var target = EvenWidth(Compact.DesiredSize.Width + 4, IslandTuning.Get(S, "width"), 500);
        // Morph the width on a lively spring; retargeting mid-flight keeps the motion continuous.
        var heading = Springs.TargetOf(Pill, WidthProperty) ?? Pill.Width;
        if (Math.Abs(target - heading) <= 1.5) return;
        Springs.To(Pill, WidthProperty, target, Feel.FitResponse, Feel.FitDamping);
        if (_autoHidden && SideEdge) Tuck(Math.Max(target, Pill.ActualWidth));   // what grew must not stick out
    }

    /// <summary>Briefly show a message in the collapsed pill (track change, timer finished, download done).</summary>
    public void Peek(string glyph, string text, double seconds = 4, Color? color = null)
    {
        if (_expanded || !IsVisible) return;
        if (PillBusy || SatelliteShowing && !_card) { ShowSatellite(glyph, null, false, text, color, Math.Min(seconds, 4)); return; }   // the capsule keeps its activity
        EndCard();
        var fresh = CPeek.Visibility != Visibility.Visible;
        _hudTimer?.Stop();
        CHud.Visibility = Visibility.Collapsed;
        CPeekGlyph.Visibility = Visibility.Visible;
        CPeekGlyph.Text = glyph;
        if (color is { } c) CPeekGlyph.Foreground = new SolidColorBrush(c);
        else CPeekGlyph.SetResourceReference(TextBlock.ForegroundProperty, SubjectColours.KeyFor(glyph));
        ShowPeek(text, seconds, fresh);
    }

    internal bool TryGreet(string message, bool preview) => TryNote(Glyph.Home, message, preview);

    /// <summary>Peek only when nothing else is showing. Returns false when the note was not shown.</summary>
    internal bool TryNote(string glyph, string message, bool preview = false)
    {
        if (_expanded || !IsVisible || !preview && (_card || _peekTimer.IsEnabled || CHud.IsVisible)) return false;
        Peek(glyph, message, 4);
        return true;
    }

    private void ShowPeek(string text, double seconds, bool fresh)
    {
        CPeekText.Text = text;
        CNormal.Visibility = Visibility.Collapsed;
        CPeek.Visibility = Visibility.Visible;
        SetAutoHidden(false);
        FitCompact();
        if (fresh) { Pop(CPeek); Droplet(1); } else Droplet(0.45);
        _peekTimer.Stop();
        _peekTimer.Interval = TimeSpan.FromSeconds(IslandTuning.Time(S, "noteTime", seconds));
        _peekTimer.Start();
    }

    // The colours first: this runs before OnMediaForLive, and the block and capsule below are painted with them.
    private void OnMediaChanged() { TintFromArt(); RefreshCompact(); if (_expanded && _tab == "media") UpdateMedia(); if (_expanded && _tab == "controls") UpdateNowPlaying(); }
    private void OnTrackChanged()
    {
        // New song: title and artwork glide in rather than snapping.
        if (_expanded && _tab == "media") { Arrive(MTitle, 8, 300); Arrive(MArtist, 10, 360); Arrive(MArt, 6, 320); }
        else if (CMedia.Visibility == Visibility.Visible) Arrive(CMedia, 6, 280);
        if (S.PeekOnMediaChange && S.ShowMedia && !Held("song", count: false) && !(_card && _cardStays) && !string.IsNullOrWhiteSpace(Hub.Media.Title))
            ShowMediaCard();
    }
    private void OnTimerChanged() { TellRing(DateTime.Now); if (!_expanded) RefreshCompact(); else if (_tab == "focus") UpdateFocus(); CheckOverrun(); }
    private void OnTimerCompleted(TimerMode mode)
    {
        var (title, sub) = TimerDoneText(mode, Hub.Timers.Total, Hub.Timers.BreakMinutes, Hub.Timers.MinutesToday, Hub.Timers.Label);
        if (Reminders.Keep || _expanded && _tab == "focus") return;   // you are looking at it: the timer itself shows that it ended
        ShowOrOwe(() => ShowCard(Glyph.Stopwatch, title, sub, Done, 8, finishFrom: OwnColour("timer"), actions: mode == TimerMode.Focus && !Hub.Timers.IsActive ? AfterFocus(true) : null));
    }

    /// <summary>The focus card's buttons, unless the card came late and a timer already runs. The break waits for you either way.</summary>
    private static (string, string, Action)[] AfterFocus(bool real) =>
        [("", Lang.T("Done"), () => { }), ("", Lang.T("10 more"), () => { if (real) Hub.Timers.MoreFocus(10); })];

    /// <summary>The closed island's countdown rolls its digits only for the last ten seconds, where it is worth a look.</summary>
    internal static bool FinalSeconds(TimerMode mode, TimeSpan remaining) => mode != TimerMode.Stopwatch && remaining <= TimeSpan.FromSeconds(10.5);

    /// <summary>What a subject's own colour is right now.</summary>
    private Color OwnColour(string id) => (TryFindResource("T.Own." + id) as SolidColorBrush)?.Color ?? AccentColor();

    /// <summary>The "done" card's words. <paramref name="total"/> is the countdown's length (focus/break use their own).</summary>
    internal static (string Title, string Subtitle) TimerDoneText(TimerMode mode, TimeSpan total, int breakMinutes, int minutesToday, string? label = null) => mode switch
    {
        TimerMode.Focus => (Lang.T("Focus block complete"), minutesToday > 0 ? Lang.F($"{minutesToday} min of focus today") : Lang.F($"Time for a {breakMinutes}-minute break")),
        TimerMode.Break => (Lang.T("Break over"), Lang.T("Ready for the next focus block")),
        _ => (label ?? Lang.T("Timer done"), Lang.F($"{Launcher.TimerCommand.Describe(total)} finished")),
    };
    private void OnDownloadsChanged()
    {
        if (!S.WatchDownloads) return;
        if (_downloads.JustCompletedPath is { } path && !Held("download")) ShowOrOwe(() => ShowDownloadCard(path));
        RefreshCompact();
    }
}
