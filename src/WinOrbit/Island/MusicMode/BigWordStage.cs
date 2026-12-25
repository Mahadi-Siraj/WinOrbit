using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WinOrbit.Core;

namespace WinOrbit.Island;

/// <summary>When one word is due below, sung in the middle, passed on to the top and gone.</summary>
/// <param name="Shown">It appears below as the next word.</param>
/// <param name="At">It is sung.</param>
/// <param name="Leaves">It makes room for the next word, or fades when nothing follows soon.</param>
/// <param name="Rises">Whether it goes on to stand above the next word.</param>
/// <param name="Gone">It starts to disappear from there.</param>
internal readonly record struct WordBeat(string Text, double Shown, double At, double Leaves, bool Rises, double Gone)
{
    /// <summary>
    /// Words that follow each other faster than this share the screen, however many: big white letters changing in one
    /// place more than three times a second are a flash, and unsafe for some people.
    /// </summary>
    internal const double Fastest = 0.34;
    private const double Ahead = 2.5, Before = 1, Least = 0.9, Rest = 1.5, Clear = 0.12;

    /// <summary>The times of every word of a song, in order.</summary>
    internal static WordBeat[] Plan(IReadOnlyList<SungLine> lines)
    {
        var words = Together(lines);
        var beats = new WordBeat[words.Count];
        for (var i = words.Count - 1; i >= 0; i--)
        {
            var word = words[i];
            var hold = Math.Max(word.End, word.At + Least) + Rest;   // in a long pause a word doesn't stay up
            var rises = i + 1 < words.Count && words[i + 1].At <= hold;
            var leaves = rises ? Math.Max(word.At, words[i + 1].At) : hold;
            var shown = i == 0 ? word.At - Before : Math.Min(word.At, Math.Max(words[i - 1].At + Clear, word.At - Ahead));   // once the word that stood there is out of the way
            beats[i] = new WordBeat(word.Text, shown, word.At, leaves, rises, rises ? beats[i + 1].Leaves : leaves);
        }
        return beats;
    }

    private static List<SungWord> Together(IReadOnlyList<SungLine> lines)
    {
        var all = new List<SungWord>();
        void Merge(SungWord next) => all[^1] = new SungWord(LyricTiming.Join([all[^1].Text, next.Text]), all[^1].At, Math.Max(all[^1].End, next.End));
        var before = 0;   // where the line before began
        foreach (var line in lines)
        {
            if (line.Words.Count == 0) continue;
            // A line's last word, cut short by the next line, goes with the word before it rather than with that line.
            if (all.Count - before > 1 && line.Words[0].At - all[^1].At < Fastest)
            {
                var last = all[^1];
                all.RemoveAt(all.Count - 1);
                Merge(last);
            }
            before = all.Count;
            foreach (var word in line.Words)
                if (all.Count > 0 && word.At - all[^1].At < Fastest) Merge(word); else all.Add(word);
        }
        return all;
    }

    /// <summary>The last word that has begun, or -1.</summary>
    internal static int Current(WordBeat[] beats, double at)
    {
        int low = 0, high = beats.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (beats[middle].At <= at) low = middle + 1; else high = middle;
        }
        return low - 1;
    }
}

/// <summary>
/// Big Word: the word being sung fills the middle. The one before stands small above it, and the next one waits below
/// in an italic serif.
/// </summary>
internal sealed class BigWordStage : LyricStage
{
    private const double Pop = 0.2, Settle = 0.28, Fade = 0.45, Ink = 0.72;
    private static readonly FontFamily Serif = new("Sitka Display, Constantia, Georgia");

    private WordBeat[] _beats = [];
    private readonly Dictionary<int, Word> _shown = new();
    private readonly List<int> _old = new();

    private int[] _again = [];

    protected override void Load()
    {
        _beats = WordBeat.Plan(Lines);
        _again = Echoes.Count([.. _beats.Select(b => b.Text)]);
    }

