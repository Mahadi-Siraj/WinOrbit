using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Design;

/// <summary>
/// Live glass at rest: the graphics card draws the backdrop in a sheet of its own under the window
/// (<see cref="GlassPlates"/>), and WPF, which would redraw the whole window for every new picture, draws none of it. As
/// soon as the glass moves, grows or fades inside its window, WPF takes the backdrop back in the same frame, so glass and
/// content always move as one; a moment after it stops, it goes to the sheet again. Neither change can be seen: each time
/// the new one is there before the old one goes.
/// </summary>
public partial class GlassSurface
{
    /// <summary>Where the glass is in its window (in the screen's pixels) and what shape it has.</summary>
    internal readonly record struct Seat(double X, double Y, double Width, double Height, Size Size, CornerRadius Corners);

    private enum Drawn { ByWpf, ByBoth, ByPlate }

    /// <summary>How often a glass that WPF draws is looked at, and how many times in a row it must have stayed as it was.</summary>
    internal const int LookMs = 50, StillLooks = 2;
    /// <summary>The same once nothing has come of it for a while (glass that is hidden, or see-through as a whole).</summary>
    internal const int RareLookMs = 500, RareAfter = 40;
    /// <summary>Frames both draw it: until the sheet is on the screen, and until WPF's picture is.</summary>
    private const int LandFrames = 2, LeaveFrames = 3, JumpFrames = 2;

    // Clicks fall through a pixel that is fully clear, so the window keeps this much of a backdrop.
    private static readonly SolidColorBrush Held = Frozen(Color.FromArgb(1, 0, 0, 0));
    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private Drawn _drawn;
    private Seat? _seat;
    private int _still, _landIn, _leaveIn;
    private bool _somethingBehind;

    /// <summary>
    /// Whether the window draws something right behind this glass (a coloured rim's halo, the neck to the island's side bubble). A sheet is under
    /// everything in the window, so what is behind the glass would come out in front of it: WPF keeps drawing it.
    /// </summary>
    public bool SomethingBehind
    {
        get => _somethingBehind;
        set { if (_somethingBehind == value) return; _somethingBehind = value; Moved(); }
    }

    // ----- where it is, and whether a sheet can stand in for it there -----

    /// <summary>Its place in the window, or null while a sheet under the window couldn't look exactly the same.</summary>
    private Seat? See()
    {
        if (_somethingBehind || !IsVisible || !AllowLive || _window is not { AllowsTransparency: true } window || !LiquidGlassEffect.Usable(this)) return null;
        try
        {
            if (PresentationSource.FromVisual(this) is not HwndSource { CompositionTarget: { } target } source || !ReferenceEquals(source.RootVisual, window)) return null;
            var own = new Rect(RenderSize);
            for (DependencyObject? at = this; at is not null; at = VisualTreeHelper.GetParent(at))
            {
                if (at is not UIElement e) return null;
                if (e.Opacity < 0.999 || e.OpacityMask is not null) return null;
                if (!ReferenceEquals(e, this) && (e.Effect is not null || Paints(e))) return null;
                if (VisualTreeHelper.GetClip(e) is { } clip && !Holds(clip, ReferenceEquals(e, this) ? own : TransformToAncestor(e).TransformBounds(own))) return null;
            }
            var to = TransformToAncestor(window);
            var device = target.TransformToDevice;
            return Upright(device.Transform(to.Transform(own.TopLeft)), device.Transform(to.Transform(own.TopRight)), device.Transform(to.Transform(own.BottomLeft))) is { } r
                ? new Seat(Math.Round(r.X, 2), Math.Round(r.Y, 2), Math.Round(r.Width, 2), Math.Round(r.Height, 2), RenderSize, CornerRadius)
                : null;
        }
        catch (InvalidOperationException) { return null; }   // not (or no longer) in its window
    }

    /// <summary>The rectangle with these three corners, or null when it is turned, mirrored or without size: a sheet only draws upright ones.</summary>
    internal static Rect? Upright(Point topLeft, Point topRight, Point bottomLeft)
    {
        if (Math.Abs(topRight.Y - topLeft.Y) > 0.01 || Math.Abs(bottomLeft.X - topLeft.X) > 0.01) return null;
        double w = topRight.X - topLeft.X, h = bottomLeft.Y - topLeft.Y;
        return w >= 1 && h >= 1 ? new Rect(topLeft.X, topLeft.Y, w, h) : null;
    }

