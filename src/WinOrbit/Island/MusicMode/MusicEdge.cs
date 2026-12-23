using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// The edge light: a comet in the cover's colours that goes slowly round the edge of Music Mode, a little brighter
/// when the music is louder, over a faint glow that stays. It is made of soft round lights drawn once and only moved.
/// Not moving (Reduced Motion, on battery), just the faint glow is there.
/// </summary>
internal sealed class MusicEdge : FrameworkElement
{
    /// <summary>Seconds for one lap.</summary>
    internal const double Lap = 6;
    private const int Lights = 44;
    /// <summary>How much of the way round the tail reaches, and how far the light reaches in (at 1360 × 800).</summary>
    private const double Tail = 0.34, Depth = 62;
    /// <summary>The comet's brightness in silence. Loud music brings it to 1.</summary>
    internal const double Quiet = 0.55;

    private readonly VisualCollection _visuals;
    private readonly DrawingVisual _rim = new();
    private readonly DrawingVisual[] _lights = new DrawingVisual[Lights];
    private readonly TranslateTransform[] _at = new TranslateTransform[Lights];
    private readonly FrameLoop _loop;
    private readonly Func<double> _loudness;
    private Color _colour = Colors.White;
    private double _lap = 0.12, _level = Quiet, _heard, _next, _shown;
    private bool _moving;

    /// <param name="loudness">How loud it is now, 0 to 1. Asked 20 times a second.</param>
    internal MusicEdge(Func<double> loudness)
    {
        _loudness = loudness;
        _visuals = new VisualCollection(this) { _rim };
        IsHitTestVisible = false;
        for (var i = Lights - 1; i >= 0; i--) _visuals.Add(_lights[i] = new DrawingVisual { Transform = _at[i] = new TranslateTransform(), Opacity = 0 });
        _loop = new FrameLoop(Step);
        SizeChanged += (_, _) => Draw();
    }

    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];

    /// <summary>The cover's colour. The comet dips and comes back in the new one.</summary>
    internal Color Colour { set { if (_colour == value) return; _colour = value; _shown = 0; Draw(); } }

    /// <summary>Go round, or stay where it is.</summary>
    internal void Move(bool on)
    {
        if (on == _moving) return;
        _moving = on;
        _loop.Run(on);
    }

    /// <summary>Without its movement the comet would be a smear in a corner, so only the faint glow is left.</summary>
    internal void Rest()
    {
        Move(false);
        _shown = 0;
        foreach (var light in _lights) light.Opacity = 0;
    }

    /// <summary>The point a share (0 to 1) of the way round, clockwise from the top left corner.</summary>
    internal static Point Along(double share, double width, double height)
    {
        var d = (share - Math.Floor(share)) * 2 * (width + height);
        if (d <= width) return new(d, 0);
        if ((d -= width) <= height) return new(width, d);
        if ((d -= height) <= width) return new(width - d, height);
        return new(0, Math.Max(0, height - (d - width)));
    }

    /// <summary>How bright one light of the comet is: a soft nose, the brightest just behind it, then a long tail.</summary>
    internal static double Shine(int light) => light < 3 ? (light + 1) / 3.0 : Math.Pow(1 - (light - 2) / (double)(Lights - 2), 1.25);

    private void Step(double dt)
    {
        if ((_next -= dt) <= 0)
        {
            _next = Math.Max(_next + LevelBars.Every, 0);
            _heard = Math.Clamp(_loudness(), 0, 1);
        }
        // It swells and sinks over most of a second, so it breathes with the music and can't flash.
        _level = FrameLoop.Follow(_level, Quiet + (1 - Quiet) * _heard, dt, 0.35, 0.7);
        _shown = FrameLoop.Follow(_shown, 1, dt, 0.5, 0.5);
        _lap += dt / Lap;
        if (_lap >= 1) _lap -= 1;
        Place();
    }

    private void Place()
    {
        double w = ActualWidth, h = ActualHeight;
        for (var i = 0; i < Lights; i++)
        {
            var p = Along(_lap - i * Tail / Lights, w, h);
            (_at[i].X, _at[i].Y) = (p.X, p.Y);
            _lights[i].Opacity = _level * _shown * Shine(i);
        }
    }

    private void Draw()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var unit = ConstellationMap.Unit(w, h);
        var r = Depth * unit;
        var vivid = Vivid(_colour);
        var (hue, colour, light) = ColorMath.ToHsl(vivid);
        // The nose is a little lighter and the tail turns towards the neighbouring hue.
        var parts = new BitmapSource[Lights / 4];
        for (var i = 0; i < parts.Length; i++)
        {
            var k = i / (parts.Length - 1.0);
            var tint = colour < 0.08 ? vivid : ColorMath.FromHsl(hue - 40 * k, colour, light);
            parts[i] = Light(ColorMath.Lerp(tint, Colors.White, 0.3 * Math.Pow(1 - k, 4)));
        }
        for (var i = 0; i < Lights; i++)
            using (var dc = _lights[i].RenderOpen()) dc.DrawImage(parts[i * parts.Length / Lights], new Rect(-r, -r, 2 * r, 2 * r));

        using (var dc = _rim.RenderOpen())
        {
            var deep = r * 0.7;
            dc.DrawRectangle(Fade(new(0, 0), new(0, 1)), null, new Rect(0, 0, w, deep));
            dc.DrawRectangle(Fade(new(0, 1), new(0, 0)), null, new Rect(0, h - deep, w, deep));
            dc.DrawRectangle(Fade(new(0, 0), new(1, 0)), null, new Rect(0, 0, deep, h));
            dc.DrawRectangle(Fade(new(1, 0), new(0, 0)), null, new Rect(w - deep, 0, deep, h));
        }
        Place();   // also while it stands still: the edges may have moved
    }

    private LinearGradientBrush Fade(Point from, Point to)
    {
        var c = Vivid(_colour);
        var brush = new LinearGradientBrush { StartPoint = from, EndPoint = to };
        foreach (var (at, a) in new[] { (0.0, 0x42), (0.12, 0x28), (0.45, 0x0D), (1.0, 0) }) brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, c.R, c.G, c.B), at));
        brush.Freeze();
        return brush;
    }

    /// <summary>The colour with its strength back: light in a colour, not milk. Grey covers stay grey.</summary>
    internal static Color Vivid(Color c)
    {
        var (hue, colour, light) = ColorMath.ToHsl(c);
        return colour < 0.08 ? c : ColorMath.FromHsl(hue, Math.Max(colour, 0.92), Math.Clamp(light, 0.56, 0.64));
    }

    /// <summary>One soft round light, as a small picture.</summary>
    private static BitmapSource Light(Color c)
    {
        const int size = 96;
        var px = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                double dx = (x + 0.5) / size * 2 - 1, dy = (y + 0.5) / size * 2 - 1, k = Math.Max(0, 1 - Math.Sqrt(dx * dx + dy * dy));
                k = 0.38 * k * k * (3 - 2 * k) + 0.24 * Math.Pow(k, 2.4);   // a wide haze and a brighter heart, without an edge between one light and the next
                var i = (y * size + x) * 4;
                (px[i], px[i + 1], px[i + 2], px[i + 3]) = ((byte)(c.B * k), (byte)(c.G * k), (byte)(c.R * k), (byte)(255 * k));
            }
        var picture = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, px, size * 4);
        picture.Freeze();
        return picture;
    }
}
