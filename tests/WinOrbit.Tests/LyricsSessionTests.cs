using System.Net;
using System.Net.Http;
using WinOrbit.Core;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class LyricsSessionTests
{
    private sealed class Responses : HttpMessageHandler
    {
        public List<(TaskCompletionSource<HttpResponseMessage> Reply, CancellationToken Token)> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            // The search that compares versions finds nothing here.
            if (request.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") });
            var source = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            Calls.Add((source, token));
            return source.Task; // Deliberately finish even after cancellation.
        }

        public void Reply(int i, string line) => Calls[i].Reply.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"syncedLyrics\":\"[00:01]" + line + "\"}")
        });
    }

    private readonly PrivacySettings _settings = new() { NetworkAllowed = true, LyricsEnabled = true };
    private static readonly TimeSpan Duration = TimeSpan.FromMinutes(3);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Opt_out_cancels_pending_request_and_reenable_cannot_reuse_it(bool master)
    {
        var fake = new Responses();
        using var client = new HttpClient(fake);
        var service = new LyricsService(new NetworkGate(() => _settings, client), () => _settings);
        var old = service.GetAsync("Song", "Artist", "Album", Duration);
        if (master) _settings.NetworkAllowed = false;
        else _settings.LyricsEnabled = false;
        service.RefreshAccess();
        Assert.True(fake.Calls[0].Token.IsCancellationRequested);
        Assert.Null(await service.GetAsync("Song", "Artist", "Album", Duration));
        _settings.NetworkAllowed = _settings.LyricsEnabled = true;
        service.RefreshAccess();
        var fresh = service.GetAsync("Song", "Artist", "Album", Duration);
        fake.Reply(1, "new");
        var result = await fresh;
        fake.Reply(0, "old");
        Assert.Null(await old);
        Assert.Equal("new", Assert.Single(result!).Text);
        Assert.Same(result, await service.GetAsync("Song", "Artist", "Album", Duration));
        Assert.Equal(2, fake.Calls.Count);
    }

    [Fact]
    public async Task The_newest_song_stays_remembered_after_hundreds()
    {
        var fake = new Responses();
        using var client = new HttpClient(fake);
        var service = new LyricsService(new NetworkGate(() => _settings, client), () => _settings);
        for (var i = 0; i < 205; i++)
        {
            var ask = service.GetAsync("Song " + i, "Artist", "Album", Duration);
            fake.Reply(i, "line");
            await ask;
        }
        await service.GetAsync("Song 203", "Artist", "Album", Duration);
        Assert.Equal(205, fake.Calls.Count);
    }

    [Fact]
    public async Task Shared_lookup_distinguishes_album_duration_and_return_to_first_track()
    {
        var fake = new Responses();
        using var client = new HttpClient(fake);
        var service = new LyricsService(new NetworkGate(() => _settings, client), () => _settings);
        Task<List<LyricLine>?> Ask(string album, int seconds = 180) =>
            service.GetAsync("Song", "Artist", album, TimeSpan.FromSeconds(seconds));
        var a = Ask("First");
        Assert.Same(a, Ask("First"));
        var b = Ask("Second");
        var back = Ask("First");
        Assert.Equal(3, fake.Calls.Count);
        fake.Reply(2, "current");
        Assert.Equal("current", Assert.Single((await back)!).Text);
        fake.Reply(0, "late");
        fake.Reply(1, "other");
        Assert.Null(await a);
        Assert.Null(await b);
        var different = Ask("First", 200);
        fake.Reply(3, "longer");
        Assert.Equal("longer", Assert.Single((await different)!).Text);
        Assert.Equal("current", Assert.Single((await Ask("First"))!).Text);
        _settings.LyricsEnabled = false;
        service.RefreshAccess();
        _settings.LyricsEnabled = true;
        service.RefreshAccess();
        var uncached = Ask("First");
        fake.Reply(4, "after clearing");
        Assert.Equal("after clearing", Assert.Single((await uncached)!).Text);
    }

    [Fact]
    public void Invalid_timestamps_do_not_discard_later_lines()
    {
        var lines = LyricsService.Parse("[00:NaN]bad\n[00:1e300]bad\n[-1:22]bad\n[00:60]bad\n[01:04.5]valid");
        Assert.Equal(new LyricLine(TimeSpan.FromSeconds(64.5), "valid"), Assert.Single(lines!));
    }

    private sealed class Versions(string get, Func<string>? search) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Asked.Add(request.RequestUri!.AbsolutePath);
            var exact = request.RequestUri.AbsolutePath.EndsWith("/get", StringComparison.Ordinal);
            if (!exact && search is null) throw new HttpRequestException("busy");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(exact ? get : search!()) });
        }
    }

    private static string Version(double length, double late, string name = "Song", int lines = 8) =>
        "{\"trackName\":\"" + name + "\",\"duration\":" + length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"syncedLyrics\":\""
        + string.Join("\\n", Enumerable.Range(0, lines).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[00:{10 + i * 4 + late:00.00}]line number {(char)('a' + i)}"))) + "\"}";

    private async Task<(double First, List<string> Asked)> Found(string get, Func<string>? search, int seconds = 180)
    {
        var web = new Versions(get, search);
        using var client = new HttpClient(web);
        var service = new LyricsService(new NetworkGate(() => _settings, client), () => _settings);
        var lines = await service.GetAsync("Song", "Artist", "", TimeSpan.FromSeconds(seconds));
        return (lines![0].At.TotalSeconds, web.Asked);
    }

    [Fact]
    public async Task Versions_that_agree_beat_a_first_match_that_runs_ahead()
    {
        var early = Version(180, -0.8);
        var (first, asked) = await Found(early, () => $"[{early},{Version(180, 0)},{Version(181, 0.1)},{Version(179, 0.05)}]");
        Assert.InRange(first, 10, 10.1);
        Assert.Equal(["/api/get", "/api/search"], asked);
    }

    [Fact]
    public async Task Copies_of_one_file_are_one_opinion()
    {
        var copy = Version(180, -0.8);
        var (first, _) = await Found(copy, () => $"[{copy},{copy},{copy},{Version(180, 0)},{Version(180, 0.1)}]");
        Assert.InRange(first, 10, 10.1);
    }

    [Fact]
    public async Task Other_recordings_have_no_say()
    {
        // Another length (a video with an intro) and a live version, however many agree.
        var (first, _) = await Found(Version(180, 0), () => $"[{Version(200, 5)},{Version(200, 5.1)},{Version(180, 3, "Song (Live)")},{Version(180, 3.1, "Song - Live")}]");
        Assert.Equal(10, first, 3);
    }

    [Fact]
    public async Task The_first_match_stays_when_the_search_fails_or_disagrees_one_to_one()
    {
        Assert.Equal(10, (await Found(Version(180, 0), null)).First, 3);
        Assert.Equal(10, (await Found(Version(180, 0), () => "not json")).First, 3);
        Assert.Equal(10, (await Found(Version(180, 0), () => $"[{Version(180, 2)}]")).First, 3);
    }

    private static string Words(string json, string words) => json.Replace("line number", words, StringComparison.Ordinal);

    [Fact]
    public async Task Other_words_never_replace_the_first_match()
    {
        // Another language, however many agree, and an unrelated song whose length fits better.
        var japanese = $"[{Words(Version(180, 1), "kotoba")},{Words(Version(180, 1.1), "kotoba")},{Words(Version(180, 1.05), "kotoba")}]";
        Assert.Equal(10, (await Found(Version(180, 0), () => japanese)).First, 3);
        Assert.Equal(10, (await Found(Version(181.9, 0), () => $"[{Words(Version(180, 3), "part two")}]")).First, 3);
        // The same words with a better length, but nobody to agree with it.
        Assert.Equal(10, (await Found(Version(181.9, 0), () => $"[{Version(180, 3)}]")).First, 3);
    }

    [Fact]
    public async Task A_copy_with_an_empty_last_line_is_still_a_copy()
    {
        var early = Version(180, -0.8);
        var copy = early.Replace("\"}", "\\n[03:00.00]\"}", StringComparison.Ordinal);
        Assert.NotEqual(early, copy);
        Assert.InRange((await Found(early, () => $"[{copy},{Version(180, 0)},{Version(180, 0.1)}]")).First, 10, 10.1);
    }

    [Fact]
    public async Task A_search_that_fails_is_tried_again_later()
    {
        var web = new Failing();
        using var client = new HttpClient(web);
        var service = new LyricsService(new NetworkGate(() => _settings, client), () => _settings);
        Assert.Null(await service.GetAsync("Artist - Song", "Channel", "", TimeSpan.FromSeconds(180)));
        var before = web.Calls;
        Assert.Equal(3, before);
        Assert.Null(await service.GetAsync("Artist - Song", "Channel", "", TimeSpan.FromSeconds(180)));
        Assert.True(web.Calls > before);
    }

    /// <summary>No exact match, versions of another length only, and then the site is busy.</summary>
    private sealed class Failing : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => (Calls++ % 3) switch
        {
            0 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)),
            1 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"[{Version(200, 0)}]") }),
            _ => throw new HttpRequestException("busy"),
        };
    }

    [Fact]
    public async Task Words_in_hand_survive_a_newer_lookup()
    {
        var web = new Stuck();
        using var client = new HttpClient(web);
        var service = new LyricsService(new NetworkGate(() => _settings, client), () => _settings);
        var first = service.GetAsync("Song", "Artist", "", TimeSpan.Zero);
        await web.Searching.Task.WaitAsync(TimeSpan.FromSeconds(5));
        _ = service.GetAsync("Song", "Artist", "", TimeSpan.FromSeconds(180));
        Assert.Equal(8, (await first.WaitAsync(TimeSpan.FromSeconds(5)))!.Count);
    }

    private sealed class Stuck : HttpMessageHandler
    {
        public TaskCompletionSource Searching { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/get", StringComparison.Ordinal)) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Version(180, 0)) };
            Searching.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        }
    }

    [Fact]
    public void Word_times_are_worth_more_than_a_tenth_of_a_second()
    {
        static List<LyricLine> Lines(double at, bool worded) => "a b c d e f".Split(' ').Select((w, i) =>
            new LyricLine(TimeSpan.FromSeconds(at + i * 3), w) { Words = worded ? [new(TimeSpan.FromSeconds(at + i * 3), w)] : null }).ToList();
        Assert.Equal(0, LyricsService.Best([(180, Lines(0, true)), (180, Lines(0.1, false)), (180, Lines(0.2, false))], 180, true));
        Assert.Equal(1, LyricsService.Best([(180, Lines(0, true)), (180, Lines(0.8, false)), (180, Lines(0.9, false))], 180, true));   // too far off
    }

    [Fact]
    public async Task A_live_version_is_used_when_there_is_nothing_else() =>
        Assert.Equal(13, (await Found("{}", () => $"[{Version(180, 3, "Song (Live)")}]")).First, 3);

    [Theory]
    [InlineData("Song", "Song (Live at Wembley)", true)]
    [InlineData("Song (Live)", "Song - live", false)]
    [InlineData("Song", "Song (Album Version)", false)]
    [InlineData("Alive", "Alive", false)]
    [InlineData("Song", "", false)]
    public void Live_and_remixed_versions_are_told_apart(string asked, string name, bool other) => Assert.Equal(other, LyricsService.OtherVersion(asked, name));

    [Fact]
    public void Versions_without_enough_in_common_are_not_compared()
    {
        static List<LyricLine> Lines(string words, double at) => words.Split(' ').Select((w, i) => new LyricLine(TimeSpan.FromSeconds(at + i * 3), w)).ToList();
        Assert.Equal(-1, LyricsService.Best([], 180));
        Assert.Equal(-1, LyricsService.Best([(250, Lines("a b c d e f", 0))], 180));
        Assert.Equal(1, LyricsService.Best([(183, Lines("a b c d e f", 0)), (180, Lines("u v w x y z", 0))], 180));   // the closer length
        Assert.Equal(0, LyricsService.Best([(0, Lines("a b c d e f", 0)), (250, Lines("a b c d e f", 0))], 180));     // no length: a last resort
        Assert.Equal(1, LyricsService.Best([(180, Lines("a b c d e f", 0)), (170, Lines("a b c d e f", 1)), (175, Lines("a b c d e f", 1.1))], 0));
    }

    private sealed class PlainResponses : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.AbsolutePath.EndsWith("/get", StringComparison.Ordinal)
                    ? """{"plainLyrics":"Words"}""" : "[]")
            });
    }

    [Fact]
    public async Task Plain_words_are_scoped_to_the_recording_and_cleared_on_opt_out()
    {
        using var client = new HttpClient(new PlainResponses());
        var service = new LyricsService(new NetworkGate(() => _settings, client), () => _settings);
        Assert.Null(await service.GetAsync("Song", "Artist", "Live", Duration));
        Assert.Equal("Words", service.PlainFor("Song", "Artist", "Live", Duration));
        Assert.Null(service.PlainFor("Song", "Artist", "Studio", Duration));
        _settings.LyricsEnabled = false;
        service.RefreshAccess();
        _settings.LyricsEnabled = true;
        Assert.Null(service.PlainFor("Song", "Artist", "Live", Duration));
    }
}
