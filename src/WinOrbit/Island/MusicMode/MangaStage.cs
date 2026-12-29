using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Wallpaper;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>How a line is cut into panels. Pure functions, unit tested.</summary>
internal static class MangaPage
{
    /// <summary>Panels never land faster than this, so that a page can't flash.</summary>
    internal const double Fastest = 0.36;
    private const int Most = 4;

    /// <summary>The words of each panel: about two each, cut after a word that carries weight.</summary>
    internal static (int From, int To)[] Cut(IReadOnlyList<SungWord> words)
    {
        var panels = Math.Clamp((int)Math.Ceiling(words.Count / 2.2), 1, Most);
        var share = words.Count / (double)panels;
        var from = new List<int> { 0 };
        for (var i = 1; i < words.Count && from.Count < panels; i++)
        {
            var held = i - from[^1];
            if (held < share - 0.01 || words[i].At - words[from[^1]].At < Fastest) continue;
            if (SceneTiming.Filler(words[i - 1].Text) && held < share + 1 && i + 1 < words.Count) continue;
            from.Add(i);
        }
        return [.. from.Select((f, k) => (f, k + 1 < from.Count ? from[k + 1] : words.Count))];
    }

    /// <summary>The panels of a page in reading order, on a page of 1 by 1, with cuts that lean.</summary>
    internal static Point[][] Frames(int panels, bool other)
    {
        static Point[] Quad(double x1, double y1, double x2, double y2, double x3, double y3, double x4, double y4) => [new(x1, y1), new(x2, y2), new(x3, y3), new(x4, y4)];
        return (panels, other) switch
        {
            (1, _) => [Quad(0, 0.06, 1, 0, 1, 0.94, 0, 1)],
            (2, false) => [Quad(0, 0, 0.6, 0, 0.46, 1, 0, 1), Quad(0.6, 0, 1, 0, 1, 1, 0.46, 1)],
            (2, true) => [Quad(0, 0, 1, 0, 1, 0.42, 0, 0.56), Quad(0, 0.56, 1, 0.42, 1, 1, 0, 1)],
            (3, false) => [Quad(0, 0, 1, 0, 1, 0.44, 0, 0.54), Quad(0, 0.54, 0.56, 0.484, 0.46, 1, 0, 1), Quad(0.56, 0.484, 1, 0.44, 1, 1, 0.46, 1)],
            (3, true) => [Quad(0, 0, 0.5, 0, 0.4, 1, 0, 1), Quad(0.5, 0, 1, 0, 1, 0.5, 0.445, 0.55), Quad(0.445, 0.55, 1, 0.5, 1, 1, 0.4, 1)],
            (_, false) => [Quad(0, 0, 0.42, 0, 0.5, 0.52, 0, 0.56), Quad(0.42, 0, 1, 0, 1, 0.48, 0.5, 0.52), Quad(0, 0.56, 0.62, 0.51, 0.54, 1, 0, 1), Quad(0.62, 0.51, 1, 0.48, 1, 1, 0.54, 1)],
            _ => [Quad(0, 0, 0.62, 0, 0.54, 0.45, 0, 0.42), Quad(0.62, 0, 1, 0, 1, 0.48, 0.54, 0.45), Quad(0, 0.42, 0.4, 0.442, 0.46, 1, 0, 1), Quad(0.4, 0.442, 1, 0.48, 1, 1, 0.46, 1)],
        };
    }

    /// <summary>The same shape with every side moved in by <paramref name="by"/>. The corners go round clockwise.</summary>
    internal static Point[] Inset(Point[] shape, double by)
    {
        var n = shape.Length;
        var inner = new Point[n];
        for (var i = 0; i < n; i++)
        {
            Point before = shape[(i + n - 1) % n], here = shape[i], after = shape[(i + 1) % n];
            Vector a = here - before, b = after - here;
            a.Normalize();
            b.Normalize();
            // Where the two moved sides meet.
            Vector side = new(-a.Y, a.X), next = new(-b.Y, b.X);
            var turn = a.X * b.Y - a.Y * b.X;
            var along = (next - side).X * b.Y - (next - side).Y * b.X;
            inner[i] = here + side * by + a * (by * along / turn);
        }
        return inner;
    }