    /// <summary>Whether <paramref name="clip"/> leaves all of <paramref name="glass"/> to be seen; only sure of a plain rectangle.</summary>
    internal static bool Holds(Geometry clip, Rect glass)
    {
        if (clip is not RectangleGeometry { RadiusX: 0, RadiusY: 0 } || clip.Transform is { Value.IsIdentity: false }) return false;
        var r = clip.Bounds;
        r.Inflate(0.5, 0.5);
        return r.Contains(glass);
    }

    /// <summary>Whether an element round the glass paints a background, which would lie behind the glass.</summary>
    internal static bool Paints(UIElement e)
    {
        var brush = e switch { Panel p => p.Background, Border b => b.Background, Control c => c.Background, _ => null };
        return brush switch { null => false, SolidColorBrush s => s.Color.A * s.Opacity > 3, _ => brush.Opacity > 0.01 };
    }

    /// <summary>What the sheet's shaders need: the constants the lens has, and where the glass is as fractions of its window.</summary>
    private PlateLook Look(Seat seat, Rect view, int windowWidth, int windowHeight)
    {
        var look = new PlateLook { Place = PlateLook.Of(Within(seat, windowWidth, windowHeight)), View = PlateLook.Of(view) };
        if (_liquid is { } l) { look.Shape = PlateLook.Of(l.Shape); look.Radii = PlateLook.Of(l.Radii); look.Light = PlateLook.Of(l.Light); look.Lens = PlateLook.Of(l.Lens); look.Pad = PlateLook.Of(l.Pad); }
        else if (_lens is { } c) { look.Shape = PlateLook.Of(c.Shape); look.Radii = PlateLook.Of(c.Radii); look.Light = PlateLook.Of(c.Light); look.Lens = new((float)c.Rim, 0, 0, 0); }
        else { look.Shape = PlateLook.Of(new Point4D(ActualWidth, ActualHeight, 1, 0)); look.Radii = PlateLook.Of(LiquidGlassEffect.Corners(CornerRadius, ActualWidth, ActualHeight)); }
        return look;
    }

    /// <summary>Whether <paramref name="now"/> hides <paramref name="old"/>, but for the few pixels an animation goes in a frame.</summary>
    internal static bool Covers(Seat now, Seat old)
    {
        var r = new Rect(now.X, now.Y, now.Width, now.Height);
        r.Inflate(24, 24);
        return r.Contains(new Rect(old.X, old.Y, old.Width, old.Height));
    }

    internal static Rect Within(Seat seat, int windowWidth, int windowHeight) =>
        new(seat.X / windowWidth, seat.Y / windowHeight, seat.Width / windowWidth, seat.Height / windowHeight);

