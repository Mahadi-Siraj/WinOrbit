using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>Which picture belongs to a line. Pure functions, unit tested.</summary>
internal static class Tale
{
    internal enum Place { Hills, Forest, City, Sea, Rain, Road, Home, Heart }
    internal enum Hour { Day, Sunset, Night }

    private static readonly (Place Place, string[] Words)[] Places =
    [
        (Place.Heart, ["love", "loved", "lover", "loving", "heart", "hearts", "kiss", "darling", "honey"]),
        (Place.Rain, ["rain", "raining", "storm", "thunder", "tears", "cry", "crying", "cloud", "clouds", "umbrella"]),
        (Place.Sea, ["sea", "ocean", "water", "wave", "waves", "river", "swim", "drown", "drowning", "beach", "shore", "sail", "boat", "tide", "island"]),
        (Place.City, ["city", "cities", "street", "streets", "streetlight", "streetlights", "town", "downtown", "building", "buildings", "crowd", "club"]),
        (Place.Road, ["road", "roads", "drive", "driving", "car", "highway", "run", "running", "miles", "ride", "riding", "away", "windows"]),
        (Place.Home, ["home", "house", "room", "door", "bed", "window", "family", "mama"]),
        (Place.Forest, ["tree", "trees", "forest", "wild", "bird", "birds", "wings", "fly", "flying", "leaves", "garden", "flower", "flowers", "rose", "roses"]),
        (Place.Hills, ["mountain", "mountains", "hill", "hills", "sky", "sun", "world", "high"]),
    ];
    private static readonly string[] Dark = ["night", "nights", "tonight", "midnight", "dark", "darkness", "moon", "moonlight", "star", "stars", "sleep", "dream", "dreams", "streetlight", "streetlights"];
    private static readonly string[] Low = ["sunset", "golden", "gold", "evening", "fire", "burn", "burning", "goodbye", "slipping", "fade", "last"];

    /// <summary>The first word that names a place decides; a line that names none always gets the same one of the quiet ones.</summary>
    internal static (Place Place, Hour Hour) Of(string line)
    {
        var words = line.Split([' ', '-', '—'], StringSplitOptions.RemoveEmptyEntries).Select(w => new string([.. w.Where(char.IsLetter)]).ToLowerInvariant()).ToArray();
        var luck = LyricStage.Hash(line);
        var place = (Place)(luck % 4 is var q && q < 2 ? q : q == 2 ? (uint)Place.Sea : (uint)Place.Road);
        foreach (var w in words)
        {
            var found = Array.FindIndex(Places, p => p.Words.Contains(w));
            if (found < 0) continue;
            place = Places[found].Place;
            break;
        }
        var hour = words.Any(Dark.Contains) ? Hour.Night : words.Any(Low.Contains) ? Hour.Sunset : (Hour)((luck >> 7) % 3);
        return (place, hour);
    }
}

/// <summary>
/// Storybook: a pen writes each word on the right page as it is sung. On the left page a paper scene chosen by the line's
/// own words springs up in layers, and for every new line the page turns over.
/// </summary>
internal sealed class StoryStage : WordStage
{
    private const double Turning = 0.85, Size = 104;
    private static readonly FontFamily Type = new("Georgia, Cambria, Segoe UI");
    private readonly ContainerVisual _book = new(), _lefts = new(), _rights = new();
    private readonly TranslateTransform _rise = new();
    private readonly RotateTransform _pen = new();
    private readonly TranslateTransform _penAt = new();
    private DrawingVisual? _quill;
    private Rect _page;   // the right page; the left one is its mirror image
    private Color _paper, _ink;

    protected override Scene Make(int line) => new Spread(this, line);
    private double Flips(int line) => line + 1 < Maps.Count ? Comes(line + 1) : double.PositiveInfinity;
    protected override double Over(int line) => Flips(line) + Turning;
    internal override bool Covers => Shown.Count > 0;

    /// <summary>A newer right page lies under the one that is turning, and a newer left page lands on the old one.</summary>
    protected override void Place(Scene scene, bool there)
    {
        var spread = (Spread)scene;
        if (there && Later(scene) is Spread later)
        {
            _lefts.Children.Insert(_lefts.Children.IndexOf(later.Left), spread.Left);
            _rights.Children.Insert(_rights.Children.IndexOf(later.Right) + 1, spread.Right);
        }
        else if (there) { _lefts.Children.Add(spread.Left); _rights.Children.Insert(0, spread.Right); }
        else { _lefts.Children.Remove(spread.Left); _rights.Children.Remove(spread.Right); }
    }

    internal override void Relayout()
    {
        base.Relayout();
        _lefts.Children.Clear();
        _rights.Children.Clear();
        _book.Children.Clear();
        _quill = null;
    }