    /// <summary>The largest upright box inside a panel with four corners.</summary>
    internal static Rect Room(Point[] q)
    {
        double left = Math.Max(q[0].X, q[3].X), right = Math.Min(q[1].X, q[2].X), top = Math.Max(q[0].Y, q[1].Y), bottom = Math.Min(q[2].Y, q[3].Y);
        return new Rect(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }
}

/// <summary>
/// Manga: every line is a page of a comic, and its panels are slammed down as they are sung: a word shouted over focus
/// lines, a speech bubble, the cover printed in dots, a word racing past. The next page scrolls up from below.
/// </summary>
/// <param name="colour">Printed in colours that go with the cover, or in black ink on white paper.</param>
internal sealed class MangaStage(bool colour) : WordStage
{
    private readonly bool _colour = colour;
    private const double Scroll = 0.5;
    private enum Kind { Shout, Speech, Print, Race }
    private static readonly Color Black = Color.FromRgb(0x08, 0x08, 0x0A), Paper = Color.FromRgb(0xF4, 0xF1, 0xEA);
    private static readonly FontFamily Hand = new("Segoe Print, Segoe UI"), Loud = new("Impact, Segoe UI Black, Segoe UI");

    protected override Scene Make(int line) => new Page(this, line);
    protected override double Over(int line) => Turn(line) + Scroll;
    internal override bool Covers => Shown.Count > 0;

    private sealed class Page : Scene
    {
        private readonly MangaStage _stage;
        private readonly Panel[] _panels;
        private readonly TranslateTransform _at = new();
        private readonly double _comes, _turn;

        internal Page(MangaStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            var words = stage.Maps[index].Words;
            var seed = Hash(stage.Maps[index].Text);
            var cuts = MangaPage.Cut(words);
            var frames = MangaPage.Frames(cuts.Length, seed % 2 == 1);
            var rtl = RightToLeft(stage.Maps[index].Text);
            double wide = stage.ActualWidth, high = stage.ActualHeight;
            var page = new Rect(wide * 0.09, high * 0.07, wide * 0.82, high * 0.76);
            // The panel that is held longest is the loud one.
            var loud = Enumerable.Range(0, cuts.Length).MaxBy(k => (k + 1 < cuts.Length ? words[cuts[k + 1].From].At : words[^1].End) - words[cuts[k].From].At);
            _panels = new Panel[cuts.Length];
            var quiet = (int)(seed >> 3) % 3;
            for (var k = 0; k < cuts.Length; k++)
            {
                var shape = frames[k].Select(p => new Point(page.X + (rtl ? 1 - p.X : p.X) * page.Width, page.Y + p.Y * page.Height)).ToArray();
                if (rtl) shape = [shape[1], shape[0], shape[3], shape[2]];
                var kind = k == loud ? Kind.Shout : (Kind)(1 + quiet++ % 3);
                _panels[k] = new Panel(stage, MangaPage.Inset(shape, 7 * stage.Unit), kind, words.Skip(cuts[k].From).Take(cuts[k].To - cuts[k].From).ToArray(), seed + (uint)k * 7919, rtl);
                Root.Children.Add(_panels[k].Waiting);
            }
            foreach (var p in _panels) Root.Children.Add(p.Root);
            Root.Transform = _at;
        }

        internal override void Set(double at)
        {
            double comes = Ease(_stage.Phase(at, _comes, Scroll)), gone = Ease(_stage.Phase(at, _turn, Scroll));
            double lookX = 0, lookY = 0;
            foreach (var p in _panels)
            {
                p.Set(at);
                // The page leans towards the panel being read.
                var k = Out(_stage.Phase(at, p.At - 0.1, 0.5));
                lookX = Mix(lookX, (p.Middle.X - _stage.Middle.X) * -0.07, k);
                lookY = Mix(lookY, (p.Middle.Y - _stage.Middle.Y) * -0.07, k);
            }
            _at.X = lookX;
            _at.Y = lookY + (1 - comes - gone) * _stage.ActualHeight;
            // Reduced Motion: pages change in place.
            if (_stage.Still) Root.Opacity = at >= _turn ? 0 : 1;
        }

        private static double Ease(double x) => x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(2 - 2 * x, 3) / 2;
    }

    private sealed class Panel
    {
        internal readonly ContainerVisual Root = new() { Opacity = 0 };
        internal readonly DrawingVisual Waiting;
        internal readonly double At;
        internal readonly Point Middle;
        private readonly MangaStage _stage;
        private readonly Word[] _words;
        private readonly Kind _kind;
        private readonly Point _middle;
        private readonly double _end, _lean;
        private readonly ScaleTransform _land = new(), _bubble = new(), _drift = new();
        private readonly TranslateTransform _move = new();