    /// <summary>Put the glass as it is now on its sheet. False when there is no sheet to be had.</summary>
    private bool Put(Seat seat, bool now)
    {
        if (Hub.LiveGlass is not { } live || _window is null) return false;
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var r) || r.Width < 1 || r.Height < 1) return false;
        var pad = _liquid is not null ? LiquidLensEffect.PadFor(ActualWidth, ActualHeight, LiquidStrength) : 0;
        if (Under(this, new Rect(0, 0, ActualWidth, ActualHeight), true, pad) is not { } under) return false;
        if (_liquid is not null) _liquid.Pad = PadOf(under.Pad);
        return live.Rest(this, hwnd, under.On.Device, Look(seat, under.View, r.Width, r.Height), _liquid is not null, now);
    }

    // ----- from WPF to the sheet -----

    /// <summary>WPF draws live glass here: see from time to time whether it has come to rest.</summary>
    private void AwaitRest()
    {
        if (_drawn != Drawn.ByWpf) return;
        _still = 0;
        Resting.Wait(this);
    }

    /// <summary>One look. False when it needs no more of them.</summary>
    private bool LookForRest()
    {
        if (_drawn != Drawn.ByWpf || !_hooked) return false;
        var seat = See();
        _still = seat is not null && seat == _seat ? _still + 1 : 0;
        _seat = seat;
        if (seat is not { } s || _still < StillLooks) return true;
        if (!Put(s, true)) { _still = 0; return true; }
        _drawn = Drawn.ByBoth;
        _leaveIn = 0;
        _landIn = LandFrames;
        Watch(true);
        Resting.Count(this);
        return false;
    }

    /// <summary>A frame went by while both draw it.</summary>
    private bool Frame()
    {
        if (_landIn > 0 && --_landIn == 0 && _drawn == Drawn.ByBoth && _backdrop is not null)
        {
            _drawn = Drawn.ByPlate;
            Backdrop = Held;
            Wear();
            UpdateShadowClip();
            Hub.LiveGlass?.NotRead(this);
        }
        if (_leaveIn > 0 && --_leaveIn == 0) Hub.LiveGlass?.Unrest(this);
        return _landIn > 0 || _leaveIn > 0;
    }

    /// <summary>The lens and the edge of the shadow for who draws the glass.</summary>
    private void Wear()
    {
        if (_backdrop is null) return;
        var atRest = _drawn == Drawn.ByPlate;
        System.Windows.Media.Effects.Effect? effect = atRest ? null : _liquid is not null ? _liquid : _lens;
        if (!ReferenceEquals(_backdrop.Effect, effect)) _backdrop.Effect = effect;
        // The liquid lens cuts its own anti-aliased outline from a plain rectangle that also holds what lies beyond the edge.
        _backdrop.CornerRadius = _liquid is not null && !atRest ? new CornerRadius(0) : CornerRadius;
    }

    // ----- and back -----

    /// <summary>Something about its place, shape or visibility may have changed.</summary>
    private void Moved()
    {
        if (_drawn == Drawn.ByWpf || See() == _seat && _seat is not null) return;
        Leave();
        UpdateBackdrop();
    }

    private void OnMaybeMoved(object? sender, EventArgs e) => Moved();

    private void OnTransformSwapped(object? sender, EventArgs e)
    {
        Moved();
        if (_drawn != Drawn.ByWpf) Watch(true);
    }

    /// <summary>
    /// WPF draws the backdrop again, from this frame on; the sheet goes once that is on the screen. The caller sees to it
    /// that the picture WPF draws is the newest (<see cref="UpdateBackdrop"/>).
    /// </summary>
    private void Leave()
    {
        if (_drawn == Drawn.ByWpf) return;
        Watch(false);
        // With Reduced Motion it goes to its new size at once, and what stands out from under it has to go as soon as it can.
        var jumped = _seat is { } old && See() is { } now && !Covers(now, old);
        var alone = _drawn == Drawn.ByPlate;
        _drawn = Drawn.ByWpf;
        _seat = null;
        _landIn = 0;
        if (ReferenceEquals(Backdrop, Held)) Backdrop = _brush;
        Wear();
        if (alone) UpdateShadowClip();
        if (IsVisible && _hooked) { _leaveIn = jumped ? JumpFrames : LeaveFrames; Resting.Count(this); }
        else { _leaveIn = 0; Hub.LiveGlass?.Unrest(this); }
    }

    /// <summary>At rest and only the light or the lens changed, or the whole window moved: the sheet draws it as it is now.</summary>
    private bool Redraw(bool now)
    {
        if (_drawn == Drawn.ByWpf) return false;
        return _seat is { } seat && See() == seat && Put(seat, now);
    }

    // ----- noticing it in the same frame -----

    private static readonly DependencyPropertyDescriptor OpacityOf = DependencyPropertyDescriptor.FromProperty(OpacityProperty, typeof(UIElement));
    private static readonly DependencyPropertyDescriptor VisibilityOf = DependencyPropertyDescriptor.FromProperty(VisibilityProperty, typeof(UIElement));
    private static readonly DependencyPropertyDescriptor TransformOf = DependencyPropertyDescriptor.FromProperty(RenderTransformProperty, typeof(UIElement));
    private readonly List<UIElement> _watched = new();
    private readonly List<Transform> _transforms = new();

    private void Watch(bool on)
    {
        LayoutUpdated -= OnMaybeMoved;
        foreach (var e in _watched)
        {
            OpacityOf.RemoveValueChanged(e, OnMaybeMoved);
            VisibilityOf.RemoveValueChanged(e, OnMaybeMoved);
            TransformOf.RemoveValueChanged(e, OnTransformSwapped);
        }
        foreach (var t in _transforms) t.Changed -= OnMaybeMoved;
        _watched.Clear();
        _transforms.Clear();
        if (!on) return;
        LayoutUpdated += OnMaybeMoved;
        for (DependencyObject? at = this; at is UIElement e; at = VisualTreeHelper.GetParent(at))
        {
            _watched.Add(e);
            OpacityOf.AddValueChanged(e, OnMaybeMoved);
            VisibilityOf.AddValueChanged(e, OnMaybeMoved);
            TransformOf.AddValueChanged(e, OnTransformSwapped);
            if (e.RenderTransform is { IsFrozen: false } t) { _transforms.Add(t); t.Changed += OnMaybeMoved; }
        }
    }

    /// <summary>The sheets are going (live glass stops, or has nothing to copy): WPF draws every glass again.</summary>
    internal static void LeaveSheets() => Resting.LeaveAll();
    /// <summary>There are sheets again: look for glass at rest.</summary>
    internal static void LookForRestAgain() => Resting.Go();

    /// <summary>The glasses WPF draws that may come to rest, and those both draw at the moment. All on the UI thread.</summary>
    private static class Resting
    {
        private static readonly List<GlassSurface> Waiting = new(), Counting = new(), OnSheets = new();
        private static DispatcherTimer? _timer;
        private static int _idle;
        private static TimeSpan _frame;

        public static void Wait(GlassSurface g)
        {
            if (!Waiting.Contains(g)) Waiting.Add(g);
            Go();
        }

        /// <summary>Its window is closing: these lists live as long as the app, and it must not.</summary>
        public static void Drop(GlassSurface g) { Waiting.Remove(g); OnSheets.Remove(g); }

        public static void Go()
        {
            if (Waiting.Count == 0 || Hub.LiveGlass is not { HasSheets: true }) return;
            _idle = 0;
            _timer ??= new DispatcherTimer(DispatcherPriority.Background, Waiting[0].Dispatcher);
            _timer.Tick -= OnTick; _timer.Tick += OnTick;
            _timer.Interval = TimeSpan.FromMilliseconds(LookMs);
            _timer.Start();
        }

        private static void OnTick(object? sender, EventArgs e)
        {
            var before = Waiting.Count;
            Waiting.RemoveAll(g => !g.LookForRest());
            if (Waiting.Count == 0 || Hub.LiveGlass is not { HasSheets: true }) { _timer!.Stop(); return; }
            _idle = Waiting.Count == before ? _idle + 1 : 0;
            var ms = _idle >= RareAfter ? RareLookMs : LookMs;
            if (_timer!.Interval.TotalMilliseconds != ms) _timer.Interval = TimeSpan.FromMilliseconds(ms);
        }

        public static void Count(GlassSurface g)
        {
            if (g._drawn != Drawn.ByWpf && !OnSheets.Contains(g)) OnSheets.Add(g);
            if (Counting.Contains(g)) return;
            Counting.Add(g);
            if (Counting.Count == 1) CompositionTarget.Rendering += OnFrame;
        }

        // Rendering can come more than once for a frame.
        private static void OnFrame(object? sender, EventArgs e)
        {
            if (e is RenderingEventArgs r) { if (r.RenderingTime == _frame) return; _frame = r.RenderingTime; }
            Counting.RemoveAll(g => !g.Frame());
            OnSheets.RemoveAll(g => g._drawn == Drawn.ByWpf);
            if (Counting.Count == 0) CompositionTarget.Rendering -= OnFrame;
        }

        public static void LeaveAll()
        {
            foreach (var g in OnSheets.ToList()) { g.Leave(); g.UpdateBackdrop(); }
            OnSheets.Clear();
        }
    }
}
