using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <param name="Words">When each word starts, for the files that say so; a last one without text is where the line ends.</param>
public sealed record LyricLine(TimeSpan At, string Text, IReadOnlyList<WordStamp>? Words = null);

public readonly record struct WordStamp(TimeSpan At, string Text);

/// <summary>
/// Optional time-synced lyrics from LRCLIB (free, open, no account or key). Off by default and only active while
/// the network switch is on. Sends the track title, artist, album and length — nothing about the user — and
/// keeps results in memory only. Players that publish no title (some browser videos) get no lookup.
/// </summary>
public sealed class LyricsService
{
    private readonly NetworkGate _net;
    private readonly Func<PrivacySettings> _privacy;
    internal readonly record struct Recording(string Title, string Artist, string Album, long Seconds)
    {
        public static Recording From(string title, string artist, string album, TimeSpan duration) =>
            new(title.Trim(), artist.Trim(), album?.Trim() ?? "", (long)Math.Round(duration.TotalSeconds));
    }

    private readonly OrderedDictionary<Recording, List<LyricLine>?> _cache = new();   // in order, so the first is the oldest
    private readonly Dictionary<Recording, string> _plain = new();
    /// <summary>Words that are the song's, but timed to a recording of another length: shown once the sound says where they go.</summary>
    private readonly Dictionary<Recording, List<LyricLine>> _loose = new();
    private Recording? _current;
    private CancellationTokenSource? _source;
    private Task<List<LyricLine>?>? _pending;
    private Action? _accessChanged;
    internal event Action AccessChanged
    {
        add => _accessChanged += value;
        remove
        {
            _accessChanged -= value;
            if (_accessChanged is null) StopLookup();
        }
    }

    // The song playing now and its words, shared by every island and the music view (all on the UI dispatcher).
    private LyricsSong? _song;
    private Task<List<LyricLine>?>? _words;
    private Recording _looked;
    private CancellationTokenSource? _following;
    private bool _waiting;
    internal Func<TimeSpan> Clock = () => TimeSpan.FromMilliseconds(Environment.TickCount64);
    internal Func<TimeSpan, CancellationToken, Task> Delay = Task.Delay;
    internal static readonly Task<List<LyricLine>?> Nothing = Task.FromResult<List<LyricLine>?>(null);
    /// <summary>Lyrics files the user added. They come first, with no lookup.</summary>
    internal OwnLyrics? Own { get; init; }
    internal void OwnChanged() => WordsRenewed?.Invoke();

    /// <summary>Hears how far the words are off (<see cref="SongEar"/>): the words, the largest shift, the score it needs, the
    /// song's length and who to tell, on this dispatcher. Null where nothing can listen.</summary>
    internal Func<IReadOnlyList<LyricLine>, double, double, double, Action<double>, Action, IDisposable?>? Listen { get; init; }
    internal Func<MusicModeSettings> Settings { get; init; } = static () => NoSettings;
    private static readonly MusicModeSettings NoSettings = new();
    internal Action TimingChanged { get; init; } = () => { };
    private IDisposable? _ear;
    /// <summary>Words without a place yet are being matched to the sound.</summary>
    internal bool Placing { get; private set; }

    /// <summary>
    /// The words with the shift that was heard for them, and the start of the listening when there is none yet. Words
    /// for a recording of another length aren't shown until then. A song moved by hand stays where the user put it.
    /// </summary>
    private List<LyricLine>? InTime(Recording key, List<LyricLine>? lines)
    {
        StopListening();
        var loose = lines is null && _loose.TryGetValue(key, out lines);
        var timing = Settings();
        if (Listen is null || !timing.Listen || lines is not { Count: > 0 } words) return loose ? null : lines;
        string song = MusicModeSettings.SongKey(key.Title, $"{key.Artist}\n{key.Seconds}"), byHand = MusicModeSettings.SongKey(key.Title, key.Artist);
        var print = SongMatch.Print(words);
        if (timing.TimingFor(song, print) is { } known) return known == 0 ? words : SongMatch.Shifted(words, known);
        if (timing.NudgeFor(byHand) != 0) return loose ? null : words;
        IDisposable? ear = null;
        ear = Listen(words, loose ? MusicModeSettings.MostTiming - 5 : 8, loose ? SongMatch.Certain : SongMatch.Likely, key.Seconds, shift =>
        {
            if (ear is null || !ReferenceEquals(_ear, ear)) return;   // another song is on
            StopListening();
            if (Settings().NudgeFor(byHand) != 0) return;
            Settings().SetTiming(song, print, shift);
            TimingChanged();
            if (shift == 0 && !loose) return;   // they were right
            _words = Task.FromResult<List<LyricLine>?>(shift == 0 ? words : SongMatch.Shifted(words, shift));
            WordsRenewed?.Invoke();
        }, () =>
        {
            if (ear is null || !ReferenceEquals(_ear, ear)) return;
            var placing = Placing;
            StopListening();
            if (placing) WordsRenewed?.Invoke();   // nobody should go on reading that it is being worked on
        });
        _ear = ear;
        Placing = loose && ear is not null;
        return loose ? null : words;
    }

