using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>Who says a line, and when they start typing it. Pure functions, unit tested.</summary>
internal static class Texting
{
    /// <summary>The lines you sing along: those that come back. When none do, the two sides take turns, two lines each.</summary>
    internal static bool[] Yours(IReadOnlyList<SungLine> lines)
    {
        static string Plain(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        var often = lines.Select(l => Plain(l.Text)).Where(t => t.Length > 0).GroupBy(t => t).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var yours = lines.Select(l => often.Contains(Plain(l.Text))).ToArray();
        // A song that is nearly all chorus still needs two people.
        var count = yours.Count(y => y);
        if (count == 0 || count > lines.Count * 0.8) for (var i = 0; i < yours.Length; i++) yours[i] = i / 2 % 2 == 1;
        return yours;
    }

    /// <summary>When the typing dots of a line appear: a moment before it is sung, once the line before is done.</summary>
    internal static double Types(IReadOnlyList<SungLine> lines, int i)
    {
        var from = lines[i].At - 1.2;
        if (i > 0) from = Math.Max(from, Math.Min(lines[i - 1].Words[^1].End + 0.05, lines[i].At));
        return Math.Max(i > 0 ? lines[i - 1].At + 0.01 : double.NegativeInfinity, Math.Min(from, lines[i].At - 0.2));
    }
}

/// <summary>
/// Messages: the song texts you. Three dots while the singer breathes, then the bubble stretches word by word as the line
/// is sung. The chorus comes from your side, because that is the part you sing along.
/// </summary>
internal sealed class MessagesStage : WordStage
{
    /// <summary>How visible a message is by where its top is, as a part of the screen's height. It is gone before it reaches the clock.</summary>
    internal static double Kept(double top) => Math.Clamp((top - 0.2) / 0.08, 0, 1);

    private const double Size = 66, Between = 20, Lag = 0.035;
    private bool[] _yours = [];
    private double[] _bottoms = [];   // where each bubble ends, down the whole conversation
    private double[] _stamps = [];    // the room a time stamp takes above it, or 0
    private double[][] _grows = [];   // when a bubble gets each row after its first
    private double[] _sizes = [];
    private const double Row = 1.16;

    protected override bool Counts => false;   // the typing dots do that
    protected override int Behind => 6;
    protected override double Comes(int line) => Texting.Types(Maps, line);
    protected override double Over(int line) => double.PositiveInfinity;
    protected override Scene Make(int line) => new Bubble(this, line);

    protected override void Load() { base.Load(); _yours = Texting.Yours(Maps); }

    internal override void Relayout()
    {
        base.Relayout();
        (_bottoms, _stamps, _grows) = ([], [], []);
    }

    private Word[] Set(int line)
    {
        // As few rows as it fits in, so that a bubble is never a narrow tower.
        for (var rows = 1; ; rows++)
        {
            var set = Lay(Maps[line].Words, Size * Unit, FontWeights.SemiBold, rows, ActualWidth * 0.56);
            if (rows == 4 || rows >= set.Length || set[0].Set.Size >= Size * Unit - 0.01) return set;
        }
    }
    private static double Tall(Word[] words) => words[^1].Home.Y - words[0].Home.Y + words[0].Set.Size * 1.62;

    protected override void Draw(double at)
    {
        if (_bottoms.Length != Maps.Count)
        {
            _bottoms = new double[Maps.Count];
            _stamps = new double[Maps.Count];
            _grows = new double[Maps.Count][];
            _sizes = new double[Maps.Count];
            var y = 0.0;
            for (var i = 0; i < Maps.Count; i++)
            {
                _stamps[i] = i == 0 || LyricTiming.Pause(Maps, i - 1) is not null ? 56 * Unit : 0;
                var words = Set(i);
                var whole = RightToLeft(Maps[i].Text);
                _grows[i] = [.. words.Where((w, k) => k > 0 && w.Home.Y > words[k - 1].Home.Y + 1).Select(w => whole ? words[0].Sung.At : w.Sung.At)];
                _sizes[i] = words[0].Set.Size;
                y += _stamps[i] + Between * Unit + Tall(words);
                _bottoms[i] = y;
            }
        }
        base.Draw(at);
    }

    /// <summary>How much shorter a bubble still is than it will be, in rows.</summary>
    private double Missing(int line, double at)
    {
        var rows = 0.0;
        foreach (var t in _grows[line]) rows += 1 - Swing.Settle(Phase(at, t - 0.12, 0.6), 1.1);
        return rows;
    }