    private void Begin()
    {
        double high = Math.Min(ActualHeight * 0.72, ActualWidth * 0.62), wide = Math.Min(ActualWidth * 0.43, high * 0.86);
        _page = new Rect(0, -high / 2, wide, high);
        var tint = ColorMath.IsColourless(Accent) ? Color.FromRgb(0x9A, 0x9C, 0xA4) : Accent with { A = 255 };
        _paper = ColorMath.Lerp(Color.FromRgb(0xF6, 0xF0, 0xE2), tint, 0.05);
        _ink = Color.FromRgb(0x1E, 0x1A, 0x22);
        double u = Unit, r = 14 * u;
        var cover = Paint(ColorMath.Lerp(tint, Colors.Black, 0.62));
        _book.Children.Add(Drawn(dc =>
        {
            dc.DrawRoundedRectangle(Paint(Colors.Black, 0.35), null, new Rect(-wide - 26 * u, -high / 2 + 8 * u, 2 * wide + 52 * u, high + 34 * u), r * 2, r * 2);
            dc.DrawRoundedRectangle(cover, null, new Rect(-wide - 16 * u, -high / 2 - 14 * u, 2 * wide + 32 * u, high + 28 * u), r, r);
            // The edges of the pages underneath.
            for (var i = 3; i > 0; i--) dc.DrawRoundedRectangle(Paint(ColorMath.Lerp(_paper, Colors.Black, 0.12 * i)), null, new Rect(-wide - i * 3 * u, -high / 2 + i * 2 * u, 2 * (wide + i * 3 * u), high), 5 * u, 5 * u);
            dc.DrawRectangle(Paint(_paper), null, new Rect(-wide, -high / 2, 2 * wide, high));
        }));
        _book.Children.Add(_lefts);
        _book.Children.Add(_rights);
        if (!Still)
        {
            // A pen whose tip is at the origin.
            var body = Paint(ColorMath.Lerp(tint, Colors.Black, 0.35));
            _quill = Drawn(dc =>
            {
                double w = 13 * u;
                var nib = new StreamGeometry();
                using (var c = nib.Open()) { c.BeginFigure(default, true, true); c.PolyLineTo([new Point(w * 0.62, -w * 2.6), new Point(-w * 0.62, -w * 2.6)], true, false); }
                dc.DrawGeometry(Paint(Color.FromRgb(0xD9, 0xB8, 0x6A)), Frozen(new Pen(Paint(_ink, 0.6), u)), Frozen(nib));
                dc.DrawLine(Frozen(new Pen(Paint(_ink), u)), default, new Point(0, -w * 1.6));
                dc.DrawRoundedRectangle(Paint(_ink), null, new Rect(-w * 0.72, -w * 5, w * 1.44, w * 2.5), w * 0.3, w * 0.3);
                dc.DrawRoundedRectangle(body, null, new Rect(-w, -w * 19, w * 2, w * 14.4), w, w);
                dc.DrawRectangle(Paint(Color.FromRgb(0xD9, 0xB8, 0x6A)), null, new Rect(-w, -w * 6.2, w * 2, w * 0.6));
                dc.DrawRoundedRectangle(Paint(Colors.White, 0.25), null, new Rect(-w * 0.6, -w * 18, w * 0.4, w * 11), w * 0.2, w * 0.2);
            });
            _quill.Transform = new TransformGroup { Children = { _pen, _penAt } };
            _book.Children.Add(_quill);
        }
        _book.Transform = new TransformGroup { Children = { _rise, Frozen(new TranslateTransform(ActualWidth / 2, ActualHeight * 0.45)) } };
        Visuals.Add(_book);
    }

    protected override void Draw(double at)
    {
        if (Maps.Count == 0) return;
        if (_book.Children.Count == 0) Begin();
        var open = Phase(at, Comes(0), 0.9);
        _book.Opacity = Math.Min(1, open * 3);
        _rise.Y = (1 - Swing.Settle(open, 0.8)) * ActualHeight * 0.3;
        base.Draw(at);
        if (_quill is not null) Write(at);
    }

    /// <summary>The pen follows the ink, and lifts off when nothing is being written.</summary>
    private void Write(double at)
    {
        var line = LyricTiming.LineAt(Maps, at);
        if (line < 0 || !Shown.TryGetValue(line, out var scene)) { _quill!.Opacity = 0; return; }
        var spread = (Spread)scene;
        var (tip, busy) = spread.Tip(at);
        var here = Phase(at, Maps[line].At - 0.02, 0.18) * (1 - Phase(at, Math.Min(Maps[line].Words[^1].End + 0.15, Flips(line) - 0.12), 0.3));
        _quill!.Opacity = here;
        _penAt.X = tip.X + (1 - here) * 60 * Unit;
        _penAt.Y = tip.Y - (1 - here) * 60 * Unit + (busy ? Math.Sin(at * 26) * 9 * Unit : -8 * Unit);
        _pen.Angle = 38 + (busy ? Math.Sin(at * 13) * 3 : 0);
        if (busy) Moving();
    }

