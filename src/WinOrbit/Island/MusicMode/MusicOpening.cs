using System.Windows;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// How Music Mode opens: a star flies out of the island to the middle of the screen, and the cover's colours spread
/// from the island behind it. About a second. With Reduced Motion, on battery or in a window it is a plain fade instead.
/// </summary>
internal sealed class MusicOpening : FrameworkElement
{
    /// <summary>Seconds it takes, when the star lands, and when the island can go because the colours have passed it.</summary>
    internal const double Seconds = 1.05, Lands = 0.56, Passed = 0.34;
    private const double Leaves = 0.05, Spreads = 0.14;
    private const int Sparks = 9;

    private readonly VisualCollection _visuals;
    private readonly DrawingVisual _front = new(), _star = new(), _ring = new();
    private readonly DrawingVisual[] _sparks = new DrawingVisual[Sparks];
    private readonly TranslateTransform[] _sparkAt = new TranslateTransform[Sparks];
    private readonly RotateTransform _turn = new();
    private readonly ScaleTransform _starScale = new(), _ringScale = new();
    private readonly TranslateTransform _starAt = new(), _ringAt = new();
    private readonly RadialGradientBrush _mask = new() { MappingMode = BrushMappingMode.Absolute }, _wave = new() { MappingMode = BrushMappingMode.Absolute };
    private readonly FrameLoop _loop;
    private UIElement? _scene;
    private Action<double>? _step;
    private Point _from, _to, _bend;
    private double _time, _far;

    internal MusicOpening()
    {
        _visuals = new VisualCollection(this) { _front };
        IsHitTestVisible = false;
        foreach (var (at, a) in new[] { (0.0, 255), (0.8, 255), (0.97, 0), (1.0, 0) }) _mask.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 0, 0, 0), at));
        for (var i = Sparks - 1; i >= 0; i--) _visuals.Add(_sparks[i] = new DrawingVisual { Transform = _sparkAt[i] = new TranslateTransform() });
        _ring.Transform = new TransformGroup { Children = { _ringScale, _ringAt } };
        _star.Transform = new TransformGroup { Children = { _turn, _starScale, _starAt } };
        _visuals.Add(_ring);
        _visuals.Add(_star);
        _loop = new FrameLoop(dt => Show(_time + dt / Math.Max(0.2, Motion.TimeScale)));
    }

    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];

    /// <summary>Where the star comes from when the island can't be seen: the middle of the edge it lives on.</summary>
    internal static Point Edge(string edge, double width, double height) => edge switch
    {
        "Bottom" => new(width / 2, height),
        "Left" => new(0, height / 2),
        "Right" => new(width, height / 2),
        _ => new(width / 2, 0),
    };

    /// <summary>The star's way there: it swings out to one side and curls in.</summary>
    internal static Point Along(Point from, Point bend, Point to, double k)
    {
        double a = (1 - k) * (1 - k), b = 2 * k * (1 - k), c = k * k;
        return new(a * from.X + b * bend.X + c * to.X, a * from.Y + b * bend.Y + c * to.Y);
    }

    /// <param name="scene">What is uncovered.</param>
    /// <param name="step">Told the time on every frame, and <see cref="Seconds"/> at the end.</param>
    internal void Play(UIElement scene, Point from, Point to, double width, double height, Color glow, Action<double> step)
    {
        var unit = ConstellationMap.Unit(width, height);
        (_scene, _from, _to, _step) = (scene, from, to, step);
        var way = to - from;
        _bend = from + way * 0.45 + new Vector(-way.Y, way.X) * 0.42;
        _far = new[] { new Point(0, 0), new(width, 0), new(0, height), new(width, height) }.Max(c => (c - from).Length) / 0.8;
        _mask.Center = _mask.GradientOrigin = _wave.Center = _wave.GradientOrigin = from;
        _wave.GradientStops.Clear();
        glow = MusicEdge.Vivid(glow);
        foreach (var (at, a) in new[] { (0.0, 0), (0.7, 0), (0.86, 0x58), (0.92, 0xB0), (1.0, 0) }) _wave.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, glow.R, glow.G, glow.B), at));

        var white = new SolidColorBrush(Colors.White); white.Freeze();
        var halo = new RadialGradientBrush(Color.FromArgb(0xA0, glow.R, glow.G, glow.B), Color.FromArgb(0, glow.R, glow.G, glow.B)); halo.Freeze();
        using (var dc = _front.RenderOpen()) dc.DrawRectangle(_wave, null, new Rect(0, 0, width, height));
        using (var dc = _star.RenderOpen()) { dc.DrawEllipse(halo, null, default, 54 * unit, 54 * unit); dc.DrawGeometry(white, null, LyricStage.Star(22 * unit)); }
        using (var dc = _ring.RenderOpen()) dc.DrawEllipse(null, new Pen(white, 2 * unit), default, 70 * unit, 70 * unit);
        for (var i = 0; i < Sparks; i++)
            using (var dc = _sparks[i].RenderOpen()) dc.DrawGeometry(white, null, LyricStage.Star(unit * (11 - i)));
        scene.OpacityMask = _mask;
        Show(0);
        _loop.Run(true);
    }

    private static double Part(double t, double start, double end) => Math.Clamp((t - start) / (end - start), 0, 1);
    private static double Smooth(double k) => k * k * (3 - 2 * k);

    private void Show(double t)
    {
        if (t >= Seconds) { End(); return; }
        _time = t;
        double fly = Smooth(Part(t, Leaves, Lands)), landed = Part(t, Lands, Lands + 0.34);
        (_starAt.X, _starAt.Y) = Along(_from, _bend, _to, fly) is var p ? (p.X, p.Y) : default;
        _turn.Angle = 270 * fly;
        _starScale.ScaleX = _starScale.ScaleY = 0.35 + 0.65 * Part(t, 0, 0.3) + 0.9 * Smooth(landed);
        _star.Opacity = Part(t, 0, 0.08) * (1 - Smooth(Part(landed, 0, 0.8)));
        for (var i = 0; i < Sparks; i++)
        {
            var behind = Smooth(Part(t - 0.022 * (i + 1), Leaves, Lands));
            var s = Along(_from, _bend, _to, behind);
            (_sparkAt[i].X, _sparkAt[i].Y) = (s.X, s.Y);
            _sparks[i].Opacity = behind is > 0 and < 1 ? 0.6 * (1 - i / (double)Sparks) : 0;
        }
        (_ringAt.X, _ringAt.Y) = (_to.X, _to.Y);
        _ringScale.ScaleX = _ringScale.ScaleY = 0.2 + 1.3 * (1 - Math.Pow(1 - landed, 3));
        _ring.Opacity = landed > 0 ? 0.7 * (1 - landed) : 0;

        var spread = Part(t, Spreads, Seconds);
        spread = Math.Pow(spread, 1.7) * (2.2 - 1.2 * spread);   // eases away from the island and is gone past the corners
        _mask.RadiusX = _mask.RadiusY = _wave.RadiusX = _wave.RadiusY = Math.Max(1, _far * spread);
        _front.Opacity = Part(t, Spreads, Spreads + 0.1) * (1 - Part(t, 0.7, Seconds));
        _step?.Invoke(t);
    }

    /// <summary>Finish now: everything is uncovered.</summary>
    internal void End()
    {
        _loop.Run(false);
        if (_scene is null) return;
        _scene.OpacityMask = null;
        _scene = null;
        Visibility = Visibility.Collapsed;
        var step = _step;
        _step = null;
        step?.Invoke(Seconds);
    }
}
