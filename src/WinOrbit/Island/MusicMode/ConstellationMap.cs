using System.Windows;

namespace WinOrbit.Island;

/// <summary>A word to place: how big it is while sung (width, letter height) and how wide the small label it leaves is.</summary>
internal readonly record struct MapWord(double Width, double Height, double Label);

/// <summary>Where a word's star goes. <paramref name="Big"/> and <paramref name="Small"/> shrink the sung word and its label when space is tight.</summary>
internal readonly record struct MapStar(double X, double Y, double Big, double Small);

/// <summary>
/// Turns a line of lyrics into a star map: a seeded walk over the screen, so the same words always draw the same shape.
/// A word being sung never covers a star or label already there, labels never touch each other, and nothing leaves the
/// screen or runs into the song card. Pure functions, unit tested.
/// </summary>
internal static class ConstellationMap
{
    internal const double LabelSize = 15, StarSize = 11, OldStar = 5.5, Ring = 23;
    private const double LabelDrop = 19, WordDrop = 34, MostRing = Ring * 1.32;
    private static readonly double[] Shrink = [1, 0.88, 0.76, 0.64];

    /// <summary>The size everything is measured in: 1 on a 1360 x 800 screen.</summary>
    internal static double Unit(double width, double height) => width < height ? width / 640 : Math.Min(width / 1360, height / 800);

    /// <summary>A word sung for longer is written bigger.</summary>
    internal static double WordSize(double seconds, double unit) => unit * (46 + 58 * Math.Clamp((seconds - 0.2) / 0.95, 0, 1));

    /// <summary>The centre of the sung word, below its star, for a letter height.</summary>
    internal static double WordCentre(double starY, double size, double unit) => starY + unit * WordDrop + size * 0.42;
    internal static double LabelCentre(double starY, double unit) => starY + unit * LabelDrop;

    /// <summary>The space a sung word takes: its letters, and the ring round its star.</summary>
    internal static (Rect Word, Rect Ring) BigSpace(MapStar at, MapWord word, double unit)
    {
        double w = word.Width * at.Big, h = word.Height * at.Big, r = MostRing * unit;
        return (new Rect(at.X - w / 2, WordCentre(at.Y, h, unit) - h * 0.5, w, h), new Rect(at.X - r, at.Y - r, r * 2, r * 2));
    }

    /// <summary>The space a word takes afterwards: a small star with its label under it.</summary>
    internal static Rect SmallSpace(MapStar at, MapWord word, double unit)
    {
        double w = Math.Max(word.Label * at.Small, OldStar * 2 * unit), top = at.Y - OldStar * unit;
        return new Rect(at.X - w / 2, top, w, LabelCentre(at.Y, unit) + LabelSize * 0.62 * unit - top);
    }

    /// <summary>The part of the screen words may use.</summary>
    internal static Rect Safe(double width, double height) => new(width * 0.04, height * 0.25, width * 0.92, height * 0.69);

    internal static uint Seed(string line)
    {
        var hash = 2166136261u;
        foreach (var c in line) if (char.IsLetterOrDigit(c)) hash = (hash ^ char.ToLowerInvariant(c)) * 16777619;
        return hash;
    }

    /// <param name="card">The song card in the corner, which words stay clear of.</param>
    /// <param name="rightToLeft">Start on the right, for Arabic and Hebrew.</param>
    internal static MapStar[] Place(IReadOnlyList<MapWord> words, double width, double height, Rect card, uint seed, bool rightToLeft = false)
    {
        if (words.Count == 0 || !(width > 0) || !(height > 0)) return new MapStar[words.Count];
        var unit = Unit(width, height);
        foreach (var shrink in Shrink)
            for (var attempt = 0u; attempt < 5; attempt++)
                if (Walk(words, width, height, unit, card, seed + attempt * 7919, shrink, rightToLeft) is { } stars) return stars;
        return Rows(words, width, height, unit, card, rightToLeft);
    }

