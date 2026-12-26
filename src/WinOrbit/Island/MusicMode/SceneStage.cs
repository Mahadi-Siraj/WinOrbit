using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Wallpaper;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>When a line comes and goes for the looks that show a line at a time. Pure functions, unit tested.</summary>
internal static class SceneTiming
{
    private const double Lead = 0.5, Last = 4;

    /// <summary>When a line makes way: just before the next one starts, or soon after its last word when a long pause follows.</summary>
    internal static double Turn(IReadOnlyList<SungLine> lines, int i)
    {
        var line = lines[i];
        if (i + 1 >= lines.Count) return line.Words[^1].End + Last;
        if (LyricTiming.Pause(lines, i) is { } pause) return pause.From;
        var next = lines[i + 1].At;
        return Math.Max(line.At, Math.Max(next - 0.32, Math.Min(line.Words[^1].End, next - 0.12)));
    }

    /// <summary>When a line's scene may begin.</summary>
    internal static double Comes(IReadOnlyList<SungLine> lines, int i) =>
        i == 0 || LyricTiming.Pause(lines, i - 1) is not null ? lines[i].At - Lead : Turn(lines, i - 1);

    /// <summary>Which row each word goes on, for rows as even as possible: the narrowest block of at most <paramref name="rows"/> rows.</summary>
    internal static int[] Rows(IReadOnlyList<double> widths, double gap, int rows)
    {
        double low = widths.Count == 0 ? 0 : widths.Max(), high = widths.Sum() + gap * widths.Count;
        for (var k = 0; k < 24; k++)
        {
            var middle = (low + high) / 2;
            if (Fill(middle)[^1] < rows) high = middle; else low = middle;
        }
        return Fill(high)[..^1];

        // The rows of a given width, and the last row's number at the end.
        int[] Fill(double room)
        {
            var at = new int[widths.Count + 1];
            var (row, x) = (0, 0.0);
            for (var i = 0; i < widths.Count; i++)
            {
                if (x > 0 && x + widths[i] > room + 1e-6) (row, x) = (row + 1, 0);
                at[i] = row;
                x += widths[i] + gap;
            }
            at[^1] = row;
            return at;
        }
    }

    private static readonly HashSet<string> Small = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "and", "or", "but", "so", "if", "as", "at", "by", "for", "from", "in", "into", "of", "off", "on", "to", "up", "with",
        "i", "i'm", "i'll", "i've", "i'd", "me", "my", "you", "your", "you're", "we", "we're", "our", "us", "he", "his", "him", "she", "her", "it", "it's", "its",
        "they", "them", "their", "is", "are", "am", "was", "be", "been", "do", "did", "does", "don't", "have", "has", "had", "will", "can", "that", "this",
        "than", "then", "just", "oh", "ooh", "la", "de", "el", "y", "que", "un", "una", "le", "les", "et", "der", "die", "das", "und",
    };

    /// <summary>A little word that carries no weight of its own, so it is set small beside the ones that do.</summary>
    internal static bool Filler(string word) => Small.Contains(word.Trim(',', '.', '!', '?', ';', ':', '(', ')', '"', '“', '”').Replace('’', '\''));

    /// <summary>The words of a line to set large: the ones that carry it, or the one held longest when all are little.</summary>
    internal static bool[] Large(IReadOnlyList<SungWord> words)
    {
        var large = words.Select(w => !Filler(w.Text)).ToArray();
        if (large.Length > 0 && !large.Contains(true)) large[Held(words, large, false)] = true;
        return large;
    }

    /// <summary>The word held longest among those that are (or aren't) large.</summary>
    internal static int Held(IReadOnlyList<SungWord> words, bool[] large, bool which)
    {
        var best = -1;
        for (var i = 0; i < words.Count; i++)
            if (large[i] == which && (best < 0 || words[i].End - words[i].At > words[best].End - words[best].At + 0.01)) best = i;
        return best;
    }
}

/// <summary>A look that builds a scene for each line: drawn once, then only moved, faded and uncovered.</summary>
internal abstract class SceneStage : LyricStage
{
    protected abstract class Scene
    {
        internal readonly ContainerVisual Root = new();
        internal int Line;
        internal abstract void Set(double at);
    }

