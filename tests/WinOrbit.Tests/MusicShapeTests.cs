using System.Buffers.Binary;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Capture;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class MusicShapeTests
{
    private static readonly AudioMath.Format Float48 = new(48000, 2, 32, true);

    /// <summary>Bass, voice and treble after a second and a half of the given tones (frequency, strength).</summary>
    private static double[] Hear(int rate, params (double Hz, double Strength)[] tones) => Hear(new SoundBands(rate), rate, 1.5, tones);

    private static double[] Hear(SoundBands ear, int rate, double seconds, params (double Hz, double Strength)[] tones)
    {
        var frames = (int)(rate * seconds);
        var data = new byte[frames * 8];
        for (var i = 0; i < frames; i++)
        {
            var v = (float)tones.Sum(t => t.Strength * Math.Sin(2 * Math.PI * t.Hz * i / rate));
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i * 8), v);
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i * 8 + 4), v);
        }
        ear.Add(data, frames, Float48 with { Rate = rate });
        var three = new double[3];
        SoundBands.Group(ear.Levels, three);
        return three;
    }

    [Theory]
    [InlineData(48000, 70, 0), InlineData(48000, 700, 1), InlineData(48000, 4500, 2)]
    [InlineData(44100, 70, 0), InlineData(44100, 700, 1), InlineData(192000, 4500, 2)]
    public void Each_pitch_moves_its_own_part(int rate, double hz, int part)
    {
        var heard = Hear(rate, (hz, 0.3));
        Assert.True(heard[part] > 0.5, string.Join(' ', heard));
        for (var i = 0; i < 3; i++) if (i != part) Assert.True(heard[i] < heard[part] / 2, string.Join(' ', heard));
    }

    [Fact]
    public void Silence_and_hiss_show_nothing()
    {
        Assert.All(Hear(48000, (700, 0)), v => Assert.Equal(0, v, 3));
        Assert.All(Hear(48000, (700, 0.0001)), v => Assert.True(v < 0.15));
    }

    [Fact]
    public void A_quiet_player_moves_the_shape_like_a_loud_one()
    {
        var loud = Hear(48000, (70, 0.4), (700, 0.2));
        var quiet = Hear(48000, (70, 0.04), (700, 0.02));
        for (var i = 0; i < 2; i++) Assert.Equal(loud[i], quiet[i], 1);
    }

    [Fact]
    public void A_drop_in_the_music_is_seen_at_once()
    {
        var ear = new SoundBands(48000);
        var before = Hear(ear, 48000, 1.5, (70, 0.4));
        var after = Hear(ear, 48000, 0.2, (70, 0.04));
        Assert.True(after[0] < before[0] * 0.6, $"{before[0]} {after[0]}");
    }

    [Fact]
    public void Made_up_music_stays_in_range_and_beats_less_than_three_times_a_second()
    {
        var bands = new double[SoundBands.Count];
        var beats = 0; var up = false;
        for (var t = 0.0; t < 10; t += 0.02)
        {
            SoundBands.Guess(1, t, bands);
            Assert.All(bands, b => Assert.InRange(b, 0, 1));
            SoundBands.Pretend(t, bands);
            Assert.All(bands, b => Assert.InRange(b, 0, 1));
            var high = bands[1] > 0.5;
            if (high && !up) beats++;
            up = high;
        }
        Assert.InRange(beats, 10, 29);
    }

    [Fact]
    public void Wave_and_liquid_rest_at_their_ends_and_stay_inside()
    {
        for (var t = 0.0; t < 8; t += 0.13)
            for (var x = 0.0; x <= 1.0001; x += 0.05)
            {
                Assert.InRange(Equalizer.WaveAt(x, t, 1, 1, 1), -1, 1);
                Assert.InRange(Equalizer.Drops(x, t, 1, 1, 1), 0, 1);
            }
        Assert.Equal(0, Equalizer.WaveAt(0, 3, 1, 1, 1), 6);
        Assert.Equal(0, Equalizer.WaveAt(1, 3, 1, 1, 1), 6);
        Assert.True(Equalizer.Drops(0.2, 0, 1, 0, 0) > Equalizer.Drops(0.52, 0, 1, 0, 0) * 2);   // the bass swells its own drop
    }

    [Theory]
    [InlineData(1360, 800), InlineData(800, 1360), InlineData(3440, 1440), InlineData(200, 120)]
    public void The_way_round_the_screen_is_even_and_points_inwards(double w, double h)
    {
        var spots = SoundEdge.Round(w, h, 10, 50, 15);
        Assert.Equal(0, spots[0].Pitch, 6);
        Assert.Equal(1, spots[spots.Length / 2].Pitch, 6);
        Assert.Equal(1, spots[0].Room, 6);
        Assert.Equal(10, spots[spots.Length / 2].At.Y, 6);   // the treble is in the middle of the top
        Assert.Equal(w / 2, spots[spots.Length / 2].At.X, 6);
        for (var i = 0; i < spots.Length; i++)
        {
            var (at, into, pitch, room) = spots[i];
            Assert.InRange(room, 0, 1);
            Assert.Equal(1, into.Length, 6);
            Assert.InRange(at.X, 9.99, w - 9.99);
            Assert.InRange(at.Y, 9.99, h - 9.99);
            var further = at + into * 5;
            Assert.True((further - new Point(w / 2, h / 2)).Length < (at - new Point(w / 2, h / 2)).Length);
            Assert.InRange((spots[(i + 1) % spots.Length].At - at).Length, 1, 19);
            Assert.Equal(pitch, spots[(spots.Length - i) % spots.Length].Pitch, 6);   // both sides alike
        }
    }

    [Fact]
    public void Between_two_bands_the_edge_is_smooth()
    {
        double[] bands = [0, 1, 0.5];
        Assert.Equal(0, SoundEdge.Between(bands, 0));
        Assert.Equal(1, SoundEdge.Between(bands, 0.5));
        Assert.Equal(0.5, SoundEdge.Between(bands, 1));
        Assert.InRange(SoundEdge.Between(bands, 0.25), 0.49, 0.51);
    }

    [Fact]
    public void Every_look_draws_something_of_its_own() => WpfTest.Run(() =>
    {
        var seen = new HashSet<string>();
        foreach (var look in Equalizer.Looks)
        {
            var shape = new Equalizer { Look = look, Height = 28, External = true };
            shape.Tint(Colors.White);
            shape.Measure(new Size(200, 28));
            shape.Arrange(new Rect(shape.DesiredSize));
            shape.Levels(0.9, 0.6, 0.3);
            shape.UpdateLayout();
            var picture = new RenderTargetBitmap((int)Math.Ceiling(shape.ActualWidth), 28, 96, 96, PixelFormats.Pbgra32);
            picture.Render(shape);
            var px = new byte[picture.PixelWidth * 28 * 4];
            picture.CopyPixels(px, picture.PixelWidth * 4, 0);
            Assert.InRange(px.Count(p => p > 100) / (double)px.Length, 0.05, 0.9);
            seen.Add(Convert.ToBase64String(px));
        }
        Assert.Equal(Equalizer.Looks.Length, seen.Count);
    });

    [Fact]
    public void A_shape_scrolled_out_of_view_or_in_a_minimised_window_stands_still() => WpfTest.Run(() =>
    {
        var shape = new Equalizer();
        var page = new StackPanel { Children = { shape, new Border { Height = 2000 } } };
        var scroller = new ScrollViewer { Content = page };
        var window = new Window { Width = 300, Height = 200, Left = -4000, Top = -4000, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Content = scroller };
        try
        {
            window.Show();
            shape.Set(true);
            window.UpdateLayout();
            if (Motion.Still) return;   // Windows' own animations are off on this PC: nothing ever moves
            Assert.True(shape.Moves);
            scroller.ScrollToVerticalOffset(900);
            window.UpdateLayout();
            Assert.False(shape.Moves);
            scroller.ScrollToVerticalOffset(0);
            window.UpdateLayout();
            Assert.True(shape.Moves);
            window.WindowState = WindowState.Minimized;
            Assert.False(shape.Moves);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void Old_settings_keep_the_bars_and_the_light()
    {
        Assert.Equal("Bars", new IslandSettings().SoundLook);
        Assert.True(new MusicModeSettings().EdgeLight);
        Assert.False(new MusicModeSettings().EdgeSound);
        WpfTest.Run(() => Assert.Equal("Bars", new Equalizer { Look = "Something else" }.Look));
    }
}
