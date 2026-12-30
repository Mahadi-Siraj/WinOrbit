using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class MediaTests
{
    [Fact]
    public void A_player_that_reports_no_time_is_not_centuries_into_the_song()
    {
        Assert.Equal(default, MediaService.Reported(DateTimeOffset.FromFileTime(0)));
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(now, MediaService.Reported(now));
    }

    private static WindowPlayer Window(string process, bool playing = true) => new(IntPtr.Zero, 1, process, "Song", "Artist", playing) { Process = process };

    [Fact]
    public void A_window_that_plays_goes_before_a_paused_session_but_not_before_the_app_you_picked()
    {
        Assert.True(MediaService.PrefersWindow(Window("vlc"), "Spotify.exe", sessionPlaying: false, pinned: false));
        Assert.False(MediaService.PrefersWindow(Window("vlc"), "Spotify.exe", sessionPlaying: false, pinned: true));
        Assert.False(MediaService.PrefersWindow(Window("vlc"), "Spotify.exe", sessionPlaying: true, pinned: false));
        Assert.False(MediaService.PrefersWindow(Window("vlc", playing: false), "Spotify.exe", sessionPlaying: false, pinned: false));
    }

    [Theory]
    [InlineData("foobar2000.exe")]
    [InlineData("Foobar2000.EXE")]
    [InlineData(@"C:\Program Files\foobar2000\foobar2000.exe")]
    public void A_paused_session_goes_before_the_window_of_the_same_player(string id) =>
        Assert.False(MediaService.PrefersWindow(Window("foobar2000"), id, sessionPlaying: false, pinned: false));
}