    private sealed class Spread : Scene
    {
        internal readonly ContainerVisual Left = new(), Right = new();
        private readonly StoryStage _stage;
        private readonly (Word Word, RectangleGeometry Seen, Rect Box, bool Rtl)[] _words;
        private readonly Pop _picture;
        private readonly double _comes, _flips;
        private readonly bool _first;
        private readonly Leaf _left, _right;
        private readonly Point _middle;

        internal Spread(StoryStage stage, int index)
        {
            _stage = stage;
            (_comes, _flips, _first) = (stage.Comes(index), stage.Flips(index), index == 0);
            var line = stage.Maps[index];
            var page = stage._page;
            var u = stage.Unit;
            var tint = ColorMath.IsColourless(stage.Accent) ? Color.FromRgb(0x5A, 0x5C, 0x66) : stage.Accent with { A = 255 };
            var strong = tint;
            for (var k = 0; k < 20 && ColorMath.Contrast(strong, stage._paper) < 5; k++) strong = ColorMath.Lerp(strong, Colors.Black, 0.12);

            _left = new Leaf(Left, page, true, stage._paper);
            _right = new Leaf(Right, page, false, stage._paper);
            var frame = new Rect(-page.Width * 0.9, page.Y + page.Height * 0.09, page.Width * 0.8, page.Height * 0.78);
            _picture = new Pop(frame, Tale.Of(line.Text), tint, Hash(line.Text), u);
            Left.Children.Insert(1, _picture.Root);
            Left.Children.Insert(2, Drawn(dc => Number(dc, 2 * index + 2, -page.Width / 2)));

            _middle = new Point(page.Width * 0.5, page.Y + page.Height * 0.47);
            var room = new Size(page.Width * 0.76, page.Height * 0.66);
            var laid = stage.Fill(line.Words, room, Size * u, FontWeights.Normal, Type, 5);
            var key = SceneTiming.Held(line.Words, SceneTiming.Large(line.Words), true);
            _words = new (Word, RectangleGeometry, Rect, bool)[laid.Length];
            for (var i = 0; i < laid.Length; i++)
            {
                var w = laid[i];
                var place = Frozen(new TranslateTransform(_middle.X + w.Home.X, _middle.Y + w.Home.Y));
                // Pencil first, ink over it.
                var pencil = Drawn(dc => w.Set.Draw(dc, Paint(stage._ink, 0.2)));
                pencil.Transform = place;
                var seen = new RectangleGeometry();
                var inked = Drawn(dc => w.Set.Draw(dc, Paint(i == key ? strong : stage._ink)));
                inked.Transform = place;
                inked.Clip = seen;
                Right.Children.Insert(1, pencil);
                Right.Children.Insert(2, inked);
                _words[i] = (w, seen, Box(w.Set), RightToLeft(w.Sung.Text));
            }
            Right.Children.Insert(1, Drawn(dc =>
            {
                Number(dc, 2 * index + 3, page.Width / 2);
                // A small flourish at the top of the page.
                var pen = Frozen(new Pen(Paint(strong, 0.7), 1.6 * u));
                double y = page.Y + page.Height * 0.09, x = page.Width / 2;
                dc.DrawLine(pen, new Point(x - 60 * u, y), new Point(x - 14 * u, y));
                dc.DrawLine(pen, new Point(x + 14 * u, y), new Point(x + 60 * u, y));
                dc.PushTransform(Frozen(new TranslateTransform(x, y)));
                dc.DrawGeometry(Paint(strong), null, Star(9 * u));
                dc.Pop();
            }));

            void Number(DrawingContext dc, int number, double x)
            {
                var set = new StageWord(number.ToString(System.Globalization.CultureInfo.InvariantCulture), Type, FontWeights.Normal, 24 * u, stage.Dpi, 0);
                dc.PushTransform(Frozen(new TranslateTransform(x, page.Bottom - page.Height * 0.055)));
                set.Draw(dc, Paint(stage._ink, 0.55));
                dc.Pop();
            }
        }

        /// <summary>Where the pen's tip is, and whether it is writing.</summary>
        internal (Point At, bool Busy) Tip(double at)
        {
            var i = _words.Length - 1;
            while (i > 0 && _words[i].Word.Sung.At > at) i--;
            var (word, _, box, rtl) = _words[i];
            var k = Written(word, at);
            Point End(int n, double done)
            {
                var (w, _, b, right) = _words[n];
                return new(_middle.X + w.Home.X + (right ? b.Right - b.Width * done : b.X + b.Width * done), _middle.Y + w.Home.Y + w.Set.Size * 0.22);
            }
            if (k < 1 || i + 1 >= _words.Length) return (End(i, k), k < 1);
            // On its way to the next word.
            var next = _words[i + 1].Word.Sung.At;
            var go = _stage.Phase(at, Math.Max(next - 0.22, word.Sung.At + Takes(word)), 0.22);
            Point a = End(i, 1), b2 = End(i + 1, 0);
            return (new Point(Mix(a.X, b2.X, Out(go)), Mix(a.Y, b2.Y, Out(go))), false);
        }

