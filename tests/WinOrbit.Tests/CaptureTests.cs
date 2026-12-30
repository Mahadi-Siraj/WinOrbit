using System.IO;
using System.Windows;
using WinOrbit.Capture;
using WinOrbit.Interop;
using Xunit;

namespace WinOrbit.Tests;

public class ScreenCaptureTests
{
    [Fact]
    public void The_front_most_window_under_the_pointer_is_picked()
    {
        var front = new CaptureWindow(1, new Int32Rect(100, 100, 400, 300), false);
        var back = new CaptureWindow(2, new Int32Rect(0, 0, 1920, 1080), true);
        var list = new[] { front, back };
        Assert.Equal(front, ScreenCapture.WindowAt(list, 150, 150));
        Assert.Equal(back, ScreenCapture.WindowAt(list, 50, 50));
        Assert.Equal(back, ScreenCapture.WindowAt(list, 500, 150));    // right edge is exclusive
        Assert.Null(ScreenCapture.WindowAt(list, 1920, 10));
    }

    [Fact]
    public void Windows_only_count_when_they_reach_the_screen()
    {
        var screen = new Int32Rect(0, 0, 1920, 1080);
        Assert.True(ScreenCapture.Overlaps(screen, new Native.RECT { Left = 1900, Top = 10, Right = 2500, Bottom = 400 }));
        Assert.False(ScreenCapture.Overlaps(screen, new Native.RECT { Left = 1920, Top = 10, Right = 2500, Bottom = 400 }));
        Assert.False(ScreenCapture.Overlaps(screen, new Native.RECT { Left = -32000, Top = -32000, Right = -31800, Bottom = -31970 }));   // minimised
    }

    [Fact]
    public void Files_are_named_like_Windows_names_them_and_never_overwrite()
    {
        var at = new DateTime(2026, 12, 3, 9, 5, 7);
        Assert.Equal("Screenshot 2026-12-03 090507.png", ScreenCapture.PhotoName(at));
        Assert.Equal("Screen Recording 2026-12-03 090507.mp4", ScreenCapture.VideoName(at));
        var taken = new HashSet<string> { Path.Combine("d", "a.png"), Path.Combine("d", "a (2).png") };
        Assert.Equal(Path.Combine("d", "a (3).png"), ScreenCapture.Unique("d", "a.png", taken.Contains));
        Assert.Equal(Path.Combine("d", "b.png"), ScreenCapture.Unique("d", "b.png", taken.Contains));
    }

    [Fact]
    public void The_recorded_area_stays_on_screen_with_even_sides()
    {
        Assert.Equal(new Int32Rect(10, 20, 300, 200), ScreenCapture.EvenArea(new Int32Rect(10, 20, 301, 201), 1920, 1080));
        Assert.Equal(new Int32Rect(0, 0, 100, 100), ScreenCapture.EvenArea(new Int32Rect(-50, -50, 150, 150), 1920, 1080));
        Assert.Equal(new Int32Rect(1800, 1000, 120, 80), ScreenCapture.EvenArea(new Int32Rect(1800, 1000, 500, 500), 1920, 1080));
        Assert.Null(ScreenCapture.EvenArea(new Int32Rect(10, 10, 30, 300), 1920, 1080));          // too thin
        Assert.Null(ScreenCapture.EvenArea(new Int32Rect(5000, 10, 300, 300), 1920, 1080));       // off screen
    }

    [Fact]
    public void Videos_fit_4K_either_way_round_and_keep_their_shape()
    {
        Assert.Equal((1920, 1080), ScreenCapture.OutputSize(1920, 1080));
        Assert.Equal((3840, 2160), ScreenCapture.OutputSize(3840, 2160));
        Assert.Equal((3840, 1080), ScreenCapture.OutputSize(7680, 2160));    // a very wide area
        Assert.Equal((2160, 3840), ScreenCapture.OutputSize(2160, 3840));    // portrait
        var (w, h) = ScreenCapture.OutputSize(5120, 2880);
        Assert.True(w <= 3840 && h <= 2160 && w % 2 == 0 && h % 2 == 0);
        Assert.Equal(16.0 / 9, (double)w / h, 2);
    }

