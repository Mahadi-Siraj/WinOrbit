using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The visualizer round the edge of Music Mode, in the look chosen for the island (<see cref="Equalizer.Looks"/>). The
/// bass rises from the middle of the bottom edge; higher pitch follows up both sides and meets at the top. Pause lets it
/// sink into the edge; then, and with Reduced Motion or on battery, it isn't there and costs nothing.
/// </summary>
internal sealed class SoundEdge : FrameworkElement
{
    /// <summary>
    /// How far the loudest band reaches in (at 1360 × 800): little at the sides, where the song's card stands, and
    /// <see cref="Surge"/> more in the middle of the bottom. <see cref="Corner"/> is how round the corners of its way are.
    /// </summary>
    private const double Depth = 27, Surge = 58, Corner = 64;
    /// <summary>Seconds to rise when music starts, and to sink when it stops.</summary>
    private const double Rise = 0.5, Sink = 0.7;

    /// <summary>A place on the way round: where it is, which way is in, how far from the bass (0) towards the treble (1), and how much room it has (0 to 1).</summary>
    internal readonly record struct Spot(Point At, Vector In, double Pitch, double Room);

    /// <summary>Separate bars and dots are drawn a few at a time: WPF needs far longer for hundreds of pieces in one shape.</summary>
    private const int Together = 8;
    private StreamGeometry[] _shapes = [];
    private readonly double[] _heard = new double[SoundBands.Count], _now = new double[SoundBands.Count];
    private readonly FrameLoop _loop;
    private readonly bool _sample;
    private Spot[] _spots = [];
    private Color _low = Colors.White, _high = Colors.White;
    private Brush? _brush, _haze;
    private string _look = Equalizer.Looks[0];
    private double _time, _going, _unit = 1;
    private double _surge = 1;
    private bool _moving, _listening, _tucked;

    /// <param name="sample">The sample song makes no sound, so the shape moves to a made-up one.</param>
    internal SoundEdge(bool sample)
    {
        _sample = sample;
        IsHitTestVisible = false;
        _loop = new FrameLoop(Step);
        SizeChanged += (_, _) => Lay();
    }

    internal string Look { set { if (_look == value) return; _look = value; Lay(); } }

    /// <summary>The cover's two colours: the bass has the first, the treble the second.</summary>
    internal void Paint(Color first, Color second)
    {
        (_low, _high) = (MusicEdge.Vivid(first), MusicEdge.TailEnd(first, second));
        _brush = _haze = null;
        InvalidateVisual();
    }

    /// <summary>The buttons are out: the bass stays low, below them.</summary>
    internal void Tuck(bool on) => _tucked = on;

    /// <param name="seen">Out of sight it stops at once: nobody sees it sink.</param>
    internal void Move(bool on, bool seen = true)
    {
        _moving = on;
        var listen = on && !_sample && Hub.Settings.Island.AudioReactive;   // off: it moves to made-up music and nothing is heard
        if (listen != _listening) { _listening = listen; if (listen) MusicEar.Listen(); else MusicEar.Leave(); }
        if (on) { _loop.Run(true); return; }
        if (seen) return;   // the loop ends itself once it has sunk
        _going = 0;
        _loop.Run(false);
        Draw();
    }

    private void Step(double dt)
    {
        _time += dt;
        _surge = FrameLoop.Follow(_surge, _tucked ? 0 : 1, dt, 0.5, 0.12);
        _going = Math.Clamp(_going + (_moving ? dt / Rise : -dt / Sink), 0, 1);
        if (_listening) MusicEar.Read(_heard);
        else if (_moving) SoundBands.Pretend(_time, _heard);
        for (var i = 0; i < _now.Length; i++) _now[i] = FrameLoop.Follow(_now[i], _heard[i], dt, 0.05, 0.26);
        Draw();
        if (!_moving && _going <= 0) _loop.Run(false);
    }

