using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Island;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using WinOrbit.WindowsIntegration;

namespace WinOrbit.Skylight;

/// <summary>
/// The Skylight: the sky over your town as it is now, over the whole screen, with the time standing behind the hills.
/// Drag to move through the day, point at a light to hear its name. Worked out on this PC. One at a time.
/// </summary>
public sealed class Skylight : Window
{
    private static Skylight? _open;
    public static bool IsOpen => _open is not null;
    internal static bool IsAway => _open is { _away: true };

    public static void Open()
    {
        if (_open is { } v) { v.Activate(); return; }
        Day.Dashboard.Shut();
        Show(new Skylight(false));
    }

    /// <summary>Nobody is at the PC (<see cref="StepAway"/>): fill the screen until the first touch.</summary>
    internal static void OpenAway() { if (_open is null) Show(new Skylight(true) { Topmost = true }); }

    private static void Show(Skylight v)
    {
        MusicMode.Shut();
        _open = v;
        ((Window)v).Show();
        v.Activate();
    }

    internal static void Shut() => _open?.Close();

    // ------------------------------------------------------------------ parts

    private static readonly TimeSpan Forgets = TimeSpan.FromSeconds(40);
    private const double DaySeconds = 48;

    private readonly bool _away;
    private readonly MonitorInfo _screen;
    private readonly (double Lat, double Lon)? _place;
    private readonly double _lat, _lon;
    private readonly bool _south;

    private readonly Grid _root = new() { Background = Brushes.Black, Opacity = 0 };
    private readonly Image _sky = new() { Stretch = Stretch.Fill }, _ground = new() { Stretch = Stretch.Fill, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
    private readonly TextBlock _time, _day, _next, _hint;
    private readonly SolidColorBrush _ink = new(Colors.White);
    private readonly Canvas _marks = new() { IsHitTestVisible = false };
    private readonly Path _lines = new() { Stroke = Faded(0x8C), StrokeThickness = 1.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private readonly Border _label;
    private readonly TextBlock _name, _about;
    private readonly Button _close;

    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) }, _idle = new() { Interval = TimeSpan.FromSeconds(3) }, _touch = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly int[] _moon = new int[MoonFace.Side * MoonFace.Side];
    private Picture? _full, _quick;
    private Picture? _shown;
    private SkyMath? _now;
    private SkyView? _view;
    private DateTime _utc, _painted;
    private List<SkyThing> _things = [];
    private bool _seen, _dark = true, _closing, _running;

    /// <summary>Pixels kept between paintings, at one size.</summary>
    private sealed class Picture(int w, int h)
    {
        internal readonly int W = w, H = h;
        internal readonly int[] Sky = new int[w * h], Ground = new int[w * (h - SkyGround.From(h))];
        internal readonly WriteableBitmap SkyMap = new(w, h, 96, 96, PixelFormats.Bgr32, null), GroundMap = new(w, h - SkyGround.From(h), 96, 96, PixelFormats.Pbgra32, null);
    }

    private static readonly DependencyProperty ShiftProperty = DependencyProperty.Register("Shift", typeof(double), typeof(Skylight), new PropertyMetadata(0.0, (d, _) => ((Skylight)d).Paint(quick: true)));
    /// <summary>How far the sky shown is from now, in minutes.</summary>
    private double Shift { get => (double)GetValue(ShiftProperty); set => SetValue(ShiftProperty, value); }