    [Fact]
    public void Bitrate_is_generous_but_bounded()
    {
        Assert.Equal(2_000_000u, ScreenCapture.Bitrate(64, 64, 30));
        Assert.Equal(14_929_920u, ScreenCapture.Bitrate(1920, 1080, 60));
        Assert.Equal(50_000_000u, ScreenCapture.Bitrate(3840, 2160, 60));
    }

    [Fact]
    public void Times_and_sizes_read_short()
    {
        Assert.Equal("0:05", Services.Fmt.Clock(TimeSpan.FromSeconds(5.9)));
        Assert.Equal("12:34", Services.Fmt.Clock(new TimeSpan(0, 12, 34)));
        Assert.Equal("1:02:03", Services.Fmt.Clock(new TimeSpan(1, 2, 3)));
        Assert.Equal("0:00", Services.Fmt.Clock(TimeSpan.FromSeconds(-3)));
        Assert.Equal("1 KB", Services.Fmt.Size(1100));
        Assert.Equal("12.5 MB", Services.Fmt.Size(13_107_200));
        Assert.Equal("2.0 GB", Services.Fmt.Size(2L << 30));
    }
}

public class CaptureAreaEditingTests
{
    private static readonly Rect Sel = new(100, 100, 200, 100);

    [Theory]
    [InlineData(200, 150, "move")]
    [InlineData(100, 150, "l")]
    [InlineData(303, 150, "r")]
    [InlineData(200, 97, "t")]
    [InlineData(200, 200, "b")]
    [InlineData(98, 98, "tl")]
    [InlineData(300, 200, "br")]
    [InlineData(300, 100, "tr")]
    [InlineData(100, 200, "bl")]
    [InlineData(50, 50, "")]
    [InlineData(320, 150, "")]
    public void A_press_takes_an_edge_a_corner_the_middle_or_nothing(double x, double y, string grab) =>
        Assert.Equal(grab, CaptureArea.GrabAt(Sel, new Point(x, y), 6));

    [Fact]
    public void The_size_pill_sits_under_the_area_but_steps_around_the_bar_and_the_screen_edge()
    {
        var screen = new Size(1920, 1080);
        var pill = new Size(80, 20);
        var bar = new Rect(560, 980, 800, 70);
        Assert.Equal(new Rect(160, 208, 80, 20), CaptureArea.PillAt(Sel, pill, screen, bar));                       // under
        var low = new Rect(500, 300, 900, 670);                                                                          // ends just above the bar
        Assert.Equal(new Rect(910, 272, 80, 20), CaptureArea.PillAt(low, pill, screen, bar));                       // so above it
        var full = new Rect(0, 0, 1920, 1080);
        Assert.Equal(new Rect(920, 8, 80, 20), CaptureArea.PillAt(full, pill, screen, bar));                         // inside, at the top
        Assert.Equal(new Rect(160, 208, 80, 20), CaptureArea.PillAt(Sel, pill, screen, Rect.Empty));
    }

    [Theory]
    [InlineData(null, true)]        // the shortcut again
    [InlineData("video", true)]
    [InlineData("photo", false)]    // the island's Screenshot tile
    [InlineData("text", false)]
    public void Only_the_shortcut_or_video_ends_a_recording(string? mode, bool ends) => Assert.Equal(ends, ScreenCapture.EndsRecording(mode));

    [Fact]
    public void Moving_keeps_the_area_on_screen()
    {
        var screen = new Rect(0, 0, 1920, 1080);
        Assert.Equal(new Rect(150, 120, 200, 100), CaptureArea.Adjust(Sel, "move", new Vector(50, 20), screen, 32));
        Assert.Equal(new Rect(0, 0, 200, 100), CaptureArea.Adjust(Sel, "move", new Vector(-500, -500), screen, 32));
        Assert.Equal(new Rect(1720, 980, 200, 100), CaptureArea.Adjust(Sel, "move", new Vector(5000, 5000), screen, 32));
    }

