using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WinOrbit.Core;

namespace WinOrbit.Island;

/// <summary>
/// Constellation: every word sung lights a star, and the line grows into a star map. The word being sung is big; it
/// then shrinks to a label by its star. The finished map sinks back while the next one begins over it.
/// </summary>
internal sealed class ConstellationStage : LyricStage
{
    private const double Pop = 0.2, Tie = 0.22, Settle = 0.3, Sink = 0.45, Sunk = 0.2, LabelInk = 0.72;

    private IReadOnlyList<SungLine> _maps = [];
    private readonly Dictionary<int, Map> _shown = new();
    private readonly List<int> _old = new();
    private Rect _card;

    protected override void Load() => _maps = LyricTiming.Maps(Lines);

    internal override Rect Card { get => _card; set { if (_card == value) return; _card = value; Relayout(); } }

    internal override void Relayout() { _shown.Clear(); Visuals.Clear(); }

    protected override void Draw(double at)
    {
        var now = LyricTiming.LineAt(_maps, at);
        _old.Clear();
        foreach (var k in _shown.Keys) if (k != now && k != now - 1) _old.Add(k);
        foreach (var old in _old) if (_shown.Remove(old, out var map)) Visuals.Remove(map.Root);
        if (now > 0) Draw(now - 1, at);
        if (now >= 0) Draw(now, at);
        if (now + 1 < _maps.Count) Phase(at, _maps[now + 1].At, 0);
    }

    internal override IEnumerable<(ContainerVisual Word, double Width, double Height)> Loose() => _shown.Values.SelectMany(m => m.Words).Select(w => w.Loose);

