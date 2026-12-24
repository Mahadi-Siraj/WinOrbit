using System.IO;
using System.Text.Json;
using WinOrbit.Core;
using Xunit;

namespace WinOrbit.Tests;

public class SafeStartTests
{
    [Fact]
    public void Three_starts_that_die_young_make_the_fourth_a_safe_one()
    {
        var file = Path.Combine(Path.GetTempPath(), "winorbit-starts-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            Assert.Equal([0, 1, 2, 3], Enumerable.Range(0, 4).Select(_ => SafeStart.Begin(file)));
            Assert.Equal(3, SafeStart.Tries);
            SafeStart.Settled(file);
            Assert.Equal(0, SafeStart.Begin(file));
            File.WriteAllText(file, "\0\0\0");           // the power went while it was written
            Assert.Equal(1, SafeStart.Begin(file));
            SafeStart.Settled(file);
            SafeStart.Settled(file);                     // nothing there is fine
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void What_was_on_comes_back_as_it_was_and_nothing_else()
    {
        var s = new AppSettings();
        s.General.LiveGlass = s.Feedback.Glow = true;
        s.Island.WeatherInGlass = "Snow";
        s.Island.Notifications = false;
        var before = JsonSerializer.Serialize(s);

        SafeStart.Enter(s);
        Assert.False(s.General.LiveGlass || s.Feedback.Glow || s.Layout.WidgetsVisible || s.LiveWallpaperCapture);
        Assert.True(s.General.LowMemoryMode);
        Assert.Equal("Off", s.Island.WeatherInGlass);
        Assert.Contains("Live glass", SafeStart.Words(s));
        Assert.DoesNotContain("Windows notifications", SafeStart.Words(s));

        SafeStart.Enter(s);                              // it failed once more: what is remembered stays
        s = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s))!;
        SafeStart.Leave(s);
        Assert.Equal(before, JsonSerializer.Serialize(s));
        Assert.Empty(SafeStart.Words(s));
    }

    [Fact]
    public void Low_memory_mode_that_was_chosen_stays()
    {
        var s = new AppSettings { General = { LowMemoryMode = true } };
        SafeStart.Enter(s);
        SafeStart.Leave(s);
        Assert.True(s.General.LowMemoryMode);
    }
}
