using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>One sticker poster: a giant word, and the little words around it on tags.</summary>
internal sealed record SlamPoster(double At, double KeyAt, string Text, IReadOnlyList<(string Text, double At)> Tags, double Gone)
{
    /// <summary>Giant words never change faster than this, so that the screen can't flash.</summary>
    internal const double Fastest = 0.36;
    private const int MostTags = 3;

    internal static SlamPoster[] Plan(IReadOnlyList<SungLine> lines)
    {
        var posters = new List<SlamPoster>();
        for (var l = 0; l < lines.Count; l++)
        {
            var words = lines[l].Words;
            var large = SceneTiming.Large(words);
            var lead = new List<(string Text, double At)>();   // little words before the line's first big one
            var own = false;                                   // whether this line has a poster yet
            for (var i = 0; i < words.Count; i++)
            {
                var (text, at) = (words[i].Text, words[i].At);
                var from = lead.Count > 0 ? lead[0].At : at;
                if (large[i] && (posters.Count == 0 || at - posters[^1].KeyAt >= Fastest && from - posters[^1].At >= Fastest))
                {
                    posters.Add(new(from, at, text, lead, double.PositiveInfinity));
                    (lead, own) = ([], true);
                }
                else if (own) posters[^1] = posters[^1] with { Tags = Stick(posters[^1].Tags, text, at) };
                else lead = Stick(lead, text, at);
            }
            // The whole line went by too quickly for a poster of its own, so it goes on the one that is up.
            foreach (var (text, at) in lead) posters[^1] = posters[^1] with { Tags = Stick(posters[^1].Tags, text, at) };
            posters[^1] = posters[^1] with { Gone = SceneTiming.Turn(lines, l) };
        }
        for (var i = 0; i + 1 < posters.Count; i++) posters[i] = posters[i] with { Gone = Math.Min(posters[i].Gone, posters[i + 1].At) };
        return posters.ToArray();

        // Another tag, or, when it comes too soon after the last one or there are enough, more words on that one.
        static List<(string Text, double At)> Stick(IReadOnlyList<(string Text, double At)> tags, string text, double at)
        {
            var all = tags.ToList();
            if (all.Count > 0 && (all.Count == MostTags || at - all[^1].At < 0.2)) all[^1] = (LyricTiming.Join([all[^1].Text, text]), all[^1].At);
            else all.Add((text, at));
            return all;
        }
    }

    internal static int Current(SlamPoster[] posters, double at)
    {
        int low = 0, high = posters.Length;
        while (low < high) { var mid = (low + high) / 2; if (posters[mid].At <= at) low = mid + 1; else high = mid; }
        return low - 1;
    }
}

/// <summary>
/// Slam: a gig poster that never stops being made. Each big word lands like a thick sticker, a little crooked, the small
/// words are slapped onto its corners, and the next one knocks it off the wall.
/// </summary>
internal sealed class SlamStage : LyricStage
{
    private const double Leave = 0.2;
    private SlamPoster[] _posters = [];
    private readonly Dictionary<int, Poster> _shown = new();
    private readonly List<int> _old = new();

    protected override void Load() => _posters = SlamPoster.Plan(Lines);
    internal override void Relayout() { _shown.Clear(); Visuals.Clear(); }

    protected override void Draw(double at)
    {
        var now = SlamPoster.Current(_posters, at);
        _old.Clear();
        foreach (var k in _shown.Keys) if (k < now - 1 || k > now) _old.Add(k);
        foreach (var k in _old) if (_shown.Remove(k, out var gone)) Visuals.Remove(gone.Root);
        for (var i = Math.Max(0, now - 1); i <= now; i++)
        {
            if (at >= _posters[i].Gone + Leave) { if (_shown.Remove(i, out var over)) Visuals.Remove(over.Root); continue; }
            if (!_shown.TryGetValue(i, out var poster)) { _shown[i] = poster = new Poster(this, _posters[i]); Visuals.Add(poster.Root); }
            poster.Set(at);
        }
        if (now + 1 < _posters.Length) Phase(at, _posters[now + 1].At, 0);
    }

    internal override IEnumerable<(ContainerVisual Word, double Width, double Height)> Loose() => _shown.Values.SelectMany(p => p.Loose);

    private sealed class Poster
    {
        internal readonly List<(ContainerVisual, double, double)> Loose = [];
        internal readonly ContainerVisual Root = new();
        private readonly SlamStage _stage;
        private readonly SlamPoster _plan;
        private readonly ContainerVisual _word;
        private readonly ScaleTransform _slam = new();
        private readonly TranslateTransform _at = new();
        private readonly RotateTransform _turn = new();
        private readonly (ContainerVisual Visual, ScaleTransform Slap, double At)[] _tags;
        private readonly double _w, _h, _away;

