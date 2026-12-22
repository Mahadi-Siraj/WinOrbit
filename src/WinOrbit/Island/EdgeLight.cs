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

    internal bool Play(IEnumerable<MonitorInfo> monitors, GlowCue cue, int strength, Color? album, GlowEdge origin)
    {
        Clear();
        bool still = Motion.Intensity <= 0.01 || !SystemParameters.ClientAreaAnimation;
        var duration = TimeSpan.FromSeconds(still ? 1.15 : GlowWave.Seconds * Motion.TimeScale);
        try
        {
            foreach (var monitor in monitors)
            {
                var r = monitor.Bounds;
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
                foreach (var strip in _strips) ((GlowBand)strip.Content).Start(duration);
            _expiry.Interval = duration + TimeSpan.FromMilliseconds(50);
            _expiry.Start();
            return true;
        }
        catch (Exception ex)
        {
            Clear();
            Log.WarnOnce("Edge glow", ex);
            return false;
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
            Place();
        };
        // On a display with another scale Windows resizes the new window, so put it back on the edge afterwards.
        window.DpiChanged += (_, _) => window.Dispatcher.BeginInvoke(Place);
        return window;

        void Place()
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero)
                Native.SetWindowPos(handle, Native.HWND_TOPMOST, box.X, box.Y, box.Width, box.Height, Native.SWP_NOACTIVATE);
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