        internal Panel(MangaStage stage, Point[] shape, Kind kind, SungWord[] words, uint seed, bool rtl)
        {
            (_stage, _kind, At, _end) = (stage, kind, words[0].At, words[^1].End);
            var unit = stage.Unit;
            var room = MangaPage.Room(shape);
            Middle = _middle = new Point(room.X + room.Width / 2, room.Y + room.Height / 2);
            var outline = new StreamGeometry();
            using (var c = outline.Open()) { c.BeginFigure(shape[0], true, true); c.PolyLineTo(shape[1..], true, true); }
            outline.Freeze();
            Waiting = Drawn(dc => dc.DrawGeometry(null, new Pen(Paint(Colors.White, 0.16), 1.5 * unit).Frozen(), outline));

            var accent = Readable(stage.Accent);
            var bounds = outline.Bounds;
            var inside = new ContainerVisual { Clip = outline };
            var picture = Drawn(dc => Picture(dc, bounds, accent, seed));
            picture.CacheMode = new BitmapCache(Math.Max(1, stage.Dpi)).Frozen();
            _drift.CenterX = _middle.X;
            _drift.CenterY = _middle.Y;
            picture.Transform = _drift;
            inside.Children.Add(picture);
            Root.Children.Add(inside);
            Root.Children.Add(Drawn(dc => dc.DrawGeometry(null, new Pen(Paint(kind == Kind.Print ? Paper : Black), 5 * unit) { LineJoin = PenLineJoin.Miter }.Frozen(), outline)));

            _lean = (seed % 2 == 0 ? -1 : 1) * (kind == Kind.Shout ? 5 : 3);
            switch (kind)
            {
                case Kind.Speech:
                {
                    var space = new Size(room.Width * 0.66, room.Height * 0.52);
                    _words = stage.Fill(words, space, 74 * unit, FontWeights.Bold, Hand, rtl: rtl);
                    double half = _words.Max(w => Math.Abs(w.Home.X) + w.Set.Width / 2), tall = _words.Max(w => Math.Abs(w.Home.Y)) + _words[0].Set.Size * 0.55;
                    double rx = half * 1.22 + 26 * unit, ry = tall * 1.3 + 16 * unit, side = seed % 2 == 0 ? 1 : -1;
                    var tail = new StreamGeometry();
                    using (var c = tail.Open())
                    {
                        c.BeginFigure(new Point(side * rx * 0.1, ry * 0.8), true, true);
                        c.QuadraticBezierTo(new Point(side * rx * 0.4, ry * 1.25), new Point(side * rx * 0.66, ry * 1.42), true, true);
                        c.QuadraticBezierTo(new Point(side * rx * 0.5, ry * 1.1), new Point(side * rx * 0.46, ry * 0.7), true, true);
                    }
                    var balloon = Geometry.Combine(new EllipseGeometry(default, rx, ry), tail, GeometryCombineMode.Union, null).Frozen();
                    var paper = Drawn(dc => dc.DrawGeometry(Brushes.White, new Pen(Paint(Black), 4.5 * unit) { LineJoin = PenLineJoin.Round }.Frozen(), balloon));
                    paper.Transform = new TransformGroup { Children = { _bubble, new TranslateTransform(_middle.X, _middle.Y).Frozen() } };
                    Root.Children.Add(paper);
                    foreach (var w in _words) Root.Children.Add(w.Paint(Paint(Black)).Root);
                    break;
                }
                case Kind.Print:
                    _words = stage.Fill(words, new Size(room.Width * 0.84, room.Height * 0.66), 120 * unit, FontWeights.Black, stage.Family, rtl: rtl);
                    foreach (var w in _words) Outlined(w, White, [(Paint(Black), 0.2)]);
                    break;
                default:
                {
                    var shout = kind == Kind.Shout;
                    var loud = words.Select(w => w with { Text = w.Text.Trim(',', '.', ';', ':').ToUpperInvariant() }).Select((w, i) => w.Text.Length == 0 ? words[i] : w).ToArray();
                    _words = stage.Fill(loud, new Size(room.Width * (shout ? 0.86 : 0.8), room.Height * (shout ? 0.8 : 0.6)), (shout ? 260 : 150) * unit, FontWeights.Normal, Loud, 3, shout ? FontStyles.Normal : FontStyles.Italic, rtl);
                    foreach (var w in _words) Outlined(w, shout ? White : Paint(Black), shout ? [(White, 0.26), (Paint(Black), 0.16)] : [(Paint(Paper), 0.14)]);
                    break;
                }
            }
            Root.Transform = new TransformGroup { Children = { Centred(_land), _move } };
        }

