using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Wallpaper;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>The way a song takes through the city: a street corner for each word. Pure functions, unit tested.</summary>
internal static class MapRoute
{
    /// <summary>A block is 1 by 1; seen from above at an angle, going along x is right and down, against y right and up.</summary>
    internal static Point Seen(double x, double y) => new((x - y) * 0.866, (x + y) * 0.5);

    /// <summary>
    /// A corner for each word, far enough from the last one for both to be read (widths are in blocks). It keeps turning,
    /// but never strays far up or down, and a long pause is a long drive.
    /// </summary>
    internal static Point[] Plan(IReadOnlyList<(double Width, double At, bool First, bool FromRight)> words)
    {
        var corners = new Point[words.Count];
        double x = 0, y = 0, drift = 0;
        for (var i = 1; i < words.Count; i++)
        {
            var (width, at, first, fromRight) = words[i];
            var blocks = Math.Max(1, (int)Math.Ceiling(((words[i - 1].Width + width) / 2 + 0.3) / 0.866));
            if (first) blocks += 1 + (int)Math.Min(12, Math.Max(0, at - words[i - 1].At - 2) * 0.6);
            var up = drift > 0 || drift == 0 && i % 2 == 0;
            drift += up ? -blocks : blocks;
            var way = fromRight ? -1 : 1;
            if (up == !fromRight) y -= blocks * way; else x += blocks * way;
            corners[i] = new Point(x, y);
        }
        return corners;
    }

    /// <summary>The last corner the car has been to, or -1.</summary>
    internal static int Passed(IReadOnlyList<double> times, double at)
    {
        int low = 0, high = times.Count;
        while (low < high) { var mid = (low + high) / 2; if (times[mid] <= at) low = mid + 1; else high = mid; }
        return low - 1;
    }

    /// <summary>Where the car is, in blocks. It reaches each corner as its word is sung.</summary>
    internal static Point At(Point[] corners, IReadOnlyList<double> times, double at)
    {
        if (corners.Length == 0) return default;
        var low = Passed(times, at) + 1;
        if (low == 0) return corners[0];
        if (low == corners.Length) return corners[^1];
        var k = Math.Clamp((at - times[low - 1]) / Math.Max(0.01, times[low] - times[low - 1]), 0, 1);
        k = 0.45 * k + 0.55 * k * k * (3 - 2 * k);
        return corners[low - 1] + (corners[low] - corners[low - 1]) * k;
    }
}

/// <summary>
/// Night Drive: a city at night, seen from above in the cover's colours. A light drives through it and leaves a glowing
/// road; at every corner it reaches, the word being sung stands up like a sign.
/// </summary>
internal sealed class MapStage : WordStage
{
    private const double Block = 170, Size = 78;
    private const int Part = 4;       // blocks along a side of one drawn piece of the city
    private readonly ContainerVisual _world = new(), _city = new(), _signs = new();
    private readonly TranslateTransform _camera = new();
    private TranslateTransform _car = new();
    private readonly ScaleTransform _ring = new();
    private readonly Dictionary<(int X, int Y), DrawingVisual> _parts = new();
    private readonly List<(int, int)> _far = new();
    private readonly DrawingVisual _road = new(), _ahead = new();
    private readonly LineGeometry _now = new();
    private DrawingVisual? _ripple;
    private Point[] _corners = [];
    private double[] _times = [], _sizes = [];
    private int[] _firsts = [];
    private int _drawn = -2;
    private double _span;

    internal override void Relayout()
    {
        base.Relayout();
        _parts.Clear();
        _city.Children.Clear();
        _signs.Children.Clear();
        _world.Children.Clear();
        _ripple = null;
        _drawn = -2;
    }

    // The words of the next line are already there to read.
    protected override double Comes(int line) => line == 0 || LyricTiming.Pause(Maps, line - 1) is not null ? base.Comes(line) : Maps[line - 1].At;
    protected override double Over(int line) => Turn(line) + 0.8;
    protected override Scene Make(int line) => new Signs(this, line);
    // The signs stand in the city and move with it.
    protected override void Place(Scene scene, bool there) { if (there) _signs.Children.Add(scene.Root); else _signs.Children.Remove(scene.Root); }

    private Point Seen(Point block) { var p = MapRoute.Seen(block.X, block.Y); return new(p.X * _span, p.Y * _span); }