    private void StopListening()
    {
        _ear?.Dispose();
        _ear = null;
        Placing = false;
    }
    /// <summary>The same song turned out to be another recording, so <see cref="Follow"/> now has newer words for it.</summary>
    internal event Action? WordsRenewed;

    /// <summary>
    /// The words for what the player reports now: the same task for as long as it is the same song, whatever happens
    /// to its length or album meanwhile (<see cref="LyricsSong"/> decides). A view that is <paramref name="opening"/>
    /// gives a lookup that failed another try.
    /// </summary>
    internal Task<List<LyricLine>?> Follow(Recording? heard, bool opening = false)
    {
        if (heard is { Title.Length: > 0 } song && Own?.For(song.Title, song.Artist) is { } own) { StopLookup(); return own; }
        if (!Enabled || heard is not { Title.Length: > 0 } now) { StopLookup(); return Nothing; }
        if (opening && _words is { IsCompleted: true } && !_cache.ContainsKey(_looked)) StopLookup();
        var fresh = _song is null || !LyricsSong.Same(_song.Heard, now);
        if (fresh) StopLookup();
        _song = LyricsSong.Hear(_song, now, Clock());
        if (fresh)
        {
            _following = new CancellationTokenSource();
            _words = FirstLookAsync(_following.Token);
        }
        else if (_song.Other is not null && _song.Heard != _looked && _cache.TryGetValue(_song.Heard, out var kept))
        {
            // Back from an advert in the middle: its words are still here, and it costs no lookup.
            _looked = _song.Heard;
            _song = _song with { Length = _looked.Seconds, Other = null };
            _words = Task.FromResult(InTime(_looked, kept));
        }
        else if (!_waiting && _song.Due is not null) _ = LookAgainAsync(_following!.Token);
        return _words!;
    }

    internal enum Others { None, Found, Timing, First, NoAnswer, Gone }

    /// <summary>
    /// The words shown are the wrong ones: look for others and remember these for the song. After the last one it starts
    /// over with the first. Nothing changes, here or in the settings, unless the answer is Found, Timing (the same words
    /// at other times) or First.
    /// </summary>
    internal async Task<Others> TryOthersAsync()
    {
        if (_song is null || !LyricsSong.Same(_song.Heard, _looked) || !_cache.TryGetValue(_looked, out var timed)) return Others.Gone;
        var (key, following, song) = (_looked, _following!, SongOf(_looked));
        var old = timed ?? _loose.GetValueOrDefault(key);
        _plain.TryGetValue(key, out var text);
        if (old is null && text is null) return Others.Gone;
        CancelRequest();
        var token = following.Token;
        var refused = Settings().RefusedFor(song).ToHashSet();
        var others = refused.Count > 0;
        refused.Add(old is null ? SongMatch.Print(text!) : SongMatch.PrintWithWords(old));
        var found = await LookupAsync(key, refused, old, token);
        var answer = Others.Found;
        if (found is { Nothing: true } && others)
        {
            refused.Clear();
            found = await LookupAsync(key, refused, null, token);
            answer = Others.First;
        }
        // Another song, a hidden one or a switch turned off meanwhile ends what was being followed.
        if (!ReferenceEquals(following, _following) || key != _looked) return Others.Gone;
        if (found is not { Whole: true }) return Others.NoAnswer;
        if (found.Nothing) return Others.None;
        if (answer is Others.Found && old is not null && found.Timed is not null && Apart(Starts(old), Starts(found.Timed), 0.8) is not null) answer = Others.Timing;
        Settings().Refuse(song, false, refused);
        Settings().SetNudge(song, 0);   // that was for the other words
        ForgetSong(song);
        Keep(key, found);
        TimingChanged();
        _words = Task.FromResult(InTime(key, found.Timed));
        WordsRenewed?.Invoke();
        return answer;
    }