        private ScaleTransform Centred(ScaleTransform s) { (s.CenterX, s.CenterY) = (_middle.X, _middle.Y); return s; }

        /// <summary>Letters with borders round them, the widest first.</summary>
        private void Outlined(Word w, Brush fill, (Brush Ink, double Width)[] borders)
        {
            var shape = w.Set.Shape();
            w.Root.Children.Add(Drawn(dc =>
            {
                foreach (var (ink, width) in borders) dc.DrawGeometry(null, new Pen(ink, width * w.Set.Size) { LineJoin = PenLineJoin.Round }.Frozen(), shape);
                dc.DrawGeometry(fill, null, shape);
            }));
            Root.Children.Add(w.Root);
        }

        /// <summary>What is printed in the panel, behind the words.</summary>
        private void Picture(DrawingContext dc, Rect area, Color accent, uint seed)
        {
            double unit = _stage.Unit, reach = Math.Sqrt(area.Width * area.Width + area.Height * area.Height) / 2 + 20 * unit;
            var luck = seed;
            double Luck() { luck = luck * 1664525u + 1013904223u; return (luck >> 8) % 10000 / 10000.0; }
            var full = Rect.Inflate(area, 40 * unit, 40 * unit);
            // What is kept of the picture is as large as what is drawn, so nothing is drawn far outside the panel.
            dc.PushClip(new RectangleGeometry(full).Frozen());
            switch (_kind)
            {
                case Kind.Shout:
                    dc.DrawRectangle(Paint(_stage._colour ? Print(accent, 24, 0.6) : Paper), null, full);
                    // In colour a burst of light comes from behind the word.
                    if (_stage._colour) dc.DrawGeometry(Paint(Print(accent, 34, 0.76)), null, Lines(15, i =>
                    {
                        double a = i * 2 * Math.PI / 15, half = Math.PI / 30;
                        return (_middle, new Point(_middle.X + Math.Cos(a - half) * reach * 1.8, _middle.Y + Math.Sin(a - half) * reach * 1.8), new Point(_middle.X + Math.Cos(a + half) * reach * 1.8, _middle.Y + Math.Sin(a + half) * reach * 1.8));
                    }));
                    dc.DrawGeometry(Paint(Black), null, Lines(110, i =>
                    {
                        double a = (i + Luck()) * 2 * Math.PI / 110, thick = 0.006 + 0.016 * Luck(), from = 0.52 + 0.3 * Luck();
                        Point P(double angle, double r) => new(_middle.X + Math.Cos(angle) * r * area.Width / area.Height * 0.72, _middle.Y + Math.Sin(angle) * r);
                        var far = reach * 1.6;
                        return (P(a, from * area.Height * 0.72), P(a - thick, far), P(a + thick, far));
                    }));
                    break;
                case Kind.Race:
                    dc.DrawRectangle(Paint(_stage._colour ? Print(accent, 190, 0.66) : Paper), null, full);
                    dc.DrawGeometry(Paint(Black, 0.85), null, Lines(46, _ =>
                    {
                        double y = full.Y + Luck() * full.Height, x = full.X + (Luck() - 0.4) * full.Width, length = full.Width * (0.35 + 0.5 * Luck()), thick = unit * (0.8 + 3.2 * Luck());
                        return (new Point(x, y), new Point(x + length, y - thick), new Point(x + length, y + thick));
                    }));
                    break;
                case Kind.Print when _stage.Art is not null:
                {
                    var side = Math.Max(full.Width, full.Height);
                    dc.DrawRectangle(new ImageBrush(_stage._colour ? _stage.Art : Grey(_stage.Art)) { Stretch = Stretch.UniformToFill }.Frozen(), null, new Rect(_middle.X - side / 2, _middle.Y - side / 2, side, side));
                    Dots(dc, full, Paint(Black, _stage._colour ? 0.5 : 0.85), 13 * unit, (x, y) => 0.1 + 0.6 * y);
                    break;
                }
                case Kind.Print:
                    dc.DrawRectangle(Paint(Black), null, full);
                    Dots(dc, full, _stage._colour ? Paint(Print(accent, 0, 0.55)) : Paint(Colors.White, 0.5), 13 * unit, (x, y) => 1 - y);
                    break;
                default:
                    dc.DrawRectangle(Paint(_stage._colour ? Print(accent, 0, 0.9) : Paper), null, full);
                    Dots(dc, full, _stage._colour ? Paint(Print(accent, 0, 0.62)) : Paint(Black, 0.6), 15 * unit, (x, y) => (seed % 2 == 0 ? x : 1 - x) * 0.6 + y * 0.6 - 0.25);
                    break;
            }
            dc.Pop();
        }

