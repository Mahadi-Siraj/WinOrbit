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
