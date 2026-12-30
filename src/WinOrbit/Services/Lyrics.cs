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
        if (answer is Others.Found && old is not null && found.Timed is not null && LyricMatch.Apart(LyricMatch.Starts(old), LyricMatch.Starts(found.Timed), 0.8) is not null) answer = Others.Timing;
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
    internal string? Plain => _song is not null && Enabled && _plain.TryGetValue(_looked, out var text) ? text : null;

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
        var lines = await GetAsync(heard);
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
        // Turned on during a song: its words are lined up now, not from the next one.
        else if (Settings().Listen && _ear is null && _words is { IsCompleted: true } && _cache.TryGetValue(_looked, out var kept))
            _words = Task.FromResult(InTime(_looked, kept));
        _accessChanged?.Invoke();
    }

    public LyricsService(NetworkGate net, Func<PrivacySettings> privacy) { _net = net; _privacy = privacy; }

    public bool Enabled => _privacy().NetworkAllowed && _privacy().LyricsEnabled;

    /// <summary>Synced lines for a track, or null when lyrics are off, unknown or not time-synced.</summary>
    /// <remarks>
    /// Players often publish messy names — "Artist - Song (Official Video) [4K]" from a YouTube channel called
    /// "ArtistVEVO". The name is cleaned first (<see cref="LyricMatch.Queries"/>); at most three requests are made per track:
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
            if (unlike is null || Math.Min(lines.Count, unlike.Count) < 0.9 * Math.Max(lines.Count, unlike.Count) || LyricMatch.Apart(LyricMatch.Starts(unlike), LyricMatch.Starts(lines), 0.9) is not < 0.3) return false;
            return refused.Add(print);
        }
        string? Kept(string? text) => text is null || refused.Contains(SongMatch.Print(text)) ? null : text;
        var queries = LyricMatch.Queries(title, artist);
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
                    else if (LyricMatch.OtherVersion(t, NameOf(r))) others.Add((LengthOf(r), lines));
                    else if (exact && LyricMatch.Apart(LyricMatch.Starts(found[0].Lines), LyricMatch.Starts(lines), 0.5) is null) continue;   // another song, or another language
                    else found.Add((LengthOf(r), lines));
                }
                if (LyricMatch.Best(found, seconds, exact) < 0) found.AddRange(others);
                if (LyricMatch.Best(found, seconds, exact) >= 0) break;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return Enabled && exact ? new(found[0].Lines, null, null, false) : null; }
        catch (Exception ex)
        {
            Log.Warn("Lyrics lookup failed: " + ex.GetType().Name);
            if (LyricMatch.Best(found, seconds, exact) < 0 && plain is null && plainFound.Count == 0) return null;
        }
        var result = LyricMatch.Best(found, seconds, exact) is >= 0 and var best ? found[best].Lines : null;
        if (!Enabled || token.IsCancellationRequested) return null;
        if (result is null && plain is null && LyricMatch.Pick(plainFound.Select(f => f.Duration).ToList(), seconds) is >= 0 and var pi) plain = plainFound[pi].Text;
        var loose = result is null && LyricMatch.Loose(found, seconds) is >= 0 and var near ? found[near].Lines : null;
        if (loose is not null) plain ??= string.Join('\n', loose.Select(l => l.Text));
        return new(result, loose, result is null ? plain : null, Whole: !unsure || result is not null || loose is not null || plain is not null);   // "none" only counts from a site that answered
    }

    /// <summary>
    /// The words without timings, for songs whose lyrics aren't time-synced (only after <see cref="GetAsync"/> found
    /// no synced ones; it never makes a request of its own).
    /// </summary>
    internal string? PlainFor(string title, string artist, string album, TimeSpan duration) =>
        Enabled && _plain.TryGetValue(Recording.From(title, artist, album, duration), out var text) ? text : null;

    private static string? PlainOf(JsonElement r) =>
        r.TryGetProperty("plainLyrics", out var p) && p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } s ? s.Trim() : null;

    private static double LengthOf(JsonElement r) => r.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0;
    private static string NameOf(JsonElement r) => r.Text("trackName") ?? "";

    private static List<LyricLine>? FromRecord(JsonElement r)
        => r.TryGetProperty("syncedLyrics", out var s) && s.ValueKind == JsonValueKind.String ? LyricFile.Parse(s.GetString() ?? "") : null;
}