        /// <summary>A printer's colour: the cover's, turned round the wheel, always strong. A cover without colour gets a red to start from.</summary>
        private static Color Print(Color accent, double turn, double light) =>
            ColorMath.FromHsl((ColorMath.IsColourless(accent) ? 350 : ColorMath.ToHsl(accent).H) + turn, 0.92, light);

        private static ImageSource Grey(ImageSource art) => art is BitmapSource picture ? new FormatConvertedBitmap(picture, PixelFormats.Gray8, null, 0).Frozen() : art;

        private static StreamGeometry Lines(int count, Func<int, (Point, Point, Point)> make)
        {
            var g = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var c = g.Open())
                for (var i = 0; i < count; i++)
                {
                    var (a, b, d) = make(i);
                    c.BeginFigure(a, true, true);
                    c.LineTo(b, false, false);
                    c.LineTo(d, false, false);
                }
            return g.Frozen();
        }

        /// <summary>Printer's dots on a slanted grid, larger where the shade is darker.</summary>
        private static void Dots(DrawingContext dc, Rect area, Brush ink, double pitch, Func<double, double, double> shade)
        {
            var g = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var c = g.Open())
                for (var row = 0; row * pitch / 2 < area.Height; row++)
                    for (var x = row % 2 * pitch / 2; x < area.Width; x += pitch)
                    {
                        var y = row * pitch / 2;
                        var r = pitch * 0.46 * Math.Sqrt(Math.Clamp(shade(x / area.Width, y / area.Height), 0, 1));
                        if (r < pitch * 0.08) continue;
                        var left = new Point(area.X + x - r, area.Y + y);
                        c.BeginFigure(left, true, true);
                        c.ArcTo(new Point(left.X + 2 * r, left.Y), new Size(r, r), 0, true, SweepDirection.Clockwise, false, false);
                        c.ArcTo(left, new Size(r, r), 0, true, SweepDirection.Clockwise, false, false);
                    }
            dc.DrawGeometry(ink, null, g.Frozen());
        }

        internal void Set(double at)
        {
            var land = _stage.Phase(at, At - 0.08, 0.5);
            Root.Opacity = Math.Min(1, land * 8);
            Waiting.Opacity = 1 - Root.Opacity;
            _land.ScaleX = _land.ScaleY = Mix(1.22, 1, Swing.Settle(land, 1.1));
            // The loud panel shakes when it lands.
            var shake = _kind == Kind.Shout ? Swing.Shake(_stage.Phase(at, At, 0.45), 4) * 12 * _stage.Unit : 0;
            (_move.X, _move.Y) = (shake, -shake * 0.6);
            // The picture creeps closer for as long as the panel is sung.
            _drift.ScaleX = _drift.ScaleY = Mix(1, 1.07, _stage.Phase(at, At, Math.Max(1.6, _end - At)));
            if (_kind == Kind.Speech) _bubble.ScaleX = _bubble.ScaleY = Math.Max(0.001, Swing.Settle(_stage.Phase(at, At - 0.02, 0.55), 1.2));
            foreach (var w in _words)
            {
                var k = _stage.Phase(at, w.Sung.At, _kind == Kind.Shout ? 0.42 : 0.34);
                double x = _middle.X + w.Home.X, y = _middle.Y + w.Home.Y, size = _kind switch
                {
                    Kind.Shout => Mix(1.9, 1, Swing.Settle(k, 0.9)),
                    Kind.Speech => Mix(0.6, 1, Back(k)),
                    _ => 1,
                };
                if (_kind == Kind.Race) x -= (1 - Out(k)) * 420 * _stage.Unit * (w.Home.X < 0 && RightToLeft(w.Sung.Text) ? -1 : 1);
                if (_kind == Kind.Print) y += (1 - Back(k)) * 40 * _stage.Unit;
                w.Put(x, y, size, size, _kind == Kind.Speech ? 0 : _lean, k * 5);
            }
        }
    }
}