    /// <summary>Whether this song is without words because they were turned down, so that they can be brought back.</summary>
    internal bool TurnedDown(string title, string artist)
    {
        var song = MusicModeSettings.SongKey(title, artist);
        return Settings().Hides(song) || Settings().RefusedFor(song).Count > 0 && _song is not null && SongOf(_looked) == song && _cache.TryGetValue(_looked, out var lines)
            && lines is null && !_loose.ContainsKey(_looked) && !_plain.ContainsKey(_looked);
    }

    /// <summary>Turn the words off for a song, or on again. No lookup is made for it while they are off.</summary>
    internal void Hide(string title, string artist, bool hide)
    {
        var (song, settings) = (MusicModeSettings.SongKey(title, artist), Settings());
        // On again without having been off: every version was turned down, so all of them may come back.
        settings.Refuse(song, hide, hide || settings.Hides(song) ? settings.RefusedFor(song) : []);
        ForgetSong(song);
        TimingChanged();
        StopLookup();
        WordsRenewed?.Invoke();
    }

    private static string SongOf(Recording key) => MusicModeSettings.SongKey(key.Title, key.Artist);
    private void ForgetSong(string song) { foreach (var key in _cache.Keys.Where(k => SongOf(k) == song).ToList()) Forget(key); }
    private void Forget(Recording key) { _cache.Remove(key); _plain.Remove(key); _loose.Remove(key); }

    /// <summary>What a lookup brought: words in time, words of another length (with or without a place yet), words without times.</summary>
    /// <param name="Whole">False when it was cut short: the words can be shown, but the next look asks again.</param>
    private sealed record Answer(List<LyricLine>? Timed, List<LyricLine>? Loose, string? Plain, bool Whole = true)
    {
        public bool Nothing => Whole && Timed is null && Loose is null && Plain is null;
    }

    private void Keep(Recording key, Answer answer)
    {
        _cache[key] = answer.Timed;
        if (answer.Loose is not null) _loose[key] = answer.Loose;
        if (answer.Plain is not null) _plain[key] = answer.Plain;
        if (_cache.Count > 200) Forget(_cache.Keys.First());
    }

    /// <summary>The words without timings for the song being followed, when it has no synced ones.</summary>
    internal string? Plain => _song is null ? null : PlainFor(_looked.Title, _looked.Artist, _looked.Album, TimeSpan.FromSeconds(_looked.Seconds));

    private async Task<List<LyricLine>?> FirstLookAsync(CancellationToken token)
    {
        try { if (!_cache.ContainsKey(_song!.Heard)) await DueAsync(token); }
        catch (OperationCanceledException) { return null; }
        var heard = _song!.Heard;
        var lines = await Look();
        return token.IsCancellationRequested ? lines : InTime(heard, lines);
    }

    private async Task LookAgainAsync(CancellationToken token)
    {
        try { if (!await DueAsync(token)) return; }
        catch (OperationCanceledException) { return; }
        _song = _song!.LookedUp();
        var heard = _song.Heard;
        var again = GetAsync(heard);
        var lines = await again;
        // No answer (offline, too slow): the words already found stay.
        if (token.IsCancellationRequested || !_cache.ContainsKey(heard)) return;
        _looked = heard;
        _words = Task.FromResult(InTime(heard, lines));
        WordsRenewed?.Invoke();
    }

    private Task<List<LyricLine>?> Look()
    {
        _song = _song!.LookedUp();
        _looked = _song.Heard;
        return GetAsync(_looked);
    }

