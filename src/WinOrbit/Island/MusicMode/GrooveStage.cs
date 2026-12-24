using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>How far a record with the words cut into it has turned. Pure functions, unit tested.</summary>
internal static class GrooveTurn
{
    /// <summary>The empty groove between two lines, in radians.</summary>
    internal const double Gap = 0.42;
    private const double Soft = 0.2;

    /// <summary>The moments and how far the record has turned at each: every word passes the needle just as it is sung.</summary>
    /// <param name="ends">For each line, how far along it each word begins and ends.</param>
    /// <param name="starts">Where each line begins on the record.</param>
    internal static (double At, double Turned)[] Plan(IReadOnlyList<SungLine> lines, IReadOnlyList<(double From, double To)[]> ends, out double[] starts)
    {
        var plan = new List<(double, double)>();
        starts = new double[lines.Count];
        double start = 0, last = double.NegativeInfinity;
        void Add(double at, double turned) { last = Math.Max(at, last + 0.001); plan.Add((last, turned)); }
        for (var i = 0; i < lines.Count; i++)
        {
            starts[i] = start;
            var words = lines[i].Words;
            if (i == 0 && words.Count > 0) Add(words[0].At - 3, -Gap);
            for (var k = 0; k < words.Count; k++)
            {
                var next = k + 1 < words.Count ? words[k + 1].At : i + 1 < lines.Count ? lines[i + 1].At : double.PositiveInfinity;
                Add(words[k].At, start + ends[i][k].From);
                Add(Math.Min(words[k].End, next), start + ends[i][k].To);
            }
            start += (words.Count > 0 ? ends[i][^1].To : 0) + Gap;
        }
        return plan.ToArray();
    }

    /// <summary>How far it has turned at a moment: evenly from one word to the next, with the corners taken off so that it never jerks.</summary>
    internal static double At((double At, double Turned)[] plan, double at)
    {
        if (plan.Length == 0) return 0;
        double sum = 0, weight = 0;
        for (var i = -4; i <= 4; i++)
        {
            var w = 5 - Math.Abs(i);
            sum += w * Straight(plan, at + i * Soft / 4);
            weight += w;
        }
        return sum / weight;
    }

    private static double Straight((double At, double Turned)[] plan, double at)
    {
        if (at <= plan[0].At) return plan[0].Turned;
        if (at >= plan[^1].At) return plan[^1].Turned;
        int low = 0, high = plan.Length - 1;
        while (high - low > 1)
        {
            var middle = (low + high) / 2;
            if (plan[middle].At <= at) low = middle; else high = middle;
        }
        var (a, b) = (plan[low], plan[high]);
        return a.Turned + (b.Turned - a.Turned) * (at - a.At) / (b.At - a.At);
    }
}

/// <summary>
/// Groove: the words are cut into a record. It turns with the voice, so each word lights up as it passes under the
/// needle, and with every line the needle moves one groove further in. The cover is the label and turns along.
/// </summary>
internal sealed class GrooveStage : SceneStage
{
    private const double In = 0.74, Slide = 0.6, Most = 2.4;   // each groove's size beside the one before; the longest line, in radians

    private (double At, double Turned)[] _plan = [];
    private double[] _starts = [];
    private (double From, double To)[][] _ends = [];
    private double[] _sizes = [];
    private bool _rtl;
    private double _radius;
    private Point _middle;
    private RotateTransform _label = new();
    private DrawingVisual? _needle;

    protected override int Behind => 2;
    // Dots would stand on the label; here the next line can be seen coming to the needle instead.
    protected override bool Counts => Still;
    protected override double Comes(int line) => line == 0 || Still ? base.Comes(line) : Maps[line - 1].At;
    protected override double Over(int line) => (line + 1 < Maps.Count ? Turn(line + 1) : Turn(line)) + Slide;
    protected override Scene Make(int line) => new Ring(this, line);