    [Fact]
    public void Resizing_never_flips_or_shrinks_below_the_minimum_or_leaves_the_screen()
    {
        var screen = new Rect(0, 0, 1920, 1080);
        Assert.Equal(new Rect(80, 100, 220, 100), CaptureArea.Adjust(Sel, "l", new Vector(-20, 999), screen, 32));
        Assert.Equal(new Rect(268, 100, 32, 100), CaptureArea.Adjust(Sel, "l", new Vector(500, 0), screen, 32));
        Assert.Equal(new Rect(100, 100, 200, 32), CaptureArea.Adjust(Sel, "b", new Vector(0, -500), screen, 32));
        Assert.Equal(new Rect(0, 0, 300, 200), CaptureArea.Adjust(Sel, "tl", new Vector(-500, -500), screen, 32));
        Assert.Equal(new Rect(100, 100, 1820, 980), CaptureArea.Adjust(Sel, "br", new Vector(5000, 5000), screen, 32));
    }

    [Theory]
    [InlineData(0, 500, 10, 100, "l")]
    [InlineData(1910, 500, 10, 100, "r")]
    [InlineData(500, 0, 100, 10, "t")]
    [InlineData(500, 1070, 100, 10, "b")]
    public void A_sliver_against_the_screens_edge_can_still_be_taken_hold_of(double x, double y, double w, double h, string grab)
    {
        var screen = new Rect(0, 0, 1920, 1080);
        var area = CaptureArea.Adjust(new Rect(x, y, w, h), grab, new Vector(5, 5), screen, 16);
        Assert.True(screen.Contains(area));
    }
}

public class RecordingSoundTests
{
    private static byte[] WaveFormat(ushort tag, ushort channels, int rate, ushort bits, ushort? sub = null)
    {
        var b = new byte[sub is null ? 18 : 40];
        BitConverter.GetBytes(tag).CopyTo(b, 0);
        BitConverter.GetBytes(channels).CopyTo(b, 2);
        BitConverter.GetBytes(rate).CopyTo(b, 4);
        BitConverter.GetBytes((ushort)(channels * bits / 8)).CopyTo(b, 12);
        BitConverter.GetBytes(bits).CopyTo(b, 14);
        if (sub is { } s) BitConverter.GetBytes(s).CopyTo(b, 24);
        return b;
    }

    [Fact]
    public void Common_Windows_mix_formats_are_understood()
    {
        Assert.Equal(new AudioMath.Format(48_000, 2, 32, true), AudioMath.ParseFormat(WaveFormat(0xFFFE, 2, 48_000, 32, 3)));
        Assert.Equal(new AudioMath.Format(44_100, 2, 16, false), AudioMath.ParseFormat(WaveFormat(1, 2, 44_100, 16)));
        Assert.Equal(new AudioMath.Format(96_000, 6, 24, false), AudioMath.ParseFormat(WaveFormat(0xFFFE, 6, 96_000, 24, 1)));
    }

    [Fact]
    public void Odd_or_broken_formats_are_refused_rather_than_recorded_as_noise()
    {
        Assert.Null(AudioMath.ParseFormat(new byte[10]));
        Assert.Null(AudioMath.ParseFormat(WaveFormat(0x55, 2, 44_100, 16)));              // MP3
        Assert.Null(AudioMath.ParseFormat(WaveFormat(3, 2, 48_000, 64)));                  // 64-bit float
        Assert.Null(AudioMath.ParseFormat(WaveFormat(1, 0, 48_000, 16)));
        Assert.Null(AudioMath.ParseFormat(WaveFormat(0xFFFE, 2, 48_000, 16, 2)));          // ADPCM sub-format
    }

    [Theory]
    [InlineData(44_100, 44_100)]
    [InlineData(48_000, 48_000)]
    [InlineData(96_000, 48_000)]
    [InlineData(192_000, 48_000)]
    [InlineData(22_050, 48_000)]
    public void Sound_is_kept_at_a_rate_AAC_takes(int rate, int output) => Assert.Equal(output, AudioMath.OutputRate(rate));

