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
        Assert.Equal(1, MediaService.PickSession([("App", false), ("App", true)], "App", "App", pinnedId: "App"));   // two windows of it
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

    [Fact]
    public void Of_two_silent_windows_of_one_app_the_one_shown_stays()
    {
        (string, bool)[] windows = [("App", false), ("App", false), ("Other", false)];
        Assert.Equal(1, MediaService.SameApp(windows, picked: 0, shown: 1));
        Assert.Equal(0, MediaService.SameApp(windows, picked: 0, shown: 2));    // another app was picked
        Assert.Equal(0, MediaService.SameApp(windows, picked: 0, shown: -1));   // the one shown is gone
        Assert.Equal(1, MediaService.SameApp([("App", false), ("App", true)], picked: 1, shown: 0));
        Assert.Equal(-1, MediaService.SameApp([], -1, -1));
    }
}

public class MusicModeTests
{
    [Fact]
    public void Times_read_like_a_player()
    {
        Assert.Equal("3:07", Fmt.Clock(TimeSpan.FromSeconds(187.9)));
        Assert.Equal("1:00:00", Fmt.Clock(TimeSpan.FromHours(1)));
        Assert.Equal("0:00", Fmt.Clock(TimeSpan.FromSeconds(-2)));
    }

    [Fact]
    public void Word_timing_reads_as_sooner_or_later()
    {
        Assert.Equal("on time", MusicMode.NudgeText(0));
        Assert.Equal("on time", MusicMode.NudgeText(0.0000001));
        Assert.Equal("0.3 s sooner", MusicMode.NudgeText(-0.3));
        Assert.Equal("1.2 s later", MusicMode.NudgeText(1.2));
    }

    public static TheoryData<byte, byte, byte> Covers => new() { { 255, 255, 255 }, { 255, 255, 0 }, { 0, 255, 0 }, { 255, 40, 40 }, { 60, 90, 255 }, { 128, 128, 128 }, { 8, 8, 10 }, { 0, 0, 0 } };

    [Theory, MemberData(nameof(Covers))]
    public void White_words_stand_out_on_any_cover(byte r, byte g, byte b)
    {
        const int size = 24;
        var px = new byte[size * size * 4];
        for (var i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2], px[i + 3]) = (b, g, r, 255);
        MusicBackdrop.Treat(px, size, size, 5, 1.6);
        for (var i = 0; i < px.Length; i += 4)
        {
            var c = System.Windows.Media.Color.FromRgb(px[i + 2], px[i + 1], px[i]);
            Assert.True(WinOrbit.Wallpaper.ColorMath.Contrast(System.Windows.Media.Colors.White, c) >= 7, $"{c}");
            Assert.Equal(255, px[i + 3]);
        }
    }

    [Fact]
    public void A_dark_cover_keeps_its_own_colours()
    {
        var px = new byte[] { 40, 14, 20, 255, 40, 14, 20, 255, 40, 14, 20, 255, 40, 14, 20, 255 };
        MusicBackdrop.Treat(px, 2, 2, 1, 1);
        Assert.InRange(px[0], (byte)36, (byte)40);
        Assert.True(px[0] > px[2] && px[2] > px[1]);
    }

    [Fact]
    public void Only_the_languages_that_read_leftwards_are_laid_out_that_way()
    {
        Assert.True(LyricStage.RightToLeft("سلام"));
        Assert.True(LyricStage.RightToLeft("1. שלום"));
        Assert.False(LyricStage.RightToLeft("hello"));
        Assert.False(LyricStage.RightToLeft("আমার সোনার বাংলা"));
        Assert.False(LyricStage.RightToLeft("♪"));
    }

    [Fact]
    public void Its_own_volume_slider_does_not_pop_the_island_volume_meter_but_other_changes_do()
    {
        Assert.True(AudioWatcher.IsQuiet(Audio.QuietContext));   // Music Mode's own slider
        Assert.False(AudioWatcher.IsQuiet(Guid.Empty));           // keys, taskbar, island scroll wheel
        Assert.False(AudioWatcher.IsQuiet(Guid.NewGuid()));       // another app
    }
}
