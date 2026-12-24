using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Island;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using WinOrbit.Widgets;

namespace WinOrbit.Shell;

/// <summary>
/// A look picked in the settings window spreads from the click. The window as it was lies on top as one picture, and a
/// circle opens in it with a thin light on its rim. Undo runs it backwards: the circle closes. The island and the widgets
/// come up in the new look, the nearest first. Only for a look chosen by hand, never for a slider, the clock or Windows.
/// </summary>
internal sealed class ThemeSpread : FrameworkElement
{
    internal const double Seconds = 0.52, Fade = 0.15;
    /// <summary>The island and widgets: how dim they start, how long they take, and the longest any of them waits.</summary>
    private const double Dim = 0.35, Rise = 0.28, Wait = 0.22;
    private const double Glow = 34;

    private readonly DrawingVisual _old = new(), _rim = new();
    private readonly FrameLoop _loop;
    private readonly Panel _host;
    private readonly BitmapSource _picture;
    private readonly Rect _place;
    private readonly Point _from;
    private readonly bool _closing;
    private readonly double _reach, _seconds = Seconds * Motion.TimeScale;
    private readonly Color _light;
    private readonly Pen _line;
    private double _time;

    private ThemeSpread(Panel host, BitmapSource picture, Rect place, Point from, bool closing, Color accent)
    {
        (_host, _picture, _place, _from, _closing) = (host, picture, place, from, closing);
        _reach = Reach(from, place);
        _light = accent;
        _line = new Pen(new SolidColorBrush(ColorMath.Lerp(accent, Colors.White, 0.4)), 1.8);
        _line.Freeze();
        IsHitTestVisible = false;
        AddVisualChild(_old);
        AddVisualChild(_rim);
        _loop = new FrameLoop(Step, full: true);
        Panel.SetZIndex(this, 9000);   // under the two dots RenderGuard looks for
        Unloaded += (_, _) => _loop.Run(false);
    }

    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int index) => index == 0 ? _old : _rim;

    /// <summary>Makes the change, and lets it spread when it was made in the settings window.</summary>
    /// <param name="closing">The change takes something back.</param>
    internal static void Change(Action change, bool closing = false)
    {
        var window = Application.Current?.Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsVisible && w.WindowState != WindowState.Minimized);
        if (window?.Content is not Panel host || !GlowEffect.Available || Take(window, host) is not { } old) { change(); return; }
        var from = Origin(host);
        // A click during another spread: the picture just taken shows it half way, so the new one goes on from there.
        foreach (var running in host.Children.OfType<ThemeSpread>().ToList()) running.End();
        change();
        var spread = new ThemeSpread(host, old.Picture, old.Place, from, closing, (window.TryFindResource("T.Accent") as SolidColorBrush)?.Color ?? Hub.Theme.Accent);
        if (host is Grid grid)
        {
            Grid.SetColumnSpan(spread, Math.Max(1, grid.ColumnDefinitions.Count));
            Grid.SetRowSpan(spread, Math.Max(1, grid.RowDefinitions.Count));
        }
        host.Children.Add(spread);
        if (Motion.Intensity <= 0.01) { spread.FadeOut(); return; }
        spread.Draw();
        spread._loop.Run(true);
        Others(window, host.PointToScreen(from));
    }

    /// <summary>The window as it is on the screen now, glass and all, and where it lies in <paramref name="host"/>.</summary>
    private static (BitmapSource Picture, Rect Place)? Take(Window window, Panel host)
    {
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (!Native.GetWindowRect(handle, out var r) || r.Width < 50 || r.Height < 50) return null;
            if (RenderGuard.Snap(handle, r.Width, r.Height) is not { } px || RenderGuard.IsFlat(px, r.Width, r.Height)) return null;
            var picture = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgr32, null, px, r.Width * 4);
            picture.Freeze();
            return (picture, new Rect(host.PointFromScreen(new Point(r.Left, r.Top)), host.PointFromScreen(new Point(r.Right, r.Bottom))));
        }
        catch (Exception ex) { Log.WarnOnce("Theme change picture", ex); return null; }   // the look still changes, at once
    }

    /// <summary>Where the change was made: the pointer, or the control the keyboard is on.</summary>
    private static Point Origin(Panel host)
    {
        var focus = Keyboard.FocusedElement is FrameworkElement f && host.IsAncestorOf(f)
            ? f.TranslatePoint(new Point(f.ActualWidth / 2, f.ActualHeight / 2), host) : (Point?)null;
        return Start(InputManager.Current.MostRecentInputDevice is KeyboardDevice, Mouse.GetPosition(host), focus, host.RenderSize);
    }

    internal static Point Start(bool keyboard, Point mouse, Point? focus, Size size)
    {
        var all = new Rect(size);
        if (!keyboard && all.Contains(mouse)) return mouse;
        return focus is { } f && all.Contains(f) ? f : new Point(size.Width / 2, size.Height / 2);
    }

    /// <summary>How far it is to the farthest corner, plus the width of the light.</summary>
    internal static double Reach(Point from, Rect area) =>
        new[] { area.TopLeft, area.TopRight, area.BottomLeft, area.BottomRight }.Max(c => (c - from).Length) + 20;

    /// <summary>How wide the circle is (0 to 1) after a share of the time: off quickly, landing softly.</summary>
    internal static double Open(double time, bool closing)
    {
        time = Math.Clamp(time, 0, 1);
        var open = 1 - Math.Pow(1 - time, 2.4);
        return closing ? 1 - open : open;
    }

    private void Step(double dt)
    {
        // The first frames build the new look and take long; the circle doesn't jump ahead because of them.
        _time += Math.Min(dt, 1 / 30d) / _seconds;
        if (_time >= 1) { End(); return; }
        Draw();
    }

    private void Draw()
    {
        var open = Open(_time, _closing);
        var circle = new EllipseGeometry(_from, open * _reach, open * _reach);
        // Opening, the old look is all round the circle. Closing, it is what is still inside.
        var clip = _closing ? (Geometry)circle : new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(_place), circle);
        clip.Freeze();
        using (var dc = _old.RenderOpen())
        {
            dc.PushClip(clip);
            dc.DrawImage(_picture, _place);
        }
        _rim.Opacity = Math.Min(1, 3 * (1 - _time));
        using (var dc = _rim.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(_place));
            double r = circle.RadiusX, outer = r + Glow;
            dc.DrawEllipse(Ring(r), null, _from, outer, outer);
            dc.DrawEllipse(null, _line, _from, r, r);
        }
    }

    /// <summary>Light that is brightest on the rim and dies away to both sides.</summary>
    private RadialGradientBrush Ring(double r)
    {
        double outer = r + Glow;
        GradientStop At(double opacity, double where) => new(_light.Alpha(opacity), Math.Max(0, where) / outer);
        var ring = new RadialGradientBrush(new GradientStopCollection { At(0, r - Glow), At(0.12, r - Glow * 0.4), At(0.42, r), At(0.12, r + Glow * 0.4), At(0, outer) });
        ring.Freeze();
        return ring;
    }

    /// <summary>Reduced Motion: nothing travels, the old look just goes.</summary>
    private void FadeOut()
    {
        using (var dc = _old.RenderOpen()) dc.DrawImage(_picture, _place);
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(Fade));
        fade.Completed += (_, _) => End();
        BeginAnimation(OpacityProperty, fade);
    }

    private void End()
    {
        _loop.Run(false);
        _host.Children.Remove(this);
    }

    /// <summary>
    /// The island and the widgets have see-through edges, so a picture of them would show the desktop twice. They change
    /// at once and come up again, the ones near the click first.
    /// </summary>
    private static void Others(Window window, Point click)
    {
        foreach (Window other in Application.Current.Windows)
        {
            if (other == window || !other.IsVisible || other is not (IslandWindow or WidgetWindow) || other.Content is not UIElement content) continue;
            if (content.HasAnimatedProperties || !Native.GetWindowRect(new WindowInteropHelper(other).Handle, out var r)) continue;
            var away = (new Point((r.Left + r.Right) / 2d, (r.Top + r.Bottom) / 2d) - click).Length;
            var wait = TimeSpan.FromSeconds(Later(away) * Motion.TimeScale);
            var rise = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            var full = content.Opacity;
            rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(full * Dim, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(full * Dim, KeyTime.FromTimeSpan(wait)));
            rise.KeyFrames.Add(new EasingDoubleKeyFrame(full, KeyTime.FromTimeSpan(wait + TimeSpan.FromSeconds(Rise * Motion.TimeScale)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            content.BeginAnimation(OpacityProperty, rise);
        }
    }

    /// <summary>Seconds one of them waits, by how many pixels away it is.</summary>
    internal static double Later(double away) => Wait * Math.Clamp(away / 1600, 0, 1);
}
