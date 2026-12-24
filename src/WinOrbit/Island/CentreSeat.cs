using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// Shows where the middle of the edge is while the island is carried: a faint outline of the island itself, waiting in its
/// place, with a short mark under it. It closes round the island as that comes near, and a ring runs outwards when the
/// two meet. Clicks go through it. It is kept, hidden and idle, for the next drag.
/// </summary>
internal sealed class CentreSeat : Window
{
    private const double Pad = 16, Near = 180, Slack = 9, Hug = 3;

    private readonly Border _outline = Line(1.5), _shade = Line(3.5), _ring = Line(2), _mark = new() { Width = 3, Height = 10, CornerRadius = new CornerRadius(1.5), BorderThickness = new Thickness(0.5) };
    private readonly Grid _root = new() { Opacity = 0 };
    private readonly TranslateTransform _away = new();
    private readonly ScaleTransform _scale = new();
    private string _edge = "Top";
    private bool _leaving;
    private Size _island;
    private CornerRadius _corners;

    private static readonly DependencyProperty SpreadProperty = DependencyProperty.Register("Spread", typeof(double), typeof(CentreSeat),
        new PropertyMetadata(0.0, (d, _) => ((CentreSeat)d).DrawRing()));

    private static Border Line(double thickness) => new() { BorderThickness = new Thickness(thickness) };

    internal CentreSeat()
    {
        Title = "WinOrbit centre";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        IsHitTestVisible = false;
        // Light with a dark edge, so it is there on any wallpaper.
        _outline.BorderBrush = _ring.BorderBrush = Tone(255, 0.95);
        _shade.BorderBrush = Tone(0, 0.3);
        _mark.Background = Tone(255, 0.95);
        _mark.BorderBrush = Tone(0, 0.4);
        _ring.Opacity = 0;
        _root.RenderTransform = _away;
        _root.LayoutTransform = _scale;
        foreach (var part in new[] { _shade, _outline, _ring, _mark }) _root.Children.Add(part);
        Content = _root;
        SourceInitialized += (_, _) => Native.AddExStyle(new WindowInteropHelper(this).Handle,
            Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
    }

    private static SolidColorBrush Tone(byte v, double opacity)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), v, v, v));
        b.Freeze();
        return b;
    }

    /// <summary>Wait at the middle of an edge. The window covers every distance from the edge the island can be carried to.</summary>
    internal void Show(string edge, bool flush, MonitorInfo mon, double islandScale, Size island)
    {
        _edge = edge;
        _leaving = false;
        _scale.ScaleX = _scale.ScaleY = islandScale;
        var side = edge is "Left" or "Right";
        var (h, v) = edge switch
        {
            "Bottom" => (HorizontalAlignment.Center, VerticalAlignment.Bottom),
            "Left" => (HorizontalAlignment.Left, VerticalAlignment.Center),
            "Right" => (HorizontalAlignment.Right, VerticalAlignment.Center),
            _ => (HorizontalAlignment.Center, VerticalAlignment.Top),
        };
        foreach (var part in new[] { _shade, _outline, _ring, _mark }) { part.HorizontalAlignment = h; part.VerticalAlignment = v; }
        (_mark.Width, _mark.Height) = side ? (10, 3) : (3, 10);
        // Room for a capsule that grows on the way (a song starts), or for the open panel.
        double along = side ? Math.Max(200, island.Height + 80) : Math.Max(900, island.Width + 80), across = side ? Math.Max(900, island.Width + 220) : Math.Max(330, island.Height + 220);
        int w = (int)((side ? across : along) * islandScale * mon.Scale), ht = (int)((side ? along : across) * islandScale * mon.Scale);
        var (x, y) = IslandWindow.WindowSpot(edge, (0, 0), flush, mon.Bounds, mon.Work, mon.Scale, w, ht);
        var pad = (int)(Pad * islandScale * mon.Scale);
        (x, y) = edge switch { "Bottom" => (x, y + pad), "Left" => (x - pad, y), "Right" => (x + pad, y), _ => (x, y - pad) };
        Width = w / mon.Scale; Height = ht / mon.Scale;
        _place = (x, y, w, ht);
        if (!IsVisible) Show();
        PutInPlace();
        Motion.To(_root, OpacityProperty, 1, 160);
    }

    private (int X, int Y, int W, int H) _place;
    private void PutInPlace() => Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, _place.X, _place.Y, _place.W, _place.H, Native.SWP_NOACTIVATE);

    // Moved to a display with another scale, Windows gives the window a size and place of its own.
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (_place.W > 0) Dispatcher.BeginInvoke(PutInPlace);
    }

    /// <summary>The island is <paramref name="along"/> px from the middle and <paramref name="away"/> px from the edge.</summary>
    internal void Follow(double along, double away, double width, double height, CornerRadius corners)
    {
        if (!IsVisible) return;
        (_island, _corners) = (new Size(width, height), corners);
        var near = Closeness(along);
        (_away.X, _away.Y) = _edge switch { "Bottom" => (0, -away), "Left" => (away, 0), "Right" => (-away, 0), _ => (0.0, away) };
        var gap = Hug + Slack * (1 - near);
        Wrap(_outline, gap);
        Wrap(_shade, gap + 1);
        _outline.Opacity = 0.38 + 0.52 * near;
        _shade.Opacity = 0.5 + 0.4 * near;
        // The mark sits past the outline, on the side away from the edge.
        var far = Pad + 1 + (_edge is "Left" or "Right" ? width : height) + Hug + Slack + 6;
        _mark.Margin = At(far);
        _mark.Opacity = 0.45 + 0.5 * near;
        DrawRing();
    }

    /// <summary>0 far from the middle, 1 on it.</summary>
    internal static double Closeness(double along)
    {
        var t = 1 - Math.Clamp(Math.Abs(along) / Near, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private Thickness At(double fromEdge) => _edge switch
    {
        "Bottom" => new Thickness(0, 0, 0, fromEdge), "Left" => new Thickness(fromEdge, 0, 0, 0), "Right" => new Thickness(0, 0, fromEdge, 0), _ => new Thickness(0, fromEdge, 0, 0),
    };

    private void Wrap(Border line, double gap)
    {
        line.Width = _island.Width + 2 * gap;
        line.Height = _island.Height + 2 * gap;
        line.Margin = At(Pad + 1 - gap);
        double R(double r) => r <= 0 ? 0 : r + gap;
        line.CornerRadius = new CornerRadius(R(_corners.TopLeft), R(_corners.TopRight), R(_corners.BottomRight), R(_corners.BottomLeft));
    }

    /// <summary>One ring runs outwards and fades.</summary>
    internal void Ring()
    {
        if (!IsVisible || Motion.Intensity <= 0.01) return;
        Springs.Stop(this, SpreadProperty);
        SetValue(SpreadProperty, 0.0);
        Springs.To(this, SpreadProperty, 1, 0.62, Springs.Smooth);
    }

    private void DrawRing()
    {
        var spread = (double)GetValue(SpreadProperty);
        var on = spread is > 0 and < 0.995 && _island.Width > 0;
        _ring.Opacity = on ? 0.8 * (1 - spread) : 0;
        if (on) Wrap(_ring, Hug + spread * (Pad - Hug - 1));
    }

    /// <summary>The island has been put down: fade out, a moment later when it was put down here.</summary>
    internal void Leave(bool centred)
    {
        if (!IsVisible) return;
        _leaving = true;
        Motion.To(_root, OpacityProperty, 0, centred ? 480 : 200, null, () => { if (_leaving) Hide(); });
    }
}