    internal override void Relayout()
    {
        base.Relayout();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        _radius = Math.Max(20, Math.Min(h * 0.62, w * 0.56));
        _middle = new Point(w / 2, Math.Min(h * 1.02, h * 0.42 + _radius));
        _rtl = Maps.Count > 0 && RightToLeft(Maps[0].Text);
        var full = _radius * 0.165;
        _sizes = new double[Maps.Count];
        _ends = new (double, double)[Maps.Count][];
        for (var i = 0; i < Maps.Count; i++)
        {
            var words = Maps[i].Words;
            var ends = new (double From, double To)[words.Count];
            var x = 0.0;
            for (var k = 0; k < words.Count; k++)
            {
                var wide = new StageWord(words[k].Text, Family, FontWeights.Bold, full, Dpi, Tracking).Width;
                ends[k] = (x, x + wide);
                x += wide + full * 0.3;
            }
            // A long line is cut smaller, so that it doesn't run into its own beginning.
            var fit = ends.Length == 0 ? 1 : Math.Min(1, Most * _radius / Math.Max(1, ends[^1].To));
            for (var k = 0; k < ends.Length; k++) ends[k] = (ends[k].From * fit / _radius, ends[k].To * fit / _radius);
            _sizes[i] = full * fit;
            _ends[i] = ends;
        }
        _plan = GrooveTurn.Plan(Maps, _ends, out _starts);
        Visuals.Add(Record());
        Visuals.Add(Label());
        Visuals.Add(_needle = Needle());
    }

    private const double Tracking = -0.02;

    protected override void Draw(double at)
    {
        var turned = Still ? 0 : GrooveTurn.At(_plan, at);
        if (!Still && _plan.Length > 0 && at < _plan[^1].At + 0.3)
            if (at >= _plan[0].At - 0.3) Moving(); else Phase(at, _plan[0].At - 0.3, 0);
        _label.Angle = (_rtl ? 1 : -1) * turned * 180 / Math.PI;
        if (_needle is not null) _needle.Opacity = _plan.Length == 0 || Still ? 0 : Phase(at, Comes(0), 0.6);   // nothing to read before the first line
        base.Draw(at);
    }