    // ------------------------------------------------------------------ the way round
    private void Lay()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        _unit = ConstellationMap.Unit(w, h);
        var (inset, step) = _look switch { "Mirror" => (20.0, 14.0), "Dots" => (11.0, 16.0), "Bars" => (9.0, 15.0), _ => (0.0, 17.0) };
        _spots = Round(w, h, inset * _unit, Math.Max(8, (Corner - inset) * _unit), step * _unit);
        var shapes = _look is "Wave" or "Liquid" ? 1 : (_spots.Length + Together - 1) / Together;
        if (_shapes.Length != shapes) _shapes = [.. Enumerable.Range(0, shapes).Select(_ => new StreamGeometry())];
        _brush = _haze = null;
        InvalidateVisual();
        Draw();
    }

    /// <summary>Evenly spaced spots clockwise from the middle of the bottom, on a rounded frame <paramref name="inset"/> inside the edge.</summary>
    internal static Spot[] Round(double w, double h, double inset, double corner, double step)
    {
        double ww = Math.Max(2, w - 2 * inset), hh = Math.Max(2, h - 2 * inset), r = Math.Min(corner, Math.Min(ww, hh) / 2);
        double flat = ww - 2 * r, side = hh - 2 * r, bend = Math.PI * r / 2, all = 2 * (flat + side) + 4 * bend;
        var count = Math.Max(8, (int)Math.Round(all / step / 2) * 2);
        var spots = new Spot[count];
        for (var i = 0; i < count; i++)
        {
            var share = (double)i / count;
            var d = share * all;
            double x = inset + ww / 2, y = inset + hh;   // from the middle of the bottom to the left, up, over the top and down again
            Point at; Vector into;
            if (d <= flat / 2) (at, into) = (new(x - d, y), new(0, -1));
            else if ((d -= flat / 2) <= bend) (at, into) = Turn(inset + r, y - r, Math.PI / 2 + d / r);
            else if ((d -= bend) <= side) (at, into) = (new(inset, y - r - d), new(1, 0));
            else if ((d -= side) <= bend) (at, into) = Turn(inset + r, inset + r, Math.PI + d / r);
            else if ((d -= bend) <= flat) (at, into) = (new(inset + r + d, inset), new(0, 1));
            else if ((d -= flat) <= bend) (at, into) = Turn(inset + ww - r, inset + r, 1.5 * Math.PI + d / r);
            else if ((d -= bend) <= side) (at, into) = (new(inset + ww, inset + r + d), new(-1, 0));
            else if ((d -= side) <= bend) (at, into) = Turn(inset + ww - r, y - r, d / r);
            else (at, into) = (new(inset + ww - r - (d - bend), y), new(0, -1));
            var pitch = 1 - Math.Abs(1 - 2 * share);
            // All the room is in the middle of the bottom; the clock is under the middle of the top, so there is less.
            var level = flat / all;
            var room = pitch < level ? 1 - pitch / level : pitch > 1 - level ? (pitch - 1 + level) / level : 0;
            spots[i] = new(at, into, pitch, room * room * (3 - 2 * room) * (pitch < 0.5 ? 1 : 0.3));
        }
        return spots;

        (Point, Vector) Turn(double cx, double cy, double angle)
        {
            var out_ = new Vector(Math.Cos(angle), Math.Sin(angle));
            return (new Point(cx, cy) + out_ * r, -out_);
        }
    }

    /// <summary>The strength at a pitch between the bands, without corners between one band and the next.</summary>
    internal static double Between(ReadOnlySpan<double> bands, double pitch)
    {
        var at = Math.Clamp(pitch, 0, 1) * (bands.Length - 1);
        var i = Math.Min((int)at, bands.Length - 2);
        var k = at - i;
        k = k * k * (3 - 2 * k);
        return bands[i] + (bands[i + 1] - bands[i]) * k;
    }

    // ------------------------------------------------------------------ drawing
    private void Draw()
    {
        for (var i = 0; i < _shapes.Length; i++)
        {
            using var c = _shapes[i].Open();
            if (_going > 0) Trace(c, _shapes.Length == 1 ? _spots : _spots.AsSpan(i * Together, Math.Min(Together, _spots.Length - i * Together)));
        }
    }

    private void Trace(StreamGeometryContext c, ReadOnlySpan<Spot> spots)
    {
        var rise = _going * _going * (3 - 2 * _going);
        // Bent a little, so that what is loud stands out from what is not.
        double Level(in Spot s) => Math.Pow(Between(_now, s.Pitch), 1.35);
        double Reach(in Spot s) => (Depth + Surge * _surge * s.Room) * _unit;
        switch (_look)
        {
            case "Mirror":
            case "Bars":
                foreach (var s in spots)
                {
                    var tall = rise * (3 * _unit + Reach(s) * Level(s));
                    var (from, to) = _look == "Bars" ? (0.0, tall) : (-tall * 0.45, tall * 0.45);
                    c.BeginFigure(s.At + s.In * from, false, false);
                    c.LineTo(s.At + s.In * to, true, false);
                }
                break;
            case "Dots":
                foreach (var s in spots)
                {
                    var apart = 10 * _unit;
                    var rows = 1 + (int)(Reach(s) / apart);
                    var lit = Level(s) * (rows + 0.4);
                    for (var row = 0; row < rows; row++)
                    {
                        var size = rise * 3.4 * _unit * Math.Clamp(lit - row, row == 0 ? 0.45 : 0, 1);
                        if (size > 0.3) Equalizer.Dot(c, s.At.X + s.In.X * row * apart, s.At.Y + s.In.Y * row * apart, size);
                    }
                }
                break;
            default:
            {
                // A curve through the crests. Liquid fills everything between it and the edge; the wave is only the curve.
                var liquid = _look == "Liquid";
                var last = Crest(_spots.Length - 1);
                var first = new Point((last.X + Crest(0).X) / 2, (last.Y + Crest(0).Y) / 2);
                if (liquid)
                {
                    c.BeginFigure(new Point(0, 0), true, false);
                    c.LineTo(new Point(ActualWidth, 0), false, false);
                    c.LineTo(new Point(ActualWidth, ActualHeight), false, false);
                    c.LineTo(new Point(0, ActualHeight), false, false);
                }
                c.BeginFigure(first, liquid, true);
                for (var i = 0; i < _spots.Length; i++)
                {
                    Point here = Crest(i), next = Crest((i + 1) % _spots.Length);
                    c.QuadraticBezierTo(here, new Point((here.X + next.X) / 2, (here.Y + next.Y) / 2), true, true);
                }
                break;

                Point Crest(int i)
                {
                    var s = _spots[i];
                    // Slow swells travel along the edge, stronger where the sound is, so it moves like a surface and not like a graph.
                    double level = Level(s), depth = Reach(s);
                    var swell = Math.Sin(i * 0.42 - _time * 1.7) * 0.55 + Math.Sin(i * 0.23 + _time * 1.1) * 0.45;
                    var deep = liquid ? 4 * _unit + depth * level * (0.8 + 0.2 * swell) : 9 * _unit + depth * level * (0.6 + 0.4 * swell);
                    return s.At + s.In * (rise * deep);
                }
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_shapes.Length == 0) return;
        _brush ??= Colours(0xE6);
        _haze ??= Colours(0x40);
        switch (_look)
        {
            case "Dots": foreach (var s in _shapes) dc.DrawGeometry(_brush, null, s); break;
            case "Liquid": dc.DrawGeometry(Colours(0x70), Line(_brush, 1.6), _shapes[0]); break;
            case "Wave":
                dc.DrawGeometry(null, Line(_haze, 11), _shapes[0]);
                dc.DrawGeometry(null, Line(_brush, 2.4), _shapes[0]);
                break;
            default:
                var pen = Line(_brush, _look == "Bars" ? 5 : 3.4);
                foreach (var s in _shapes) dc.DrawGeometry(null, pen, s);
                break;
        }
    }

    private Pen Line(Brush brush, double width) => new Pen(brush, width * _unit) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }.Frozen();

    private Brush Colours(byte alpha)
    {
        Color low = Color.FromArgb(alpha, _low.R, _low.G, _low.B), high = Color.FromArgb(alpha, _high.R, _high.G, _high.B);
        return new LinearGradientBrush(low, high, new Point(0, ActualHeight), new Point(0, 0)) { MappingMode = BrushMappingMode.Absolute }.Frozen();
    }
}