        private static double Takes(Word w) => Math.Clamp((w.Sung.End - w.Sung.At) * 0.8, 0.12, 0.9);
        private double Written(Word w, double at) => _stage.Phase(at, w.Sung.At, Takes(w));

        internal override void Set(double at)
        {
            double comes = _first ? 1 : Ease(_stage.Phase(at, _comes, Turning)), goes = Ease(_stage.Phase(at, _flips, Turning));
            _left.Turn(comes);
            _right.Turn(1 - goes);
            _picture.Set(_stage, at, _comes + (_first ? 0.35 : Turning * 0.62), _words[^1].Word.Sung.End);
            foreach (var (word, seen, box, rtl) in _words) seen.Rect = Uncovered(box, Written(word, at), rtl);
        }

        private static double Ease(double x) => x * x * (3 - 2 * x);
    }

    /// <summary>One side of a sheet, which turns about the spine.</summary>
    private sealed class Leaf
    {
        private readonly ScaleTransform _wide = new();
        private readonly SkewTransform _lift = new();
        private readonly DrawingVisual _shade;
        private readonly ContainerVisual _root;
        private readonly bool _left;

        internal Leaf(ContainerVisual root, Rect page, bool left, Color paper)
        {
            (_root, _left) = (root, left);
            var area = left ? new Rect(-page.Width, page.Y, page.Width, page.Height) : page;
            // Paper bends down into the spine.
            var bend = new LinearGradientBrush { StartPoint = new Point(left ? 1 : 0, 0), EndPoint = new Point(left ? 0 : 1, 0) };
            foreach (var (at, k) in new[] { (0.0, 0.34), (0.05, 0.14), (0.16, 0.03), (0.5, 0.0), (1.0, 0.07) }) bend.GradientStops.Add(new GradientStop(ColorMath.Lerp(paper, Color.FromRgb(0x3A, 0x2A, 0x20), k), at));
            root.Children.Add(Drawn(dc => dc.DrawRectangle(Frozen(bend), null, area)));
            root.Children.Add(_shade = Drawn(dc => dc.DrawRectangle(Paint(Color.FromRgb(0x20, 0x14, 0x10)), null, area)));
            root.Transform = new TransformGroup { Children = { _wide, _lift } };
        }

        /// <param name="down">1 when it lies open, 0.5 when it stands upright, less when its back is to you.</param>
        internal void Turn(double down)
        {
            var wide = -Math.Cos(Math.PI * down);
            _root.Opacity = wide > 0 ? 1 : 0;
            _wide.ScaleX = Math.Max(0.001, wide);
            _lift.AngleY = (_left ? 1 : -1) * 16 * Math.Sin(Math.PI * Math.Clamp(down, 0, 1));
            _shade.Opacity = 0.45 * (1 - Math.Clamp(wide, 0, 1));
        }
    }

    /// <summary>A paper scene in a frame: layers that spring up one after another, and one thing that moves while the line is sung.</summary>
    private sealed class Pop
    {
        internal readonly ContainerVisual Root = new();
        private readonly List<(ScaleTransform Up, TranslateTransform Move, double Late)> _layers = new();
        private readonly Rect _frame;
        private readonly Tale.Place _place;
        private readonly Color _tint;
        private readonly double _unit, _w, _h, _hue, _full;
        private readonly Tale.Hour _hour;
        private readonly TranslateTransform _go = new();
        private readonly ScaleTransform _far = new();
        private uint _luck;

