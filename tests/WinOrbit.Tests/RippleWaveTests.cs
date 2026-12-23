using System.Text.Json;
using System.Windows;
using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class RippleWaveTests
{
    private const double End = GlowWave.Seconds;

    [Theory, InlineData(16 / 9d), InlineData(21 / 9d), InlineData(9 / 16d), InlineData(1)]
    public void It_opens_in_the_middle_passes_the_corners_and_ends_with_the_light(double aspect)
    {
        var first = RippleWave.At(0, aspect);
        Assert.Equal((0d, 0d, 0d, 0d, 0d, 0d), (first.Radius, first.Power, first.Sparks, first.RearRadius, first.RearPower, first.Film));

        var early = RippleWave.At(RippleWave.Opens + 0.25, aspect);
        Assert.InRange(early.Radius, 0.15, 0.6);   // there to be seen right away, and still in the middle
        Assert.True(early.Power > 0.8);

        var (w, h) = RippleWave.Size(aspect);
        double corner = Math.Sqrt(w * w + h * h) / 2;
        var last = RippleWave.At(End, aspect);
        Assert.True(last.Radius > corner && last.RearRadius > corner);
        Assert.Equal((0d, 0d, 0d, 0d), (last.Power, last.Sparks, last.RearPower, last.Film));
    }

    [Theory, InlineData(16 / 9d), InlineData(21 / 9d), InlineData(9 / 16d), InlineData(1)]
    public void Every_moment_is_a_real_number_and_the_rings_only_run_outwards(double aspect)
    {
        var before = RippleWave.At(0, aspect);
        for (double t = 0; t <= End + 1; t += 1 / 120d)
        {
            var now = RippleWave.At(t, aspect);
            foreach (var n in (double[])[now.Radius, now.Width, now.Power, now.Sparks, now.RearRadius, now.RearWidth, now.RearPower, now.Film])
                Assert.True(double.IsFinite(n) && n >= 0, $"{now} at {t:0.00}");
            Assert.True(now.Width > 0 && now.RearWidth > 0);
            Assert.True(now.Power <= 1 && now.RearPower <= 1 && now.Sparks <= 1 && now.Film <= 1);
            Assert.InRange(now.Radius - before.Radius, 0, 0.05);
            Assert.True(now.RearRadius <= now.Radius, $"the second ring overtakes at {t:0.00}");
            before = now;
        }
    }

    [Fact]
    public void News_that_asks_for_care_has_no_green_or_blue_side()
    {
        foreach (var cue in (GlowCue[])[GlowCue.Low, GlowCue.Failure, GlowCue.Disconnected, GlowCue.Attention])
        {
            var (a, b, c) = GlowCentre.Colours(cue, null);
            foreach (var colour in (System.Windows.Media.Color[])[a, b, c])
                Assert.True(colour.R >= Math.Max(colour.G, colour.B) - 2, $"{cue} shows {colour}");
        }
    }

    [Theory]
    [InlineData("Liquid")]
    [InlineData("Tide")]
    [InlineData("Stars")]
    [InlineData("Strings")]
    [InlineData("Eclipse")]
    public void A_finished_ripple_and_its_picture_leave_memory(string scene)
    {
        WpfTest.Run(() =>
        {
            var (ripple, picture) = Finished(scene);
            for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            Assert.False(picture.IsAlive, "the picture of the screen is still held");
            Assert.False(ripple.IsAlive, "the ripple is still held");
        });

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static (WeakReference, WeakReference) Finished(string scene)
        {
            var picture = System.Windows.Media.Imaging.BitmapSource.Create(4, 4, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[64], 16);
            picture.Freeze();
            var ripple = new GlowCentre(320, 180, GlowCue.Charging, 100, null, scene: new ChargeScene(64, ChargeScene.Named(scene)));
            ripple.Behind(picture, [new Rect(0, 0, 0.5, 0.5)]);
            ripple.Draw(1);
            ripple.Release();
            return (new WeakReference(ripple), new WeakReference(picture));
        }
    }

    [Fact]
    public void It_gets_fainter_with_the_slider_like_the_light()
    {
        Assert.Equal(1, GlowCentre.Strength(100), 6);
        Assert.True(GlowCentre.Strength(10) <= 0.2 + 1e-9);
        for (var p = 20; p <= 100; p += 10) Assert.True(GlowCentre.Strength(p) > GlowCentre.Strength(p - 10));
    }

    [Fact]
    public void Windows_missing_from_the_picture_are_found_on_their_own_screen_only()
    {
        var second = new Int32Rect(1920, 0, 1000, 500);
        Interop.Native.RECT At(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };
        Assert.Equal(new Rect(0.1, 0.2, 0.2, 0.4), EdgeLight.Part(second, At(2020, 100, 2220, 300))!.Value);
        Assert.Equal(new Rect(0, 0, 0.1, 0.1), EdgeLight.Part(second, At(1800, -50, 2020, 50))!.Value);   // half on the screen before it
        Assert.Null(EdgeLight.Part(second, At(0, 0, 1920, 500)));
    }

    [Fact]
    public void The_ripple_is_on_for_old_settings_and_can_be_turned_off()
    {
        Assert.True(JsonSerializer.Deserialize<FeedbackSettings>("""{"Glow":true}""")!.Ripple);
        Assert.False(JsonSerializer.Deserialize<FeedbackSettings>("""{"Glow":true,"Ripple":false}""")!.Ripple);
    }

    [Fact]
    public void Its_window_lets_clicks_through_and_never_takes_the_keyboard()
    {
        WpfTest.Run(() =>
        {
            var window = EdgeLight.Strip(new Int32Rect(-9000, 0, 320, 179), 1, new GlowCentre(320, 179, GlowCue.Charging, 100, null));
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
                const int through = 0x20, noActivate = 0x08000000;
                Assert.Equal(through | noActivate, (int)Interop.Native.GetWindowLongPtr(hwnd, -20) & (through | noActivate));
                Assert.False(window.ShowActivated);
            }
            finally { window.Close(); }
        });
    }
}
