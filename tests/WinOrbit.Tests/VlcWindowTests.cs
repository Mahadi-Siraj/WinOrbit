using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>VLC shows its place in the song as a slider of 10,000 steps and two labels in whole seconds. Together they give the exact place.</summary>
public class VlcWindowTests
{
    private const double Song = 161.73;

    private static double PositionAt(VlcTimeline t, double now) => Math.Clamp(t.Playing == true ? t.Position + (now - t.At) * t.Rate : t.Position, 0, t.Length);

    /// <summary>What VLC's window shows at a moment: it redraws about three times a second and cuts times to whole seconds.</summary>
    private static VlcReading Shown(double at, double length = Song, bool remaining = false)
    {
        var drawn = Math.Floor(at / 0.29) * 0.29;
        return new((int)(drawn / length * 10000), 10000, Label((int)drawn), remaining ? "-" + Label((int)(length - drawn)) : Label((int)length));
    }
    private static string Label(int s) => s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60:00}:{s % 60:00}";

    [Theory]
    [InlineData("00:36", 36)]
    [InlineData("02:41", 161)]
    [InlineData("1:02:03", 3723)]
    [InlineData("-02:05", 125)]
    [InlineData("--:--", null)]
    [InlineData("", null)]
    [InlineData("100%", null)]
    [InlineData("1:2:3:4", null)]
    public void Time_labels_are_read(string label, int? seconds) => Assert.Equal(seconds, VlcClock.Seconds(label));

    [Theory]
    [InlineData(false, Song)]
    [InlineData(true, Song)]
    [InlineData(false, 5400.6)]
    public void The_place_is_exact_although_the_window_is_a_little_behind(bool remaining, double length)
    {
        var clock = new VlcClock();
        VlcTimeline? t = null;
        for (var at = 20.0; at < 60; at += 0.5)
        {
            t = clock.Read(Shown(at, length, remaining), at + 1000);
            if (at < 25) continue;
            Assert.True(t!.Playing);
            Assert.InRange(PositionAt(t, at + 1000), at - 0.2, at + 0.2);
        }
        Assert.InRange(t!.Length, length - 1.1, length + 1.1);
    }

    [Fact]
    public void The_files_own_length_is_used_when_it_agrees()
    {
        var clock = new VlcClock { FileLength = Song };
        Assert.Equal(Song, clock.Read(Shown(20), 0)!.Length);
        clock.FileLength = 300;   // another file with a similar name
        Assert.InRange(clock.Read(Shown(20.5), 0.5)!.Length, 161, 162);
    }

    [Fact]
    public void Pausing_and_jumping_are_noticed()
    {
        var clock = new VlcClock { FileLength = Song };
        for (var at = 20.0; at < 30; at += 0.5) clock.Read(Shown(at), at);
        VlcTimeline? t = null;
        for (var now = 30.0; now < 32; now += 0.5) t = clock.Read(Shown(29.6), now);
        Assert.False(t!.Playing);
        Assert.InRange(PositionAt(t, 40), 29.2, 29.7);          // stands still
        for (var i = 0; i < 3; i++) t = clock.Read(Shown(90 + i * 0.5), 32 + i * 0.5);
        Assert.True(t!.Playing);
        Assert.InRange(PositionAt(t, 33), 90.6, 91.1);          // forward at once
        t = clock.Read(Shown(10), 33.5);
        Assert.InRange(PositionAt(t!, 33.5), 9.6, 10.1);        // and back
    }

    [Fact]
    public void The_first_look_at_a_paused_song_says_paused_and_a_song_without_a_length_has_no_timeline()
    {
        var clock = new VlcClock();
        clock.Read(Shown(50), 0);
        Assert.False(clock.Read(Shown(50), 1.3)!.Playing);
        Assert.Null(clock.Read(new(0, 10000, "00:12", "--:--"), 2));
        Assert.Null(clock.Read(new(0, 10000, "00:12", "00:00"), 3));
    }

    [Fact]
    public void A_long_film_that_moves_a_step_a_second_is_still_playing()
    {
        var clock = new VlcClock();
        const double film = 3 * 3600 + 20;
        for (var at = 100.0; at < 130; at += 0.5)
        {
            var t = clock.Read(Shown(at, film), at);
            if (at > 102) Assert.True(t!.Playing, $"at {at}");
        }
    }

    [Fact]
    public void Nothing_is_said_about_playing_until_it_can_be_told()
    {
        // A paused song: two looks right after each other must not make it a playing one.
        var paused = new VlcClock();
        Assert.Null(paused.Read(Shown(50), 0)!.Playing);
        Assert.Null(paused.Read(Shown(50), 0.01)!.Playing);
        Assert.Null(paused.Read(Shown(50), 0.5)!.Playing);
        Assert.False(paused.Read(Shown(50), 1)!.Playing);
        Assert.False(paused.Read(Shown(90), 1.5)!.Playing);   // moved to another place while paused
        Assert.False(paused.Read(Shown(90), 2.5)!.Playing);

        var playing = new VlcClock();
        Assert.Null(playing.Read(Shown(50), 0)!.Playing);
        Assert.Null(playing.Read(Shown(50.01), 0.01)!.Playing);
        Assert.True(playing.Read(Shown(50.5), 0.5)!.Playing);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.9)]
    [InlineData(1.1)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void Another_speed_is_followed(double speed)
    {
        var clock = new VlcClock { FileLength = Song };
        for (var now = 0.0; now < 40; now += 0.5)
        {
            var t = clock.Read(Shown(10 + now * speed), now)!;
            if (now < 10) continue;
            Assert.True(t.Playing);
            Assert.Equal(speed, t.Rate, 1);
            Assert.InRange(PositionAt(t, now + 0.25), 10 + (now + 0.25) * speed - 0.25, 10 + (now + 0.25) * speed + 0.25);
        }
    }

    [Fact]
    public void Normal_speed_is_never_taken_for_another()
    {
        foreach (var length in new[] { Song, 30, 5400.6, 3 * 3600 + 20 })
            for (var phase = 0.0; phase < 0.5; phase += 0.07)
            {
                var clock = new VlcClock();
                for (var now = 0.0; now < 25; now += 0.51) Assert.Equal(1, clock.Read(Shown(1 + phase + now, length), now)!.Rate);
            }
    }

    [Theory]
    [InlineData(0.1, 183)]
    [InlineData(0.5, 917)]
    [InlineData(0.9, 1651)]
    public void A_jump_lands_where_vlcs_own_slider_maps_it(double fraction, int about)
    {
        var x = VlcWindow.SliderX(fraction, 1834);
        Assert.InRange(x, about - 7, about + 7);
        // VLC leaves half the handle free at each end.
        Assert.InRange((x - VlcWindow.Handle / 2.0) / (1834 - VlcWindow.Handle), fraction - 0.001, fraction + 0.001);
        Assert.InRange(VlcWindow.SliderX(0, 1834), 0, 1833);
        Assert.InRange(VlcWindow.SliderX(1, 1834), 0, 1833);
    }
}
