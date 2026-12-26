using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WinOrbit.Core;
using WinOrbit.Wallpaper;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Lamplight: the words hang on the wall of a dark room. A lamp on a cord swings over to each one as it is sung, lights
/// it and its neighbours, and throws their shadows to the far side.
/// </summary>
internal sealed class LampStage : WordStage
{
    private const double Size = 128, Swinging = 0.9, Lead = 0.14, Follow = 0.55;
    private static readonly Color Bulb = Color.FromRgb(0xFF, 0xD2, 0x94);   // for covers without a colour

    /// <summary>One thing the lamp turns to.</summary>
    private readonly record struct Aim(double At, Point To, double Seconds);
    private readonly Dictionary<int, Aim[]> _aims = [];
    private TranslateTransform _pool = new();
    private readonly TranslateTransform _rail = new(), _drop = new();
    private readonly RotateTransform _swing = new();
    private ContainerVisual? _light, _lamp;
    private DrawingVisual? _dark;
    private ContainerVisual? _beam;
    private Point _spot;      // what the lamp shines on now
    private double _power;

    protected override Scene Make(int line) => new Wall(this, line);
    // The lamp hangs down where the clock is.
    internal override bool Covers => Maps.Count > 0 && _lamp is { Opacity: > 0 };

    protected override void Load() { base.Load(); _aims.Clear(); }
    internal override void Relayout() { base.Relayout(); _aims.Clear(); _light = null; }

    private Color Warm => ColorMath.IsColourless(Accent) ? Bulb : ColorMath.Lerp(Readable(Accent), Bulb, 0.3);
    private Word[] Set(int line) => Lay(Maps[line].Words, Size * Unit, FontWeights.ExtraBold, 2, ActualWidth * 0.74);
    private Point Centre => new(ActualWidth / 2, ActualHeight * 0.56);

    private Aim[] Aims(int line)
    {
        if (_aims.TryGetValue(line, out var known)) return known;
        var aims = Set(line).Select(w => new Aim(w.Sung.At - Lead, new Point(Centre.X + w.Home.X, Centre.Y + w.Home.Y), Swinging)).ToList();
        // With nothing to light it hangs straight down again.
        if (LyricTiming.Pause(Maps, line) is { } pause) aims.Add(new Aim(pause.From, Centre, 1.8));
        return _aims[line] = [.. aims];
    }

    /// <summary>
    /// How brightly a lamp shines on something <paramref name="away"/> from the middle of its light, in widths of that light:
    /// 1 right under it, and nothing beyond.
    /// </summary>
    internal static double Lit(double away)
    {
        away = Math.Clamp(Math.Abs(away), 0, 1);
        return (1 - away * away) * (1 - away * away);
    }

    /// <summary>The angle in degrees, clockwise, that turns something hanging straight down towards a point.</summary>
    internal static double Lean(double across, double down) => -Math.Atan2(across, Math.Max(1, down)) * 180 / Math.PI;

    protected override void Draw(double at)
    {
        if (Maps.Count == 0) { base.Draw(at); return; }
        if (_light is null) Hang();
        Swing(at);
        base.Draw(at);
    }

