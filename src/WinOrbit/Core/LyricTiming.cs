using System.Globalization;
using System.Text;
using WinOrbit.Services;

namespace WinOrbit.Core;

/// <summary>A word (or two or three quick ones shown together) and when it is sung, in seconds from the song's start.</summary>
public readonly record struct SungWord(string Text, double At, double End);

/// <summary>A line of the song in words. It stays on screen until <paramref name="End"/>, when the next line starts.</summary>
/// <param name="Exact">The word times came from the lyrics file; otherwise they are estimated.</param>
/// <param name="Also">A second line the file puts at the same moment, usually a translation.</param>
public sealed record SungLine(double At, double End, IReadOnlyList<SungWord> Words, bool Exact, string? Also = null)
{
    public string Text => LyricTiming.Join(Words.Select(w => w.Text));
}

/// <summary>
/// Works out when each word is sung. Some lyrics files say so and are used as they are; most only say when a line
/// starts, so a word's moment is estimated from how long it takes to say, at the pace the whole song is sung at. A long
/// gap after a line stays a gap. Pure functions, unit tested.
/// </summary>
internal static class LyricTiming
{
    /// <summary>Words that would show for less than this are put together.</summary>
    internal const double Quickest = 0.18;
    internal const int MostTogether = 3;
    /// <summary>The most words one star map holds; a longer line becomes several maps.</summary>
    internal const int MostStars = 9;

    // Seconds per unit of Weight(): the usual pace, and the quickest and slowest that are believed.
    private const double UsualPace = 0.19, QuickPace = 0.07, SlowPace = 0.3;
    /// <summary>The last word of a line is usually held.</summary>
    private const double Held = 1.5;

    internal static IReadOnlyList<SungLine> Build(IReadOnlyList<LyricLine> lines, double duration)
    {
        // Each moment that has words, with the moment the singing must be over by (the next line, or an empty one).
        var parts = new List<(double At, double Stop, List<string> Words, IReadOnlyList<WordStamp>? Times, string? Also)>();
        for (int i = 0, next; i < lines.Count; i = next)
        {
            var at = lines[i].At.TotalSeconds;
            for (next = i + 1; next < lines.Count && lines[next].At.TotalSeconds - at < 0.05;) next++;
            var here = Enumerable.Range(i, next - i).Select(k => (Line: lines[k], Words: Split(lines[k].Text))).Where(l => l.Words.Count > 0).ToList();
            if (here.Count == 0) continue;
            parts.Add((at, next < lines.Count ? lines[next].At.TotalSeconds : double.PositiveInfinity, here[0].Words, here[0].Line.Words, here.Count > 1 ? here[1].Line.Text : null));
        }
        var pace = Pace(parts.Select(p => (p.Stop - p.At, Total(p.Words))));
        var built = new List<SungLine>(parts.Count);
        for (var i = 0; i < parts.Count; i++)
        {
            var (at, stop, words, times, also) = parts[i];
            var exact = Exact(at, stop, times, pace);
            var sung = Group(exact ?? Estimate(at, stop, words, pace));
            var end = i + 1 < parts.Count ? parts[i + 1].At : Math.Max(duration, sung[^1].End + 4);
            built.Add(new SungLine(at, end, sung, exact is not null, also));
        }
        return built;
    }

    /// <summary>A silence at least this long between two lines gets a count-in.</summary>
    internal const double Silence = 5;

    /// <summary>The long pause after a line, from when its last word has faded to the next one, or null when there is none.</summary>
    internal static (double From, double Next)? Pause(IReadOnlyList<SungLine> lines, int line)
    {
        if (line < 0 || line + 1 >= lines.Count || lines[line].Words.Count == 0) return null;
        double from = lines[line].Words[^1].End + 1, next = lines[line + 1].At;
        return next - from >= Silence ? (from, next) : null;
    }

