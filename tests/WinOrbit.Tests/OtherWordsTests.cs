using System.Net;
using System.Net.Http;
using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>"Not the right words?" in Music Mode: other versions, back to the first, and no words at all.</summary>
public class OtherWordsTests
{
    /// <summary>A lyrics site with these versions of one song; the first is its exact match.</summary>
    private sealed class Site(params object[] versions) : HttpMessageHandler
    {
        public bool Down { get; set; }
        public int Asked { get; private set; }
        public TaskCompletionSource? Hold { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Asked++;
            if (Hold is { } hold) await hold.Task;
            if (Down) throw new HttpRequestException("offline", null, HttpStatusCode.ServiceUnavailable);
            var search = request.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(search ? versions : versions[0])) };
        }
    }

    private static object Timed(string words, double first, double seconds = 180) => new
    {
        trackName = "Song", duration = seconds, plainLyrics = words,
        syncedLyrics = string.Join('\n', Enumerable.Range(0, 8).Select(i => { var at = first + i * 9; return $"[{(int)at / 60:00}:{at % 60:00.00}]{words} {(char)('a' + i)}"; })),
    };

    private static object Untimed(string words) => new { trackName = "Song", duration = 180.0, plainLyrics = words };

    private readonly MusicModeSettings _music = new() { Listen = false };
    private int _saved;

    private LyricsService Service(HttpMessageHandler site)
    {
        var on = new PrivacySettings { NetworkAllowed = true, LyricsEnabled = true };
        return new LyricsService(new NetworkGate(() => on, new HttpClient(site)), () => on) { Settings = () => _music, TimingChanged = () => _saved++, Delay = (_, _) => Task.CompletedTask, Clock = Later };
    }

    private TimeSpan _now;
    private TimeSpan Later() => _now += TimeSpan.FromSeconds(10);

    private static readonly LyricsService.Recording Song = LyricsService.Recording.From("Song", "Artist", "", TimeSpan.FromSeconds(180));
    private static async Task<string?> Words(LyricsService service) => (await service.Follow(Song))?[0].Text[..^2];

    [Fact]
    public async Task Others_come_one_by_one_and_then_the_first_again()
    {
        var service = Service(new Site(Timed("wrong", 5), Timed("right", 7), Timed("third", 9)));
        Assert.Equal("wrong", await Words(service));
        Assert.Equal(LyricsService.Others.Found, await service.TryOthersAsync());
        var second = await Words(service);
        Assert.Equal(LyricsService.Others.Found, await service.TryOthersAsync());
        var third = await Words(service);
        Assert.Equal(["right", "third"], new[] { second, third }.Order());
        Assert.Equal(LyricsService.Others.First, await service.TryOthersAsync());
        Assert.Equal("wrong", await Words(service));
        Assert.Empty(_music.Refused);
        Assert.Equal(3, _saved);
    }

    [Fact]
    public async Task The_same_words_at_other_times_are_called_that()
    {
        var service = Service(new Site(Timed("same", 5), Timed("same", 8)));
        await Words(service);
        Assert.Equal(LyricsService.Others.Timing, await service.TryOthersAsync());
        Assert.Equal(TimeSpan.FromSeconds(8), (await service.Follow(Song))![0].At);
    }

    [Fact]
    public async Task The_choice_is_kept_for_the_song()
    {
        var site = new Site(Timed("wrong", 5), Timed("right", 7));
        await Words(Service(site));
        var service = Service(site);
        await Words(service);
        await service.TryOthersAsync();
        Assert.Equal("right", await Words(Service(site)));   // after a restart
        Assert.DoesNotContain("Song", JsonSerializer.Serialize(_music.Refused).Replace("\"Song\"", ""));
    }

    [Fact]
    public async Task A_copy_a_moment_later_is_not_offered_as_other_words()
    {
        var service = Service(new Site(Timed("same", 5), Timed("same", 5.1), Timed("other", 20)));
        await Words(service);
        Assert.Equal(LyricsService.Others.Found, await service.TryOthersAsync());
        Assert.Equal("other", await Words(service));
    }

    [Fact]
    public async Task Without_others_the_words_stay()
    {
        var service = Service(new Site(Timed("only", 5)));
        var words = service.Follow(Song);
        await words;
        Assert.Equal(LyricsService.Others.None, await service.TryOthersAsync());
        Assert.Same(words, service.Follow(Song));
        Assert.Empty(_music.Refused);
    }

    [Fact]
    public async Task Without_an_answer_the_words_stay()
    {
        var site = new Site(Timed("first", 5), Timed("second", 9));
        var service = Service(site);
        await Words(service);
        site.Down = true;
        Assert.Equal(LyricsService.Others.NoAnswer, await service.TryOthersAsync());
        Assert.Equal("first", await Words(service));
        Assert.Empty(_music.Refused);
    }

    [Fact]
    public async Task Words_without_times_can_be_wrong_too()
    {
        var service = Service(new Site(Untimed("wrong"), Untimed("right")));
        await Words(service);
        Assert.Equal("wrong", service.Plain);
        Assert.Equal(LyricsService.Others.Found, await service.TryOthersAsync());
        await Words(service);
        Assert.Equal("right", service.Plain);
    }

    [Fact]
    public async Task A_song_changed_meanwhile_keeps_what_it_had()
    {
        var site = new Site(Timed("wrong", 5), Timed("right", 7));
        var service = Service(site);
        await Words(service);
        site.Hold = new TaskCompletionSource();
        var trying = service.TryOthersAsync();
        var next = service.Follow(LyricsService.Recording.From("Next", "Artist", "", TimeSpan.FromSeconds(200)));
        site.Hold.SetResult();
        Assert.Equal(LyricsService.Others.Gone, await trying);
        await next;
        site.Hold = null;
        Assert.Empty(_music.Refused);
        Assert.Equal("wrong", await Words(service));
    }

    [Fact]
    public async Task Hidden_words_are_not_looked_up_until_they_are_wanted_again()
    {
        var site = new Site(Timed("wrong", 5), Timed("right", 7));
        var service = Service(site);
        await Words(service);
        await service.TryOthersAsync();
        service.Hide("Song", "Artist", true);
        var asked = site.Asked;
        Assert.Null(await Words(service));
        Assert.Null(service.Plain);
        Assert.Equal(asked, site.Asked);
        service.Hide("song ", "artist", false);
        Assert.Equal("right", await Words(service));   // still not the wrong ones
    }

    [Fact]
    public async Task Hiding_the_words_while_others_are_looked_for_is_kept()
    {
        var site = new Site(Timed("wrong", 5), Timed("right", 7));
        var service = Service(site);
        await Words(service);
        site.Hold = new TaskCompletionSource();
        var trying = service.TryOthersAsync();
        service.Hide("Song", "Artist", true);
        site.Hold.SetResult();
        Assert.Equal(LyricsService.Others.Gone, await trying);
        Assert.True(service.TurnedDown("Song", "Artist"));
        Assert.Null(await Words(service));
    }

    [Fact]
    public async Task Lyrics_turned_off_meanwhile_leave_nothing_behind()
    {
        var on = new PrivacySettings { NetworkAllowed = true, LyricsEnabled = true };
        var site = new Site(Timed("wrong", 5), Timed("right", 7));
        var service = new LyricsService(new NetworkGate(() => on, new HttpClient(site)), () => on) { Settings = () => _music, Delay = (_, _) => Task.CompletedTask, Clock = Later };
        await Words(service);
        site.Hold = new TaskCompletionSource();
        var trying = service.TryOthersAsync();
        on.LyricsEnabled = false;
        service.RefreshAccess();
        site.Hold.SetResult();
        Assert.Equal(LyricsService.Others.Gone, await trying);
        Assert.Empty(_music.Refused);
        on.LyricsEnabled = true;
        site.Hold = null;
        var asked = site.Asked;
        Assert.Equal("wrong", await Words(service));
        Assert.True(site.Asked > asked);   // not from what was kept
    }

    [Fact]
    public async Task A_chosen_version_is_not_taken_for_words_turned_off()
    {
        var site = new Site(Timed("wrong", 5), Timed("right", 7));
        await Words(Service(site));
        var service = Service(site);
        await Words(service);
        await service.TryOthersAsync();
        var offline = Service(new Site(Timed("wrong", 5)) { Down = true });
        Assert.False(offline.TurnedDown("Song", "Artist"));
        await Words(offline);
        Assert.False(offline.TurnedDown("Song", "Artist"));
        service.Hide("Song", "Artist", true);
        Assert.True(offline.TurnedDown("Song", "Artist"));
    }

    [Fact]
    public async Task When_every_version_was_turned_down_they_can_all_come_back()
    {
        var site = new Site(Timed("wrong", 5), Timed("right", 7));
        var service = Service(site);
        await Words(service);
        await service.TryOthersAsync();
        var only = Service(new Site(Timed("wrong", 5)));   // the other one was taken off the site
        Assert.Null(await Words(only));
        Assert.True(only.TurnedDown("Song", "Artist"));
        only.Hide("Song", "Artist", false);
        Assert.Equal("wrong", await Words(only));
        Assert.Empty(_music.Refused);
    }

    [Fact]
    public async Task A_translation_with_the_same_times_is_another_version()
    {
        var service = Service(new Site(Timed("translated", 5), Timed("original", 5)));
        await Words(service);
        Assert.Equal(LyricsService.Others.Found, await service.TryOthersAsync());
        Assert.Equal("original", await Words(service));
    }

    [Fact]
    public async Task Words_with_and_without_a_translation_are_two_versions()
    {
        object File(bool both) => new
        {
            trackName = "Song", duration = 180.0, plainLyrics = "x",
            syncedLyrics = string.Join('\n', Enumerable.Range(0, 8).SelectMany(i => both ? new[] { $"[00:{5 + i * 6:00}.00]line {i} sung", $"[00:{8 + i * 6:00}.00]{i} in English" } : [$"[00:{5 + i * 6:00}.00]line {i} sung"])),
        };
        var service = Service(new Site(File(true), File(false)));
        Assert.Equal(16, (await service.Follow(Song))!.Count);
        Assert.NotEqual(LyricsService.Others.None, await service.TryOthersAsync());
        Assert.Equal(8, (await service.Follow(Song))!.Count);
    }

    [Fact]
    public async Task Words_turned_down_stay_away_when_the_song_is_told_with_another_length()
    {
        var service = Service(new Site(Timed("wrong", 5), Timed("right", 7)));
        var longer = LyricsService.Recording.From("Song", "Artist", "Album", TimeSpan.FromSeconds(181));
        var next = LyricsService.Recording.From("Next", "Artist", "", TimeSpan.FromSeconds(200));
        await service.Follow(longer);
        await service.Follow(next);
        await Words(service);
        await service.TryOthersAsync();
        await service.Follow(next);
        Assert.StartsWith("right", (await service.Follow(longer))![0].Text);
    }

    [Fact]
    public async Task Before_the_next_song_is_looked_up_the_last_one_is_left_alone()
    {
        TaskCompletionSource? wait = null;
        var on = new PrivacySettings { NetworkAllowed = true, LyricsEnabled = true };
        var service = new LyricsService(new NetworkGate(() => on, new HttpClient(new Site(Timed("wrong", 5), Timed("right", 7)))), () => on)
        {
            Settings = () => _music, Clock = () => _now,
            Delay = (time, _) => { if (wait is not null) return wait.Task; _now += time; return Task.CompletedTask; },
        };
        Assert.Equal("wrong", await Words(service));
        wait = new TaskCompletionSource();
        _ = service.Follow(LyricsService.Recording.From("Next", "Artist", "", TimeSpan.FromSeconds(200)));
        Assert.Equal(LyricsService.Others.Gone, await service.TryOthersAsync());
        Assert.Empty(_music.Refused);
    }

    [Fact]
    public void Only_so_many_songs_are_remembered_and_those_without_words_the_longest()
    {
        _music.Refuse("quiet", true, []);
        for (var i = 0; i < 700; i++) _music.Refuse("song " + i, false, [7, 8]);
        _music.Refuse("song 699", false, [7, 9]);
        Assert.Equal(500, _music.Refused.Count);
        Assert.Equal([7u, 9u], _music.RefusedFor("song 699"));
        Assert.Empty(_music.RefusedFor("song 1"));
        Assert.True(_music.Hides("quiet"));
        _music.Refuse("quiet", false, []);
        Assert.False(_music.Hides("quiet"));
    }

    [Theory]
    [InlineData(0.5, 1)]
    [InlineData(0.28, 1)]
    [InlineData(0.24, 0.5)]
    [InlineData(0.2, 0)]
    [InlineData(-0.1, 0)]
    public void A_message_is_gone_before_it_reaches_the_clock(double top, double seen) => Assert.Equal(seen, MessagesStage.Kept(top), 6);
}