    private void Swing(double at)
    {
        var now = LyricTiming.LineAt(Maps, at);
        // Back to where every swing has surely come to rest, however short the lines are.
        var first = Math.Max(0, now);
        while (first > 0 && Aims(first)[0].At > at - 2) first--;
        var from = first > 0 ? Aims(first - 1)[^1].To : Centre;
        // Every step is added on top of the one before, so one that is still swinging carries on into the next.
        Point spot = from, rail = from, last = from;
        for (var i = first; i <= Math.Min(Maps.Count - 1, now + 1); i++)
            foreach (var aim in Aims(i))
            {
                var k = Phase(at, aim.At, aim.Seconds);
                if (k <= 0) break;
                var step = aim.To - last;
                spot += step * Island.Swing.Settle(k, 1.4);
                rail += step * Out(k);
                last = aim.To;
            }
        _spot = spot;

        var down = Island.Swing.Settle(Phase(at, Comes(0) - 0.5, 1.1), 1.1);
        _power = Phase(at, Comes(0), 0.7);
        if (now >= 0)
        {
            if (LyricTiming.Pause(Maps, now) is { } pause) _power *= 1 - 0.6 * Phase(at, pause.From, 0.9) * (1 - Phase(at, pause.Next - 0.7, 0.6));
            else if (now == Maps.Count - 1) _power *= 1 - Phase(at, Turn(now), 1.2);
        }

        var hook = ActualWidth / 2 + (rail.X - ActualWidth / 2) * Follow;
        (_rail.X, _drop.Y) = (hook, (down - 1) * ActualHeight * 0.34);
        _swing.Angle = Lean(spot.X - hook, spot.Y);
        (_pool.X, _pool.Y) = (spot.X, spot.Y);
        _light!.Opacity = _beam!.Opacity = _power;
        _dark!.Opacity = Phase(at, Comes(0) - 0.5, 0.8);
        _lamp!.Opacity = Math.Min(1, Phase(at, Comes(0) - 0.5, 0.2));
    }

