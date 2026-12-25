using System.Windows;
using System.Windows.Media;

namespace WinOrbit.Island;

/// <summary>
/// "Oh, oh, oh": a word that is sung again sends out rings of its own outline, one more each time, up to three. The same
/// goes for a few words sung again ("let it go, let it go").
/// </summary>
internal static class Echoes
{
    internal const int Most = 3, LongestPhrase = 3;

    /// <summary>For each text how often it was just sung before, up to <see cref="Most"/>. A text can hold two or three quick words.</summary>
    internal static int[] Count(IReadOnlyList<string> texts)
    {
        var words = new List<(string Word, int Text)>();
        for (var i = 0; i < texts.Count; i++)
            foreach (var w in texts[i].Split([' ', '-', '\u2010', '\u2011', '\u2013', '\u2014'], StringSplitOptions.RemoveEmptyEntries))
                if (Plain(w) is { Length: > 0 } plain) words.Add((plain, i));
        var times = new int[words.Count];
        for (var phrase = 1; phrase <= LongestPhrase; phrase++)
            for (int i = phrase, same = 0; i <= words.Count; i++)
            {
                if (i < words.Count && words[i].Word == words[i - phrase].Word) { same++; continue; }
                // Only a phrase sung again whole counts: "you and you" is no echo.
                if (same >= phrase) for (var k = i - same; k < i; k++) times[k] = Math.Max(times[k], Math.Min(Most, times[k - phrase] + 1));
                same = 0;
            }
        var most = new int[texts.Count];
        for (var i = 0; i < words.Count; i++) most[words[i].Text] = Math.Max(most[words[i].Text], times[i]);
        return most;
    }

    private static string Plain(string word) => new([.. word.Where(c => char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark).Select(char.ToLowerInvariant)]);

    internal const double Length = 0.95, Apart = 0.13;

    /// <summary>How wide and how strong a ring is, <paramref name="x"/> of the way through its life.</summary>
    internal static (double Grown, double Strength) Ring(double x, int ring) =>
        x is <= 0 or >= 1 ? (0, 0) : (1 - Math.Pow(1 - x, 3), Math.Min(1, x * 9) * Math.Pow(1 - x, 1.4) * (0.75 - 0.15 * ring));
}

/// <summary>The rings of one word, drawn once round the letters and only moved and faded after that.</summary>
internal sealed class EchoRings
{
    internal readonly ContainerVisual Root = new() { Opacity = 0 };
    private readonly (DrawingVisual Ring, ScaleTransform Scale, TranslateTransform Lift)[] _rings;
    private readonly double _reach, _lift;

    /// <param name="shape">The letters, around the middle of the word.</param>
    /// <param name="up">They float up off the word, where others stand beside it; otherwise they widen around it.</param>
    internal EchoRings(Geometry shape, double width, double size, int count, Brush ink, bool up = false)
    {
        // A ring goes about as far out from a long word as from a short one.
        _reach = up ? 0 : size * 0.62 / Math.Max(size, width);
        _lift = up ? size * 0.62 : 0;
        var pen = new Pen(ink, Math.Max(1.2, size * 0.02)) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        _rings = new (DrawingVisual, ScaleTransform, TranslateTransform)[count];
        for (var i = 0; i < count; i++)
        {
            var ring = new DrawingVisual { Opacity = 0 };
            using (var dc = ring.RenderOpen()) dc.DrawGeometry(null, pen, shape);
            var (scale, lift) = (new ScaleTransform(1, 1), new TranslateTransform());
            ring.Transform = up ? lift : scale;
            _rings[i] = (ring, scale, lift);
            Root.Children.Add(ring);
        }
    }

    /// <param name="phase">How far a movement that begins at a moment and takes some seconds is, from 0 to 1.</param>
    internal void Set(double start, Func<double, double, double> phase)
    {
        var seen = false;
        for (var i = 0; i < _rings.Length; i++)
        {
            var (grown, strength) = Echoes.Ring(phase(start + i * Echoes.Apart, Echoes.Length), i);
            _rings[i].Ring.Opacity = strength;
            if (strength <= 0) continue;
            seen = true;
            _rings[i].Scale.ScaleX = _rings[i].Scale.ScaleY = 1 + grown * _reach;
            _rings[i].Lift.Y = -grown * _lift;
        }
        Root.Opacity = seen ? 1 : 0;
    }
}
