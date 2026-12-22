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

// Four short-lived strips keep the middle of the screen free of layered windows, even on a 4K display.
internal sealed class EdgeLight
{
    private readonly List<Window> _strips = [];
    private readonly DispatcherTimer _expiry = new(DispatcherPriority.Normal);

    internal EdgeLight() => _expiry.Tick += (_, _) => Clear();

    internal void Clear()
    {
        _expiry.Stop();
        foreach (var strip in _strips) strip.Close();
        _strips.Clear();
    }

    internal enum Side { Top, Right, Bottom, Left }
    internal static IEnumerable<(Side Side, Int32Rect Box)> Bounds(int x, int y, int w, int h, double scale)
    {
        var depth = Math.Min(Math.Min(w, h) / 12, (int)Math.Round(62 * Math.Clamp(scale, 1, 4)));
        if (depth < 1) yield break;
        // Feathered corners overlap; no hard mitres or dark breaks between sides.
        yield return (Side.Top, new(x, y, w, depth));
        yield return (Side.Right, new(x + w - depth, y, depth, h));
        yield return (Side.Bottom, new(x, y + h - depth, w, depth));
        yield return (Side.Left, new(x, y, depth, h));
    }

    internal void Play(IEnumerable<MonitorInfo> monitors, GlowCue cue, int strength, Color? album)
    {
        Clear();
        bool still = Motion.Intensity <= 0 || !SystemParameters.ClientAreaAnimation;
        var duration = TimeSpan.FromMilliseconds(still ? 1150 : 1550 * Motion.TimeScale);
        try
        {
            foreach (var monitor in monitors)
            {
                var r = monitor.Bounds;
                foreach (var (side, box) in Bounds(r.Left, r.Top, r.Width, r.Height, monitor.Scale))
                {
                    var band = Band(side, cue, strength, album, still, duration);
                    var window = Strip(box, monitor.Scale, band);
                    _strips.Add(window);
                    window.Show();
                }
            }
            if (_strips.Count == 0) return;
            _expiry.Interval = duration + TimeSpan.FromMilliseconds(50);
            _expiry.Start();
        }
        catch (Exception ex)
        {
            Clear();
            Log.WarnOnce("Edge glow", ex);
        }
    }

    internal static Window Strip(Int32Rect box, double dpi, UIElement content)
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
            Native.SetWindowPos(handle, Native.HWND_TOPMOST, box.X, box.Y, box.Width, box.Height, Native.SWP_NOACTIVATE);
        };
        return window;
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

    // The same brush is mapped clockwise along each edge. A narrower luminous core rides on the
    // broad colour wash. Light falls off toward the desktop independently of the travelling hue.
    internal static Grid Band(Side side, GlowCue cue, int strength, Color? album, bool still, TimeSpan duration)
    {
        bool horizontal = side is Side.Top or Side.Bottom;
        bool reverse = side is Side.Bottom or Side.Left;
        Point Along(double t)
        {
            if (reverse) t = 1 - t;
            return horizontal ? new Point(t, 0.5) : new Point(0.5, t);
        }
        Point Inward(double t)
        {
            if (side is Side.Right or Side.Bottom) t = 1 - t;
            return horizontal ? new Point(0.5, t) : new Point(t, 0.5);
        }
        var (hue, spread) = Hues(cue, album);
        var wash = new LinearGradientBrush { StartPoint = Along(0), EndPoint = Along(1), SpreadMethod = GradientSpreadMethod.Repeat };
        void Light(double at, double shift, double light, double opacity) =>
            wash.GradientStops.Add(new GradientStop(ColorMath.FromHsl(hue + spread * shift, 0.96, light).Alpha(opacity), at));
        Light(0, 0, 0.55, 0.86);
        Light(0.17, 1, 0.64, 0.98);
        Light(0.36, 0.28, 0.52, 0.72);
        Light(0.58, -1, 0.57, 0.96);
        Light(0.73, -0.45, 0.78, 1);
        Light(0.87, 0.16, 0.54, 0.78);
        Light(1, 0, 0.55, 0.86);

        var mist = new LinearGradientBrush { StartPoint = Inward(0), EndPoint = Inward(1) };
        foreach (var (at, opacity) in new[] { (0d, 1d), (0.035, 0.94), (0.09, 0.64), (0.24, 0.34), (0.5, 0.13), (0.8, 0.025), (1, 0) })
            mist.GradientStops.Add(new GradientStop(Colors.White.Alpha(opacity), at));
        var peak = Math.Clamp(strength, 10, 100) / 100.0;
        var band = new Grid { Background = wash, OpacityMask = mist, Opacity = still ? peak * 0.65 : 0 };
        if (still) return band;

        var travel = cue is GlowCue.Disconnected or GlowCue.Low or GlowCue.Failure ? -0.34 : 0.47;
        var shift = new TranslateTransform();
        wash.RelativeTransform = shift;
        shift.BeginAnimation(horizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty,
            new DoubleAnimation(0, reverse ? -travel : travel, duration) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
        var envelope = new DoubleAnimationUsingKeyFrames { Duration = duration, FillBehavior = FillBehavior.Stop };
        envelope.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        envelope.KeyFrames.Add(new SplineDoubleKeyFrame(peak, KeyTime.FromPercent(0.21), new KeySpline(0.18, 0.6, 0.4, 1)));
        envelope.KeyFrames.Add(new SplineDoubleKeyFrame(peak * 0.85, KeyTime.FromPercent(0.43), new KeySpline(0.35, 0, 0.65, 1)));
        envelope.KeyFrames.Add(new SplineDoubleKeyFrame(0, KeyTime.FromPercent(1), new KeySpline(0.26, 0, 0.4, 1)));
        band.BeginAnimation(UIElement.OpacityProperty, envelope);
        return band;
    }
}