        internal Pop(Rect frame, (Tale.Place Place, Tale.Hour Hour) tale, Color tint, uint luck, double unit)
        {
            (_frame, _place, _hour, _tint, _luck, _unit, _w, _h) = (frame, tale.Place, tale.Hour, tint, luck, unit, frame.Width, frame.Height);
            var (h, s, _) = ColorMath.ToHsl(tint);
            (_hue, _full) = (h, ColorMath.IsColourless(tint) ? 0.06 : Math.Clamp(s, 0.35, 0.8));
            var night = _hour == Tale.Hour.Night;
            double r = 10 * unit;
            var clip = Frozen(new RectangleGeometry(frame, r, r));
            var inside = new ContainerVisual { Clip = clip };
            var (top, low) = _hour switch
            {
                Tale.Hour.Night => (Tone(0, 0.7, 0.11), Tone(12, 0.8, 0.3)),
                Tale.Hour.Sunset => (Tone(-28, 1, 0.42), Tone(22, 1.2, 0.76)),
                _ => (Tone(0, 0.7, 0.72), Tone(14, 0.6, 0.92)),
            };
            var sky = Frozen(new LinearGradientBrush(top, low, 90));
            inside.Children.Add(Drawn(dc =>
            {
                dc.DrawRectangle(sky, null, frame);
                if (!night) return;
                for (var i = 0; i < 26; i++) dc.DrawEllipse(Paint(Colors.White, 0.3 + 0.6 * Luck()), null, At(Luck(), Luck() * 0.6), (1 + 1.8 * Luck()) * unit, (1 + 1.8 * Luck()) * unit);
            }));
            Root.Children.Add(inside);

            // The sun or the moon climbs behind everything.
            var disc = Frozen(new EllipseGeometry(At(0.68, _hour == Tale.Hour.Sunset ? 0.5 : 0.26), _w * 0.12, _w * 0.12));
            Geometry moon = night ? Frozen(Geometry.Combine(disc, new EllipseGeometry(At(0.735, 0.23), _w * 0.105, _w * 0.105), GeometryCombineMode.Exclude, null)) : disc;
            var glow = night ? Color.FromRgb(0xFB, 0xF2, 0xD2) : _hour == Tale.Hour.Sunset ? Color.FromRgb(0xFF, 0xE9, 0xB0) : Color.FromRgb(0xFF, 0xF7, 0xDC);
            if (_place != Tale.Place.Rain) Layer(inside, 0, dc =>
            {
                dc.DrawEllipse(Paint(glow, 0.16), null, new Point(disc.Bounds.X + disc.Bounds.Width / 2, disc.Bounds.Y + disc.Bounds.Height / 2), _w * 0.2, _w * 0.2);
                dc.DrawGeometry(Paint(glow), null, moon);
            }, true);
            Layer(inside, 0.05, dc => dc.DrawGeometry(Tint(0.35), null, Ridge(0.6, 0.12, 1.4)));
            Build(inside);
            Root.Children.Add(Drawn(dc => dc.DrawRoundedRectangle(null, Frozen(new Pen(Paint(Color.FromRgb(0x2A, 0x20, 0x26), 0.75), 2.4 * unit)), frame, r, r)));
        }

        private double Luck() { _luck = _luck * 1664525u + 1013904223u; return (_luck >> 8) % 10000 / 10000.0; }
        private Point At(double x, double y) => new(_frame.X + x * _w, _frame.Y + y * _h);
        /// <summary>A colour of the cover's family: turned a little, stronger or weaker, and as light as asked.</summary>
        private Color Tone(double turn, double strength, double light) => ColorMath.FromHsl(_hue + turn, _full * strength, light);
        /// <summary>Paper for something near (1) or far away (0).</summary>
        private SolidColorBrush Tint(double near) => Paint(_hour switch
        {
            Tale.Hour.Night => Tone(6 * near, 0.7, Mix(0.27, 0.075, near)),
            Tale.Hour.Sunset => Tone(-24 * near, 0.95, Mix(0.6, 0.17, near)),
            _ => Tone(-10 * near, 0.7, Mix(0.72, 0.3, near)),
        });

        private void Layer(ContainerVisual on, double late, Action<DrawingContext> draw, bool climbs = false)
        {
            var up = new ScaleTransform { CenterX = _frame.X + _w / 2, CenterY = _frame.Bottom };
            var move = new TranslateTransform();
            var layer = Drawn(draw);
            layer.Transform = climbs ? move : up;
            on.Children.Add(layer);
            _layers.Add((up, move, late));
        }

        private void Mover(ContainerVisual on, Action<DrawingContext> draw)
        {
            var v = Drawn(draw);
            v.Transform = new TransformGroup { Children = { _far, _go } };
            on.Children.Add(v);
        }

        /// <summary>Land from side to side, its top a gentle wave.</summary>
        private Geometry Ridge(double top, double swell, double waves)
        {
            var shift = Luck() * 6;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(At(0, 1.02), true, true);
                for (var i = 0; i <= 24; i++) c.LineTo(At(i / 24.0, top + swell * Math.Sin(shift + i / 24.0 * waves * 2 * Math.PI) * 0.5), true, true);
                c.LineTo(At(1, 1.02), true, true);
            }
            return Frozen(g);
        }