    /// <summary>How far the conversation has moved up for one bubble; older ones follow a little later, like beads on a string.</summary>
    private double Scrolled(int bubble, double at)
    {
        var last = -1;
        while (last + 1 < Maps.Count && Comes(last + 1) <= at) last++;
        if (last + 1 < Maps.Count) Phase(at, Comes(last + 1), 0);
        if (last < 0) return _bottoms.Length > 0 ? _bottoms[0] : 0;
        var moved = _bottoms[last];
        for (var i = Math.Max(1, last - 2); i <= last; i++)
        {
            // The rows a newer bubble doesn't have yet are room the older ones needn't make yet.
            var missing = bubble < i ? Missing(i, at) * _sizes[i] * Row : 0;
            moved -= missing + (_bottoms[i] - _bottoms[i - 1] - missing) * (1 - Swing.Settle(Phase(at, Comes(i) + Lag * Math.Clamp(i - bubble, 0, 6), 0.7), 0.8));
        }
        return moved;
    }

    private sealed class Bubble : Scene
    {
        private readonly MessagesStage _stage;
        private readonly int _index;
        private readonly Word[] _words;
        private readonly double[] _in;      // how far each word's end is from the start of its row
        private readonly int[] _rows;
        private readonly bool _yours, _whole;
        private readonly double _unit, _size, _pad, _comes, _first, _last, _next, _edge, _tall;
        private readonly RectangleGeometry _shape = new(), _hole = new();
        private readonly ContainerVisual _body = new(), _text = new();
        private readonly (DrawingVisual Dot, TranslateTransform At)[] _dots = new (DrawingVisual, TranslateTransform)[3];
        private readonly ScaleTransform _pop = new(), _loved = new();
        private readonly RotateTransform _tilt = new();
        private readonly TranslateTransform _at = new();
        private readonly TranslateTransform _heartAt = new();
        private readonly DrawingVisual? _heart, _stamp;

        internal Bubble(MessagesStage stage, int index)
        {
            (_stage, _index, _unit) = (stage, index, stage.Unit);
            var line = stage.Maps[index];
            (_comes, _first, _last, _yours) = (stage.Comes(index), line.Words[0].At, line.Words[^1].End, stage._yours[index]);
            _next = index + 1 < stage.Maps.Count ? stage.Comes(index + 1) : double.PositiveInfinity;
            _words = stage.Set(index);
            _size = _words[0].Set.Size;
            _pad = _size * 0.55;
            _tall = Tall(_words);
            _whole = RightToLeft(line.Text);
            var tint = Ink(stage.Accent);
            var paper = _yours ? tint : ColorMath.Lerp(Color.FromRgb(0x24, 0x25, 0x2C), stage.Accent with { A = 255 }, 0.12);
            var ink = _yours ? SurfaceTokens.OnAccent(tint) : Colors.White;
            var fill = Paint(paper);

            _in = new double[_words.Length];
            _rows = new int[_words.Length];
            var wide = 0.0;
            for (var i = 0; i < _words.Length; i++)
            {
                if (i > 0) _rows[i] = _rows[i - 1] + (_words[i].Home.Y > _words[i - 1].Home.Y + 1 ? 1 : 0);
                var start = _words.Where(w => Math.Abs(w.Home.Y - _words[i].Home.Y) < 1).Min(w => w.Home.X - w.Set.Width / 2);
                _in[i] = _words[i].Home.X + _words[i].Set.Width / 2 - start;
                wide = Math.Max(wide, _in[i]);
                _text.Children.Add(_words[i].Paint(Paint(ink)).Root);
            }
            Full = wide + 2 * _pad;

            _body.Children.Add(Drawn(dc => dc.DrawGeometry(fill, null, _shape)));
            // The tail: two drops that lead back to whoever is speaking.
            var side = _yours ? -1 : 1;
            _body.Children.Add(Drawn(dc =>
            {
                dc.DrawEllipse(fill, null, new Point(side * 6 * _unit, -7 * _unit), 11 * _unit, 11 * _unit);
                dc.DrawEllipse(fill, null, new Point(-side * 12 * _unit, 5 * _unit), 5 * _unit, 5 * _unit);
            }));
            var held = new ContainerVisual { Clip = _hole };
            held.Children.Add(_text);
            _body.Children.Add(held);
            for (var i = 0; i < 3; i++)
            {
                var to = new TranslateTransform();
                var dot = Drawn(dc => dc.DrawEllipse(Paint(ink), null, default, 7 * _unit, 7 * _unit));
                dot.Transform = to;
                _dots[i] = (dot, to);
                _body.Children.Add(dot);
            }
            // About every third message is loved, always the same ones.
            if (Hash(line.Text) % 3 == 0 && line.Words.Count > 2)
            {
                var red = Color.FromRgb(0xFF, 0x4D, 0x6D);
                _heart = Drawn(dc =>
                {
                    dc.DrawEllipse(Paint(Color.FromRgb(0x14, 0x14, 0x18)), null, default, 27 * _unit, 27 * _unit);
                    dc.DrawEllipse(Paint(Color.FromRgb(0x33, 0x34, 0x3C)), null, default, 23 * _unit, 23 * _unit);
                    dc.DrawGeometry(Paint(red), null, Heart(13 * _unit));
                });
                _heart.Transform = new TransformGroup { Children = { _loved, _heartAt } };
                _body.Children.Add(_heart);
            }
            _body.Transform = new TransformGroup { Children = { _pop, _tilt } };
            Root.Children.Add(_body);

            var margin = stage.ActualWidth * 0.14;
            _edge = _yours ? stage.ActualWidth - margin : margin;
            if (!_yours && (index == 0 || stage._yours[index - 1] || stage._stamps[index] > 0))
            {
                double r = 30 * _unit;
                var face = stage.Art is null ? (Brush)Paint(tint) : new ImageBrush(stage.Art) { Stretch = Stretch.UniformToFill }.Frozen();
                var who = Drawn(dc => dc.DrawEllipse(face, null, new Point(-r - 26 * _unit, -r + 4 * _unit), r, r));
                Root.Children.Add(who);
            }
            if (stage._stamps[index] > 0)
            {
                var when = new StageWord(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(int)_first / 60}:{(int)_first % 60:00}"), stage.Family, FontWeights.SemiBold, 26 * _unit, stage.Dpi, 0.02);
                _stamp = Drawn(dc => when.Draw(dc, Paint(Colors.White, 0.7)));
                _stamp.Transform = new TranslateTransform(stage.ActualWidth / 2 - _edge, -_tall - 34 * _unit).Frozen();
                Root.Children.Add(_stamp);
            }
            Root.Transform = _at;
        }

