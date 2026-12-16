using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class MusicPlayerChoiceTests
{
    private static readonly (string Id, bool Playing)[] Apps = { ("Chrome", false), ("Spotify", true), ("MediaPlayer", false) };

    [Fact]
    public void The_island_follows_whatever_is_playing_even_when_Windows_points_at_a_paused_tab()
    {
        Assert.Equal(1, MediaService.PickSession(Apps, currentId: "Chrome", shownId: null, pinnedId: null));
        Assert.Equal(1, MediaService.PickSession(Apps, currentId: "Spotify", shownId: "Chrome", pinnedId: null));
    }

    [Fact]
    public void An_app_you_pick_stays_chosen_while_it_is_open_even_paused()
    {
        Assert.Equal(2, MediaService.PickSession(Apps, "Spotify", "Spotify", pinnedId: "MediaPlayer"));
        Assert.Equal(1, MediaService.PickSession(Apps, "Spotify", "Spotify", pinnedId: "Closed app"));   // gone: back to following
    }

    [Fact]
    public void With_nothing_playing_the_one_shown_stays_then_Windows_choice_then_the_first()
    {
        var paused = new[] { ("A", false), ("B", false), ("C", false) };
        Assert.Equal(2, MediaService.PickSession(paused, currentId: "B", shownId: "C", pinnedId: null));
        Assert.Equal(1, MediaService.PickSession(paused, currentId: "B", shownId: "gone", pinnedId: null));
        Assert.Equal(0, MediaService.PickSession(paused, currentId: null, shownId: null, pinnedId: null));
        Assert.Equal(-1, MediaService.PickSession(Array.Empty<(string, bool)>(), null, null, null));
    }

    [Fact]
    public void Repeat_goes_off_then_all_then_this_song_then_off()
    {
        Assert.Equal(MediaRepeat.List, MediaService.NextRepeat(MediaRepeat.Off));
        Assert.Equal(MediaRepeat.Track, MediaService.NextRepeat(MediaRepeat.List));
        Assert.Equal(MediaRepeat.Off, MediaService.NextRepeat(MediaRepeat.Track));
        Assert.Equal(MediaRepeat.List, MediaService.NextRepeat(null));    // a player that doesn't say
    }
}

public class MusicViewTests
{
    [Fact]
    public void The_line_being_sung_sits_a_third_of_the_way_down()
    {
        Assert.Equal(165 - 20, MusicView.LyricOffset(lineTop: 0, lineHeight: 40, viewHeight: 500));
        Assert.Equal(165 - 1000 - 20, MusicView.LyricOffset(lineTop: 1000, lineHeight: 40, viewHeight: 500));
    }

    [Fact]
    public void The_cover_shrinks_to_fit_a_short_screen_but_never_below_140()
    {
        Assert.Equal(300, MusicView.ArtSize(640));
        Assert.Equal(226, MusicView.ArtSize(516));
        Assert.Equal(140, MusicView.ArtSize(300));
    }

    [Fact]
    public void Times_read_like_a_player()
    {
        Assert.Equal("3:07", MusicView.Clock(TimeSpan.FromSeconds(187.9)));
        Assert.Equal("1:00:00", MusicView.Clock(TimeSpan.FromHours(1)));
        Assert.Equal("0:00", MusicView.Clock(TimeSpan.FromSeconds(-2)));
    }

    [Fact]
    public void The_music_view_slider_does_not_pop_the_island_volume_meter_but_other_changes_do()
    {
        Assert.True(AudioWatcher.IsQuiet(Audio.QuietContext));   // the music view's own slider
        Assert.False(AudioWatcher.IsQuiet(Guid.Empty));           // keys, taskbar, island scroll wheel
        Assert.False(AudioWatcher.IsQuiet(Guid.NewGuid()));       // another app
    }
}