    private void Begin()
    {
        _span = Block * Unit;
        var words = new List<(double, double, bool, bool)>();
        var sizes = new List<double>();
        _firsts = new int[Maps.Count];
        for (var l = 0; l < Maps.Count; l++)
        {
            _firsts[l] = words.Count;
            var rtl = RightToLeft(Maps[l].Text);
            for (var i = 0; i < Maps[l].Words.Count; i++)
            {
                // A very long word is made to fit a narrow window.
                var width = new StageWord(Maps[l].Words[i].Text, Family, FontWeights.Bold, Size * Unit, Dpi).Width;
                var fit = Math.Min(1, ActualWidth * 0.85 / Math.Max(1, width));
                sizes.Add(Size * Unit * fit);
                words.Add((width * fit / _span, Maps[l].Words[i].At, i == 0, rtl));
            }
        }
        _corners = MapRoute.Plan(words);
        _times = [.. words.Select(w => w.Item2)];
        _sizes = [.. sizes];

        var ink = Ink(Accent);
        _car = new TranslateTransform();   // one that lives on would keep every car it ever moved
        _world.Transform = _camera;
        _world.Children.Add(_city);
        _world.Children.Add(_ahead);
        _world.Children.Add(_road);
        // The road being driven right now grows with the car; everything behind it is drawn once.
        _world.Children.Add(Drawn(dc => { foreach (var pen in Pens(ink)) dc.DrawGeometry(null, pen, _now); }));
        if (!Lite && !Still)
        {
            _ripple = Drawn(dc => dc.DrawEllipse(null, new Pen(Paint(ink), 0.05).Frozen(), default, 1, 0.58));
            _ripple.Transform = new TransformGroup { Children = { _ring, _car } };
            _world.Children.Add(_ripple);
        }
        var car = Drawn(dc =>
        {
            dc.DrawEllipse(Paint(ink, 0.35), null, default, 26 * Unit, 15 * Unit);
            dc.DrawEllipse(White, null, default, 13 * Unit, 8 * Unit);
        });
        car.Transform = _car;
        _world.Children.Add(car);
        _world.Children.Add(_signs);
        Visuals.Insert(0, _world);
    }

