using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

// Four short-lived strips carry the light along the edges. The ripple has a window of its own under them, so the light is
// the same with it or without it.
internal sealed class EdgeLight
{
    private readonly List<Window> _strips = [];
    private readonly List<GlowCentre> _ripples = [];
    private readonly Stopwatch _clock = new();
    private readonly FrameLoop _frames;
    private readonly DispatcherTimer _expiry = new(DispatcherPriority.Normal);
    private bool _scene;

    internal EdgeLight()
    {
        _expiry.Tick += (_, _) => Clear();
        _frames = new FrameLoop(_ =>
        {
            var seconds = _clock.Elapsed.TotalSeconds / Motion.TimeScale;
            foreach (var ripple in _ripples) ripple.Draw(seconds);
        });
    }

    internal void Clear()
    {
        _expiry.Stop();
        _frames.Run(false);
        _scene = false;
        foreach (var ripple in _ripples) ripple.Release();
        _ripples.Clear();
        foreach (var strip in _strips) strip.Close();
        _strips.Clear();
    }

    /// <summary>Stops the light if it is a charging animation, and says whether it was.</summary>
    internal bool EndCharging()
    {
        if (!_scene) return false;
        Clear();
        return true;
    }

    internal static IEnumerable<(GlowEdge Side, Int32Rect Box)> Bounds(int x, int y, int w, int h, double scale)
    {
        var depth = Math.Min(Math.Min(w, h) / 12, (int)Math.Round(62 * Math.Clamp(scale, 1, 4)));
        if (depth < 1) yield break;
        // Feathered corners overlap; no hard mitres or dark breaks between sides.
        yield return (GlowEdge.Top, new(x, y, w, depth));
        yield return (GlowEdge.Right, new(x + w - depth, y, depth, h));
        yield return (GlowEdge.Bottom, new(x, y + h - depth, w, depth));
        yield return (GlowEdge.Left, new(x, y, depth, h));
    }

    /// <param name="edges">Whether light runs along the edges.</param>
    /// <param name="ripple">Whether rings run out from the middle.</param>
    /// <param name="scene">The battery's level to show in the middle, if any.</param>
    internal bool Play(IEnumerable<MonitorInfo> monitors, GlowCue cue, int strength, Color? album, GlowEdge origin, bool ripple,
        Func<string, Window?>? island = null, ChargeScene? scene = null, bool edges = true)
    {
        Clear();
        if (!GlowEffect.Available) { ripple = false; scene = null; }
        bool still = Still;
        var light = still ? TimeSpan.FromSeconds(1.15) : Length(false);
        var length = scene is null ? light : still ? TimeSpan.FromSeconds(StillScene) : Length(true);
        ripple &= !still;
        try
        {
            foreach (var monitor in monitors)
            {
                var r = monitor.Bounds;
                if (ripple || scene is not null)
                {
                    var under = Ripple(monitor, cue, strength, album, island?.Invoke(monitor.Device), ripple, scene, still);
                    _strips.Add(under);
                    under.Show();
                }
                if (!edges) continue;
                foreach (var (side, box) in Bounds(r.Left, r.Top, r.Width, r.Height, monitor.Scale))
                {
                    var path = GlowPath.For(side, origin, r.Width, r.Height);
                    var band = new GlowBand(side, path, cue, strength, album, still);
                    var window = Strip(box, monitor.Scale, band);
                    _strips.Add(window);
                    window.Show();
                }
            }
            if (_strips.Count == 0) return false;
            // Start together after all HWNDs exist, even when the first display takes time to create.
            if (!still)
                foreach (var strip in _strips) (strip.Content as GlowBand)?.Start(light);
            else
                foreach (var held in _ripples) Hold(held, length);
            if (_ripples.Count > 0 && !still)
            {
                _clock.Restart();
                _frames.Run(true);
            }
            _expiry.Interval = (_ripples.Count > 0 ? length : light) + TimeSpan.FromMilliseconds(50);
            _expiry.Start();
            _scene = scene is not null;
            return true;
        }
        catch (Exception ex)
        {
            Clear();
            Log.WarnOnce("Edge glow", ex);
            return false;
        }
    }

    /// <summary>Whether the light stands still: Reduced Motion, or Windows' own animations are off.</summary>
    internal static bool Still => Motion.Intensity <= 0.01 || !SystemParameters.ClientAreaAnimation;

    /// <summary>With Reduced Motion the scene is one still picture, long enough to read the figure.</summary>
    private const double StillScene = 2.4;

