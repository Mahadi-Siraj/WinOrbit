using WinOrbit.Design;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class SongReliefTests
{
    [Fact]
    public void A_chorus_stands_out_even_in_a_loud_song()
    {
        var s = new SongRelief();
        for (var i = 0; i < 60; i++) for (var n = 0; n < 10; n++) s.Hear((i + 0.5) / SongRelief.Places, i is >= 20 and < 40 ? 0.9 : 0.6);
        var h = s.Heights();
        Assert.True(h[30] > 0.95);
        Assert.InRange(h[5], 0.05, 0.5);
        Assert.Equal(0, h[70]);                         // not heard yet
        Assert.InRange(SongLine.Soft(h, 19), h[5], h[30]);
        Assert.Equal(0, SongLine.Soft(h, 60));          // the line stays flat ahead of the song
    }

    [Fact]
    public void Silence_an_even_song_and_odd_places_draw_no_nonsense()
    {
        var silent = new SongRelief();
        silent.Hear(0.5, 0);
        Assert.All(silent.Heights(), v => Assert.Equal(0, v));
        var even = new SongRelief();
        for (var i = 0; i <= 200; i++) even.Hear(i / 200.0, 0.5);
        Assert.All(even.Heights(), v => Assert.InRange(v, 0.9, 1));
        var before = even.Version;
        even.Hear(double.NaN, 1); even.Hear(-0.1, 1); even.Hear(1.2, 1); even.Hear(double.PositiveInfinity, 1);
        Assert.Equal(before, even.Version);
    }

    [Fact]
    public void A_song_keeps_its_shape_and_old_ones_go()
    {
        Assert.Null(SongReliefs.Key("Live radio", "", TimeSpan.Zero));
        Assert.Null(SongReliefs.Key("Clip", "", TimeSpan.FromSeconds(12)));
        Assert.Null(SongReliefs.Key("", "Someone", TimeSpan.FromMinutes(3)));
        Assert.NotEqual(SongReliefs.Key("Song", "A", TimeSpan.FromSeconds(180)), SongReliefs.Key("Song", "A", TimeSpan.FromSeconds(240)));   // a remix
    }

    [Fact]
    public void The_line_fits_its_box() => WpfTest.Run(() =>
    {
        var h = Enumerable.Range(0, SongRelief.Places).Select(i => i < 80 ? 0.2 + 0.8 * (i % 7) / 6 : 0).ToArray();
        foreach (var heights in new[] { null, new double[SongRelief.Places], h })
            foreach (var (w, tall, inset) in new[] { (300.0, 22.0, 11.0), (150.0, 16.0, 0.0), (40.0, 6.0, 2.0) })
            {
                var b = SongLine.Build(heights, w, tall, 5, inset).Bounds;
                Assert.InRange(b.Left, -0.01, 0.01);
                Assert.InRange(b.Right, w - 0.01, w + 0.01);
                Assert.InRange(b.Height, 4.9, tall + 0.01);
                Assert.Equal(tall / 2, b.Top + b.Height / 2, 1);
            }
    });
}
