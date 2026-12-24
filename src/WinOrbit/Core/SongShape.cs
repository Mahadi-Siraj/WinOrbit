namespace WinOrbit.Core;

/// <summary>
/// Finds the chorus: the lines of a song that come back. Only the words and their times are looked at, so it works for
/// any song with timed words, and says nothing when no part clearly returns. Pure functions, unit tested.
/// </summary>
internal static class SongShape
{
    internal readonly record struct Part(double Start, double End);

    private const int Longest = 12, FewestWords = 6;
    /// <summary>Two times the chorus with less than this between them are one stretch of it.</summary>
    private const double Together = 8;
    /// <summary>Jumping lands this long before the first word, so it isn't cut off.</summary>
    internal const double Lead = 0.7;

    /// <summary>Every time the chorus is sung, in order; empty when the song has none.</summary>
    internal static IReadOnlyList<Part> Chorus(IReadOnlyList<SungLine> lines)
    {
        var words = lines.Select(l => Plain(l.Text)).ToArray();
        var n = words.Length;
        var alike = new bool[n, n];
        for (var i = 0; i < n; i++)
            for (var j = i; j < n; j++) alike[i, j] = alike[j, i] = Alike(words[i], words[j]);

        IReadOnlyList<Part> best = [];
        var most = 0;
        for (var first = 0; first < n; first++)
            for (var size = 1; size <= Longest && first + size <= n; size++)
            {
                var said = 0;
                for (var k = 0; k < size; k++) said += words[first + k].Length;
                if (said < FewestWords) continue;
                var parts = Times(lines, alike, first, size);
                // One line that returns is a hook only when it does so again and again.
                if (parts.Count < (size == 1 ? 3 : 2)) continue;
                var worth = (parts.Count - 1) * said;
                if (worth > most) (most, best) = (worth, parts);
            }
        return best;
    }

    private static List<Part> Times(IReadOnlyList<SungLine> lines, bool[,] alike, int first, int size)
    {
        var parts = new List<Part>();
        for (var at = 0; at + size <= lines.Count;)
        {
            var same = true;
            for (var k = 0; k < size && same; k++) same = alike[first + k, at + k];
            if (!same) { at++; continue; }
            // A line stays up until the next one, which can be a long solo away; its last word says when it is over.
            var last = lines[at + size - 1];
            var end = last.Words.Count > 0 ? Math.Max(last.At, last.Words[^1].End) : last.End;
            if (parts.Count > 0 && lines[at].At - parts[^1].End < Together) parts[^1] = parts[^1] with { End = end };
            else parts.Add(new Part(lines[at].At, end));
            at += size;
        }
        return parts;
    }

    /// <summary>The words without capitals, punctuation or what is sung in brackets behind them.</summary>
    internal static string[] Plain(string line)
    {
        var text = new System.Text.StringBuilder();
        var depth = 0;
        foreach (var c in line.ToLowerInvariant())
        {
            if (c is '(' or '[') depth++;
            else if (c is ')' or ']') depth = Math.Max(0, depth - 1);
            else if (depth == 0 && c is not ('\'' or '’')) text.Append(char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark ? c : ' ');
        }
        return text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>The same line, or nearly: a chorus often changes a word the last time.</summary>
    internal static bool Alike(string[] a, string[] b)
    {
        if (a.Length == 0 || b.Length == 0) return false;
        if (a.AsSpan().SequenceEqual(b)) return true;
        if (Math.Min(a.Length, b.Length) < 4) return false;
        var left = b.ToList();
        var shared = a.Count(left.Remove);
        return shared >= 0.75 * Math.Max(a.Length, b.Length);
    }

    /// <summary>Where the next chorus starts after <paramref name="now"/>; after the last one, the first again.</summary>
    internal static double? Next(IReadOnlyList<Part> chorus, double now)
    {
        if (chorus.Count == 0) return null;
        // The lead is part of it: pressed again right after a jump, it goes on to the one after.
        foreach (var part in chorus) if (part.Start - Lead > now + 0.3) return Math.Max(0, part.Start - Lead);
        return Math.Max(0, chorus[0].Start - Lead);
    }

    /// <summary>The parts as shares of the song, for the position bar. Outside the song (a shorter recording) they are left out.</summary>
    internal static IReadOnlyList<(double From, double To)> Marks(IReadOnlyList<Part> chorus, double shift, double length)
    {
        if (!(length > 0)) return [];
        return chorus.Select(p => (From: Math.Clamp((p.Start + shift) / length, 0, 1), To: Math.Clamp((p.End + shift) / length, 0, 1)))
            .Where(m => m.To > m.From).ToList();
    }
}