        private static Geometry Shape(params Point[] p)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(p[0], true, true); c.PolyLineTo(p[1..], true, true); }
            return Frozen(g);
        }

        private void Pine(DrawingContext dc, Brush ink, double x, double foot, double tall)
        {
            var wide = tall * 0.2 * _h / _w;
            for (var i = 0; i < 3; i++) dc.DrawGeometry(ink, null, Shape(At(x, foot - tall * (1 - i * 0.08)), At(x + wide * (0.55 + i * 0.25), foot - tall * (0.55 - i * 0.2)), At(x - wide * (0.55 + i * 0.25), foot - tall * (0.55 - i * 0.2))));
            dc.DrawRectangle(ink, null, new Rect(At(x - wide * 0.1, foot - tall * 0.16), At(x + wide * 0.1, foot)));
        }

        private void Cloud(DrawingContext dc, Brush ink, double size)
        {
            foreach (var (x, y, r) in new[] { (-0.9, 0.0, 0.5), (-0.3, -0.35, 0.7), (0.45, -0.2, 0.6), (1.0, 0.05, 0.42) }) dc.DrawEllipse(ink, null, new Point(x * size, y * size), r * size, r * size);
            dc.DrawRoundedRectangle(ink, null, new Rect(-1.35 * size, -0.1 * size, 2.75 * size, 0.6 * size), 0.3 * size, 0.3 * size);
        }

        private void Build(ContainerVisual on)
        {
            var light = Paint(Color.FromRgb(0xFF, 0xE0, 0x8C));
            var pale = Paint(Colors.White, _hour == Tale.Hour.Night ? 0.35 : 0.85);
            var u = _w / 100;   // the picture is 100 wide for what moves in it
            switch (_place)
            {
                case Tale.Place.City:
                    foreach (var (near, most, count) in new[] { (0.55, 0.52, 9), (0.95, 0.4, 7) })
                        Layer(on, near * 0.3, dc =>
                        {
                            for (var i = 0; i < count; i++)
                            {
                                double tall = most * (0.45 + 0.55 * Luck()), wide = 1.0 / count, x = i * wide;
                                dc.DrawRectangle(Tint(near), null, new Rect(At(x, 1 - tall), At(x + wide * (0.86 + 0.14 * Luck()), 1.02)));
                                if (Luck() > 0.6) dc.DrawRectangle(Tint(near), null, new Rect(At(x + wide * 0.4, 1 - tall - 0.05), At(x + wide * 0.46, 1 - tall)));
                                for (var row = 0; row < (int)(tall / 0.055) - 1; row++)
                                    for (var col = 0; col < 3; col++)
                                        if (Luck() < (_hour == Tale.Hour.Day ? 0.25 : 0.5)) dc.DrawRectangle(light, null, new Rect(At(x + wide * (0.14 + col * 0.25), 1 - tall + 0.025 + row * 0.055), At(x + wide * (0.27 + col * 0.25), 1 - tall + 0.05 + row * 0.055)));
                            }
                        });
                    Mover(on, dc => Cloud(dc, pale, 7 * u));
                    break;
                case Tale.Place.Sea:
                    Layer(on, 0.15, dc => dc.DrawGeometry(Tint(0.55), null, Ridge(0.68, 0.02, 5)));
                    Mover(on, dc =>
                    {
                        dc.DrawGeometry(Tint(1), null, Shape(new(-11 * u, 0), new(11 * u, 0), new(7 * u, 5 * u), new(-7 * u, 5 * u)));
                        dc.DrawGeometry(Paint(Colors.White), null, Shape(new(1 * u, -2 * u), new(1 * u, -22 * u), new(11 * u, -2 * u)));
                        dc.DrawGeometry(Paint(_tint), null, Shape(new(-1 * u, -2 * u), new(-1 * u, -18 * u), new(-8 * u, -2 * u)));
                    });
                    Layer(on, 0.25, dc => dc.DrawGeometry(Tint(0.75), null, Ridge(0.78, 0.035, 4)));
                    Layer(on, 0.35, dc => dc.DrawGeometry(Tint(0.95), null, Ridge(0.9, 0.04, 3)));
                    break;
                case Tale.Place.Road:
                    Layer(on, 0.15, dc => dc.DrawGeometry(Tint(0.6), null, Ridge(0.7, 0.03, 1)));
                    Layer(on, 0.25, dc =>
                    {
                        dc.DrawGeometry(Tint(1), null, Shape(At(0.14, 1.02), At(0.47, 0.69), At(0.53, 0.69), At(0.86, 1.02)));
                        for (var i = 0; i < 5; i++)
                        {
                            double a = 0.71 + i * i * 0.014, b = a + 0.012 + i * 0.008;
                            double t = (a - 0.69) * 0.05, s = (b - 0.69) * 0.05;
                            dc.DrawGeometry(light, null, Shape(At(0.5 - t, a), At(0.5 + t, a), At(0.5 + s, b), At(0.5 - s, b)));
                        }
                    });
                    Mover(on, dc =>
                    {
                        dc.DrawRoundedRectangle(Paint(_tint), null, new Rect(-7 * u, -14 * u, 14 * u, 8 * u), 3 * u, 3 * u);
                        dc.DrawRoundedRectangle(Paint(_tint), null, new Rect(-10 * u, -9 * u, 20 * u, 7 * u), 2 * u, 2 * u);
                        dc.DrawRoundedRectangle(Tint(1), null, new Rect(-5.5 * u, -12.6 * u, 11 * u, 4 * u), 1.4 * u, 1.4 * u);
                        foreach (var side in new[] { -1, 1 })
                        {
                            dc.DrawRectangle(Tint(1), null, new Rect(side * 7 * u - 1.6 * u, -2 * u, 3.2 * u, 2.4 * u));
                            dc.DrawEllipse(Paint(Color.FromRgb(0xFF, 0x4A, 0x4A)), null, new Point(side * 7.6 * u, -6 * u), 1.4 * u, 1.1 * u);
                        }
                    });
                    break;
                case Tale.Place.Rain:
                    Layer(on, 0.15, dc => dc.DrawGeometry(Tint(0.7), null, Ridge(0.82, 0.03, 1)));
                    Layer(on, 0.1, dc =>
                    {
                        var drop = Frozen(new Pen(pale, 0.45 * u) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
                        for (var i = 0; i < 70; i++) { var p = At(Luck(), 0.24 + 0.62 * Luck()); dc.DrawLine(drop, p, new Point(p.X - 1.3 * u, p.Y + 4.5 * u)); }
                        foreach (var (x, y, size) in new[] { (0.24, 0.17, 11.0), (0.62, 0.13, 14.0), (0.9, 0.2, 10.0) })
                        {
                            var p = At(x, y);
                            dc.PushTransform(Frozen(new TranslateTransform(p.X, p.Y)));
                            Cloud(dc, Tint(0.45), size * u);
                            dc.Pop();
                        }
                    }, true);
                    Mover(on, dc =>
                    {
                        var stick = Frozen(new Pen(Tint(1), 1.1 * u));
                        dc.DrawLine(stick, new Point(0, -24 * u), new Point(0, -8 * u));
                        dc.DrawEllipse(Tint(1), null, new Point(-3 * u, -13.5 * u), 2.6 * u, 2.8 * u);
                        dc.DrawGeometry(Tint(1), null, Shape(new(-6 * u, 0), new(-4.4 * u, -10.6 * u), new(-1.4 * u, -10.6 * u), new(0.4 * u, 0)));
                        var top = new StreamGeometry();
                        using (var c = top.Open())
                        {
                            c.BeginFigure(new Point(-15 * u, -20 * u), true, true);
                            c.ArcTo(new Point(15 * u, -20 * u), new Size(15 * u, 13 * u), 0, false, SweepDirection.Clockwise, true, true);
                            for (var i = 0; i < 4; i++) c.ArcTo(new Point((7.5 - i * 7.5) * u, -20 * u), new Size(4 * u, 2.4 * u), 0, false, SweepDirection.Counterclockwise, true, true);
                        }
                        dc.DrawGeometry(Paint(_tint), null, Frozen(top));
                    });
                    break;
                case Tale.Place.Home:
                    Layer(on, 0.15, dc => dc.DrawGeometry(Tint(0.6), null, Ridge(0.78, 0.04, 1)));
                    Layer(on, 0.25, dc =>
                    {
                        dc.DrawRectangle(Tint(0.9), null, new Rect(At(0.62, 0.42), At(0.68, 0.6)));
                        dc.DrawRectangle(Paint(_tint), null, new Rect(At(0.32, 0.6), At(0.7, 0.86)));
                        dc.DrawGeometry(Tint(1), null, Shape(At(0.26, 0.61), At(0.51, 0.4), At(0.76, 0.61)));
                        dc.DrawRectangle(light, null, new Rect(At(0.38, 0.67), At(0.47, 0.75)));
                        dc.DrawRoundedRectangle(Tint(1), null, new Rect(At(0.55, 0.69), At(0.64, 0.86)), u, u);
                    });
                    Layer(on, 0.35, dc => { Pine(dc, Tint(1), 0.14, 0.93, 0.42); Pine(dc, Tint(1), 0.87, 0.95, 0.34); dc.DrawGeometry(Tint(1), null, Ridge(0.9, 0.02, 2)); });
                    Mover(on, dc => { foreach (var (x, y, r) in new[] { (0.0, 0.0, 2.6), (2.5, -6.0, 3.4), (6.0, -13.0, 4.4) }) dc.DrawEllipse(pale, null, new Point(x * u, y * u), r * u, r * u); });
                    break;
                case Tale.Place.Heart:
                    Layer(on, 0.15, dc => dc.DrawGeometry(Tint(0.7), null, Ridge(0.82, 0.06, 1.5)));
                    Mover(on, dc =>
                    {
                        var rope = Frozen(new Pen(Tint(1), 0.6 * u));
                        dc.DrawLine(rope, new Point(-9 * u, 5 * u), new Point(-3.5 * u, 22 * u));
                        dc.DrawLine(rope, new Point(9 * u, 5 * u), new Point(3.5 * u, 22 * u));
                        dc.DrawGeometry(Paint(Color.FromRgb(0xFF, 0x4D, 0x6D)), null, Heart(16 * u));
                        dc.PushClip(Heart(16 * u));
                        dc.DrawEllipse(Paint(Colors.White, 0.28), null, new Point(-9 * u, -9 * u), 6 * u, 5 * u);
                        dc.Pop();
                        dc.DrawRoundedRectangle(Tint(1), null, new Rect(-4.5 * u, 21 * u, 9 * u, 6.5 * u), u, u);
                    });
                    Layer(on, 0.3, dc => { dc.DrawGeometry(Tint(1), null, Ridge(0.92, 0.05, 1)); Pine(dc, Tint(1), 0.12, 0.94, 0.2); Pine(dc, Tint(1), 0.2, 0.95, 0.15); });
                    break;
                case Tale.Place.Forest:
                    foreach (var (near, count, tall) in new[] { (0.55, 9, 0.38), (0.8, 7, 0.46), (1.0, 5, 0.5) })
                        Layer(on, near * 0.35, dc =>
                        {
                            for (var i = 0; i < count; i++) Pine(dc, Tint(near), (i + 0.2 + 0.6 * Luck()) / count, 0.86 + near * 0.12, tall * (0.7 + 0.4 * Luck()));
                            dc.DrawGeometry(Tint(near), null, Ridge(0.82 + near * 0.12, 0.02, 2));
                        });
                    Mover(on, dc =>
                    {
                        var wing = Frozen(new Pen(Tint(1), 1 * u) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
                        foreach (var (x, y, s) in new[] { (0.0, 0.0, 1.0), (-10.0, 5.0, 0.8), (-9.0, -6.0, 0.7), (-20.0, 9.0, 0.6) })
                        {
                            var g = new StreamGeometry();
                            using (var c = g.Open())
                            {
                                c.BeginFigure(new Point((x - 4.5 * s) * u, (y - 1.8 * s) * u), false, false);
                                c.QuadraticBezierTo(new Point((x - 1.6 * s) * u, (y - 2.8 * s) * u), new Point(x * u, y * u), true, true);
                                c.QuadraticBezierTo(new Point((x + 1.6 * s) * u, (y - 2.8 * s) * u), new Point((x + 4.5 * s) * u, (y - 1.8 * s) * u), true, true);
                            }
                            dc.DrawGeometry(null, wing, Frozen(g));
                        }
                    });
                    break;
                default:
                    Mover(on, dc => Cloud(dc, pale, 8 * u));
                    Layer(on, 0.15, dc =>
                    {
                        dc.DrawGeometry(Tint(0.6), null, Shape(At(-0.1, 1.02), At(0.3, 0.4), At(0.7, 1.02)));
                        dc.DrawGeometry(Paint(Colors.White, 0.8), null, Shape(At(0.3, 0.4), At(0.365, 0.5), At(0.32, 0.48), At(0.29, 0.52), At(0.236, 0.5)));
                        dc.DrawGeometry(Tint(0.72), null, Shape(At(0.38, 1.02), At(0.74, 0.5), At(1.1, 1.02)));
                    });
                    Layer(on, 0.25, dc => dc.DrawGeometry(Tint(0.85), null, Ridge(0.8, 0.07, 1.2)));
                    Layer(on, 0.35, dc => { dc.DrawGeometry(Tint(1), null, Ridge(0.92, 0.04, 1)); Pine(dc, Tint(1), 0.8, 0.95, 0.2); Pine(dc, Tint(1), 0.88, 0.96, 0.26); });
                    break;
            }
        }

        internal void Set(StoryStage stage, double at, double from, double until)
        {
            foreach (var (up, move, late) in _layers)
            {
                var k = Swing.Settle(stage.Phase(at, from + late, 0.75), 0.9);
                up.ScaleY = Math.Max(0.001, k);
                move.Y = (1 - k) * _h * 0.8;
            }
            // What moves takes the whole line for it. With Reduced Motion it stands where it looks best.
            var t = stage.Still ? 0.45 : stage.Phase(at, from + 0.1, Math.Max(2.5, until - from));
            var here = Swing.Settle(stage.Phase(at, from + 0.3, 0.7), 1);
            Point p;
            var size = 1.0;
            switch (_place)
            {
                case Tale.Place.Road: (p, size) = (At(0.5, Mix(0.98, 0.72, Out(t))), Mix(1.5, 0.28, Out(t))); break;
                case Tale.Place.Heart: p = At(0.4 + 0.06 * Math.Sin(t * 5), Mix(0.62, 0.3, t)); break;
                case Tale.Place.Home: (p, size) = (At(0.65 + 0.03 * t, 0.38 - 0.05 * t), 0.8 + 0.35 * t); break;
                case Tale.Place.Sea: p = At(Mix(0.2, 0.62, t), 0.735 + 0.008 * Math.Sin(t * 22)); break;
                case Tale.Place.Rain: p = At(Mix(0.18, 0.7, t), 0.93 - 0.008 * Math.Abs(Math.Sin(t * 24))); break;
                case Tale.Place.Forest: (p, size) = (At(Mix(0.2, 0.72, t), Mix(0.42, 0.2, t)), 1.1); break;
                default: p = At(Mix(0.16, 0.42, t), 0.24); break;
            }
            (_go.X, _go.Y) = (p.X, p.Y);
            _far.ScaleX = _far.ScaleY = Math.Max(0.001, size * here);
        }
    }
}