    internal override void Relayout() { _shown.Clear(); Visuals.Clear(); }

    /// <summary>The size of a word that fits: as tall as the look allows, or smaller so that a long one stays on the screen.</summary>
    internal static double Fit(double widthAtFull, double full, double room) => widthAtFull <= room || widthAtFull <= 0 ? full : full * room / widthAtFull;

    protected override void Draw(double at)
    {
        var now = WordBeat.Current(_beats, at);
        // Sung quickly, a word may still be fading out when the third after it begins.
        int first = Math.Max(0, now - 3), last = Math.Min(_beats.Length - 1, now + 1);
        _old.Clear();
        foreach (var k in _shown.Keys) if (k < first || k > last) _old.Add(k);
        foreach (var old in _old) if (_shown.Remove(old, out var word)) Visuals.Remove(word.Root);
        for (var i = first; i <= last; i++)
        {
            var beat = _beats[i];
            if (at >= beat.Gone + Fade)
            {
                if (_shown.Remove(i, out var over)) Visuals.Remove(over.Root);   // after a jump, too
                continue;
            }
            var shown = Phase(at, beat.Shown, 0.25);
            if (!_shown.TryGetValue(i, out var word))
            {
                if (at < beat.Shown) continue;
                _shown[i] = word = new Word(this, beat.Text, Lite || Still ? 0 : _again[i]);
                Visuals.Add(word.Root);
            }
            word.Set(Out(shown), at >= beat.At, Phase(at, beat.At, 0.09), Back(Phase(at, beat.At, Pop)),
                beat.Rises ? Out(Phase(at, beat.Leaves, Settle)) : 0, Out(Phase(at, beat.Gone, beat.Rises ? Settle : Fade)));
            if (word.Rings is { } rings) Echo(rings, at, beat.At);
        }
        if (now + 2 < _beats.Length) Phase(at, _beats[now + 2].Shown, 0);
    }

    internal override IEnumerable<(ContainerVisual Word, double Width, double Height)> Loose() => _shown.Values.SelectMany(w => w.Loose);

    /// <summary>One word in its three sizes, drawn once and only moved, scaled and faded after that.</summary>
    private sealed class Word
    {
        internal readonly ContainerVisual Root = new();
        private readonly DrawingVisual _next = new(), _before = new();
        private readonly ContainerVisual _big = new();
        private readonly ScaleTransform _bigScale = new(), _beforeScale = new();
        private readonly TranslateTransform _nextAt = new(), _bigAt = new(), _beforeAt = new();
        private readonly BitmapCache _picture;
        private readonly double _middle, _above, _below, _small, _step;
        internal readonly (ContainerVisual, double, double)[] Loose;
        internal readonly EchoRings? Rings;