    /// <summary>Waits until a lookup is due; false when it no longer is. Reports that arrive meanwhile move the moment.</summary>
    private async Task<bool> DueAsync(CancellationToken token)
    {
        _waiting = true;
        while (_song!.Due is { } due)
        {
            var wait = due - Clock();
            if (wait <= TimeSpan.Zero) { _waiting = false; return true; }
            await Delay(wait, token);
            token.ThrowIfCancellationRequested();
        }
        _waiting = false;
        return false;
    }

    internal void StopLookup()
    {
        CancelRequest();
        StopListening();
        var old = _following;
        _following = null;
        _song = null;
        _words = null;
        _waiting = false;
        old?.Cancel();
        old?.Dispose();
    }

    private void CancelRequest()
    {
        var old = _source;
        _current = null;
        _source = null;
        _pending = null;
        old?.Cancel();
        old?.Dispose();
    }

    internal void RefreshAccess(bool reset = false)
    {
        if (!Settings().Listen) StopListening();
        if (reset || !Enabled)
        {
            StopLookup();
            _cache.Clear();
            _plain.Clear();
            _loose.Clear();
        }
        _accessChanged?.Invoke();
    }

    public LyricsService(NetworkGate net, Func<PrivacySettings> privacy) { _net = net; _privacy = privacy; }

    public bool Enabled => _privacy().NetworkAllowed && _privacy().LyricsEnabled;

    /// <summary>Synced lines for a track, or null when lyrics are off, unknown or not time-synced.</summary>
    /// <remarks>
    /// Players often publish messy names — "Artist - Song (Official Video) [4K]" from a YouTube channel called
    /// "ArtistVEVO". The name is cleaned first (<see cref="Queries"/>); at most three requests are made per track:
    /// one exact lookup and up to two searches (one when the exact lookup found timed words, to check them against others).
    /// </remarks>
    public Task<List<LyricLine>?> GetAsync(string title, string artist, string album, TimeSpan duration) =>
        GetAsync(Recording.From(title, artist, album, duration));

    private Task<List<LyricLine>?> GetAsync(Recording key)
    {
        if (!Enabled || key.Title.Length == 0)
        {
            CancelRequest();
            return Nothing;
        }
        if (_current == key && _pending is { IsCompleted: false }) return _pending;
        CancelRequest();
        if (_cache.TryGetValue(key, out var cached)) return Task.FromResult(cached);
        var song = SongOf(key);
        if (Settings().Hides(song)) return Task.FromResult(_cache[key] = null);
        _current = key;
        _source = new CancellationTokenSource();
        return _pending = Kept(LookupAsync(key, Settings().RefusedFor(song).ToHashSet(), null, _source.Token));

        async Task<List<LyricLine>?> Kept(Task<Answer?> lookup)
        {
            var answer = await lookup;
            if (answer is { Whole: true }) Keep(key, answer);
            return answer?.Timed;
        }
    }

