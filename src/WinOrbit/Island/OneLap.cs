using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>The island a lap leaves from: its screen, the way round it, and its window, which the dot goes behind.</summary>
internal sealed record LapStart(MonitorInfo Screen, LapPath Path, IntPtr Island);

/// <summary>
/// One Lap (opt-in): while a focus session runs, one small dot goes once round the edge of the island's screen, and is back
/// when the session ends. An amber notch marks something in the calendar that starts before then. The dot is a tiny
/// click-through window that is moved, never redrawn on a straight edge. Between moves nothing runs but one timer.
/// </summary>
internal sealed class OneLap
{
    /// <summary>What there is to show: a focus session, or the preview.</summary>
    private readonly record struct Session(bool Running, TimeSpan Elapsed, TimeSpan Total, TimeSpan? Meeting, TimeSpan Step)
    {
        internal double Share(TimeSpan at) => Total <= TimeSpan.Zero ? 1 : Math.Min(1, at / Total);
    }

    private static readonly TimeSpan PreviewTime = TimeSpan.FromSeconds(20);
    private static readonly Color Amber = Color.FromRgb(0xFF, 0xB0, 0x20);
    private const double Dim = 0.35;

    private readonly Dispatcher _ui;
    private readonly Func<string?, LapStart?> _start;
    private readonly DispatcherTimer _next;
    private readonly FrameLoop _frames;
    private readonly Stopwatch _clock = new();   // of the glide
    private Stopwatch? _preview;
    private TimeSpan _previewTime;
    private LapStart? _from;
    private string? _device;
    private LapDot? _dot;
    private Window? _window, _notch;
    private LapGlide _glide;
    private (Int32Rect Box, IntPtr Above)? _placed;
    private double _gone, _notchAt;
    private bool _listening, _closed, _paused, _home;

    /// <param name="start">Asked for the island on this screen, or for the one the session was started from (null).</param>
    internal OneLap(Dispatcher ui, Func<string?, LapStart?> start)
    {
        _ui = ui;
        _start = start;
        _next = new DispatcherTimer(DispatcherPriority.Render, ui);
        _next.Tick += (_, _) => Step();
        _frames = new FrameLoop(_ => Step());
    }

    private static bool On => Hub.Settings.Island is { Enabled: true, OneLap: true };
    internal bool Showing => _window is not null;

    /// <summary>The switch, the island's place or the screens may have changed.</summary>
    internal void Apply()
    {
        if (_closed) return;
        Listen(On || _preview is not null);
        if (!On && _preview is null) { Remove(); return; }
        Moved();
        Look();
    }

    private void Listen(bool on)
    {
        if (_listening == on) return;
        _listening = on;
        if (on)
        {
            Hub.Timers.Changed += Look;
            Hub.Timers.Completed += Completed;
            Hub.Foreground.FullscreenChanged += Look;
            Hub.Power.ScreenChanged += ScreenChanged;
            Hub.Theme.Applied += Tint;
            MusicMode.CoveredChanged += Look;
        }
        else
        {
            Hub.Timers.Changed -= Look;
            Hub.Timers.Completed -= Completed;
            Hub.Foreground.FullscreenChanged -= Look;
            Hub.Power.ScreenChanged -= ScreenChanged;
            Hub.Theme.Applied -= Tint;
            MusicMode.CoveredChanged -= Look;
        }
    }

    internal void Close()
    {
        _closed = true;
        _preview = null;
        Remove();
        Listen(false);
    }

    /// <summary>A lap in twenty seconds with a notch on the way. The timer is left alone.</summary>
    internal void Preview(TimeSpan? time = null)
    {
        if (_closed) return;
        Remove();
        _previewTime = time ?? PreviewTime;
        _preview = Stopwatch.StartNew();
        Listen(true);
        Look();
    }

    private void EndPreview()
    {
        _preview = null;
        if (!On) Listen(false);
    }

    private Session? Now()
    {
        if (_preview is { } preview)
            return new(true, preview.Elapsed, _previewTime, _previewTime * 0.62 - preview.Elapsed, TimeSpan.FromSeconds(1));
        var t = Hub.Timers;
        if (!On || t.Mode != TimerMode.Focus || !t.IsActive) return null;
        return new(t.Running, t.Elapsed, t.Total, LapPath.Meeting(Hub.Store.Data.Events, DateTime.Now, t.Remaining), TimeSpan.FromMinutes(1));
    }