        internal Poster(SlamStage stage, SlamPoster plan)
        {
            (_stage, _plan, _w, _h) = (stage, plan, stage.ActualWidth, stage.ActualHeight);
            double unit = stage.Unit, dpi = stage.Dpi, full = Math.Min(_h * 0.44, _w * 0.3), room = _w * 0.82;
            var seed = LyricStage.Hash(plan.Text);
            var tilt = 2.5 + seed % 5;
            if ((seed >> 4) % 2 == 0) tilt = -tilt;
            _away = tilt < 0 ? -1 : 1;

            var colour = stage.Accent with { A = 255 };
            if (ColorMath.IsColourless(colour)) colour = Color.FromRgb(0xE8, 0xE8, 0xEC);
            else for (var k = 0; k < 12 && ColorMath.Contrast(colour, Colors.Black) < 6; k++) colour = ColorMath.Lerp(colour, Colors.White, 0.1);
            // Every third poster swaps its colours, so a verse is not the same thing over and over.
            var loud = (seed >> 7) % 3 == 0;
            var face = loud ? colour : Colors.White;
            var side = ColorMath.Lerp(loud ? colour : ColorMath.Lerp(colour, Colors.Black, 0.1), Colors.Black, 0.55);

            var text = plan.Text.Trim(',', '.', ';', ':').ToUpperInvariant();
            var word = Set(text, full, dpi);
            if (word.Width > room) word = Set(text, BigWordStage.Fit(word.Width, full, room), dpi);
            _word = new ContainerVisual { Opacity = 0, Transform = new TransformGroup { Children = { _slam, new RotateTransform(Math.Abs(tilt) * (word.Width > _w * 0.6 ? 0.45 : 1) * _away).Frozen() } } };
            var body = new DrawingVisual();
            using (var dc = body.RenderOpen())
            {
                // The sticker's thickness: the word again and again, one step further each time.
                var deep = word.Size * 0.055;
                var steps = (int)Math.Clamp(Math.Ceiling(deep * dpi / 1.5), 4, 14);
                var edge = new SolidColorBrush(side).Frozen();
                for (var k = steps; k > 0; k--)
                {
                    dc.PushTransform(new TranslateTransform(deep * k / steps, deep * k / steps).Frozen());
                    word.Draw(dc, edge);
                    dc.Pop();
                }
                word.Draw(dc, new SolidColorBrush(face).Frozen());
            }
            body.CacheMode = new BitmapCache(Math.Max(1, dpi)).Frozen();
            _word.Children.Add(body);
            Root.Children.Add(_word);
            Loose.Add((_word, word.Width, word.Size * 0.72));

            _tags = new (ContainerVisual, ScaleTransform, double)[plan.Tags.Count];
            var tag = loud ? Colors.White : colour;
            var spots = _away < 0 ? new[] { new Point(-0.42, -0.62), new Point(0.44, 0.6), new Point(0.3, -0.72) } : [new Point(0.4, -0.62), new Point(-0.42, 0.6), new Point(-0.3, -0.72)];
            // A tag sung before the word goes top left first, so the poster still reads in order.
            if (plan.Tags.Count > 0 && plan.Tags[0].At < plan.KeyAt && spots[0].X > 0) (spots[0], spots[2]) = (spots[2], spots[0]);
            for (var i = 0; i < _tags.Length; i++)
            {
                var label = new StageWord(plan.Tags[i].Text.ToUpperInvariant(), stage.Family, FontWeights.ExtraBold, 46 * unit, dpi, -0.02);
                // A long run of small words ("la la la") on a narrow screen: smaller letters rather than off the edge.
                var most = Math.Max(80, _w - 90 * unit);
                if (label.Width > most) label = new StageWord(plan.Tags[i].Text.ToUpperInvariant(), stage.Family, FontWeights.ExtraBold, 46 * unit * most / label.Width, dpi, -0.02);
                var edge = Math.Max(0, _w / 2 - label.Width / 2 - 40 * unit);
                var slap = new ScaleTransform();
                double half = word.Width, tall = word.Size * 0.72, x = Math.Clamp(half * spots[i].X, -edge, edge);
                var visual = new ContainerVisual { Opacity = 0, Transform = new TransformGroup { Children = { slap, new RotateTransform(-_away * (3 + (seed >> (9 + i * 2)) % 5)).Frozen(), new TranslateTransform(x, tall * spots[i].Y).Frozen() } } };
                var paper = new DrawingVisual();
                using (var dc = paper.RenderOpen())
                {
                    var box = new Rect(-label.Width / 2 - 20 * unit, -34 * unit, label.Width + 40 * unit, 68 * unit);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)).Frozen(), null, Rect.Offset(box, 5 * unit, 6 * unit), 9 * unit, 9 * unit);
                    dc.DrawRoundedRectangle(new SolidColorBrush(tag).Frozen(), null, box, 9 * unit, 9 * unit);
                    label.Draw(dc, new SolidColorBrush(SurfaceTokens.OnAccent(tag)).Frozen());
                }
                visual.Children.Add(paper);
                Root.Children.Add(visual);
                Loose.Add((visual, label.Width + 40 * unit, 68 * unit));
                _tags[i] = (visual, slap, plan.Tags[i].At);
            }
            Root.Transform = new TransformGroup { Children = { _turn, _at } };
        }

        private static StageWord Set(string text, double size, double dpi) => new(text, Condensed, FontWeights.Bold, size, dpi, -0.01, default, FontStretches.Condensed);
        private static readonly FontFamily Condensed = new("Bahnschrift, Segoe UI");

        internal void Set(double at)
        {
            var gone = _stage.Phase(at, _plan.Gone, Leave);
            var push = gone * gone;
            _at.X = _w / 2 + _away * _w * 0.3 * push;
            _at.Y = _h * 0.52 + _h * 0.1 * push;
            _turn.Angle = _away * 9 * push;
            Root.Opacity = 1 - gone;
            _word.Opacity = _stage.Phase(at, _plan.KeyAt, 0.06);
            _slam.ScaleX = _slam.ScaleY = Mix(1.32, 1, Back(_stage.Phase(at, _plan.KeyAt, 0.2)));
            foreach (var (visual, slap, when) in _tags)
            {
                visual.Opacity = _stage.Phase(at, when, 0.05);
                slap.ScaleX = slap.ScaleY = Mix(1.6, 1, Back(_stage.Phase(at, when, 0.16)));
            }
        }
    }
}