    /// <summary>Asks the site. It changes nothing but <paramref name="refused"/>, which gets the copies of <paramref name="unlike"/> it meets.</summary>
    private async Task<Answer?> LookupAsync(Recording key, HashSet<uint> refused, List<LyricLine>? unlike, CancellationToken token)
    {
        var (title, artist, album, seconds) = key;
        // Words the user didn't want for this song, and copies of them a moment earlier or later.
        bool Refused(List<LyricLine> lines)
        {
            var print = SongMatch.PrintWithWords(lines);
            if (refused.Contains(print)) return true;
            if (unlike is null || Math.Min(lines.Count, unlike.Count) < 0.9 * Math.Max(lines.Count, unlike.Count) || Apart(Starts(unlike), Starts(lines), 0.9) is not < 0.3) return false;
            return refused.Add(print);
        }
        string? Kept(string? text) => text is null || refused.Contains(SongMatch.Print(text)) ? null : text;
        var queries = Queries(title, artist);
        if (queries.Count == 0) return null;
        string? plain = null;
        var plainFound = new List<(double Duration, string Text)>();
        // Every version found: people time these files by hand, and some are a second out or belong to a video.
        var found = new List<(double Duration, List<LyricLine> Lines)>();
        bool exact = false, unsure = false;
        try
        {
            var (t0, a0) = queries[0];
            var q = $"track_name={Uri.EscapeDataString(t0)}&artist_name={Uri.EscapeDataString(a0)}";
            // The album only helps when the name came through untouched (a music app, not a video page).
            if (!string.IsNullOrWhiteSpace(album) && t0 == title.Trim()) q += "&album_name=" + Uri.EscapeDataString(album);
            if (seconds > 0) q += "&duration=" + seconds;
            try
            {
                using var doc = JsonDocument.Parse(await _net.GetStringAsync("https://lrclib.net/api/get?" + q, "Lyrics: look up track", token));
                var synced = FromRecord(doc.RootElement);
                if (synced is not null && Refused(synced)) { }
                else if (synced is { } lines) { found.Add((LengthOf(doc.RootElement) is > 0 and var d ? d : seconds, lines)); exact = true; }
                if (synced is null || exact) plain = Kept(PlainOf(doc.RootElement));
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { }   // no exact match: the search below may have it
            catch (HttpRequestException ex) { unsure = true; Log.Warn("Lyrics: the exact lookup failed: " + (ex.StatusCode?.ToString() ?? "no connection")); }
            foreach (var (t, a) in queries.Take(exact ? 1 : 2))
            {
                if (!Enabled || token.IsCancellationRequested) return null;
                var s = $"track_name={Uri.EscapeDataString(t)}&artist_name={Uri.EscapeDataString(a)}";
                // With words in hand the search only makes them better, so they don't wait long for it.
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(token);
                if (exact) patience.CancelAfter(TimeSpan.FromSeconds(4));
                using var doc = JsonDocument.Parse(await _net.GetStringAsync("https://lrclib.net/api/search?" + s, "Lyrics: search track", patience.Token));
                var others = new List<(double Duration, List<LyricLine> Lines)>();
                foreach (var r in doc.RootElement.EnumerateArray())
                {
                    if (FromRecord(r) is not { } lines) { if (Kept(PlainOf(r)) is { } words) plainFound.Add((LengthOf(r), words)); }
                    else if (Refused(lines)) continue;
                    else if (OtherVersion(t, NameOf(r))) others.Add((LengthOf(r), lines));
                    else if (exact && Apart(Starts(found[0].Lines), Starts(lines), 0.5) is null) continue;   // another song, or another language
                    else found.Add((LengthOf(r), lines));
                }
                if (Best(found, seconds, exact) < 0) found.AddRange(others);
                if (Best(found, seconds, exact) >= 0) break;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return Enabled && exact ? new(found[0].Lines, null, null, false) : null; }
        catch (Exception ex)
        {
            Log.Warn("Lyrics lookup failed: " + ex.GetType().Name);
            if (Best(found, seconds, exact) < 0 && plain is null && plainFound.Count == 0) return null;
        }
        var result = Best(found, seconds, exact) is >= 0 and var best ? found[best].Lines : null;
        if (!Enabled || token.IsCancellationRequested) return null;
        if (result is null && plain is null && Pick(plainFound.Select(f => f.Duration).ToList(), seconds) is >= 0 and var pi) plain = plainFound[pi].Text;
        var loose = result is null && Loose(found, seconds) is >= 0 and var near ? found[near].Lines : null;
        if (loose is not null) plain ??= string.Join('\n', loose.Select(l => l.Text));
        return new(result, loose, result is null ? plain : null, Whole: !unsure || result is not null || loose is not null || plain is not null);   // "none" only counts from a site that answered
    }

    /// <summary>
    /// The words without timings, for songs whose lyrics aren't time-synced (only after <see cref="GetAsync"/> found
    /// no synced ones; it never makes a request of its own).
    /// </summary>
    public string? PlainFor(string title, string artist, string album, TimeSpan duration) =>
        Enabled && _plain.TryGetValue(Recording.From(title, artist, album, duration), out var text) ? text : null;

    private static string? PlainOf(JsonElement r) =>
        r.TryGetProperty("plainLyrics", out var p) && p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } s ? s.Trim() : null;

    private static readonly System.Text.RegularExpressions.Regex Noise = new(
        @"\s*[\(\[【]([^\)\]】]*\b(official|video|audio|lyrics?|visuali[sz]er|hd|hq|4k|8k|1080p|720p|mv|m/v|remaster(ed)?|explicit|clean|colou?r coded|full song|music video|performance video)\b[^\)\]】]*)[\)\]】]",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex Featuring = new(
        @"\s*(?:[\(\[]\s*(?:feat\.?|ft\.?|featuring)\s[^\)\]]*[\)\]]|\s(?:feat\.?|ft\.?|featuring)\s.*$)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex RemasterTail = new(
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
    private static string Short(string name) => name.Trim() is { Length: > 300 } longer ? longer[..300] : name.Trim();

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

    private static bool LooksLikeChannel(string artist) =>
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
    private static Dictionary<string, List<double>> Starts(List<LyricLine> lines)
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
    private static double? Apart(Dictionary<string, List<double>> a, Dictionary<string, List<double>> b, double share = 0.3)
    {
        var apart = new List<double>();
        foreach (var (key, at) in a)
            if (b.TryGetValue(key, out var other) && other.Count == at.Count) apart.AddRange(at.Zip(other, (x, y) => Math.Abs(x - y)));
        if (apart.Count < 5 || apart.Count < share * Math.Min(a.Values.Sum(v => v.Count), b.Values.Sum(v => v.Count))) return null;
        apart.Sort();
        return apart[apart.Count / 2];
    }

    private static readonly System.Text.RegularExpressions.Regex VersionWord = new(
        @"\b(live|remix|acoustic|sped up|speed up|slowed|nightcore|instrumental|karaoke|cover|demo|mashup)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The search also returns live versions, remixes and the like, which are other recordings unless asked for.</summary>
    internal static bool OtherVersion(string asked, string name)
    {
        var wanted = VersionWord.Matches(asked).Select(m => m.Value.ToLowerInvariant()).ToHashSet();
        return !wanted.SetEquals(VersionWord.Matches(name).Select(m => m.Value.ToLowerInvariant()));
    }

    private static double LengthOf(JsonElement r) => r.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0;
    private static string NameOf(JsonElement r) => r.Text("trackName") ?? "";

    private static List<LyricLine>? FromRecord(JsonElement r)
        => r.TryGetProperty("syncedLyrics", out var s) && s.ValueKind == JsonValueKind.String ? Parse(s.GetString() ?? "") : null;

    /// <summary>
    /// Parse LRC text: "[mm:ss.xx] words", several time tags per line allowed. "Enhanced" files also have a time before
    /// every word or syllable, "&lt;00:19.25&gt;no &lt;00:19.53&gt;strangers", which is kept. Other metadata is ignored.
    /// </summary>
    /// <remarks>Anyone can publish lyrics, and one short line with thousands of times in front would fill the memory: hence the limits.</remarks>
    internal static List<LyricLine>? Parse(string lrc)
    {
        const int mostText = 1 << 20, mostLines = 5000, mostTimes = 100, mostLetters = 500_000;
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
    private static TimeSpan? Time(string tag)
    {
        var colon = tag.IndexOf(':');
        return colon > 0 && int.TryParse(tag[..colon], NumberStyles.Integer, CultureInfo.InvariantCulture, out var min)
            && double.TryParse(tag[(colon + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var sec)
            && min >= 0 && sec is >= 0 and < 60 && min < int.MaxValue / 60000
            ? TimeSpan.FromMinutes(min) + TimeSpan.FromSeconds(sec) : null;
    }

    /// <summary>A time in front of a word: &lt;00:19.25&gt;, or [00:19.25] in some karaoke files.</summary>
    private static readonly System.Text.RegularExpressions.Regex WordTime = new(@"<(\d+:\d+(?:[.:]\d+)?)>|\[(\d+:\d+(?:[.:]\d+)?)\]");

    /// <summary>A time in square brackets after some words, which only karaoke files have.</summary>
    private static readonly System.Text.RegularExpressions.Regex SquareWordTime = new(@"^(?:[^\S\n]*\[\d+:\d+[^\]\n]*\])+[^\S\n]*[^\s\[][^\n\[]*\[\d+:\d+(?:[.:]\d+)?\]", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.NonBacktracking);

    /// <summary>A line's text without its word times, and the word times when they make sense for a line starting at <paramref name="at"/>.</summary>
    private static (string Text, List<WordStamp>? Words) Words(string line, TimeSpan at)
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