    /// <summary>Nobody can see it behind a full-screen app, or while the screen is off or locked.</summary>
    private static bool Covered(string device) =>
        Hub.Power.Locked || Hub.Power.Display == 0 || MusicMode.CoveredDevice == device ||
        Hub.Foreground.IsFullscreen && (Hub.Foreground.FullscreenDevice == device || Monitors.All().Count == 1);

    private void ScreenChanged()
    {
        if (_ui.CheckAccess()) Look(); else _ui.BeginInvoke(Look);
    }

    private void Look()
    {
        if (_closed) return;
        if (_home) { if (Covered(_from!.Screen.Device)) Arrived(); return; }   // on its way in: the timer has already moved on
        if (Now() is not { } session) { Remove(); _device = null; return; }
        if (_window is null && !Open(session)) return;
        if (Covered(_from!.Screen.Device)) { Remove(); if (_preview is not null) EndPreview(); return; }
        if (_paused == session.Running) Pause(!session.Running, session);
        Notch(session);
        Step();
    }

    private bool Open(Session session)
    {
        if (_start(_device) is not { } from || Covered(from.Screen.Device)) { if (_preview is not null) EndPreview(); return false; }
        (_from, _device, _paused) = (from, from.Screen.Device, !session.Running);
        // Fresh from Start it leaves the island. When it was only out of sight, it is simply there again.
        var launch = session.Running && session.Elapsed < TimeSpan.FromSeconds(1.5) && !Motion.Still;
        _gone = 0;
        if (launch) Glide(session, LapPath.Launch, LapGlide.Out); else _glide = default;
        try
        {
            var scale = from.Screen.Scale;
            _dot = new LapDot(scale) { Opacity = 0 };
            Tint();
            Draw(launch ? 0 : Target(session));
            _window = EdgeLight.Strip(Place(), scale, _dot);
            _window.Title = "WinOrbit lap";
            // A strip goes back to where it was made when Windows changes its scale. This one has moved on since.
            _window.DpiChanged += (_, _) => _ui.BeginInvoke(() => { _placed = null; if (_window is not null) Move(); });
            _window.Show();
            if (launch) _clock.Restart();   // making the window took a moment, and the dot should be seen to leave
            Motion.To(_dot, UIElement.OpacityProperty, _paused ? Dim : 1, launch ? 0 : 200);
            return true;
        }
        catch (Exception ex) { Remove(); Log.WarnOnce("One Lap", ex); return false; }
    }

    private void Remove()
    {
        _next.Stop();
        _frames.Run(false);
        _window?.Close();
        _notch?.Close();
        (_window, _notch, _dot, _glide, _placed, _home) = (null, null, null, default, null, false);
    }

    /// <summary>Where it belongs now, apart from a glide.</summary>
    private double Target(Session session)
    {
        var path = _from!.Path;
        if (_home) return path.Round;
        var at = Motion.Still ? LapPath.StillTime(session.Elapsed, session.Step) : session.Elapsed;
        var gone = path.Gone(session.Share(at));
        return _paused && !Motion.Still ? Math.Min(path.Gone(1), gone + LapPath.Coast(path.Speed(session.Total))) : gone;
    }

    /// <summary>From where it is to where it belongs. That may move on meanwhile, so the dot leaves at the right speed.</summary>
    private void Glide(Session session, double seconds, Func<double, double> ease)
    {
        if (Motion.Still) { _glide = default; return; }
        _glide = new(_gone - Target(session), seconds * Motion.TimeScale, ease);
        _clock.Restart();
    }

    private void Pause(bool on, Session session)
    {
        _paused = on;
        Glide(session, LapPath.Stop, LapGlide.Slow);
        foreach (var part in new UIElement?[] { _dot, _notch?.Content as UIElement })
            if (part is not null) Motion.To(part, UIElement.OpacityProperty, on ? Dim : 1, (int)(LapPath.Stop * 1000));
    }

