using System.Globalization;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>Reads the timed words of a song (LRC, with or without a time for each word) and finds the line that is sung.</summary>
internal static class LyricFile
{
    /// <summary>
    /// Parse LRC text: "[mm:ss.xx] words", several time tags per line allowed. "Enhanced" files also have a time before
    /// every word or syllable, "&lt;00:19.25&gt;no &lt;00:19.53&gt;strangers", which is kept. Other metadata is ignored.
    /// </summary>
    /// <remarks>Anyone can publish lyrics, and one short line with thousands of times in front would fill the memory: hence the limits.</remarks>
    internal static List<LyricLine>? Parse(string lrc)
    {
        const int mostText = 1 << 20, mostLines = 5000, mostTimes = 100, mostLetters = 500_000, mostLine = 20_000;
        if (lrc.Length > mostText) return null;
        var letters = 0;
        var lines = new List<LyricLine>();
        var offset = TimeSpan.Zero;
        var karaoke = SquareWordTime.IsMatch(lrc);
        foreach (var raw in lrc.Split('\n'))
        {
            var line = raw.TrimEnd('\r').TrimStart('\uFEFF');
            var stamps = new List<TimeSpan>();
            var i = 0;
            var lastTime = "";
            while (i < line.Length && line[i] == '[')
            {
                var close = line.IndexOf(']', i);
                if (close < 0) break;
                var tag = line[(i + 1)..close];
                if (Time(tag) is { } time) { if (stamps.Count < mostTimes && !stamps.Contains(time)) stamps.Add(time); lastTime = tag; }
                // Milliseconds the whole file runs late (positive: show it sooner).
                else if (tag.StartsWith("offset:", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(tag[7..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) && Math.Abs((long)ms) <= 60_000)
                    offset = TimeSpan.FromMilliseconds(ms);
                i = close + 1;
                // "[00:10.00] [01:00.00]words": a space between two times is not the start of the words.
                var after = i;
                while (after < line.Length && char.IsWhiteSpace(line[after])) after++;
                if (after < line.Length && line[after] == '[' && line.IndexOf(']', after) is > 0 and var end && Time(line[(after + 1)..end]) is not null) i = after;
            }
            if (stamps.Count == 0) continue;
            var rest = line[i..];
            if (rest.Length > mostLine) return null;
            // "[00:20.00] [00:20.10]We're [00:20.50]no": in a file with times between the words, a second time in front belongs
            // to the first word. Far from the first, or later than the next word, it says when the line is sung again.
            if (karaoke && stamps.Count == 2 && stamps[1] > stamps[0] && stamps[1] - stamps[0] <= TimeSpan.FromSeconds(2)
                && (WordTime.Match(rest) is not { Success: true } m || Time(m.Value[1..^1]) is not { } then || stamps[1] <= then))
            {
                stamps.RemoveRange(1, stamps.Count - 1);
                rest = $"<{lastTime}>{rest}";
            }
            var (text, words) = Words(rest, stamps[0]);
            letters += (text.Length + 1) * stamps.Count;
            if (letters > mostLetters || lines.Count + stamps.Count > mostLines) return null;
            foreach (var t in stamps)
                lines.Add(new LyricLine(t, text, t == stamps[0] ? words : words?.Select(w => w with { At = w.At + (t - stamps[0]) }).ToList()));
        }
        if (lines.Count == 0) return null;
        if (offset > TimeSpan.Zero) lines = SongMatch.NotBefore(lines, offset);
        if (offset != TimeSpan.Zero)
            for (var i = 0; i < lines.Count; i++)
                lines[i] = new LyricLine(Sooner(lines[i].At), lines[i].Text, lines[i].Words?.Select(w => w with { At = Sooner(w.At) }).ToList());
        return lines.OrderBy(l => l.At).ToList();   // keeps the file's order for lines at the same moment

        TimeSpan Sooner(TimeSpan t) => t > offset ? t - offset : TimeSpan.Zero;
    }

    /// <summary>"mm:ss.xx" as a time, or null.</summary>
    internal static TimeSpan? Time(string tag)
    {
        var colon = tag.IndexOf(':');
        return colon > 0 && int.TryParse(tag[..colon], NumberStyles.Integer, CultureInfo.InvariantCulture, out var min)
            && double.TryParse(tag[(colon + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var sec)
            && min >= 0 && sec is >= 0 and < 60 && min < int.MaxValue / 60000
            ? TimeSpan.FromMinutes(min) + TimeSpan.FromSeconds(sec) : null;
    }

    /// <summary>A time in front of a word: &lt;00:19.25&gt;, or [00:19.25] in some karaoke files.</summary>
    internal static readonly System.Text.RegularExpressions.Regex WordTime = new(@"<(\d+:\d+(?:[.:]\d+)?)>|\[(\d+:\d+(?:[.:]\d+)?)\]");

    /// <summary>A time in square brackets after some words, which only karaoke files have.</summary>
    internal static readonly System.Text.RegularExpressions.Regex SquareWordTime = new(@"^(?:[^\S\n]*\[\d+:\d+[^\]\n]*\])+[^\S\n]*[^\s\[][^\n\[]*\[\d+:\d+(?:[.:]\d+)?\]", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.NonBacktracking);

    /// <summary>A line's text without its word times, and the word times when they make sense for a line starting at <paramref name="at"/>.</summary>
    internal static (string Text, List<WordStamp>? Words) Words(string line, TimeSpan at)
    {
        // Pieces of text, each with the time written before it (null before the first time).
        var pieces = new List<(TimeSpan? At, string Text)>();
        TimeSpan? time = null;
        var from = 0;
        foreach (System.Text.RegularExpressions.Match m in WordTime.Matches(line))
        {
            pieces.Add((time, line[from..m.Index]));
            var tag = m.Value[1..^1];
            time = Time(tag.Count(c => c == ':') > 1 ? tag[..tag.LastIndexOf(':')] + "." + tag[(tag.LastIndexOf(':') + 1)..] : tag);
            from = m.Index + m.Length;
        }
        pieces.Add((time, line[from..]));
        var text = string.Join(' ', string.Concat(pieces.Select(p => p.Text)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        // One time for all of the words says no more than the line's own; one more, before a later word or at the end, does.
        var sung = pieces.Count(p => !string.IsNullOrWhiteSpace(p.Text));
        if (sung == 0 || sung == 1 && (pieces[^1].At is null || !string.IsNullOrWhiteSpace(pieces[^1].Text))) return (text, null);

        var words = new List<WordStamp>();
        var open = false;   // the last word may go on in the next piece ("hel" + "lo")
        for (var p = 0; p < pieces.Count; p++)
        {
            var parts = pieces[p].Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SelectMany(LyricTiming.Pieces).ToList();
            var start = pieces[p].At ?? at;
            var next = p + 1 < pieces.Count && pieces[p + 1].At is { } n && n > start ? n : start + TimeSpan.FromSeconds(0.3 * Math.Max(1, parts.Count));
            for (var k = 0; k < parts.Count; k++)
            {
                if (k == 0 && open && !char.IsWhiteSpace(pieces[p].Text[0]) && !LyricTiming.CutsBefore(words[^1].Text, parts[0][0])) words[^1] = words[^1] with { Text = words[^1].Text + parts[0] };
                else words.Add(new WordStamp(start + (next - start) * ((double)k / parts.Count), parts[k]));
            }
            if (pieces[p].Text.Length > 0) open = words.Count > 0 && !char.IsWhiteSpace(pieces[p].Text[^1]);
        }
        if (pieces[^1] is { At: { } end } last && string.IsNullOrWhiteSpace(last.Text)) words.Add(new WordStamp(end, ""));
        for (var i = 0; i < words.Count; i++)
            if (words[i].At < (i == 0 ? at - TimeSpan.FromSeconds(1) : words[i - 1].At) || words[i].At > at + TimeSpan.FromMinutes(1)) return (text, null);
        return (text, words);
    }

    /// <summary>Index of the line being sung at <paramref name="position"/>, or -1 before the first line.</summary>
    public static int IndexAt(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        int lo = 0, hi = lines.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (lines[mid].At <= position) { found = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return found;
    }
}