    /// <summary>The words of a line. Languages written without spaces are cut into short pieces; notes and dashes alone are not words.</summary>
    internal static List<string> Split(string text)
    {
        var words = new List<string>();
        foreach (var token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!token.Any(char.IsLetterOrDigit))
            {
                if (words.Count > 0 && !token.Any(c => c is >= '\u2669' and <= '\u266F')) words[^1] += " " + token;
            }
            else words.AddRange(Pieces(token));
        }
        return words;
    }

    /// <summary>Chinese and Japanese: written without spaces between words.</summary>
    private static bool Unspaced(char c) => c is >= '\u3005' and <= '\u3007' or >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF';
    /// <summary>Full-width commas, brackets and the like, which bring their own space.</summary>
    private static bool Wide(char c) => !char.IsLetterOrDigit(c) && c is >= '\u3001' and <= '\u303F' or >= '\uFF01' and <= '\uFF0F' or >= '\uFF1A' and <= '\uFF20' or >= '\uFF3B' and <= '\uFF40' or >= '\uFF5B' and <= '\uFF65';
    private static bool Hiragana(char c) => c is >= '\u3040' and <= '\u309F';
    private static bool Han(char c) => c is >= '\u3005' and <= '\u3007' or >= '\u3400' and <= '\u9FFF';

    /// <summary>A run of text without spaces in it, cut where Chinese or Japanese is.</summary>
    internal static List<string> Pieces(string token)
    {
        var pieces = new List<string>();
        var from = 0;
        for (var i = 1; i < token.Length; i++)
            if (CutsBefore(token.AsSpan(from, i - from), token[i])) { pieces.Add(token[from..i]); from = i; }
        if (from < token.Length) pieces.Add(token[from..]);
        return pieces;
    }

    /// <summary>Whether a new piece starts at <paramref name="c"/>, after <paramref name="piece"/>. Never inside a word that uses spaces.</summary>
    internal static bool CutsBefore(ReadOnlySpan<char> piece, char c)
    {
        if (piece.Length == 0 || c == '々') return false;
        if (Wide(c)) return char.GetUnicodeCategory(c) == UnicodeCategory.OpenPunctuation;   // a bracket goes with what it opens
        if (!char.IsLetterOrDigit(c)) return false;
        var last = piece[^1];
        if (Wide(last)) return char.GetUnicodeCategory(last) != UnicodeCategory.OpenPunctuation;   // after a comma or full stop
        return Unspaced(c) != Unspaced(last) && char.IsLetterOrDigit(last)       // a Latin word inside the line
            || Unspaced(c) && (piece.Length >= 5 || Hiragana(last) && !Hiragana(c) || Han(c) && piece.Length >= 2 && Han(last));
    }

    /// <summary>Puts words back together, with spaces only where the language uses them.</summary>
    internal static string Join(IEnumerable<string> words)
    {
        var text = new StringBuilder();
        var last = ' ';   // the last letter, whatever stands after it: "…", "!"
        foreach (var w in words)
        {
            if (text.Length > 0 && w.Length > 0 && !(Unspaced(last) && Unspaced(w[0]) || Wide(text[^1]) || Wide(w[0]))) text.Append(' ');
            text.Append(w);
            foreach (var c in w) if (char.IsLetterOrDigit(c)) last = c;
        }
        return text.ToString();
    }

    /// <summary>How long a word takes to sing compared with others: a little for any word, and more for each syllable.</summary>
    internal static double Weight(string word)
    {
        int vowels = 0, signs = 0, digits = 0, others = 0;
        bool inVowel = false, latin = false;
        var letters = new List<char>();
        foreach (var c in word.Normalize(NormalizationForm.FormD))
        {
            if (char.IsDigit(c)) { digits++; inVowel = false; continue; }
            if (!char.IsLetter(c)) { if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) inVowel = false; continue; }
            if (Unspaced(c)) { signs++; continue; }
            if (c >= 0x250) { others++; continue; }
            latin = true;
            letters.Add(char.ToLowerInvariant(c));
            var vowel = "aeiouyæœø".Contains(letters[^1]);
            if (vowel && !inVowel) vowels++;
            inVowel = vowel;
        }
        // "were", "line": the last e is silent. "little" is not.
        if (vowels > 1 && letters.Count > 2 && letters[^1] == 'e' && letters[^2] != 'l' && !"aeiouy".Contains(letters[^2])) vowels--;
        var syllables = (latin ? Math.Max(1, vowels) : 0) + signs + digits + (others > 0 ? Math.Max(1, Math.Round(others / 2.3)) : 0);
        return 0.6 + Math.Max(1, syllables);
    }

    private static double Total(IReadOnlyList<string> words) => words.Sum(Weight) + Weight(words[^1]) * (Held - 1);

    /// <summary>The pace of the whole song: the middle one of its lines', so a few long pauses don't slow it down.</summary>
    private static double Pace(IEnumerable<(double Gap, double Weight)> lines)
    {
        var paces = lines.Where(l => double.IsFinite(l.Gap)).Select(l => l.Gap / l.Weight).Order().ToList();
        return paces.Count == 0 ? UsualPace : Math.Clamp(paces[paces.Count / 2], QuickPace, SlowPace);
    }

    private static List<SungWord> Estimate(double at, double stop, List<string> words, double pace)
    {
        var total = Total(words);
        var unit = Math.Min((stop - at) * 0.95, total * pace) / total;
        var sung = new List<SungWord>(words.Count);
        for (var i = 0; i < words.Count; i++)
        {
            var end = at + Weight(words[i]) * unit * (i == words.Count - 1 ? Held : 1);
            sung.Add(new SungWord(words[i], at, end));
            at = end;
        }
        return sung;
    }

    /// <summary>The file's own word times, or null when it has none that fit the line.</summary>
    private static List<SungWord>? Exact(double at, double stop, IReadOnlyList<WordStamp>? times, double pace)
    {
        if (times is null || times[^1].At.TotalSeconds > stop + 0.05 && times[^1].Text.Length > 0) return null;
        var sung = new List<SungWord>(times.Count);
        for (var i = 0; i < times.Count; i++)
        {
            if (times[i].Text.Length == 0) continue;
            var start = Math.Max(at, times[i].At.TotalSeconds);
            if (sung.Count > 0) start = Math.Max(start, sung[^1].At + 0.01);
            var end = i + 1 < times.Count ? times[i + 1].At.TotalSeconds : Math.Min(stop, start + Weight(times[i].Text) * pace * Held);
            sung.Add(new SungWord(times[i].Text, start, Math.Max(end, start + 0.02)));
        }
        return sung.Count == 0 ? null : sung;
    }

    /// <summary>Words that would flash by are shown two or three at a time.</summary>
    private static List<SungWord> Group(List<SungWord> words)
    {
        var groups = new List<(SungWord Word, int Count)>();
        foreach (var w in words)
        {
            if (groups.Count > 0)
            {
                var (g, n) = groups[^1];
                var last = w.At == words[^1].At;
                if (n < MostTogether && (w.At - g.At < Quickest || last && w.End - w.At < Quickest))
                {
                    groups[^1] = (new SungWord(Join(new[] { g.Text, w.Text }), g.At, w.End), n + 1);
                    continue;
                }
            }
            groups.Add((w, 1));
        }
        return groups.ConvertAll(g => g.Word);
    }

    /// <summary>The line being sung at a moment, or -1 before the first.</summary>
    internal static int LineAt(IReadOnlyList<SungLine> lines, double at)
    {
        int lo = 0, hi = lines.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (lines[mid].At <= at) { found = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return found;
    }

    /// <summary>The lines as star maps: a line of more than <see cref="MostStars"/> words is cut where it breathes, near the even split.</summary>
    internal static IReadOnlyList<SungLine> Maps(IReadOnlyList<SungLine> lines)
    {
        var maps = new List<SungLine>(lines.Count);
        foreach (var line in lines)
        {
            var words = line.Words;
            var pieces = (words.Count + MostStars - 1) / MostStars;
            if (pieces <= 1) { maps.Add(line); continue; }
            for (int piece = 0, from = 0; piece < pieces; piece++)
            {
                var after = pieces - piece - 1;   // maps still to come, which must be able to hold the rest
                var to = words.Count;
                if (after > 0)
                {
                    var even = from + (int)Math.Round((words.Count - from) / (double)(after + 1));
                    to = Enumerable.Range(even - 2, 5)
                        .Where(k => k - from is >= 1 and <= MostStars && words.Count - k >= after && words.Count - k <= after * MostStars)
                        .MinBy(k => Math.Abs(k - even) - (",.;:!?)、。".Contains(words[k - 1].Text[^1]) ? 3 : 0));
                }
                maps.Add(new SungLine(piece == 0 ? line.At : words[from].At, after > 0 ? words[to].At : line.End, words.Skip(from).Take(to - from).ToList(), line.Exact));
                from = to;
            }
        }
        return maps;
    }
}

/// <summary>
/// The song's position, smooth enough to animate by. Players report it now and then and a little off, so small
/// corrections are eased in without ever running backwards, and a real jump is followed at once.
/// </summary>
internal sealed class SongClock
{
    private const double Jump = 0.35;
    private double _at = double.NaN, _now;

    /// <param name="rate">How fast the song plays: 2 is double speed.</param>
    internal double Tick(double reported, double now, bool playing = true, double rate = 1)
    {
        var step = Math.Max(0, now - _now);
        _now = now;
        if (double.IsNaN(_at) || !playing) return _at = reported;
        var mine = _at + step * rate;
        var off = reported - mine;
        return _at = Math.Abs(off) > Jump ? reported : Math.Max(_at, mine + off * Math.Min(1, step * 4));
    }
}
