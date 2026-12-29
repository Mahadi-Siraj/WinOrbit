using WinOrbit.Design;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>What keeps the processor awake: how often WinOrbit looks at things nobody may be there to see.</summary>
public class PaceTests
{
    [Fact]
    public void Looks_come_further_apart_once_nobody_has_touched_the_PC_for_a_minute()
    {
        Assert.Equal(120, Pace.For(120, TimeSpan.FromSeconds(59)).TotalMilliseconds);
        Assert.Equal(500, Pace.For(120, TimeSpan.FromSeconds(60)).TotalMilliseconds);
        Assert.Equal(2000, Pace.For(2000, TimeSpan.FromHours(1)).TotalMilliseconds);   // slow already: never faster
    }

    [Fact]
    public void An_unchanged_notification_list_is_asked_for_only_now_and_then()
    {
        (DateTime, long)? before = (new DateTime(2026, 12, 29, 12, 0, 0), 4096), later = (new DateTime(2026, 12, 29, 12, 0, 7), 4096), longer = (new DateTime(2026, 12, 29, 12, 0, 0), 8192);
        Assert.False(WinNotifications.LookCloser(before, before, 0));
        Assert.False(WinNotifications.LookCloser(before, before, 3));
        Assert.True(WinNotifications.LookCloser(before, before, 4));     // to be sure
        Assert.True(WinNotifications.LookCloser(before, later, 0));
        Assert.True(WinNotifications.LookCloser(before, longer, 0));
        Assert.True(WinNotifications.LookCloser(before, null, 0));       // can't be seen: ask every time, as before
        Assert.True(WinNotifications.LookCloser(null, null, 0));
    }

    [Fact]
    public void The_microphones_bars_rest_after_half_a_second_of_silence_and_wake_with_a_word()
    {
        var bars = new LevelBars(0.18, [1, 1, 1], 0.8, 0.3, 0.036, 0.22);
        void For(double seconds, double loud) { for (double t = 0; t < seconds; t += 1 / 60.0) bars.Step(1 / 60.0, () => loud); }
        For(1, 0.5);
        Assert.False(bars.Resting);
        For(0.3, 0);
        Assert.False(bars.Resting);
        For(0.4, 0.01);   // the room, not a voice
        Assert.True(bars.Resting);
        bars.Wake();
        bars.Step(1 / 60.0, () => 0.4);   // the first frame after waking already moves
        Assert.False(bars.Resting);
        Assert.True(bars.Now[0] > 0.2);
    }
}