    private readonly Dictionary<int, Scene> _shown = new();
    private readonly List<int> _old = new();
    protected IReadOnlyDictionary<int, Scene> Shown => _shown;

    /// <summary>The song's lines, long ones cut into shorter ones.</summary>
    protected IReadOnlyList<SungLine> Maps { get; private set; } = [];
    protected override void Load() => Maps = LyricTiming.Maps(Lines);
    internal override void Relayout() { _shown.Clear(); Visuals.Clear(); }

    protected abstract Scene Make(int line);
    /// <summary>Puts a scene in view or takes it away, for looks that keep their scenes inside something else.</summary>
    protected virtual void Place(Scene scene, bool there)
    {
        if (!there) Visuals.Remove(scene.Root);
        else if (Later(scene) is { } later) Visuals.Insert(Visuals.IndexOf(later.Root), scene.Root);
        else Visuals.Add(scene.Root);
    }

    /// <summary>The next line in view after this one. There is one when the song is moved back, and it stays on top.</summary>
    protected Scene? Later(Scene scene)
    {
        Scene? later = null;
        foreach (var s in _shown.Values) if (s.Line > scene.Line && (later is null || s.Line < later.Line)) later = s;
        return later;
    }
    /// <summary>How many finished lines stay in view.</summary>
    protected virtual int Behind => 1;
    protected virtual double Comes(int line) => SceneTiming.Comes(Maps, line);
    protected double Turn(int line) => SceneTiming.Turn(Maps, line);
    /// <summary>When nothing of a line is left.</summary>
    protected virtual double Over(int line) => Turn(line) + 0.5;

    protected override void Draw(double at)
    {
        var now = LyricTiming.LineAt(Maps, at);
        int first = Math.Max(0, now - Behind), last = Math.Min(Maps.Count - 1, now + 1);
        _old.Clear();
        foreach (var k in _shown.Keys) if (k < first || k > last || at < Comes(k) || at >= Over(k)) _old.Add(k);
        foreach (var k in _old) if (_shown.Remove(k, out var gone)) Place(gone, false);
        for (var i = first; i <= last; i++)
        {
            if (Phase(at, Comes(i), 0) < 1 || at >= Over(i)) continue;
            if (!_shown.TryGetValue(i, out var scene)) { _shown[i] = scene = Make(i); scene.Line = i; Place(scene, true); }
            Phase(at, Over(i), 0);
            scene.Set(at);
        }
        if (last + 1 < Maps.Count) Phase(at, Comes(last + 1), 0);
    }

    /// <summary>The cover's colour, made light enough to read on the darkened cover behind it.</summary>
    internal static Color Readable(Color accent)
    {
        accent.A = 255;
        for (var k = 0; k < 20 && ColorMath.Contrast(accent, Colors.Black) < 8; k++) accent = ColorMath.Lerp(accent, Colors.White, 0.12);
        return accent;
    }

    /// <summary>The same for writing: white when the cover has no colour of its own.</summary>
    internal static Color Ink(Color accent) => ColorMath.IsColourless(accent) ? Colors.White : Readable(accent);

    protected static SolidColorBrush Paint(Color c, double opacity = 1) => new SolidColorBrush(c) { Opacity = opacity }.Frozen();

    /// <summary>A soft light in the shape of a word, kept as a picture so that it costs nothing to move or uncover.</summary>
    protected static Visual Halo(StageWord word, Color colour, double radius, double opacity, double dpi)
    {
        var glow = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = Math.Min(50, radius), RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance }.Frozen(), Opacity = opacity };
        using (var dc = glow.RenderOpen()) word.Draw(dc, Paint(colour));
        var kept = new ContainerVisual { CacheMode = new BitmapCache(Math.Max(1, dpi)).Frozen() };
        kept.Children.Add(glow);
        return kept;
    }

    /// <summary>What a word covers, with room for its accents and tails.</summary>
    protected static Rect Box(StageWord word) => new(-word.Width / 2 - word.Size * 0.12, -word.Size * 0.85, word.Width + word.Size * 0.24, word.Size * 1.6);

    /// <summary>The part of a box that has been uncovered, from the side its language starts on.</summary>
    protected static Rect Uncovered(Rect box, double k, bool fromRight) => new(fromRight ? box.Right - box.Width * k : box.X, box.Y, box.Width * k, box.Height);
}
