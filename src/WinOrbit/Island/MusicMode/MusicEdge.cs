using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// The edge light: a comet in the cover's colours that goes slowly round the edge of Music Mode, a little brighter
/// when the music is louder, over a faint glow that stays. Play sends it off and its tail streams out behind it; pause
/// lets it roll out and gather into one light. It is made of soft round lights drawn once and only moved.
/// Not moving (Reduced Motion, on battery), just the faint glow is there.
/// </summary>
internal sealed class MusicEdge : FrameworkElement
{
    /// <summary>Seconds for one lap.</summary>
    internal const double Lap = 6;
    internal const int Lights = 60;
    /// <summary>How much of the way round the tail reaches, and how far the light reaches in (at 1360 × 800).</summary>
    private const double Tail = 0.5, Depth = 62;
    /// <summary>The comet's brightness in silence. Loud music brings it to 1.</summary>
    internal const double Quiet = 0.55;
    /// <summary>Seconds to get going, and to roll out.</summary>
    internal const double Launch = 0.4, RollOut = 0.8;

    private readonly VisualCollection _visuals;
    private readonly DrawingVisual _rim = new();
    private readonly DrawingVisual[] _lights = new DrawingVisual[Lights];
    private readonly TranslateTransform[] _at = new TranslateTransform[Lights];
    private readonly FrameLoop _loop;
    private readonly Func<double> _loudness;
    private Color _colour = Colors.White, _second = Colors.White;
    private double _lap = 0.12, _level = Quiet, _heard, _next, _shown, _going;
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

    /// <summary>The cover's two colours: the nose has the first, the tail ends in the second. The comet dips and comes back in the new ones.</summary>
    internal void Paint(Color first, Color second)
    {
        if (_colour == first && _second == second) return;
        (_colour, _second) = (first, second);
        if (_loop.Running) _shown = 0;   // standing still nothing would bring it back, so it changes colour where it rests
        Draw();
    }

    /// <summary>Go round, or roll out and stay there.</summary>
    /// <param name="seen">Out of sight it stops at once, back from any dip: nobody sees it roll out.</param>
    internal void Move(bool on, bool seen = true)
    {
        if (!on && !seen) { _going = 0; if (_loop.Running) _shown = 1; _loop.Run(false); Place(); }
        if (on == _moving) return;
        _moving = on;
        if (on || seen) _loop.Run(true);
    }

    /// <summary>How fast it goes, from standing (0) to its calm lap (1). <paramref name="going"/> rises evenly from 0 to 1; setting off, it leaps ahead a little first.</summary>
    internal static double Pace(double going, bool leaving) => going * going * (3 - 2 * going) + (leaving ? 1.2 * Math.Sin(Math.PI * going) : 0);

    /// <summary>Without its movement the comet would be a smear in a corner, so only the faint glow is left.</summary>
    internal void Rest()
    {
        Move(false, seen: false);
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
        _going = Math.Clamp(_going + (_moving ? dt / Launch : -dt / RollOut), 0, 1);
        _lap += dt / Lap * Pace(_going, _moving);
        if (_lap >= 1) _lap -= 1;
        Place();
        if (!_moving && _going <= 0 && _shown > 0.98) _loop.Run(false);   // after a dip it stays on until the light is back
    }

    private void Place()
    {
        double w = ActualWidth, h = ActualHeight;
        // Standing still the tail has gathered up behind the nose; the lights then lie on each other, so each gives less.
        var reach = 0.2 + 0.8 * Pace(_going, false);
        for (var i = 0; i < Lights; i++)
        {
            var p = Along(_lap - i * Tail * reach / Lights, w, h);
            (_at[i].X, _at[i].Y) = (p.X, p.Y);
            _lights[i].Opacity = _level * _shown * Shine(i) * (0.4 + 0.6 * reach);
        }
    }

    private void Draw()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var unit = ConstellationMap.Unit(w, h);
        var r = Depth * unit;
        var vivid = Vivid(_colour);
        var colour = ColorMath.ToHsl(vivid).S;
        var end = colour < 0.08 ? vivid : TailEnd(_colour, _second);
        // The nose is a little lighter and the tail turns into the cover's second colour.
        var parts = new BitmapSource[Lights / 4];
        for (var i = 0; i < parts.Length; i++)
        {
            var k = i / (parts.Length - 1.0);
            var tint = ColorMath.Lerp(vivid, end, k * k * (3 - 2 * k));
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

    /// <summary>The cover's second colour with its strength back, or a neighbour of the first where the cover has only one.</summary>
    internal static Color TailEnd(Color first, Color second)
    {
        var (hue, colour, light) = ColorMath.ToHsl(Vivid(first));
        var other = ColorMath.ToHsl(second);
        return other.S < 0.15 || ColorMath.HueDistance(other.H, hue) < 25 ? ColorMath.FromHsl(hue - 40, colour, light) : Vivid(second);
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
