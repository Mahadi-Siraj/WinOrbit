
namespace WinOrbit.Services;

/// <summary>Which song to ask for, and which of the answers fits the recording that plays.</summary>
internal static class LyricMatch
{
    internal static readonly System.Text.RegularExpressions.Regex Noise = new(
        @"\s*[\(\[【]([^\)\]】]*\b(official|video|audio|lyrics?|visuali[sz]er|hd|hq|4k|8k|1080p|720p|mv|m/v|remaster(ed)?|explicit|clean|colou?r coded|full song|music video|performance video)\b[^\)\]】]*)[\)\]】]",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    internal static readonly System.Text.RegularExpressions.Regex Featuring = new(
        @"\s*(?:[\(\[]\s*(?:feat\.?|ft\.?|featuring)\s[^\)\]]*[\)\]]|\s(?:feat\.?|ft\.?|featuring)\s.*$)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    internal static readonly System.Text.RegularExpressions.Regex RemasterTail = new(
        @"\s+[-–—]\s+(?:\d{4}\s+)?remaster(?:ed)?(?:\s+\d{4})?(?:\s+version)?\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// A track name without the video-page noise: "(Official Video)", "[4K]", "(Lyrics)", "- 2011 Remaster",
    /// "feat. Someone", and anything after " | ". "(Live)", "(Acoustic)" and "(Remix)" stay — they are different recordings.
    /// </summary>
    internal static string CleanTitle(string title)
    {
        title = Short(title);
        var t = title;
        var bar = t.IndexOf(" | ", StringComparison.Ordinal);
        if (bar > 0) t = t[..bar];
        for (var i = 0; i < 3; i++) t = Noise.Replace(t, "");
        t = Featuring.Replace(t, "");
        t = RemasterTail.Replace(t, "");
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s{2,}", " ").Trim().TrimEnd('-', '–', '—', ' ');
        return t.Length > 0 ? t : title;
    }

    /// <summary>Any web page can publish a title of any length, and the patterns above would take seconds over a hostile one.</summary>
    internal static string Short(string name) => name.Trim() is { Length: > 300 } longer ? longer[..300] : name.Trim();

    /// <summary>An artist name without YouTube channel decorations ("ArtistVEVO", "Artist - Topic") or featured artists.</summary>
    internal static string CleanArtist(string artist)
    {
        var a = Short(artist);
        if (a.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase)) a = a[..^8];
        if (a.Length > 4 && a.EndsWith("VEVO", StringComparison.Ordinal)) a = a[..^4];
        if (a.EndsWith(" Official", StringComparison.OrdinalIgnoreCase)) a = a[..^9];
        a = Featuring.Replace(a, "");
        return a.Trim();
    }

    internal static bool LooksLikeChannel(string artist) =>
        artist.EndsWith("VEVO", StringComparison.Ordinal) || artist.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase) ||
        artist.EndsWith("Official", StringComparison.OrdinalIgnoreCase) || artist.Contains("Records", StringComparison.OrdinalIgnoreCase) ||
        artist.Contains("Music", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The (title, artist) pairs worth asking for, best first, at most two. A video titled "Artist - Song" on a
    /// channel that isn't the artist's own name is split into its parts.
    /// </summary>
    internal static List<(string Title, string Artist)> Queries(string title, string artist)
    {
        var list = new List<(string, string)>();
        void Add(string t, string a)
        {
            t = t.Trim(); a = a.Trim();
            if (t.Length == 0 || a.Length == 0 || list.Count >= 2) return;
            if (list.Any(x => string.Equals(x.Item1, t, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Item2, a, StringComparison.OrdinalIgnoreCase))) return;
            list.Add((t, a));
        }
        var cleanTitle = CleanTitle(title);
        var cleanArtist = CleanArtist(artist);

        // "Artist - Song": split on the first spaced dash.
        (string Left, string Right)? split = null;
        var m = System.Text.RegularExpressions.Regex.Match(cleanTitle, @"^(.+?)\s+[-–—]\s+(.+)$");
        if (m.Success) split = (CleanArtist(m.Groups[1].Value), CleanTitle(m.Groups[2].Value));

        var splitFirst = split is { } s && (cleanArtist.Length == 0 || LooksLikeChannel(artist.Trim())
            || s.Left.Contains(cleanArtist, StringComparison.OrdinalIgnoreCase) || cleanArtist.Contains(s.Left, StringComparison.OrdinalIgnoreCase));
        if (splitFirst) Add(split!.Value.Right, split.Value.Left);
        Add(cleanTitle, cleanArtist);
        if (split is { } later) Add(later.Right, later.Left);
        return list;
    }

    /// <summary>
    /// Which untimed words to use: the ones whose length is closest to the track's, within 4 s.
    /// Results without a length are a last resort. -1 when nothing fits.
    /// </summary>
    internal static int Pick(IReadOnlyList<double> durations, double trackSeconds)
    {
        int best = -1;
        var bestScore = double.MaxValue;
        for (var i = 0; i < durations.Count; i++)
        {
            var d = durations[i];
            double score;
            if (trackSeconds <= 0) score = i;                                  // nothing to compare: keep the server's order
            else if (d <= 0) score = 100 + i;                                  // unknown length
            else if (Math.Abs(d - trackSeconds) <= 4) score = Math.Abs(d - trackSeconds);
            else continue;
            if (score < bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    /// <summary>
    /// Which of several synced versions to follow. The length says which recording a file is for, but files with the right
    /// length can still be a second early or late, and some carry another recording's length. Versions timed by
    /// different people that agree with each other are right far more often than any single one, so each counts for the
    /// others whose lines start at about the same moments. -1 when none fits the song's length.
    /// </summary>
    /// <param name="exact">The first one is the exact match for the song, which only versions that agree with each other can replace.</param>
    internal static int Best(IReadOnlyList<(double Duration, List<LyricLine> Lines)> found, double trackSeconds, bool exact = false)
    {
        var fits = found.Select(f => f.Duration <= 0 ? 0.01 : trackSeconds <= 0 ? 1
            : Math.Abs(f.Duration - trackSeconds) is <= 4 and var off ? Math.Exp(-Math.Max(0, off - 1)) : 0).ToList();   // lengths are often cut to whole seconds
        var starts = found.Select(f => Starts(f.Lines)).ToList();
        var times = found.Select(f => f.Lines.Where(l => l.Text.Any(char.IsLetterOrDigit)).Select(l => l.At).ToList()).ToList();
        int best = -1;
        double most = 0;
        var byFit = Enumerable.Range(0, found.Count).Where(i => fits[i] > 0).OrderByDescending(i => fits[i]).ToList();
        foreach (var i in byFit.Order())
        {
            var support = fits[i];
            var counted = new List<List<TimeSpan>> { times[i] };
            var agreed = false;
            foreach (var j in byFit)
            {
                // The same file is often there many times over, and says nothing new.
                if (j == i || counted.Any(c => c.SequenceEqual(times[j]))) continue;
                counted.Add(times[j]);
                if (Apart(starts[i], starts[j]) is not { } apart || apart >= 0.5) continue;
                support += fits[j] * (1 - apart / 0.5);
                agreed |= j != 0;
            }
            if (exact && i != 0 && !agreed && fits[0] > 0) continue;
            support *= Math.Pow(fits[i], 0.25);
            if (support > most + 1e-9) { most = support; best = i; }
        }
        // A file that says when every word is sung is worth more than a tenth of a second.
        if (best >= 0 && !Worded(best))
            foreach (var i in byFit)
                if (Worded(i) && Apart(starts[best], starts[i]) is <= 0.25) return i;
        return best;

        bool Worded(int i) => found[i].Lines.Any(l => l.Words is not null);
    }

    /// <summary>
    /// The words to match to the sound when none fit the song's length: a video with a scene before the song, or a shorter
    /// cut. The version most others agree with, from those within 45 seconds. -1 when there is none.
    /// </summary>
    internal static int Loose(IReadOnlyList<(double Duration, List<LyricLine> Lines)> found, double trackSeconds)
    {
        if (trackSeconds <= 0) return -1;
        var near = Enumerable.Range(0, found.Count).Where(i => found[i].Duration > 0 && Math.Abs(found[i].Duration - trackSeconds) <= 45).ToList();
        return Best(near.Select(i => found[i]).ToList(), 0) is >= 0 and var best ? near[best] : -1;
    }

    /// <summary>When each line starts, by how its words begin (files differ in spelling and in where they cut a line).</summary>
    internal static Dictionary<string, List<double>> Starts(List<LyricLine> lines)
    {
        var starts = new Dictionary<string, List<double>>();
        foreach (var line in lines)
        {
            var key = string.Concat(line.Text.Where(char.IsLetterOrDigit).Take(12)).ToLowerInvariant();
            if (key.Length == 0) continue;
            if (!starts.TryGetValue(key, out var at)) starts[key] = at = [];
            at.Add(line.At.TotalSeconds);
        }
        return starts;
    }

    /// <summary>How many seconds two versions' lines are apart (the middle one), or null when too few lines match to tell.</summary>
    internal static double? Apart(Dictionary<string, List<double>> a, Dictionary<string, List<double>> b, double share = 0.3)
    {
        var apart = new List<double>();
        foreach (var (key, at) in a)
            if (b.TryGetValue(key, out var other) && other.Count == at.Count) apart.AddRange(at.Zip(other, (x, y) => Math.Abs(x - y)));
        if (apart.Count < 5 || apart.Count < share * Math.Min(a.Values.Sum(v => v.Count), b.Values.Sum(v => v.Count))) return null;
        apart.Sort();
        return apart[apart.Count / 2];
    }

    internal static readonly System.Text.RegularExpressions.Regex VersionWord = new(
        @"\b(live|remix|acoustic|sped up|speed up|slowed|nightcore|instrumental|karaoke|cover|demo|mashup)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The search also returns live versions, remixes and the like, which are other recordings unless asked for.</summary>
    internal static bool OtherVersion(string asked, string name)
    {
        var wanted = VersionWord.Matches(asked).Select(m => m.Value.ToLowerInvariant()).ToHashSet();
        return !wanted.SetEquals(VersionWord.Matches(name).Select(m => m.Value.ToLowerInvariant()));
    }
}
