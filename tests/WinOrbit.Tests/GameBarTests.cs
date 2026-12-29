using WinOrbit.Core;
using WinOrbit.Game;
using WinOrbit.Interop;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class GameBarTests
{
    [Theory]
    [InlineData(false, true, "eldenring", null, false)]     // off by default: a game alone doesn't show it
    [InlineData(true, true, "eldenring", null, true)]
    [InlineData(true, false, "eldenring", null, false)]     // not full screen
    [InlineData(true, true, "chrome", null, false)]         // a full-screen video isn't a game
    [InlineData(true, true, "POWERPNT", null, false)]       // nor a slide show
    [InlineData(true, true, "", null, false)]
    [InlineData(false, false, "explorer", true, true)]      // the shortcut shows it anywhere
    [InlineData(true, true, "eldenring", false, false)]     // and hides it in a game
    public void It_shows_in_full_screen_games_or_when_asked(bool auto, bool fullscreen, string process, bool? manual, bool shows)
    {
        Assert.Equal(shows, GameBar.ShouldShow(auto, fullscreen, process, manual));
    }

    [Fact]
    public void Hiding_it_in_a_game_lasts_until_that_game_leaves_full_screen()
    {
        Assert.Null(GameBar.AfterFullscreenChange(false, wasFullscreen: true, fullscreen: false));
        Assert.False(GameBar.AfterFullscreenChange(false, wasFullscreen: true, fullscreen: true));
        Assert.True(GameBar.AfterFullscreenChange(true, wasFullscreen: true, fullscreen: false));   // shown by hand stays
        Assert.Null(GameBar.AfterFullscreenChange(null, false, true));
        Assert.Null(GameBar.AfterFullscreenChange(false, false, true));                             // hidden on the desktop: the next game shows it
        Assert.False(GameBar.AfterFullscreenChange(false, false, false));
    }

    [Fact]
    public void Readings_follow_the_settings_and_warn_when_busy_or_hot()
    {
        var s = new SystemSample { Cpu = 41.6, Ram = 96, RamTotalGb = 16, Gpu = 72, GpuTemp = 84 };
        var all = GameBar.Stats(s, new GameBarSettings(), new DateTime(2026, 12, 7, 21, 4, 0), true);
        Assert.Equal(new[] { "cpu", "gpu", "ram", "clock" }, all.Select(x => x.Key));
        Assert.Equal("42%", all[0].Value);
        Assert.Equal(0, all[0].Level);
        Assert.Equal("72%", all[1].Value);
        Assert.Equal("84°", all[1].Extra);
        Assert.Equal(0, all[1].Level);                       // the load is fine...
        Assert.Equal(1, all[1].ExtraLevel);                  // ...the temperature isn't
        Assert.Equal(2, all[2].Level);                       // RAM nearly full
        Assert.Equal("21:04", all[3].Value);
        Assert.Equal(-1, all[3].Fraction);                   // no meter under the clock

        var few = GameBar.Stats(s, new GameBarSettings { ShowGpu = false, ShowRam = false, ShowClock = false }, DateTime.Now, true);
        Assert.Equal(new[] { "cpu" }, few.Select(x => x.Key));
        // No GPU reading on this PC: no GPU cell, rather than a made-up 0 %.
        Assert.DoesNotContain(GameBar.Stats(new SystemSample { Cpu = 5 }, new GameBarSettings(), DateTime.Now, true), x => x.Key == "gpu");
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(80, 1)]
    [InlineData(95, 2)]
    public void Levels(double value, int level) => Assert.Equal(level, GameBar.Level(value, 80, 95));

    [Theory]
    [InlineData("top-left", 1934, 14)]
    [InlineData("top-right", 3826 - 300, 14)]
    [InlineData("bottom-left", 1934, 1080 - 14 - 50)]
    [InlineData("bottom-right", 3826 - 300, 1080 - 14 - 50)]
    public void It_sits_in_its_corner_of_the_game_screen(string corner, int x, int y)
    {
        var second = new Native.RECT { Left = 1920, Top = 0, Right = 3840, Bottom = 1080 };
        Assert.Equal((x, y), GameBar.Place(corner, second, 300, 50, 14));
    }

    [Fact]
    public void Settings_saved_before_the_game_bar_load_with_it_off()
    {
        var s = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{"Schema":1}""")!;
        Assert.False(s.GameBar.AutoInGames);
        Assert.False(s.GameBar.InCaptures);
        Assert.Equal("top-left", s.GameBar.Corner);
        Assert.Equal("Ctrl+Alt+P", new GeneralSettings().HotkeyGameBar);
    }
}