    [Fact]
    public void Float_stereo_becomes_16_bit_and_loud_peaks_are_clipped_not_wrapped()
    {
        var f = new AudioMath.Format(48_000, 2, 32, true);
        var src = new float[] { 0.5f, -0.5f, 2f, -2f };
        var bytes = new byte[src.Length * 4];
        Buffer.BlockCopy(src, 0, bytes, 0, bytes.Length);
        var dst = new short[4];
        AudioMath.ToStereo16(bytes, 2, f, dst);
        Assert.Equal(new short[] { 16384, -16384, 32767, -32768 }, dst);
    }

    [Fact]
    public void Mono_plays_on_both_sides_and_surround_keeps_the_dialogue()
    {
        var mono = new AudioMath.Format(48_000, 1, 16, false);
        var dst = new short[2];
        AudioMath.ToStereo16(BitConverter.GetBytes((short)1000), 1, mono, dst);
        Assert.Equal(new short[] { 1000, 1000 }, dst);

        // 5.1 as 24-bit: left 0, right 0, centre ½ → both sides about 0.354.
        var surround = new AudioMath.Format(48_000, 6, 24, false);
        var frame = new byte[18];
        frame[6] = 0x00; frame[7] = 0x00; frame[8] = 0x40;   // centre = 0x400000 = ½
        AudioMath.ToStereo16(frame, 1, surround, dst);
        Assert.InRange(dst[0], 11580, 11590);
        Assert.Equal(dst[0], dst[1]);
    }

    [Fact]
    public void Gaps_are_filled_with_silence_and_overlaps_are_trimmed()
    {
        Assert.Equal((0L, 0), AudioMath.Place(written: 4800, at: 4810, frames: 480, tolerance: 48));
        Assert.Equal((5200L, 0), AudioMath.Place(written: 4800, at: 10_000, frames: 480, tolerance: 48));
        Assert.Equal((0L, 300), AudioMath.Place(written: 5100, at: 4800, frames: 480, tolerance: 48));
        Assert.Equal((0L, 480), AudioMath.Place(written: 9000, at: 4800, frames: 480, tolerance: 48));   // all old: dropped
    }

    [Fact]
    public void Resampling_keeps_the_length_and_carries_over_between_blocks()
    {
        var r = new AudioMath.Resampler(96_000, 48_000);
        var total = 0;
        for (var block = 0; block < 10; block++)
        {
            var input = new short[960 * 2];   // 10 ms at 96 kHz
            for (var i = 0; i < 960; i++) { input[2 * i] = 1000; input[2 * i + 1] = -1000; }
            var output = r.Process(input);
            total += output.Length / 2;
            for (var i = 0; i < output.Length; i += 2) { Assert.Equal(1000, output[i]); Assert.Equal(-1000, output[i + 1]); }
        }
        Assert.InRange(total, 4799, 4800);    // 100 ms at 48 kHz

        var up = new AudioMath.Resampler(44_100, 48_000);
        var produced = 0;
        for (var block = 0; block < 100; block++) produced += up.Process(new short[441 * 2]).Length / 2;
        Assert.InRange(produced, 47_998, 48_000);   // one second
    }

    [Theory]
    [InlineData(60, 60, 60)]
    [InlineData(59.94, 60, 59.94)]
    [InlineData(60.05, 60, 60)]
    [InlineData(75, 60, 60)]
    [InlineData(100, 60, 60)]
    [InlineData(120, 60, 60)]
    [InlineData(144, 60, 60)]
    [InlineData(60, 30, 30)]
    [InlineData(144, 30, 30)]
    public void A_recording_has_the_chosen_rate_on_every_screen(double screen, int fps, double expected)
    {
        long due = 0, gap = 10_000_000L / fps;
        var kept = 0;
        for (var i = 0; i < screen * 10; i++) if (Recorder.Keep((long)(i * 1e7 / screen), gap, ref due)) kept++;
        Assert.InRange(kept / 10.0, expected * 0.98, expected * 1.02);
    }

    [Fact]
    public void After_a_still_screen_a_recording_does_not_catch_up()
    {
        long due = 0;
        Assert.True(Recorder.Keep(0, 166_666, ref due));
        Assert.True(Recorder.Keep(50_000_000, 166_666, ref due));
        Assert.False(Recorder.Keep(50_080_000, 166_666, ref due));
        Assert.Equal(50_166_666, due);
    }
}
