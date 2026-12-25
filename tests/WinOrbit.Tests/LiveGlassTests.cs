using WinOrbit.Interop;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class LiveGlassTests
{
    /// <summary>
    /// How much two pictures differ where they differ most: the largest average colour change over any 8 × 8 patch.
    /// A whole-picture average would hide a window moving behind a small island.
    /// </summary>
    internal static double Change(byte[] a, byte[] b, int w, int h, int block = 8)
    {
        if (a.Length != b.Length || a.Length < w * h * 4) return 255;
        double worst = 0;
        for (var by = 0; by < h; by += block)
            for (var bx = 0; bx < w; bx += block)
            {
                long sum = 0; var n = 0;
                for (var y = by; y < Math.Min(by + block, h); y++)
                    for (int x = bx, i = (y * w + bx) * 4; x < Math.Min(bx + block, w); x++, i += 4)
                    {
                        sum += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]);
                        n += 3;
                    }
                if (n > 0) worst = Math.Max(worst, (double)sum / n);
            }
        return worst;
    }

    private static MonitorInfo Mon(int handle, string device, int left) =>
        new((IntPtr)handle, device, new Native.RECT { Left = left, Right = left + 1920, Bottom = 1080 }, new Native.RECT { Left = left, Right = left + 1920, Bottom = 1040 }, left == 0, 1);

    [Fact]
    public void Only_screens_showing_glass_are_captured()
    {
        var monitors = new[] { Mon(1, "DISPLAY1", 0), Mon(2, "DISPLAY2", 1920) };
        var want = LiveGlass.Wanted(monitors, new[] { (IntPtr)2, (IntPtr)2 }, screenOn: true);
        Assert.Equal(new[] { "DISPLAY2" }, want);
        Assert.Empty(LiveGlass.Wanted(monitors, Array.Empty<IntPtr>(), true));
    }

    [Fact]
    public void Nothing_is_captured_with_the_screen_off_or_under_a_fullscreen_app()
    {
        var monitors = new[] { Mon(1, "DISPLAY1", 0), Mon(2, "DISPLAY2", 1920) };
        var both = new[] { (IntPtr)1, (IntPtr)2 };
        Assert.Empty(LiveGlass.Wanted(monitors, both, screenOn: false));
        Assert.Equal(new[] { "DISPLAY2" }, LiveGlass.Wanted(monitors, both, true, "display1", null));
        Assert.Empty(LiveGlass.Wanted(monitors, both, true, "display1", "DISPLAY2"));   // a game on one screen, Music Mode on the other
    }

    [Fact]
    public async Task Short_waits_end_on_time()
    {
        await PreciseDelay.Wait(1);
        // Three on time in a row. An ordinary 5 ms wait that starts where the last one ended takes the whole 16 ms of
        // Windows' clock, so it never gets there; a busy PC holds some of these up too, and gets there a little later.
        var inARow = 0;
        for (var all = System.Diagnostics.Stopwatch.StartNew(); inARow < 3 && all.Elapsed.TotalSeconds < 15;)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await PreciseDelay.Wait(5);
            Assert.True(clock.Elapsed.TotalMilliseconds >= 4.4);
            inARow = clock.Elapsed.TotalMilliseconds < 10 ? inARow + 1 : 0;
        }
        Assert.Equal(3, inARow);
        Assert.True(PreciseDelay.Wait(0).IsCompleted);
    }

    [Fact]
    public void Updates_are_spaced_out_more_while_changes_are_small()
    {
        // A slowly drifting wallpaper gives many looks in a row that differ little: that alone must not slow the glass down.
        Assert.False(LiveGlass.IsCalm(lastShown: 1000, now: 1000 + LiveGlass.SmoothGapMs * 10));
        Assert.True(LiveGlass.IsCalm(lastShown: 1000, now: 1000 + LiveGlass.StillAfterMs));
        Assert.Equal(LiveGlass.MinGapMs, LiveGlass.Due(1000, 1000, calm: false));
        Assert.Equal(0, LiveGlass.Due(1000, 1000 + LiveGlass.MinGapMs + 5, calm: false));
        Assert.Equal(LiveGlass.CalmGapMs - LiveGlass.MinGapMs, LiveGlass.Due(1000, 1000 + LiveGlass.MinGapMs, calm: true));
    }

    [Fact]
    public void A_small_local_change_counts_even_when_the_rest_is_still()
    {
        const int w = 64, h = 32;
        var a = new byte[w * h * 4];
        var b = (byte[])a.Clone();
        Assert.Equal(0, Change(a, b, w, h));
        // A window moving behind a small island: one 8 × 8 patch changes a lot.
        for (var y = 8; y < 16; y++)
            for (var x = 16; x < 24; x++)
                b[(y * w + x) * 4 + 2] = 200;
        Assert.True(Change(a, b, w, h) >= LiveGlass.ChangeThreshold);
        // A gentle shimmer over everything stays below the bar.
        var c = (byte[])a.Clone();
        for (var i = 0; i < c.Length; i += 4) c[i] = 2;
        Assert.True(Change(a, c, w, h) < LiveGlass.ChangeThreshold);
    }

    [Fact]
    public void Pictures_are_an_eighth_of_the_screen_with_matching_blur()
    {
        Assert.Equal((240, 135), LiveGlass.Shrunk(1920, 1080));
        Assert.Equal((480, 270), LiveGlass.Shrunk(3840, 2160));
        Assert.Equal((1, 1), LiveGlass.Shrunk(4, 4));
        Assert.Equal(3, LiveGlass.BlurRadius(44));
        Assert.Equal(1, LiveGlass.BlurRadius(0));
    }
}