        private double Full { get; }

        internal override void Set(double at)
        {
            _at.X = _edge;
            var up = _stage._bottoms[_index] - _stage.Scrolled(_index, at);
            _at.Y = _stage.ActualHeight * 0.74 + up;
            var born = _stage.Phase(at, _comes, 0.5);
            Root.Opacity = Math.Min(1, born * 5) * Kept((_at.Y - _tall) / _stage.ActualHeight) * Mix(1, 0.72, _stage.Phase(at, _next, 0.5));
            var pop = Swing.Settle(born, 1.1);
            _pop.ScaleX = _pop.ScaleY = Math.Max(0.001, pop);
            if (_stamp is not null) _stamp.Opacity = _stage.Phase(at, _comes + 0.35, 0.4);   // once the older ones have made room
            _tilt.Angle = (_yours ? 1 : -1) * 7 * (1 - pop);

            // From three dots to the words so far.
            var spoken = _stage.Phase(at, _first - 0.12, 0.3);
            var dots = 5 * _size * 0.55;
            var wide = dots;
            for (var i = 0; i < _words.Length; i++)
            {
                var k = Swing.Settle(_stage.Phase(at, _words[i].Sung.At - 0.12, 0.6), 1.1);
                wide = Math.Max(wide, wide + (_in[i] + 2 * _pad - wide) * k);
            }
            if (_whole) wide = Mix(dots, Full, Swing.Settle(_stage.Phase(at, _first - 0.12, 0.6), 1.1));
            var step = _size * Row;
            var tall = _tall - _stage.Missing(_index, at) * step;
            var x = _yours ? -wide : 0;
            _shape.Rect = _hole.Rect = new Rect(x, -tall, Math.Max(1, wide), tall);
            _shape.RadiusX = _shape.RadiusY = _hole.RadiusX = _hole.RadiusY = Math.Min(_size * 0.72, tall / 2);

            for (var i = 0; i < 3; i++)
            {
                var (dot, to) = _dots[i];
                dot.Opacity = (1 - Math.Min(1, spoken * 3)) * 0.8;
                to.X = x + wide * 0.5 + (i - 1) * _size * 0.5;
                to.Y = -tall / 2 - (_stage.Still || dot.Opacity <= 0 ? 0 : Math.Max(0, Math.Sin((at - _comes) * 7 - i * 0.9)) * _size * 0.2);
            }
            if (spoken < 1 && !_stage.Still) _stage.Moving();

            for (var i = 0; i < _words.Length; i++)
            {
                var w = _words[i];
                var k = _stage.Phase(at, w.Sung.At - 0.04, 0.32);
                var place = _whole ? _words[i].Home.X + (_yours ? -Full : Full) / 2 : x + _pad + _in[i] - w.Set.Width / 2;
                w.Put(place, -tall + _size * 0.81 + _rows[i] * step + (1 - Out(k)) * _size * 0.35, Mix(0.8, 1, Back(k)), Mix(0.8, 1, Back(k)), 0, k * 3);
            }
            if (_heart is null) return;
            var love = Swing.Settle(_stage.Phase(at, _last + 0.15, 0.6), 1.4);
            _loved.ScaleX = _loved.ScaleY = Math.Max(0.001, love);
            (_heartAt.X, _heartAt.Y) = (_yours ? x : wide, -tall);
        }
    }
}