    private Pen[] Pens(Color ink) =>
    [
        new Pen(Paint(ink, 0.28), 20 * Unit) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }.Frozen(),
        new Pen(Paint(ink), 6 * Unit) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }.Frozen(),
    ];

    protected override void Draw(double at)
    {
        if (Maps.Count == 0) return;
        if (_world.Children.Count == 0) Begin();
        var line = Math.Max(0, LyricTiming.LineAt(Maps, at));
        Point car, look;
        if (Still)
        {
            var last = MapRoute.Passed(_times, at);
            car = Seen(_corners[Math.Max(0, last)]);
            // One place for the whole line.
            int from = _firsts[line], to = from + Maps[line].Words.Count - 1;
            Point a = Seen(_corners[from]), b = Seen(_corners[to]);
            look = Math.Abs(b.X - a.X) < ActualWidth * 0.7 ? a + (b - a) / 2 : car;
            if (last + 1 < _times.Length) Phase(at, _times[last + 1], 0);
        }
        else
        {
            car = Seen(MapRoute.At(_corners, _times, at));
            // The camera is slower than the car: the middle of where it is over a moment.
            double x = 0, y = 0;
            for (var k = -3; k <= 5; k++) { var p = Seen(MapRoute.At(_corners, _times, at + k * 0.22)); x += p.X / 9; y += p.Y / 9; }
            look = new Point(x, y);
            // The camera looks a little ahead, so it sets off this long before the first word.
            if (at < _times[0] - 1.1) Phase(at, _times[0] - 1.1, 0);
            else if (at < _times[^1] + 1.5) Moving();
        }
        (_car.X, _car.Y) = (car.X, car.Y);
        (_camera.X, _camera.Y) = (ActualWidth / 2 - look.X, ActualHeight * 0.56 - look.Y);
        City(look);
        Road(at, car);
        if (_ripple is not null)
        {
            var k = at / 1.6 - Math.Floor(at / 1.6);
            _ring.ScaleX = _ring.ScaleY = (14 + 70 * Out(k)) * Unit;
            _ripple.Opacity = 0.8 * (1 - k) * Phase(at, _times[0] - 1.1, 0.5) * (1 - Phase(at, _times[^1] + 0.5, 1));
        }
        base.Draw(at);
    }

    /// <summary>The road behind the car is drawn when it passes a corner, and the one it will take is there faintly.</summary>
    private void Road(double at, Point car)
    {
        var last = Math.Max(0, MapRoute.Passed(_times, at));
        _now.StartPoint = Seen(_corners[last]);
        _now.EndPoint = car;
        if (last == _drawn) return;
        _drawn = last;
        var ink = Ink(Accent);
        Path(_road, Math.Max(0, last - 14), last, Pens(ink));
        Path(_ahead, last, Math.Min(_corners.Length - 1, last + 14), [new Pen(Paint(ink, 0.28), 5 * Unit) { DashStyle = new DashStyle([0.2, 2.2], 0).Frozen(), DashCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }.Frozen()]);

        void Path(DrawingVisual on, int from, int to, Pen[] pens)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(Seen(_corners[from]), false, false);
                for (var i = from + 1; i <= to; i++) c.LineTo(Seen(_corners[i]), true, true);
            }
            g.Freeze();
            using var dc = on.RenderOpen();
            foreach (var pen in pens) dc.DrawGeometry(null, pen, g);
        }
    }

    /// <summary>Builds the parts of the city that are in view and drops the ones that are not.</summary>
    private void City(Point look)
    {
        double high = ActualHeight / 2 + _span, wide = ActualWidth / 2;
        // Back from the picture to blocks.
        double u = look.X / (0.866 * _span), v = look.Y / (0.5 * _span), bx = (u + v) / 2, by = (v - u) / 2;
        var reach = (int)Math.Ceiling((wide / (0.866 * _span) + high / (0.5 * _span)) / 2 / Part) + 1;
        int cx = (int)Math.Floor(bx / Part), cy = (int)Math.Floor(by / Part);
        _far.Clear();
        foreach (var key in _parts.Keys) if (!Near(key.X, key.Y, 1.25)) _far.Add(key);
        foreach (var key in _far) if (_parts.Remove(key, out var gone)) _city.Children.Remove(gone);
        for (var s = -2 * reach; s <= 2 * reach; s++)
            for (var x = -reach; x <= reach; x++)
            {
                int px = cx + x, py = cy + s - x;
                if (Math.Abs(s - x) > reach || _parts.ContainsKey((px, py)) || !Near(px, py, 1)) continue;
                var part = Piece(px, py);
                _parts[(px, py)] = part;
                // Nearer parts are drawn over the ones behind them.
                var place = 0;
                foreach (var other in _parts.Keys) if (other != (px, py) && other.X + other.Y <= px + py) place++;
                _city.Children.Insert(Math.Min(place, _city.Children.Count), part);
            }

        bool Near(int px, int py, double slack)
        {
            var p = Seen(new Point((px + 0.5) * Part, (py + 0.5) * Part));
            return Math.Abs(p.X - look.X) < (wide + Part * 0.866 * _span) * slack && Math.Abs(p.Y - look.Y) < (high + Part * 0.5 * _span) * slack;
        }
    }

    private DrawingVisual Piece(int px, int py)
    {
        var tint = ColorMath.IsColourless(Accent) ? Color.FromRgb(0x8A, 0x92, 0xA6) : Accent with { A = 255 };
        SolidColorBrush Shade(double k) => Paint(ColorMath.Lerp(Colors.Black, tint, k));
        Brush ground = Shade(0.09), roof = Shade(0.23), lit = Shade(0.155), dark = Shade(0.06), park = Shade(0.13), tree = Shade(0.21), window = Paint(Ink(Accent), 0.85);
        var piece = Drawn(dc =>
        {
            Face(dc, ground, (px * Part, py * Part, 0), (Part, 0, 0), (0, Part, 0));
            for (var sum = 0; sum <= 2 * (Part - 1); sum++)
                for (var i = Math.Max(0, sum - Part + 1); i <= Math.Min(sum, Part - 1); i++)
                {
                    int x = px * Part + i, y = py * Part + sum - i;
                    var luck = Hash($"{x},{y}");
                    const double kerb = 0.17, side = 1 - 2 * kerb;
                    if (luck % 9 == 0)
                    {
                        Face(dc, park, (x + kerb, y + kerb, 0), (side, 0, 0), (0, side, 0));
                        for (var t = 0; t < 5; t++)
                        {
                            var p = Seen(new Point(x + 0.27 + (luck >> t * 3 + 4) % 8 / 8.0 * 0.5, y + 0.27 + (luck >> t * 2 + 9) % 8 / 8.0 * 0.5));
                            dc.DrawEllipse(tree, null, new Point(p.X, p.Y - 6 * Unit), 8 * Unit, 9 * Unit);
                        }
                        continue;
                    }
                    // One big building on the block, or two smaller ones.
                    var tall = 0.1 + (luck >> 5) % 100 / 100.0 * 0.3;
                    if ((luck >> 12) % 3 != 0) House(x + kerb, y + kerb, side, side, tall, luck);
                    else { House(x + kerb, y + kerb, side, side * 0.44, tall, luck); House(x + kerb, y + kerb + side * 0.56, side, side * 0.44, 0.1 + (luck >> 17) % 100 / 100.0 * 0.22, luck >> 3); }
                }

            void House(double x, double y, double w, double d, double h, uint luck)
            {
                Face(dc, lit, (x, y + d, 0), (w, 0, 0), (0, 0, h));
                Face(dc, dark, (x + w, y, 0), (0, d, 0), (0, 0, h));
                Face(dc, roof, (x, y, h), (w, 0, 0), (0, d, 0));
                for (var k = 0; k < 7; k++)
                    if ((luck >> k + 6) % 3 == 0 && h > 0.16) Face(dc, window, (x + w * (0.1 + k * 0.12), y + d, h * (0.3 + (luck >> k) % 2 * 0.35)), (w * 0.06, 0, 0), (0, 0, h * 0.2));
            }
        });
        piece.CacheMode = new BitmapCache(Math.Max(1, Dpi)).Frozen();
        return piece;
    }

    /// <summary>A flat piece of the city: a corner in blocks (the last number is its height) and its two sides.</summary>
    private void Face(DrawingContext dc, Brush ink, (double X, double Y, double Z) at, (double X, double Y, double Z) a, (double X, double Y, double Z) b)
    {
        Point P(double x, double y, double z) { var p = Seen(new Point(x, y)); return new(p.X, p.Y - z * _span); }
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(P(at.X, at.Y, at.Z), true, true);
            c.LineTo(P(at.X + a.X, at.Y + a.Y, at.Z + a.Z), true, false);
            c.LineTo(P(at.X + a.X + b.X, at.Y + a.Y + b.Y, at.Z + a.Z + b.Z), true, false);
            c.LineTo(P(at.X + b.X, at.Y + b.Y, at.Z + b.Z), true, false);
        }
        dc.DrawGeometry(ink, null, g.Frozen());
    }

    /// <summary>The words of a line, each a sign on its corner.</summary>
    private sealed class Signs : Scene
    {
        private const double Post = 0.62;
        private readonly MapStage _stage;
        private readonly (Word Word, DrawingVisual Lit, ScaleTransform Post, DrawingVisual Stick, Point At)[] _signs;
        private readonly double _comes, _turn;

        internal Signs(MapStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            var ink = Paint(Ink(stage.Accent));
            var words = stage.Maps[index].Words;
            _signs = new (Word, DrawingVisual, ScaleTransform, DrawingVisual, Point)[words.Count];
            for (var i = 0; i < words.Count; i++)
            {
                var set = new StageWord(words[i].Text, stage.Family, FontWeights.Bold, stage._sizes[stage._firsts[index] + i], stage.Dpi);
                var word = new Word(set, words[i], default).Paint(White);
                var lit = Drawn(dc => set.Draw(dc, ink));
                word.Root.Children.Add(lit);
                var post = new ScaleTransform();
                var at = stage.Seen(stage._corners[stage._firsts[index] + i]);
                var stick = Drawn(dc => dc.DrawRectangle(White, null, new Rect(-1.5 * stage.Unit, -Post * stage._span, 3 * stage.Unit, Post * stage._span)));
                stick.Transform = new TransformGroup { Children = { post, new TranslateTransform(at.X, at.Y).Frozen() } };
                _signs[i] = (word, lit, post, stick, at);
                Root.Children.Add(stick);
                Root.Children.Add(word.Root);
            }
        }

        internal override void Set(double at)
        {
            double seen = _stage.Phase(at, _comes, 0.5), gone = _stage.Phase(at, _turn, 0.7);
            foreach (var (word, lit, post, stick, place) in _signs)
            {
                // It lies low until the car gets there, then springs up.
                var up = Swing.Settle(_stage.Phase(at, word.Sung.At - 0.06, 0.7), 1.3);
                var tall = Mix(0.3, 1, up) * (1 - 0.7 * Out(gone));
                post.ScaleY = Math.Max(0.001, tall);
                stick.Opacity = Math.Clamp(up, 0, 1) * 0.7 * (1 - gone);
                lit.Opacity = at < word.Sung.At ? 0 : 1 - _stage.Phase(at, word.Sung.End, 0.5);
                var size = Mix(0.62, 1, up);
                word.Put(place.X, place.Y - tall * Post * _stage._span - word.Set.Size * 0.42 * size, size, size, 0, seen * Mix(0.42, 1, Math.Clamp(up, 0, 1)) * (1 - gone));
            }
        }
    }
}