    private static void Hold(GlowCentre scene, TimeSpan length)
    {
        scene.Draw(SceneWave.Settled + 0.25);
        var fade = new DoubleAnimationUsingKeyFrames { Duration = length };
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.12)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.85)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        scene.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>How long a moving glow takes: with its ripple, or with the battery's level in the middle.</summary>
    internal static TimeSpan Length(bool level) => TimeSpan.FromSeconds((level ? ChargeWave.Seconds : GlowWave.Seconds) * Motion.TimeScale);

    private Window Ripple(MonitorInfo monitor, GlowCue cue, int strength, Color? album, Window? island, bool rings, ChargeScene? scene, bool still)
    {
        var r = monitor.Bounds;
        // One row short of the screen: Windows treats a window that covers all of it as a full-screen app.
        var box = new Int32Rect(r.Left, r.Top, r.Width, r.Height - 1);
        var ripple = new GlowCentre(box.Width, box.Height, cue, strength, album, rings, scene, scene?.Style == ChargeStyle.Liquid ? Mouth(box, island) : null);
        _ripples.Add(ripple);
        // To bend what is behind it, it needs one picture of the screen. Only while Live glass takes pictures of this
        // screen too: the user said yes to that. It stays in memory and goes when the ripple does. A still scene is drawn
        // before a picture could be there, so none is taken.
        if (!still && Hub.Ready && Hub.LiveGlass is { } glass && glass.Capturing(monitor.Device))
            _ = Behind(ripple, box, Missing(box, glass.HiddenFromCapture.Where(w => w != island && w.IsVisible)));
        return Strip(box, monitor.Scale, ripple, island);
    }

    /// <summary>Where these windows are on the ripple's screen, as parts of it from 0 to 1.</summary>
    private static List<Rect> Missing(Int32Rect box, IEnumerable<Window> windows)
    {
        List<Rect> parts = [];
        foreach (var window in windows)
            if (Native.GetWindowRect(new WindowInteropHelper(window).Handle, out var r) && Part(box, r) is { } part) parts.Add(part);
        return parts;
    }

    internal static Rect? Part(Int32Rect box, Native.RECT window)
    {
        double left = Math.Max(window.Left, box.X), top = Math.Max(window.Top, box.Y);
        double right = Math.Min(window.Right, box.X + box.Width), bottom = Math.Min(window.Bottom, box.Y + box.Height);
        return right <= left || bottom <= top ? null
            : new Rect((left - box.X) / box.Width, (top - box.Y) / box.Height, (right - left) / box.Width, (bottom - top) / box.Height);
    }

    /// <summary>Where an island at the top of the screen takes the bubbles in.</summary>
    private static Point? Mouth(Int32Rect box, Window? island) =>
        island is not null && Hub.Settings.Island.Edge == "Top" && Native.GetWindowRect(new WindowInteropHelper(island).Handle, out var r) ? Mouth(box, r) : null;

    internal static Point Mouth(Int32Rect box, Native.RECT island)
    {
        double unit = Math.Min(box.Width, box.Height);
        return new(((island.Left + island.Right) / 2d - box.X - box.Width / 2d) / unit, (island.Top - box.Y - box.Height / 2d) / unit + 0.022);
    }

    private async Task Behind(GlowCentre ripple, Int32Rect box, IReadOnlyList<Rect> missing)
    {
        try
        {
            var picture = await Task.Run(() => Snapshot.CaptureScreens(box.X, box.Y, box.Width, box.Height));
            if (_ripples.Contains(ripple)) ripple.Behind(picture, missing);
        }
        catch (Exception ex) { Log.WarnOnce("Ripple picture", ex); }   // it stays a ripple of light
    }

    /// <param name="below">A window it must stay under, so the ripple never covers the island.</param>
    internal static Window Strip(Int32Rect box, double dpi, UIElement content, Window? below = null)
    {
        var scale = dpi > 0 ? dpi : 1;
        var window = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = Brushes.Transparent, ShowActivated = false,
            ShowInTaskbar = false, Topmost = true, IsHitTestVisible = false, Focusable = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = box.X / scale, Top = box.Y / scale, Width = box.Width / scale, Height = box.Height / scale,
            Content = content
        };
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            Native.AddExStyle(handle, Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            Native.SetWindowDisplayAffinity(handle, Native.WDA_EXCLUDEFROMCAPTURE);
            Place();
        };
        // On a display with another scale Windows resizes the new window, so put it back on the edge afterwards.
        window.DpiChanged += (_, _) => window.Dispatcher.BeginInvoke(Place);
        return window;

        void Place()
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            Native.SetWindowPos(handle, Native.HWND_TOPMOST, box.X, box.Y, box.Width, box.Height, Native.SWP_NOACTIVATE);
            if (below is not null && new WindowInteropHelper(below).Handle is var over && over != IntPtr.Zero)
                Native.SetWindowPos(handle, over, 0, 0, 0, 0, Native.SWP_NOACTIVATE | Native.SWP_NOMOVE | Native.SWP_NOSIZE);
        }
    }

    // Hue families describe the event. Music follows the cover when the island has already sampled it.
    internal static (double Hue, double Spread) Hues(GlowCue cue, Color? album) => cue switch
    {
        GlowCue.Full => (139, 16),
        GlowCue.Charging => (172, 32),
        GlowCue.Connected => (206, 43),
        GlowCue.Disconnected => (18, 18),
        GlowCue.Low => (14, 24),
        GlowCue.Attention => (38, 18),
        GlowCue.Failure => (356, 18),
        GlowCue.Success => (154, 24),
        _ => (album is Color c && ColorMath.ToHsl(c).S > 0.15 ? ColorMath.ToHsl(c).H : 282, 52)
    };
}
