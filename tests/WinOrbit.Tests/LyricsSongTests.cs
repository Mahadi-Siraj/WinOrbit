using System.Net;
using System.Net.Http;
using WinOrbit.Core;
using WinOrbit.Services;
using Xunit;
using Recording = WinOrbit.Services.LyricsService.Recording;

namespace WinOrbit.Tests;

/// <summary>One song means one lookup, however its player reports the length and album.</summary>
public class LyricsSongTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    private static Recording Song(long seconds, string album = "Album", string title = "Song") => new(title, "Artist", album, seconds);

    /// <summary>Plays reports into the decision, looking up the moment it is due, and returns when lookups were made and for what.</summary>
    private static List<(double At, Recording Heard)> Play(double until, params (double At, Recording Heard)[] reports)
    {
        var looked = new List<(double, Recording)>();
        LyricsSong? song = null;
        var i = 0;
        for (var tick = 0; tick <= until * 10; tick++)
        {
            var now = S(tick / 10.0);
            while (i < reports.Length && S(reports[i].At) <= now) song = LyricsSong.Hear(song, reports[i++].Heard, now);
            if (song?.Due is not { } due || due > now) continue;
            looked.Add((tick / 10.0, song.Heard));
            song = song.LookedUp();
        }
        return looked;
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 5)]
    [InlineData(6, 6)]
    [InlineData(10, 10)]
    [InlineData(0.5, 30)]
    public void A_stream_whose_length_keeps_growing_is_looked_up_at_most_twice(double every, long by)
    {
        var reports = Enumerable.Range(0, 600).Select(i => (i * every, Song(100 + i * by))).ToArray();
        var looked = Play(600 * every, reports);
        Assert.InRange(looked.Count, 1, by <= LyricsSong.Small || every < 8 ? 1 : 2);
    }

    [Fact]
    public void Two_adverts_before_a_song_do_not_keep_its_words_away() =>
        Assert.Equal(200, Play(120, (0, Song(15)), (15, Song(30)), (45, Song(200)))[^1].Heard.Seconds);

    [Fact]
    public void A_late_album_and_a_length_that_wobbles_or_goes_missing_stay_one_lookup()
    {
        var looked = Play(120, (0, Song(180, "")), (2, Song(181, "Late album")), (5, Song(180, "Late album")), (8, Song(0, "")), (9, Song(182, "Other album")));
        Assert.Single(looked);
    }

    [Fact]
    public void The_first_lookup_waits_for_the_old_length_to_be_corrected()
    {
        var (at, heard) = Assert.Single(Play(60, (0, Song(200, "")), (0.4, Song(260, "")), (0.6, Song(260, "Live"))));
        Assert.Equal(260, heard.Seconds);
        Assert.Equal("Live", heard.Album);
        Assert.InRange(at, 1.2, 1.3);
        // A length that never settles can't hold the words back for long.
        Assert.InRange(Play(4, Enumerable.Range(0, 40).Select(i => (i * 0.1, Song(100 + i * 10))).ToArray())[0].At, 2.9, 3.1);
    }

    [Fact]
    public void Another_title_or_a_settled_different_length_is_looked_up_again()
    {
        Assert.Equal(2, Play(20, (0, Song(180)), (10, Song(180, title: "Next"))).Count);
        var live = Play(60, (0, Song(180)), (20, Song(300)));
        Assert.Equal([180L, 300L], live.Select(l => l.Heard.Seconds));
        Assert.InRange(live[1].At, 28, 28.1);
        // Gone again before it settled: the words were right all along.
        Assert.Single(Play(60, (0, Song(180)), (20, Song(300)), (24, Song(180))));
    }

    [Fact]
    public void A_length_that_arrives_after_the_first_lookup_is_looked_up_once_more()
    {
        var looked = Play(60, (0, Song(0)), (2, Song(300)), (3, Song(300)), (9, Song(301)));
        Assert.Equal([0L, 300L], looked.Select(l => l.Heard.Seconds));
        Assert.InRange(looked[1].At, 2.8, 2.9);
        // In time for the first lookup, or never: one is enough.
        Assert.Equal(300, Assert.Single(Play(60, (0, Song(0)), (0.5, Song(300)))).Heard.Seconds);
        Assert.Single(Play(60, (0, Song(0)), (5, Song(0))));
        // A stream that starts counting late still costs at most two.
        Assert.InRange(Play(300, Enumerable.Range(0, 300).Select(i => ((double)i, Song(i < 3 ? 0 : i))).ToArray()).Count, 1, 2);
    }

    [Fact]
    public void Lengths_that_keep_switching_are_looked_up_a_limited_number_of_times()
    {
        var reports = Enumerable.Range(0, 100).Select(i => (i * 20.0, Song(i % 2 == 0 ? 180 : 300))).ToArray();
        Assert.InRange(Play(2000, reports).Count, 2, LyricsSong.MostLookups);
    }

    // ------------------------------------------------------------------ the service around it

    private sealed class Lyrics : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];
        public string? Words = "words";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Words is not null && request.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") });   // no other versions
            Asked.Add(request.RequestUri!);
            return Words is null ? throw new HttpRequestException("offline") : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"syncedLyrics\":\"[00:01]" + Words + "\"}")
            });
        }
    }

    private readonly PrivacySettings _settings = new() { NetworkAllowed = true, LyricsEnabled = true };
    private readonly Lyrics _web = new();
    private readonly List<(TimeSpan At, TaskCompletionSource Done)> _delays = [];
    private readonly LyricsService _service;
    private TimeSpan _now;

    public LyricsSongTests() => _service = new LyricsService(new NetworkGate(() => _settings, new HttpClient(_web)), () => _settings)
    {
        Clock = () => _now,
        Delay = (wait, token) =>
        {
            var done = new TaskCompletionSource();
            token.Register(() => done.TrySetCanceled(token));
            _delays.Add((_now + wait, done));
            return done.Task;
        }
    };

    private void Pass(double seconds)
    {
        _now += S(seconds);
        foreach (var d in _delays.Where(d => d.At <= _now).ToList()) { _delays.Remove(d); d.Done.TrySetResult(); }
    }

    [Fact]
    public async Task Every_view_shares_the_words_of_a_stream_that_grows_each_second()
    {
        var words = _service.Follow(Song(100));
        Assert.Empty(_web.Asked);
        for (var i = 1; i < 300; i++)
        {
            Pass(1);
            Assert.Same(words, _service.Follow(Song(100 + i)));
            Assert.Same(words, _service.Follow(Song(100 + i), opening: i == 200 && words.IsCompleted));   // the music view opens later
            if (i == 3) await words;
        }
        Assert.Equal("words", Assert.Single((await words)!).Text);
        Assert.Single(_web.Asked);
    }

    [Fact]
    public async Task A_settled_live_version_brings_new_words_and_says_so()
    {
        var studio = _service.Follow(Song(180));
        Pass(1);
        await studio;
        var renewed = 0;
        _service.WordsRenewed += () => ++renewed;
        Assert.Same(studio, _service.Follow(Song(300)));
        Pass(4);
        Assert.Equal(0, renewed);
        Pass(5);
        Assert.Equal(1, renewed);
        var live = _service.Follow(Song(300));
        Assert.NotSame(studio, live);
        await live;
        Assert.Contains("duration=300", _web.Asked.Last().Query);
    }

    [Fact]
    public async Task Words_already_shown_stay_when_a_second_lookup_gets_no_answer()
    {
        var words = _service.Follow(Song(0));
        Pass(1);
        Assert.NotNull(await words);
        var asked = _web.Asked.Count;
        _web.Words = null;                                        // offline for a moment
        _ = _service.Follow(Song(300));
        Pass(1);
        for (var i = 0; i < 100 && _web.Asked.Count == asked; i++) await Task.Delay(10);
        await Task.Delay(50);
        Assert.True(_web.Asked.Count > asked);
        Assert.Equal("words", Assert.Single((await _service.Follow(Song(300)))!).Text);
    }

    [Fact]
    public async Task A_new_song_or_opt_out_ends_the_wait_without_a_request()
    {
        var first = _service.Follow(Song(180));
        var second = _service.Follow(Song(200, title: "Next"));
        Assert.Null(await first);
        _settings.LyricsEnabled = false;
        _service.RefreshAccess();
        Assert.Null(await second);
        Pass(10);
        Assert.Empty(_web.Asked);
        Assert.Null(await _service.Follow(Song(180)));
        _settings.LyricsEnabled = true;
        var again = _service.Follow(Song(180));
        Pass(1);
        Assert.NotNull(await again);
    }

    [Fact]
    public async Task A_failed_lookup_is_tried_again_only_when_a_view_opens()
    {
        _web.Words = null;
        var failed = _service.Follow(Song(180));
        Pass(1);
        Assert.Null(await failed);
        var asked = _web.Asked.Count;
        Assert.Same(failed, _service.Follow(Song(181)));
        Pass(30);
        Assert.Equal(asked, _web.Asked.Count);
        _web.Words = "found";
        var retry = _service.Follow(Song(181), opening: true);
        Pass(1);
        Assert.Equal("found", Assert.Single((await retry)!).Text);
    }
}