    /// <summary>The dark room, the light on its wall and the lamp. Drawn once.</summary>
    private void Hang()
    {
        double wide = ActualWidth, high = ActualHeight, u = Unit;
        var warm = Warm;
        Color Glowing(double a) => warm with { A = (byte)(255 * a) };
        _dark = Drawn(dc => dc.DrawRectangle(Paint(Colors.Black, 0.72), null, new Rect(0, 0, wide, high)));

        var wash = new RadialGradientBrush();
        foreach (var (at, a) in new[] { (0.0, 0.46), (0.25, 0.36), (0.55, 0.15), (0.8, 0.04), (1.0, 0.0) }) wash.GradientStops.Add(new GradientStop(Glowing(a), at));
        var pool = Drawn(dc => dc.DrawEllipse(wash.Frozen(), null, default, Reach, high * 0.46));
        // A new one each time: a transform that lives on would keep every light it ever moved.
        _light = new ContainerVisual { Transform = _pool = new() };
        _light.Children.Add(pool);

        double cord = high * 0.2, mouth = 62 * u, end = high * 0.62;
        var rays = Drawn(dc =>
        {
            var beam = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, cord), EndPoint = new Point(0, end) };
            beam.GradientStops.Add(new GradientStop(Glowing(Lite ? 0.22 : 0.42), 0));
            beam.GradientStops.Add(new GradientStop(Glowing(Lite ? 0.08 : 0.15), 0.5));
            beam.GradientStops.Add(new GradientStop(Glowing(0), 1));
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(new Point(-mouth * 0.8, cord - 14 * u), true, true);
                g.PolyLineTo([new Point(mouth * 0.8, cord - 14 * u), new Point(Reach * 0.5, end), new Point(-Reach * 0.5, end)], true, false);
            }
            dc.DrawGeometry(beam.Frozen(), null, shape.Frozen());
        });
        var cone = _beam = new ContainerVisual();
        cone.Children.Add(rays);
        if (!Lite)
        {
            // The soft edge is made once and kept as a picture, so swinging it costs nothing.
            rays.Effect = new BlurEffect { Radius = Math.Min(50, 44 * u), RenderingBias = RenderingBias.Performance }.Frozen();
            cone.CacheMode = new BitmapCache(0.5).Frozen();
        }

        var shade = Drawn(dc =>
        {
            dc.DrawLine(new Pen(Paint(ColorMath.Lerp(warm, Colors.Black, 0.6)), 2.4 * u).Frozen(), new Point(0, -high), new Point(0, cord - 66 * u));
            var metal = new LinearGradientBrush(ColorMath.Lerp(warm, Colors.Black, 0.55), ColorMath.Lerp(warm, Colors.Black, 0.86), new Point(0.2, 0), new Point(1, 0.4));
            dc.DrawRoundedRectangle(metal.Frozen(), null, new Rect(-11 * u, cord - 72 * u, 22 * u, 22 * u), 5 * u, 5 * u);
            var bell = new StreamGeometry();
            using (var g = bell.Open())
            {
                g.BeginFigure(new Point(-mouth, cord), true, true);
                g.BezierTo(new Point(-mouth * 0.92, cord - 40 * u), new Point(-mouth * 0.42, cord - 54 * u), new Point(0, cord - 54 * u), true, true);
                g.BezierTo(new Point(mouth * 0.42, cord - 54 * u), new Point(mouth * 0.92, cord - 40 * u), new Point(mouth, cord), true, true);
            }
            dc.DrawGeometry(metal.Frozen(), null, bell.Frozen());
        });
        var glass = Drawn(dc =>
        {
            dc.DrawEllipse(Paint(ColorMath.Lerp(warm, Colors.White, 0.55)), null, new Point(0, cord), mouth * 0.94, 7 * u);
            dc.DrawEllipse(Paint(Colors.White), null, new Point(0, cord + 2 * u), mouth * 0.4, 9 * u);
        });
        _lamp = new ContainerVisual { Transform = new TransformGroup { Children = { _swing, _rail, _drop } } };
        foreach (var part in new Visual[] { cone, shade, glass }) _lamp.Children.Add(part);
        Visuals.Insert(0, _dark);
        Visuals.Insert(1, _light);
        Visuals.Insert(2, _lamp);
    }

    /// <summary>How far to either side the light falls.</summary>
    private double Reach => ActualWidth * 0.34;

    private sealed class Wall : Scene
    {
        private readonly LampStage _stage;
        private readonly Word[] _words;
        private readonly Word[] _shadows;
        private readonly double _comes, _turn;

        internal Wall(LampStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            var ink = Paint(ColorMath.Lerp(stage.Warm, Colors.White, 0.72));
            _words = [.. stage.Set(index).Select(w => w.Paint(ink))];
            _shadows = stage.Lite ? [] : [.. stage.Set(index).Select(w => w.Paint(Brushes.Black))];
            foreach (var w in _shadows) Root.Children.Add(w.Root);
            foreach (var w in _words) Root.Children.Add(w.Root);
        }

        internal override void Set(double at)
        {
            // The old line is gone before the new one can be read in its place, unless the singing leaves no time for that.
            double seen = _stage.Phase(at, Math.Min(_comes + 0.18, _words[0].Sung.At - 0.15), 0.18), gone = _stage.Phase(at, _turn, 0.24), size = _words[0].Set.Size;
            var here = seen * (1 - gone);
            for (var i = 0; i < _words.Length; i++)
            {
                var w = _words[i];
                double x = _stage.Centre.X + w.Home.X, y = _stage.Centre.Y + w.Home.Y;
                double across = _stage._spot.X - x, half = w.Set.Width / 2;
                var light = Lit(Math.Max(0, Math.Abs(across) - half) / _stage.Reach) * Lit((_stage._spot.Y - y) / (size * 4)) * _stage._power;
                double sung = _stage.Phase(at, w.Sung.At - 0.06, 0.16), pop = Island.Swing.Shake(_stage.Phase(at, w.Sung.At - 0.06, 0.5), 1.2);
                // Waiting words are only hinted at, however near the lamp is; sung ones keep a little of its warmth.
                var bright = Math.Max(Mix(0.2, 0.56, sung), light * Mix(0.42, 1, sung));
                w.Put(x, y, 1 + 0.06 * pop, 1 + 0.06 * pop, 0, bright * here);
                if (_shadows.Length > 0)
                    _shadows[i].Put(x - across * 0.045, y + size * 0.1, 1.02, 1.02, 0, 0.55 * light * here);
            }
        }
    }
}