    private static MapStar[]? Walk(IReadOnlyList<MapWord> words, double width, double height, double unit, Rect card, uint seed, double shrink, bool rightToLeft)
    {
        var safe = Safe(width, height);
        var upright = width < height;
        double left = width * (upright ? 0.14 : 0.18), right = width * (upright ? 0.86 : 0.84);
        double top = height * (upright ? 0.3 : 0.33), bottom = height * 0.77;
        var random = new SplitMix(seed);
        var stars = new MapStar[words.Count];
        var taken = new Rect[words.Count];
        var direction = rightToLeft ? -1 : 1;
        for (var i = 0; i < words.Count; i++)
        {
            var big = Math.Min(shrink, safe.Width * 0.8 / Math.Max(1, words[i].Width));
            var small = Math.Min(1, safe.Width * 0.3 / Math.Max(1, words[i].Label));
            var best = double.NegativeInfinity;
            var turned = false;
            var sung = i > 0 ? BigSpace(stars[i - 1], words[i - 1], unit).Word : Rect.Empty;
            for (var k = 0; k < 220; k++)
            {
                double x, y;
                if (i == 0)
                {
                    var along = 0.08 + random.Next() * 0.22;
                    x = left + (right - left) * (rightToLeft ? 1 - along : along);
                    y = top + (bottom - top) * (0.25 + random.Next() * 0.5);
                }
                else
                {
                    // At the edge the walk turns round; a few steps the other way are always tried.
                    var way = k % 10 == 9 ? -direction : direction;
                    x = stars[i - 1].X + way * unit * (75 + 165 * random.Next());
                    y = stars[i - 1].Y + (random.Next() - 0.5) * unit * 340;
                }
                if (x < left || x > right || y < top || y > bottom) continue;
                var star = new MapStar(x, y, big, small);
                var (word, ring) = BigSpace(star, words[i], unit);
                var label = SmallSpace(star, words[i], unit);
                if (!safe.Contains(word) || word.IntersectsWith(card) || label.IntersectsWith(card)) continue;
                var clear = double.PositiveInfinity;
                var hit = false;
                for (var j = 0; j < i && !hit; j++)
                {
                    hit = taken[j].IntersectsWith(word) || taken[j].IntersectsWith(ring) || taken[j].IntersectsWith(Rect.Inflate(label, 8 * unit, 5 * unit));
                    clear = Math.Min(clear, Math.Sqrt(Math.Pow(stars[j].X - x, 2) + Math.Pow((stars[j].Y - y) * 1.35, 2)));
                }
                if (hit) continue;
                var score = Math.Min(clear, 165 * unit) + random.Next() * 12 * unit;
                if (i > 0)
                {
                    // Lines drawn through words are allowed, but rarely the best choice.
                    Point from = new(stars[i - 1].X, stars[i - 1].Y), to = new(x, y);
                    if (Crosses(from, to, word)) score -= 90 * unit;
                    if (sung.IntersectsWith(word)) score -= 70 * unit;   // the word before is still shrinking as this one appears
                    for (var j = 0; j < i - 1; j++) if (Crosses(from, to, taken[j])) score -= 60 * unit;
                    if (i > 1 && Math.Sign(stars[i - 1].Y - stars[i - 2].Y) == Math.Sign(y - stars[i - 1].Y)) score -= 14 * unit;   // a zigzag reads as a constellation
                }
                if (score <= best) continue;
                best = score;
                stars[i] = star;
                taken[i] = label;
                turned = i > 0 && Math.Sign(x - stars[i - 1].X) != direction;
            }
            if (double.IsNegativeInfinity(best)) return null;
            if (turned) direction = -direction;
        }
        return stars;
    }

    /// <summary>When a walk can't fit (very long words, a tiny window): rows, each word with a place of its own.</summary>
    private static MapStar[] Rows(IReadOnlyList<MapWord> words, double width, double height, double unit, Rect card, bool rightToLeft)
    {
        var safe = Safe(width, height);
        if (card.Top > safe.Top + safe.Height * 0.4) safe.Height = Math.Min(safe.Height, card.Top - safe.Top);
        var rows = (int)Math.Ceiling(Math.Sqrt(words.Count * safe.Height / safe.Width * 1.6));
        rows = Math.Clamp(rows, 1, words.Count);
        var columns = (words.Count + rows - 1) / rows;
        double cellWidth = safe.Width / columns, cellHeight = safe.Height / rows, ring = MostRing * unit;
        var stars = new MapStar[words.Count];
        for (var i = 0; i < words.Count; i++)
        {
            int row = i / columns, column = i % columns;
            if (row % 2 == 1) column = columns - 1 - column;   // back the other way, so the line between words stays short
            if (rightToLeft) column = columns - 1 - column;
            var y = safe.Top + row * cellHeight + ring;
            var room = Math.Max(1, cellHeight - ring - WordDrop * unit);
            var big = Math.Min(1, Math.Min(cellWidth * 0.94 / Math.Max(1, words[i].Width), room / Math.Max(1, words[i].Height)));
            stars[i] = new MapStar(safe.Left + (column + 0.5) * cellWidth, y, big, Math.Min(1, cellWidth * 0.94 / Math.Max(1, words[i].Label)));
        }
        return stars;
    }

    /// <summary>Whether the line from a to b passes through a rectangle (Liang–Barsky).</summary>
    internal static bool Crosses(Point a, Point b, Rect r)
    {
        double from = 0, to = 1, dx = b.X - a.X, dy = b.Y - a.Y;
        return Clip(-dx, a.X - r.Left) && Clip(dx, r.Right - a.X) && Clip(-dy, a.Y - r.Top) && Clip(dy, r.Bottom - a.Y) && from < to;

        bool Clip(double p, double q)
        {
            if (p == 0) return q >= 0;
            var t = q / p;
            if (p < 0) from = Math.Max(from, t); else to = Math.Min(to, t);
            return from <= to;
        }
    }

    /// <summary>The same numbers for the same seed, on every PC and .NET version.</summary>
    private struct SplitMix(uint seed)
    {
        private ulong _state = seed;
        internal double Next()
        {
            var z = _state += 0x9E3779B97F4A7C15;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return ((z ^ (z >> 31)) >> 11) / (double)(1UL << 53);
        }
    }
}