        internal Word(BigWordStage stage, string text, int again)
        {
            double w = stage.ActualWidth, h = stage.ActualHeight, dpi = stage.Dpi;
            var full = Math.Min(h * 0.34, w * 0.22);
            var family = stage.Family;
            var big = new StageWord(text, family, FontWeights.ExtraBold, full, dpi, -0.045);
            var room = w * 0.88;
            if (big.Width > room) big = new StageWord(text, family, FontWeights.ExtraBold, Fit(big.Width, full, room), dpi, -0.045);
            _middle = h * 0.53;
            _above = Snap(_middle - full * 0.55, dpi);
            _below = Snap(_middle + full * 0.76, dpi);
            _step = full * 0.12;
            Point centre = new(Snap(w / 2, dpi), 0);

            // Small words are drawn at their own size, so they are sharp at rest.
            var label = Math.Max(15, full * 0.15);
            var before = Small(text, family, FontWeights.SemiBold, label, room, dpi, FontStyles.Normal);
            var next = Small(text, Serif, FontWeights.Normal, label * 1.3, room, dpi, FontStyles.Italic);
            _small = before.Size / big.Size;
            using (var dc = _before.RenderOpen()) before.Draw(dc);
            using (var dc = _next.RenderOpen()) next.Draw(dc);

            if (!stage.Lite)
            {
                // The glow is made once and kept with the letters as a picture, so moving and shrinking cost nothing.
                var glow = new DrawingVisual { Effect = Frozen(new BlurEffect { Radius = Math.Min(60, full * 0.16), RenderingBias = RenderingBias.Performance }), Opacity = 0.5 };
                using (var dc = glow.RenderOpen()) big.Draw(dc, Frozen(new SolidColorBrush(stage.Glow)));
                _big.Children.Add(glow);
            }
            var ink = new DrawingVisual();
            using (var dc = ink.RenderOpen()) big.Draw(dc);
            _big.Children.Add(ink);
            _picture = Frozen(new BitmapCache(Math.Max(1, dpi)));

            _nextAt.X = _bigAt.X = _beforeAt.X = centre.X;
            _next.Transform = _nextAt;
            _big.Transform = new TransformGroup { Children = { _bigScale, _bigAt } };
            _before.Transform = new TransformGroup { Children = { _beforeScale, _beforeAt } };
            foreach (var v in new Visual[] { _next, _before, _big }) Root.Children.Add(v);
            Loose = [(_big, big.Width, Tall(big)), (_before, before.Width, Tall(before)), (_next, next.Width, Tall(next))];
            if (again == 0) return;
            Rings = new EchoRings(big.Shape(), big.Width, big.Size, again, Frozen(new SolidColorBrush(stage.Glow)));
            Rings.Root.Transform = Frozen(new TranslateTransform(centre.X, _middle));
            Root.Children.Insert(0, Rings.Root);
            Loose = [.. Loose, (Rings.Root, big.Width, Tall(big))];
        }

        private static StageWord Small(string text, FontFamily family, FontWeight weight, double size, double room, double dpi, FontStyle style)
        {
            var word = new StageWord(text, family, weight, size, dpi, 0, style);
            return word.Width <= room ? word : new StageWord(text, family, weight, Fit(word.Width, size, room), dpi, 0, style);
        }

        /// <param name="shown">How far it has come in below.</param>
        /// <param name="sung">Whether it has begun.</param>
        /// <param name="ink">0 to 1 as the big word appears.</param>
        /// <param name="pop">Its pop, a little over 1 on the way.</param>
        /// <param name="rise">0 in the middle, 1 small above it.</param>
        /// <param name="gone">1 once it has left.</param>
        internal void Set(double shown, bool sung, double ink, double pop, double rise, double gone)
        {
            _next.Opacity = Ink * shown * (sung ? 1 - ink : 1);
            _nextAt.Y = _below + _step * (1 - shown);

            // On its way up it is a shadow of itself, so the word that takes its place is easy to read from the start.
            // Nearly there, it hands over to the small one, which is sharp at its own size and moves along with it.
            var swap = Math.Clamp((rise - 0.7) / 0.3, 0, 1);
            var dim = Mix(1, 0.3, Math.Min(1, rise / 0.35));
            _big.Opacity = sung ? ink * dim * (1 - swap) * (1 - gone) : 0;
            var kept = _big.Opacity > 0 ? _picture : null;   // only words in view take up memory
            if (_big.CacheMode != kept) _big.CacheMode = kept;
            _bigScale.ScaleX = _bigScale.ScaleY = Mix(Mix(0.8, 1, pop), _small, rise);
            _bigAt.Y = Mix(_middle, _above, rise) + _step * (1 - pop) * (1 - rise);

            _before.Opacity = sung ? Ink * swap * (1 - gone) : 0;
            _beforeScale.ScaleX = _beforeScale.ScaleY = _bigScale.ScaleX / _small;
            _beforeAt.Y = _bigAt.Y - (rise >= 1 ? _step * gone : 0);
        }

        private static double Snap(double x, double dpi) => Math.Round(x * dpi) / dpi;
    }
}