    private void Draw(int index, double at)
    {
        var line = _maps[index];
        if (!_shown.TryGetValue(index, out var map))
        {
            _shown[index] = map = new Map(this, line);
            if (_shown.ContainsKey(index + 1)) Visuals.Insert(0, map.Root); else Visuals.Add(map.Root);
        }
        var words = line.Words;
        var last = words[^1];
        var ink = 1.0;
        if (index + 1 < _maps.Count)
        {
            // The finished map sinks, stays a moment behind the next one, then goes. Quick lines leave sooner.
            var next = _maps[index + 1].End - line.End;
            ink = Mix(1, Sunk, Out(Phase(at, Math.Max(line.End - Sink, last.At + 0.2), Sink)));
            ink *= 1 - Out(Phase(at, line.End + Math.Min(1.4, next * 0.4), Math.Min(1.5, next * 0.45)));
            map.Scale.ScaleX = map.Scale.ScaleY = Still ? 1 : Mix(1, 0.93, Out(Phase(at, line.End - 0.3, 0.6)));
        }
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            var here = map.Words[i];
            var settled = i + 1 < words.Count ? words[i + 1].At
                : Math.Max(last.At + 0.35, Math.Min(line.End - 0.5, Math.Max(last.End, last.At + 0.9) + 1.5));
            var arrived = Phase(at, word.At, Pop);
            var ghost = Phase(at, settled, Settle);
            var gone = ghost * ghost * (3 - 2 * ghost);
            here.Set(at >= word.At, ink * Phase(at, word.At, 0.09), Back(arrived), Out(Phase(at, word.At, Tie)), gone);
        }
    }

    /// <summary>The visuals of one line, drawn once and only moved, scaled and faded after that.</summary>
    private sealed class Map
    {
        internal readonly ContainerVisual Root = new();
        internal readonly ScaleTransform Scale;
        internal readonly Word[] Words;

        internal Map(ConstellationStage stage, SungLine line)
        {
            double w = stage.ActualWidth, h = stage.ActualHeight, unit = stage.Unit, dpi = stage.Dpi;
            Root.Transform = Scale = new ScaleTransform(1, 1, w / 2, h * 0.56);
            var family = stage.Family;
            var big = line.Words.Select(x => new StageWord(x.Text, family, FontWeights.ExtraBold, ConstellationMap.WordSize(x.End - x.At, unit), dpi)).ToArray();
            var small = line.Words.Select(x => new StageWord(x.Text, family, FontWeights.SemiBold, Math.Max(13, ConstellationMap.LabelSize * unit), dpi, 0)).ToArray();
            var stars = ConstellationMap.Place(big.Select((b, i) => new MapWord(b.Width, b.Size, small[i].Width)).ToArray(), w, h, stage._card,
                ConstellationMap.Seed(line.Text), RightToLeft(line.Text));
            var links = new ContainerVisual();
            Root.Children.Add(links);
            Words = new Word[big.Length];
            for (var i = 0; i < big.Length; i++) Words[i] = new Word(this, links, stage, stars, i, big[i], small[i], unit, dpi);
        }
    }

    private sealed class Word
    {
        private readonly DrawingVisual _star = new(), _ring = new(), _label = new();
        private readonly ContainerVisual _word = new();
        private readonly ScaleTransform _starScale = new(), _ringScale = new(), _wordScale = new(), _labelScale = new();
        private readonly TranslateTransform _wordAt = new(), _labelAt = new();
        private readonly DrawingVisual? _tie, _far;
        private readonly LineGeometry? _tieLine, _farLine;
        private readonly Point _from, _farFrom, _at;
        private readonly double _bigY, _labelY, _wide, _tall;
        private bool _on = true;

        internal Word(Map map, ContainerVisual links, ConstellationStage stage, MapStar[] stars, int i, StageWord big, StageWord small, double unit, double dpi)
        {
            var star = stars[i];
            _at = new Point(star.X, star.Y);
            if (i > 0) (_tie, _tieLine) = Link(_from = new Point(stars[i - 1].X, stars[i - 1].Y), unit);
            // Every third word also ties back to an earlier one, which is what makes it a star map and not a zigzag.
            if (i > 2 && i % 3 == 0) (_far, _farLine) = Link(_farFrom = new Point(stars[i - 3].X, stars[i - 3].Y), unit);
            if (_far is not null) links.Children.Add(_far);
            if (_tie is not null) links.Children.Add(_tie);

            using (var dc = _star.RenderOpen()) dc.DrawGeometry(White, null, Star(ConstellationMap.StarSize * unit));
            _star.Transform = At(_starScale, _at);
            using (var dc = _ring.RenderOpen())
            {
                var pen = Frozen(new Pen(White, Math.Max(1, unit * 1.3)));
                double r = ConstellationMap.Ring * unit, tick = r * 1.32;
                dc.DrawEllipse(null, pen, new Point(), r, r);
                foreach (var (x, y) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) }) dc.DrawLine(pen, new Point(x * r, y * r), new Point(x * tick, y * tick));
            }
            _ring.Transform = At(_ringScale, _at);

            _labelY = ConstellationMap.LabelCentre(star.Y, unit);
            using (var dc = _label.RenderOpen()) { dc.PushTransform(new ScaleTransform(star.Small, star.Small)); small.Draw(dc); }
            _labelY = Snap(_labelY, dpi);
            _labelAt.X = Snap(star.X, dpi);
            _label.Transform = new TransformGroup { Children = { _labelScale, _labelAt } };

            _bigY = ConstellationMap.WordCentre(star.Y, big.Size * star.Big, unit);
            // The label is set a little wider than the big word, so the word shrinks to exactly the label's width and height.
            _tall = small.Size * star.Small / big.Size;
            _wide = big.Width > 0 ? small.Width * star.Small / big.Width : _tall;
            _resting = star.Big;
            _bigSize = (big.Width, Tall(big));
            _smallSize = (small.Width * star.Small, Tall(small) * star.Small);
            var ink = new DrawingVisual();
            using (var dc = ink.RenderOpen()) big.Draw(dc);
            if (!stage.Lite)
            {
                // The glow is made once and kept with the letters as a picture, so popping and shrinking cost nothing.
                var glow = new DrawingVisual { Effect = Frozen(new BlurEffect { Radius = 26 * unit, RenderingBias = RenderingBias.Performance }), Opacity = 0.55 };
                using (var dc = glow.RenderOpen()) big.Draw(dc, Frozen(new SolidColorBrush(stage.Glow)));
                _word.Children.Add(glow);
            }
            _word.Children.Add(ink);
            _picture = Frozen(new BitmapCache(Math.Max(1, dpi)));
            _word.Transform = new TransformGroup { Children = { _wordScale, _wordAt } };
            foreach (Visual v in new Visual[] { _star, _ring, _label, _word }) map.Root.Children.Add(v);
        }

        private readonly double _resting;
        private readonly BitmapCache _picture;
        private readonly (double, double) _bigSize, _smallSize;

        /// <summary>The big word while it is sung, the label after that; its star stays in the sky.</summary>
        internal (ContainerVisual, double, double) Loose => _word.Opacity > _label.Opacity ? (_word, _bigSize.Item1, _bigSize.Item2) : (_label, _smallSize.Item1, _smallSize.Item2);

        /// <param name="ink">0 to 1 as it appears, and back as its map leaves. Each part fades by itself: fading the whole map would need a surface as big as the screen.</param>
        /// <param name="pop">The pop of the word, a little over 1 on the way.</param>
        /// <param name="tie">How much of the line to it is drawn.</param>
        /// <param name="gone">0 while it is sung, 1 once it is a label.</param>
        internal void Set(bool on, double ink, double pop, double tie, double gone)
        {
            if (!on && !_on) return;
            _on = on;
            if (!on) ink = 0;
            _star.Opacity = ink * Mix(1, 0.75, gone);
            _starScale.ScaleX = _starScale.ScaleY = Mix(1, ConstellationMap.OldStar / ConstellationMap.StarSize, gone);
            _ring.Opacity = ink * 0.9 * (1 - gone);
            _ringScale.ScaleX = _ringScale.ScaleY = Mix(1.7, 1, pop);
            // Nearly there, the big word hands over to the label, which is sharp at its own size and moves along with it.
            var swap = Math.Clamp((gone - 0.7) / 0.3, 0, 1);
            _word.Opacity = ink * (1 - swap);
            var kept = _word.Opacity > 0 ? _picture : null;   // only words in view take up memory
            if (_word.CacheMode != kept) _word.CacheMode = kept;
            _label.Opacity = ink * swap * LabelInk;
            var sung = _resting * Mix(0.72, 1, pop);
            _wordScale.ScaleX = Mix(sung, _wide, gone);
            _wordScale.ScaleY = Mix(sung, _tall, gone);
            _labelScale.ScaleX = _wide > 0 ? _wordScale.ScaleX / _wide : 1;
            _labelScale.ScaleY = _tall > 0 ? _wordScale.ScaleY / _tall : 1;
            _wordAt.X = _at.X;
            _wordAt.Y = _labelAt.Y = Mix(_bigY, _labelY, gone);
            Pull(_tie, _tieLine, _from, tie, ink * Mix(0.95, 0.5, gone));
            Pull(_far, _farLine, _farFrom, tie, ink * 0.3);
        }

        private void Pull(DrawingVisual? link, LineGeometry? line, Point from, double tie, double ink)
        {
            if (link is null) return;
            link.Opacity = ink;
            line!.EndPoint = from + (_at - from) * tie;
        }

        private static (DrawingVisual, LineGeometry) Link(Point from, double unit)
        {
            var line = new LineGeometry(from, from);
            var link = new DrawingVisual();
            using (var dc = link.RenderOpen()) dc.DrawGeometry(null, Frozen(new Pen(White, Math.Max(1, unit * 1.15)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }), line);
            return (link, line);
        }

        private static TransformGroup At(ScaleTransform scale, Point at) => new() { Children = { scale, new TranslateTransform(at.X, at.Y) } };
        private static double Snap(double x, double dpi) => Math.Round(x * dpi) / dpi;
    }
}