    /// <summary>The island was put somewhere else: the lap now ends there, and the dot moves up or back to suit.</summary>
    private void Moved()
    {
        if (_window is null || _home || Now() is not { } session) return;
        if (_start(_device) is not { } to) { Remove(); return; }
        if (to == _from) return;
        var old = _from!;
        _from = to;
        if (to.Screen.Bounds is var b && old.Screen.Bounds is var was && (b.Left, b.Top, b.Right, b.Bottom) == (was.Left, was.Top, was.Right, was.Bottom) && to.Screen.Scale == old.Screen.Scale)
        {
            _gone = to.Path.From(old.Path, _gone);
            // The short way, also past the island.
            var way = _gone - Target(session);
            if (Math.Abs(way) > to.Path.Round / 2) _gone -= Math.Sign(way) * to.Path.Round;
            Glide(session, LapPath.Launch, LapGlide.Out);
            _notch?.Close();
            _notch = null;
        }
        else Remove();   // another size or scale: Look makes it again
    }

    private void Completed(TimerMode mode)
    {
        if (mode == TimerMode.Focus && _preview is null) GoHome();
    }

    private void GoHome()
    {
        if (_window is null || _home) return;
        if (Motion.Still) { Arrived(); return; }
        _gone = _from!.Path.Gone(1);
        _home = true;
        _notch?.Close();
        _notch = null;
        Glide(default, LapPath.Return, LapGlide.InOut);
        Motion.To(_dot!, UIElement.OpacityProperty, 1, 0);
        Step();
    }

    private void Arrived()
    {
        Remove();
        _device = null;
        if (_preview is not null) EndPreview();
        if (On) Look();   // a session that has begun meanwhile
    }

    private void Step()
    {
        if (_window is null || Now() is var now && now is null && !_home) return;
        var session = now ?? default;
        var over = _glide.Over(_clock.Elapsed.TotalSeconds);
        Draw(Target(session) + _glide.Left(_clock.Elapsed.TotalSeconds));
        Move();
        if (_home) { if (over) Arrived(); else _frames.Run(true); return; }
        if (_preview is not null && session.Elapsed >= session.Total) { GoHome(); return; }

        var path = _from!.Path;
        var speed = path.Speed(session.Total);
        var frames = !over || session.Running && !Motion.Still && speed > LapPath.Smooth;
        _frames.Run(frames);
        _next.Stop();
        if (frames || !session.Running) return;
        var wait = Motion.Still ? session.Step - (session.Elapsed - LapPath.StillTime(session.Elapsed, session.Step)) + TimeSpan.FromMilliseconds(20)
            : path.Next(_gone, speed, PcFit.Saving);
        if (wait is not { } w) return;
        _next.Interval = w;
        _next.Start();
    }

    private void Draw(double gone)
    {
        _gone = gone;
        var (screen, path, _) = _from!;
        // Past the island on the short way round: the same place, counted from the other side.
        gone = Math.Floor(gone + 0.001);
        if (gone < 0 || gone > path.Round) gone -= Math.Floor(gone / path.Round) * path.Round;
        _dot!.Draw(path, gone, Motion.Still || _paused && _glide.Over(_clock.Elapsed.TotalSeconds) ? 0 : LapPath.Tail * screen.Scale, screen.Bounds);
    }

    private Int32Rect Place() => LapPath.Box(_dot!.At, _dot.Size, _from!.Screen.Bounds);

    private void Move()
    {
        var box = Place();
        var island = _from!.Island;
        // Above everything on the way round, the taskbar included; behind the island where it leaves and comes home.
        var above = island != IntPtr.Zero && _from.Path.Behind(_gone) ? Hub.LiveGlass?.LowestOf(island) ?? island : Native.HWND_TOPMOST;
        if (_placed == (box, above)) return;
        _placed = (box, above);
        Native.SetWindowPos(new WindowInteropHelper(_window!).Handle, above, box.X, box.Y, box.Width, box.Height, Native.SWP_NOACTIVATE);
    }

    private void Tint()
    {
        if (_dot is null) return;
        // It lies on the wallpaper, not on a panel, so in light mode it keeps the bright colour too.
        var own = (Application.Current?.TryFindResource("T.Own.timer") as SolidColorBrush)?.Color ?? Color.FromRgb(0xFF, 0x9F, 0x0A);
        _dot.Colour = ColorMath.ForMode(own, true);
    }