    private static bool Still => Motion.Intensity <= 0.01;
    private static Brush Faded(byte alpha) { var b = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255)); b.Freeze(); return b; }

    private Skylight(bool away)
    {
        if (_away = away) { Native.GetCursorPos(out _rested); _lastInput = StepAway.LastInput(); }
        _place = Here.Place is { } p ? (p.Lat, p.Lon) : null;
        (_lat, _lon) = Over(_place, TimeZoneInfo.Local);
        _south = _lat < 0;
        _screen = MusicMode.IslandScreen();
        Title = Lang.T("Skylight · WinOrbit");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;      // as Music Mode: layered windows draw reliably on every driver
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = !away;
        Focusable = true;
        (Left, Top, Width, Height) = (_screen.Bounds.Left / _screen.Scale, _screen.Bounds.Top / _screen.Scale, _screen.Bounds.Width / _screen.Scale, _screen.Bounds.Height / _screen.Scale);
        SetResourceReference(FontFamilyProperty, "F.Family");
        AutomationProperties.SetName(this, Lang.T("Skylight"));
        RenderOptions.SetBitmapScalingMode(_sky, BitmapScalingMode.Linear);
        RenderOptions.SetBitmapScalingMode(_ground, BitmapScalingMode.Linear);

        _time = new TextBlock { Foreground = _ink, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
        _day = Line(FontWeights.SemiBold, 0xF2);
        _next = Line(FontWeights.Normal, 0xC8);
        _hint = Line(FontWeights.Normal, 0xC8);
        _hint.Text = Still ? Lang.T("Drag, or use the arrow keys, to move through the day. Point at a light, or press N, for its name. Esc closes.")
            : Lang.T("Drag to move through the day. Space plays all of it. Point at a light, or press N, for its name. Esc closes.");
        _name = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Brushes.White };
        _about = new TextBlock { FontSize = 12, Foreground = Faded(0xD0), Margin = new Thickness(0, 1, 0, 0) };
        _label = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD0, 0x0C, 0x10, 0x1C)), CornerRadius = new CornerRadius(10), Padding = new Thickness(11, 7, 11, 8), Child = new StackPanel { Children = { _name, _about } }, Opacity = 0 };
        AutomationProperties.SetLiveSetting(_name, AutomationLiveSetting.Polite);
        _marks.Children.Add(_lines);
        _marks.Children.Add(_label);
        _close = Ui.IconButton(Glyph.Cancel, "Close the Skylight", Close, 40).With(b => { b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(18); b.Foreground = Brushes.White; b.Opacity = 0; });

        foreach (var part in new UIElement[] { _sky, _time, _ground, _marks, _day, _next, _hint, _close }) _root.Children.Add(part);
        Content = _root;

        _tick.Tick += (_, _) => Tick();
        _idle.Tick += (_, _) => { _idle.Stop(); if (!_drag) Quiet(true); };
        _touch.Tick += (_, _) => Back();
        SizeChanged += (_, _) => Arrange();
        Activated += (_, _) => Look();
        Deactivated += (_, _) => Look();
        MouseMove += (_, e) => OnPoint(e.GetPosition(this));
        MouseLeftButtonDown += (_, e) => Grab(e.GetPosition(this).X);
        MouseLeftButtonUp += (_, _) => Let();
        LostMouseCapture += (_, _) => _drag = false;
        MouseWheel += (_, e) => By(e.Delta > 0 ? 15 : -15);
        Hub.Power.ScreenChanged += OnOutside;
        Hub.Shell.DisplayChanged += OnDisplay;
        Hub.Foreground.ForegroundChanged += Look;
        Loaded += (_, _) => Arrive();
    }

    private static TextBlock Line(FontWeight weight, byte alpha) => new() { FontWeight = weight, Foreground = Faded(alpha), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <summary>The place chosen, or a guess from the clock's zone: right about the time of day, and north or south.</summary>
    internal static (double Lat, double Lon) Over((double Lat, double Lon)? place, TimeZoneInfo zone) =>
        place ?? (MoonMath.FromSouth(null, zone.Id) ? -34 : 44, Math.Clamp(zone.BaseUtcOffset.TotalHours * 15, -180, 180));

    // ------------------------------------------------------------------ the window

    private void Arrive()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var b = _screen.Bounds;
        Native.SetWindowPos(hwnd, IntPtr.Zero, b.Left, b.Top, b.Width, b.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        MoonFace.Ready(() => Dispatcher.BeginInvoke(() => Paint(quick: false)));
        Arrange();
        Look();
        Motion.To(_root, OpacityProperty, 1, 700);
        if (_away) { Cursor = Cursors.None; _hint.Opacity = 0; _touch.Start(); }
        else { Stir(); QuickControls.HoldAwake(Hub.Power.OnAc != false); }
    }

    private void Arrange()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        double w = ActualWidth, h = ActualHeight, unit = Math.Min(h, w * 0.62);
        _time.FontSize = unit * 0.31;
        _time.LineHeight = _time.FontSize;
        // Its feet stand behind the far hills.
        _time.Margin = new Thickness(0, 0, 0, h * (1 - SkyView.Horizon) - _time.FontSize * 0.165);
        _day.FontSize = Math.Clamp(unit * 0.021, 14, 34);
        _next.FontSize = _hint.FontSize = Math.Clamp(unit * 0.0165, 12, 26);
        _day.Margin = new Thickness(24, 0, 24, h * 0.082);
        _next.Margin = new Thickness(24, 0, 24, h * 0.052);
        _hint.Margin = new Thickness(24, 0, 24, h * 0.016);
        int px = Math.Max(64, _screen.Bounds.Width), py = Math.Max(64, _screen.Bounds.Height);
        // More than this can't be seen in a soft sky, and a wall-sized screen would take long to paint.
        var less = Math.Max(1, Math.Sqrt(px * (double)py / (2560 * 1440)));
        _full = new((int)(px / less), (int)(py / less));
        _quick = new((int)(px / less) / 2, (int)(py / less) / 2);
        _ground.Height = h * (_full.H - SkyGround.From(_full.H)) / _full.H;
        Paint(quick: false);
    }

    /// <summary>Whether anyone can see this. Behind another app, or with the screen off, nothing is painted.</summary>
    private void Look()
    {
        if (_closing) return;
        var front = IsActive || Hub.Foreground.ForegroundDevice != _screen.Device;
        _seen = IsVisible && Hub.Power.IsScreenShowing && (front || !Hub.Foreground.IsFullscreen);
        MusicMode.Cover(front ? _screen.Device : null);
        _tick.IsEnabled = _seen;
        if (_seen) Paint(quick: false); else Run(false);
    }

    private void OnOutside() => Dispatcher.BeginInvoke(Look);
    /// <summary>A screen came, went or changed: too much moved, so it goes.</summary>
    private void OnDisplay() => Dispatcher.BeginInvoke(() => { if (!_closing && Monitors.Find(_screen.Device) is var now && (now.Device != _screen.Device || !now.Bounds.Equals(_screen.Bounds))) Close(); });

    protected override void OnClosing(CancelEventArgs e) { base.OnClosing(e); _closing = true; }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Run(false);
        foreach (var t in new[] { _tick, _idle, _touch }) t.Stop();
        Hub.Power.ScreenChanged -= OnOutside;
        Hub.Shell.DisplayChanged -= OnDisplay;
        Hub.Foreground.ForegroundChanged -= Look;
        if (!_away) QuickControls.HoldAwake(false);
        if (ReferenceEquals(_open, this)) _open = null;
        MusicMode.Cover(null);
    }

    // ---- opened by itself
    private Native.POINT _rested;
    private uint _lastInput;

    private void Back()
    {
        Native.GetCursorPos(out var at);
        var last = StepAway.LastInput();
        if (StepAway.IsBack(at.X - _rested.X, at.Y - _rested.Y, last != _lastInput)) { Close(); return; }
        (_rested, _lastInput) = (at, last);
    }

    // ------------------------------------------------------------------ painting

    private void Tick()
    {
        if (_running || _drag) return;
        if (Shift != 0 && _moved.Elapsed > Forgets && !HasAnimatedProperties) Home();
        // The sky turns a pixel in some twenty seconds; the clock has to change on the minute.
        else if (DateTime.UtcNow is var now && (now - _painted > TimeSpan.FromSeconds(20) || now.Minute != _painted.Minute || now < _painted)) Paint(quick: false);
    }

    private void Paint(bool quick)
    {
        if (_closing || !_seen && _shown is not null || (quick ? _quick : _full) is not { } pic) return;
        _painted = DateTime.UtcNow;
        _utc = _painted.AddMinutes(Shift);
        _now = new SkyMath(_utc, _lat, _lon);
        var view = new SkyView(_now, pic.W, pic.H);
        var moon = MoonFace.Ready(null);
        if (moon) MoonFace.Light(_moon, _now.Ahead, _south);
        SkyPaint.Paint(pic.Sky, pic.W, pic.H, _now, view, Planets(_now, _utc), moon ? _moon : null);
        SkyGround.Paint(pic.Ground, pic.W, pic.H, _now, view);
        pic.SkyMap.WritePixels(new Int32Rect(0, 0, pic.W, pic.H), pic.Sky, pic.W * 4, 0);
        pic.GroundMap.WritePixels(new Int32Rect(0, 0, pic.W, pic.GroundMap.PixelHeight), pic.Ground, pic.W * 4, 0);
        if (!ReferenceEquals(_shown, pic)) { _sky.Source = pic.SkyMap; _ground.Source = pic.GroundMap; _shown = pic; }
        _view = new SkyView(_now, ActualWidth, ActualHeight);
        if (!quick) _things = SkyChart.Things(_now, _view, _utc);
        Write();
    }

    /// <summary>How bright each planet usually is. Their light changes over the year; the picture doesn't need it closer.</summary>
    private static readonly (Wanderer, double Mag, double Warm)[] Lights = [(Wanderer.Venus, -4.2, 0), (Wanderer.Mars, 0.6, 1), (Wanderer.Jupiter, -2.3, 0.15), (Wanderer.Saturn, 0.7, 0.4)];
    internal static IEnumerable<(Aim At, double Mag, double Warm)> Planets(SkyMath sky, DateTime utc) => Lights.Select(l => (sky.Over(SkyMath.Planet(l.Item1, utc)), l.Mag, l.Warm));

    private void Write()
    {
        var h24 = Hub.Settings.General.Use24Hour;
        var clock = _utc.ToLocalTime();
        Set(_time, Fmt.Time(clock, h24));
        Set(_day, Fmt.On(clock, "dddd d MMMM") + (Math.Abs(Shift) < 1 ? "" : $" · {Ago(TimeSpan.FromMinutes(Shift))}"));
        Set(_next, _place is null ? Lang.T("A sky for your part of the world. Choose your town in Settings › Your place to see your own")
            : Next(clock, d => SunDay.Of(d, _lat, _lon, TimeZoneInfo.Local), t => Fmt.Said(t, h24)));
        // White or dark, whichever can be read on the air behind it.
        var dark = OnDark(SkyPaint.At(_now!, Aim.At(_view!.Bearing, 9)), _dark);
        if (dark == _dark && _ink.HasAnimatedProperties) return;
        var to = dark ? Colors.White : ColorMath.Lerp(SkyGround.Soil(_now!.Sun.Height), Colors.Black, 0.2);
        if (dark == _dark || Still) { _ink.BeginAnimation(SolidColorBrush.ColorProperty, null); _ink.Color = to; }
        else _ink.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(500)) { FillBehavior = FillBehavior.HoldEnd });
        _dark = dark;
    }

    private static void Set(TextBlock t, string text) { if (t.Text != text) t.Text = text; }

    /// <summary>Whether white reads on this air. It keeps its colour until the other is clearly better, so it can't flicker.</summary>
    internal static bool OnDark(Color air, bool before) => ColorMath.Contrast(air, Colors.White) >= (before ? 3.0 : 3.6);

    /// <summary>"Sunset at 17:52, in 2 h 14 min".</summary>
    internal static string Next(DateTime now, Func<DateTime, SunDay> day, Func<DateTime, string> time) =>
        SunDay.Next(now, day) is { } n ? (n.Rise ? Lang.F($"Sunrise at {time(n.At)}, {PrayerTimes.In(n.At - now)}") : Lang.F($"Sunset at {time(n.At)}, {PrayerTimes.In(n.At - now)}")) : day(now.Date).Still;

    internal static string Ago(TimeSpan t)
    {
        var m = (int)Math.Round(Math.Abs(t.TotalMinutes));
        var length = m < 60 ? Lang.F($"{m} min") : m < 1440 ? m % 60 == 0 ? $"{m / 60} h" : Lang.F($"{m / 60} h {m % 60} min") : $"{m / 1440} {(m / 1440 == 1 ? Lang.T("day") : Lang.T("days"))}" + (m % 1440 / 60 is > 0 and var h ? $" {h} h" : "");
        return t > TimeSpan.Zero ? Lang.F($"in {length}") : Lang.F($"{length} ago");
    }

    // ------------------------------------------------------------------ moving through the day

    private readonly Stopwatch _moved = Stopwatch.StartNew(), _play = new();
    private bool _drag;
    private double _grabbed, _from, _started;

    private void Grab(double x)
    {
        Run(false);
        Hold(Shift);
        (_drag, _grabbed, _from) = (true, x, Shift);
        CaptureMouse();
        Stir();
    }

    private void Let()
    {
        if (!_drag) return;
        _drag = false;
        ReleaseMouseCapture();
        _moved.Restart();
        Paint(quick: false);
    }

    /// <summary>Stop where it is.</summary>
    private void Hold(double at) { BeginAnimation(ShiftProperty, null); Shift = at; _moved.Restart(); }

    /// <summary>How many minutes a drag this long is: once across is a day.</summary>
    internal static double Dragged(double dx, double width) => dx / Math.Max(1, width) * 1440;
    /// <summary>A year either way is enough, and the planets stay right.</summary>
    internal static double Within(double minutes) => Math.Clamp(minutes, -366 * 1440, 366 * 1440);

    private void By(double minutes)
    {
        Run(false);
        _goal = Within((_moved.ElapsedMilliseconds < 400 && HasAnimatedProperties ? _goal : Shift) + minutes);
        // A whole day is a jump: gliding there would race the sun across.
        if (Math.Abs(minutes) >= 1440) { Hold(_goal); Paint(quick: false); return; }
        _moved.Restart();
        Motion.To(this, ShiftProperty, _goal, 260, null, () => Settled(_goal));
    }
    private double _goal;

    private void Settled(double at) { if (_closing || _running || _drag || at != _goal) return; Hold(at); Paint(quick: false); }

    /// <summary>Back to now: the short way, by a day at most.</summary>
    private void Home()
    {
        Run(false);
        if (Shift == 0) return;
        if (Math.Abs(Shift) > 1440) Hold(Shift % 1440);
        _goal = 0;
        Motion.To(this, ShiftProperty, 0, 1400, Motion.EaseInOut, () => Settled(0));
    }

    /// <summary>The whole day in under a minute, once round to where it began.</summary>
    private void Play()
    {
        if (_running) { Run(false); Hold(Shift); Paint(quick: false); return; }
        if (Still) { By(60); return; }
        Hold(Shift);
        _started = Shift;
        _play.Restart();
        Run(true);
    }

    private void Run(bool on)
    {
        if (_running == on) return;
        _running = on;
        if (on) CompositionTarget.Rendering += Frame; else CompositionTarget.Rendering -= Frame;
    }

    private long _last;
    private void Frame(object? sender, EventArgs e)
    {
        // Thirty paintings a second are plenty for a sky.
        if (_play.ElapsedMilliseconds - _last is >= 0 and < 30) return;
        _last = _play.ElapsedMilliseconds;
        var part = _play.Elapsed.TotalSeconds / DaySeconds;
        if (part < 1) { Shift = _started + part * 1440; return; }
        Run(false);
        Hold(_started);
        Paint(quick: false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: Close(); return;
            case Key.Right: By(15); break;
            case Key.Left: By(-15); break;
            case Key.Up or Key.PageUp: By(1440); break;
            case Key.Down or Key.PageDown: By(-1440); break;
            case Key.Home or Key.Back: Home(); break;
            case Key.N when _things.Count > 0: Stir(); PointAt(_things[_at is null ? 0 : (_things.IndexOf(_at) + 1) % _things.Count]); return;
            case Key.Space when !e.IsRepeat && !_close.IsKeyboardFocused: Play(); break;
            default: e.Handled = false; break;
        }
        Stir();
    }

    // ------------------------------------------------------------------ pointing

    private Point _pointer = new(double.NaN, double.NaN);
    private SkyThing? _at;

    private void OnPoint(Point p)
    {
        if (p == _pointer || _away) return;     // WPF also says so when only the picture moved
        _pointer = p;
        Stir();
        if (_drag) { Shift = Within(_from + Dragged(p.X - _grabbed, ActualWidth)); PointAt(null); return; }
        PointAt(_running || HasAnimatedProperties ? null : SkyChart.At(_things, p.X, p.Y));
    }

    private void PointAt(SkyThing? thing)
    {
        if (thing == _at) return;
        _at = thing;
        if (thing is null || _now is null || _view is null) { Motion.To(_marks, OpacityProperty, 0, 180); return; }
        (_name.Text, _about.Text) = (thing.Name, thing.About);
        var lines = new StreamGeometry();
        using (var g = lines.Open())
            foreach (var (a, b) in thing.Lines is { } l ? SkyChart.Lines(l, _now, _view) : [])
            {
                // Short of the stars, so that they stay free.
                double dx = b.X - a.X, dy = b.Y - a.Y, r = Math.Sqrt(dx * dx + dy * dy), gap = Math.Min(7, r * 0.2);
                if (r < 1) continue;
                g.BeginFigure(new Point(a.X + dx / r * gap, a.Y + dy / r * gap), false, false);
                g.LineTo(new Point(b.X - dx / r * gap, b.Y - dy / r * gap), true, false);
            }
        lines.Freeze();
        _lines.Data = lines;
        _label.Opacity = 1;
        Say($"{thing.Name}. {thing.About}");
        _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = _label.DesiredSize.Width, off = Math.Min(thing.Reach, 40) + 8;
        // On the side its figure doesn't reach to, unless the screen ends there.
        var figure = lines.IsEmpty() ? Rect.Empty : lines.Bounds;
        var left = !figure.IsEmpty && figure.Left + figure.Right > 2 * thing.X;
        if (left ? thing.X - off - w < 12 : thing.X + off + w > ActualWidth - 12) left = !left;
        Canvas.SetLeft(_label, left ? thing.X - off - w : thing.X + off);
        Canvas.SetTop(_label, Math.Clamp(thing.Y - _label.DesiredSize.Height / 2, 12, Math.Max(12, ActualHeight - 80)));
        Motion.To(_marks, OpacityProperty, 1, 180);
    }

    /// <summary>For screen readers.</summary>
    private void Say(string text)
    {
        AutomationProperties.SetName(_label, text);
        if (System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(_name) is { } peer) peer.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    private void Stir()
    {
        if (_away) return;
        _idle.Stop();
        _idle.Start();
        Quiet(false);
    }

    private bool _quiet = true;
    /// <summary>A still hand: the pointer, the button and the hint go, and only the sky is left.</summary>
    private void Quiet(bool on)
    {
        if (_quiet == on) return;
        if (on && _close.IsKeyboardFocused) return;
        _quiet = on;
        Cursor = on ? Cursors.None : null;
        Motion.To(_hint, OpacityProperty, on ? 0 : 1, 300);
        Motion.To(_close, OpacityProperty, on ? 0 : 0.85, 300);
        if (on) PointAt(null);
    }
}