    /// <summary>The record itself: fine grooves, and the light that lies still across them while it turns.</summary>
    private ContainerVisual Record()
    {
        double outer = _radius * 1.62, inner = _radius * 0.4;
        var disc = new DrawingVisual();
        using (var dc = disc.RenderOpen())
        {
            dc.DrawEllipse(Paint(Color.FromRgb(6, 6, 9), 0.62), null, _middle, outer, outer);
            var tint = Readable(Accent);
            const int rays = 36;
            for (var side = 0; side < 2; side++)
                for (var i = 0; i < rays; i++)
                {
                    // Two soft fans of light, as on any record under a lamp.
                    var k = 1 - Math.Abs(i - (rays - 1) / 2.0) / (rays / 2.0);
                    double from = (side == 0 ? -1.12 : 0.62) + i * 0.5 / rays, to = from + 0.5 / rays + 0.002;
                    var fan = new StreamGeometry();
                    using (var g = fan.Open())
                    {
                        g.BeginFigure(On(from, inner), true, true);
                        g.LineTo(On(from, outer), false, false);
                        g.LineTo(On(to, outer), false, false);
                        g.LineTo(On(to, inner), false, false);
                    }
                    dc.DrawGeometry(Paint(ColorMath.Lerp(tint, Colors.White, 0.4), 0.1 * k * k), null, Frozen(fan));
                }
            var fine = Frozen(new Pen(Paint(Colors.White, 0.05), 1));
            var rim = Frozen(new Pen(Paint(Colors.White, 0.16), 1));
            for (var r = inner; r < outer - 2; r += _radius * 0.021) dc.DrawEllipse(null, fine, _middle, r, r);
            dc.DrawEllipse(null, rim, _middle, outer, outer);
        }
        var kept = new ContainerVisual { CacheMode = Frozen(new BitmapCache(Math.Max(1, Dpi))), Clip = Frozen(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight))) };
        kept.Children.Add(disc);
        return kept;
    }

    private Point On(double angle, double r) => new(_middle.X + Math.Sin(angle) * r, _middle.Y - Math.Cos(angle) * r);

    private DrawingVisual Label()
    {
        var r = _radius * 0.34;
        // A new one each time: a transform that lives on would keep every label it ever turned.
        var label = new DrawingVisual { Transform = _label = new RotateTransform() };
        (_label.CenterX, _label.CenterY) = (_middle.X, _middle.Y);
        RenderOptions.SetBitmapScalingMode(label, BitmapScalingMode.HighQuality);
        using var dc = label.RenderOpen();
        dc.DrawEllipse(Paint(ColorMath.Lerp(Accent, Colors.Black, 0.35)), null, _middle, r, r);
        if (Art is not null)
        {
            var side = Math.Min(Art.Width, Art.Height);
            var picture = Frozen(new ImageBrush(Art) { Stretch = Stretch.UniformToFill });
            if (side > 0) dc.DrawEllipse(picture, null, _middle, r, r);
        }
        dc.DrawEllipse(null, Frozen(new Pen(Paint(Colors.Black, 0.55), Math.Max(1, r * 0.03))), _middle, r, r);
        dc.DrawEllipse(Paint(Color.FromRgb(6, 6, 9)), Frozen(new Pen(Paint(Colors.White, 0.4), 1)), _middle, r * 0.05, r * 0.05);
        return label;
    }

    /// <summary>Where it is read: a small pointer above the groove, and its light on the words.</summary>
    private DrawingVisual Needle()
    {
        var needle = new DrawingVisual();
        double top = _middle.Y - _radius, u = _radius * 0.165;
        var ink = Readable(Accent);
        using var dc = needle.RenderOpen();
        if (!Lite)
        {
            var glow = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(0x5C, ink.R, ink.G, ink.B), 0), new GradientStop(Color.FromArgb(0x1C, ink.R, ink.G, ink.B), 0.5), new GradientStop(Color.FromArgb(0, ink.R, ink.G, ink.B), 1) } };
            dc.DrawEllipse(Frozen(glow), null, new Point(_middle.X, top), u * 2.6, u * 1.5);
        }
        var tip = new StreamGeometry();
        using (var g = tip.Open())
        {
            g.BeginFigure(new Point(_middle.X, top - u * 0.74), true, true);
            g.LineTo(new Point(_middle.X - u * 0.13, top - u * 0.98), false, false);
            g.LineTo(new Point(_middle.X + u * 0.13, top - u * 0.98), false, false);
        }
        dc.DrawGeometry(White, null, Frozen(tip));
        return needle;
    }

    /// <summary>One line in its groove. Everything is drawn once; the record's turning lights it.</summary>
    private sealed class Ring : Scene
    {
        private readonly GrooveStage _stage;
        private readonly IReadOnlyList<SungWord> _words;
        private readonly DrawingVisual[] _hot;
        private readonly (DrawingVisual Cold, double Angle)[] _all;
        private readonly ContainerVisual _lit = new();
        private readonly RotateTransform _turn = new();
        private readonly ScaleTransform _size = new();
        private readonly Geometry? _passed;
        private readonly double _start, _comes, _seen, _goes, _leaves;

        internal Ring(GrooveStage stage, int index)
        {
            _stage = stage;
            var line = stage.Maps[index];
            _words = line.Words;
            _start = stage._starts[index];
            var ends = stage._ends[index];
            var size = stage._sizes[index];
            (_seen, _comes, _goes) = (stage.Comes(index), SceneTiming.Comes(stage.Maps, index), stage.Turn(index));
            _leaves = index + 1 < stage.Maps.Count ? stage.Turn(index + 1) : double.PositiveInfinity;

            // A line that reads the other way than the song can't follow the needle: its words light up one by one.
            var own = RightToLeft(line.Text);
            var follows = !stage.Still && own == stage._rtl;
            var whole = ends.Length > 0 ? ends[^1].To : 0;
            var ink = Ink(stage.Accent);
            var cold = Paint(ColorMath.Lerp(Colors.White, ink, 0.25), 0.4);
            var turning = new ContainerVisual { Transform = _turn };
            var lit = new ContainerVisual { Transform = _turn };
            _hot = new DrawingVisual[_words.Count];
            _all = new (DrawingVisual, double)[_words.Count];
            for (var i = 0; i < _words.Count; i++)
            {
                var (from, to) = own == stage._rtl ? ends[i] : (whole - ends[i].To, whole - ends[i].From);
                if (stage._rtl) (from, to) = (-to, -from);
                if (stage.Still) { var half = (stage._rtl ? -whole : whole) / 2; (from, to) = (from - half, to - half); }
                _all[i] = (new DrawingVisual(), (from + to) / 2);
                using (var dc = _all[i].Cold.RenderOpen()) Cut(dc, _words[i].Text, from, to, size, cold);
                using (var dc = (_hot[i] = new DrawingVisual()).RenderOpen()) Cut(dc, _words[i].Text, from, to, size, Paint(ColorMath.Lerp(Colors.White, ink, 0.3)));
                turning.Children.Add(_all[i].Cold);
                lit.Children.Add(_hot[i]);
            }
            Root.Children.Add(turning);
            _lit.Children.Add(lit);
            Root.Children.Add(_lit);
            if (follows)
            {
                // Lit is what has passed the needle: the half of the record beyond it.
                var far = stage._radius * 4;
                _lit.Clip = _passed = Frozen(new RectangleGeometry(new Rect(stage._rtl ? 0 : -far, -far, far, far * 2)));
            }
            Root.Transform = new TransformGroup { Children = { _size, Frozen(new TranslateTransform(stage._middle.X, stage._middle.Y)) } };
        }

        /// <summary>A word along the groove, letter by letter where its script allows that.</summary>
        private void Cut(DrawingContext dc, string text, double from, double to, double size, Brush ink)
        {
            var r = _stage._radius;
            void Put(StageWord what, double angle)
            {
                dc.PushTransform(Frozen(new RotateTransform(angle * 180 / Math.PI)));
                dc.PushTransform(Frozen(new TranslateTransform(0, -r)));
                what.Draw(dc, ink);
                dc.Pop();
                dc.Pop();
            }
            StageWord Set(string t) => new(t, _stage.Family, FontWeights.Bold, size, _stage.Dpi, Tracking);
            if (!Separable(text)) { Put(Set(text), (from + to) / 2); return; }
            var letters = new List<StageWord>();
            foreach (var c in text) letters.Add(Set(c.ToString()));
            var wide = letters.Sum(l => l.Width);
            if (wide <= 0) return;
            var x = from;
            foreach (var letter in letters)
            {
                var part = (to - from) * letter.Width / wide;
                Put(letter, x + part / 2);
                x += part;
            }
        }

        internal override void Set(double at)
        {
            double seen = _stage.Phase(at, _seen, 0.5), comes = Smooth(_stage.Phase(at, _comes, Slide)),
                goes = Smooth(_stage.Phase(at, _goes, Slide)), leaves = Smooth(_stage.Phase(at, _leaves, Slide));
            // One groove out while it waits, then in with every line.
            _size.ScaleX = _size.ScaleY = Math.Pow(In, comes + goes + leaves - 1);
            Root.Opacity = seen * Mix(0.45, 1, comes) * Mix(1, 0.42, goes) * (1 - leaves);
            _turn.Angle = _stage.Still ? 0 : (_stage._rtl ? -1 : 1) * _start * 180 / Math.PI + _stage._label.Angle;
            if (_passed is not null)
            {
                var clip = at < _goes ? _passed : null;
                if (_lit.Clip != clip) _lit.Clip = clip;
            }
            for (var i = 0; i < _all.Length; i++)
            {
                var angle = _all[i].Angle + _turn.Angle * Math.PI / 180;
                // The groove a line waits in runs behind the clock: words go out before it, and come back as the line moves in.
                var clear = Clear(angle) * (_stage.Still ? 1 : Mix(Math.Clamp((angle - 0.3) / 0.2, 0, 1), 1, comes));
                _all[i].Cold.Opacity = clear;
                _hot[i].Opacity = _passed is null ? clear * _stage.Phase(at, _words[i].At, 0.12) : clear;
            }
        }

        private static double Smooth(double k) => k * k * (3 - 2 * k);
    }

    /// <summary>
    /// How much of a word shows at an angle from the needle. Down on the left stands the song card, so words are gone
    /// before they get there; and the end of a long line that still waits must not come up there from the other side.
    /// </summary>
    internal static double Clear(double angle) => angle > Math.PI ? 0 : Math.Clamp((angle + 1.24) / 0.26, 0, 1);

    /// <summary>Whether a word can be set letter by letter: not where letters join or stack (Arabic, Hindi) or marks are written on their own.</summary>
    internal static bool Separable(string text)
    {
        foreach (var c in text)
            if (char.IsSurrogate(c) || c is >= '\u0300' and <= '\u036F' || c >= '\u0530' && c is < '\u2000' or > '\u206F' and < '\u3000' or > '\u9FFF' and < '\uAC00' or > '\uD7A3') return false;
        return text.Length > 0;
    }
}