    private void Notch(Session session)
    {
        if (!session.Running && _notch is not null) return;   // paused, when it will be is open: it stays where it was
        if (session.Meeting is not { } until || until <= TimeSpan.Zero) { _notch?.Close(); _notch = null; return; }
        var (screen, path, island) = _from!;
        var at = path.Gone(session.Share(session.Elapsed + until));
        if (_notch is not null && Math.Abs(at - _notchAt) < 2) return;   // the same one, measured a moment later
        _notch?.Close();
        _notchAt = at;
        var bar = new Border
        {
            Background = new SolidColorBrush(Amber), BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)),
            BorderThickness = new Thickness(0.5), CornerRadius = new CornerRadius(1.5), Opacity = 0
        };
        var notch = _notch = EdgeLight.Strip(path.Notch(at, screen.Bounds, screen.Scale), screen.Scale, bar);
        notch.Title = "WinOrbit lap notch";
        notch.DpiChanged += (_, _) => _ui.BeginInvoke(Under);
        notch.Show();
        Under();
        Motion.To(bar, UIElement.OpacityProperty, _paused ? Dim : 1, 200);

        // Close to the island it is behind it, like the dot, so it never lies on the open panel.
        void Under()
        {
            if (island != IntPtr.Zero && path.Behind(at))
                Native.SetWindowPos(new WindowInteropHelper(notch).Handle, Hub.LiveGlass?.LowestOf(island) ?? island, 0, 0, 0, 0, Native.SWP_NOACTIVATE | Native.SWP_NOMOVE | Native.SWP_NOSIZE);
        }
    }
}

/// <summary>The dot and its tail, in a window just big enough for both. On a straight edge its picture stays the same.</summary>
internal sealed class LapDot(double scale) : FrameworkElement
{
    private const int Parts = 16;
    private static readonly Pen Rim = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)), 1));
    private readonly Point[] _parts = new Point[Parts];
    private readonly Brush[] _fade = new Brush[Parts];
    private Brush _heart = Brushes.White;
    private double _shine = -1;
    private int _count;

    /// <summary>The dot's middle on the screen, and its window's side, in pixels.</summary>
    internal Point At { get; private set; }
    internal int Size { get; } = (int)Math.Ceiling((LapPath.Tail + LapPath.Dot / 2 + 2) * scale) * 2;

    internal Color Colour
    {
        set
        {
            _heart = Frozen(new SolidColorBrush(ColorMath.Lerp(value, Colors.White, 0.7)));
            for (var i = 0; i < Parts; i++)
                _fade[i] = Frozen(new SolidColorBrush(Color.FromArgb((byte)(72 * Math.Pow(1 - (double)i / Parts, 1.5)), value.R, value.G, value.B)));
            InvalidateVisual();
        }
    }

    internal void Draw(LapPath path, double gone, double tail, Native.RECT bounds)
    {
        At = path.At(gone);
        var box = LapPath.Box(At, Size, bounds);
        var count = tail > 0 ? Parts : 1;
        var shine = path.Shine(gone);
        var changed = count != _count || Math.Abs(shine - _shine) > 0.004;
        for (var i = 0; i < count; i++)
        {
            var p = path.At(gone - i * tail / (Parts - 1));
            p = new((p.X - box.X) / scale, (p.Y - box.Y) / scale);
            changed |= (p - _parts[i]).LengthSquared > 0.0001;
            _parts[i] = p;
        }
        if (!changed) return;
        (_count, _shine) = (count, shine);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_count == 0) return;
        dc.PushOpacity(_shine);
        for (var i = _count - 1; i > 0; i--)
        {
            var r = LapPath.Dot / 2 * (0.9 - 0.55 * i / (Parts - 1));
            dc.DrawEllipse(_fade[i], null, _parts[i], r, r);
        }
        var dot = (LapPath.Dot - 1) / 2;   // with half of the rim outside it: 8 across
        dc.DrawEllipse(_heart, Rim, _parts[0], dot, dot);
        dc.Pop();
    }

    private static T Frozen<T>(T part) where T : Freezable { part.Freeze(); return part; }
}
