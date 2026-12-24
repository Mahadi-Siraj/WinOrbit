using System.Windows.Media.Imaging;
using WinOrbit.Design;
using Xunit;

namespace WinOrbit.Tests;

public class MadeCoverTests
{
    [Fact]
    public void A_title_cut_through_an_emoji_still_gets_a_cover() => WpfTest.Run(() => Assert.NotNull(MadeCover.Draw("Night \ud83c", "", 64)));

    [Fact]
    public void The_same_song_always_gets_the_same_cover()
    {
        Assert.Equal(MadeCover.Number("Night Drive"), MadeCover.Number(" night drive "));
        Assert.Equal(MadeCover.Arcs("Night Drive"), MadeCover.Arcs("Night Drive"));
        Assert.NotEqual(MadeCover.Arcs("Night Drive"), MadeCover.Arcs("Night Diver"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?!")]
    [InlineData("A")]
    [InlineData("夜に駆ける")]
    [InlineData("A very long name for a song that goes on and on and on")]
    public void Every_name_works(string title)
    {
        var arcs = MadeCover.Arcs(title);
        Assert.InRange(arcs.Count, 1, 13);
        Assert.All(arcs, a => { Assert.InRange(a.Radius, 0.05, 1); Assert.InRange(a.Sweep, 70, 300); });
        WpfTest.Run(() =>
        {
            var cover = MadeCover.Draw(title, "", 64);
            var px = new byte[64 * 64 * 4];
            cover.CopyPixels(px, 64 * 4, 0);
            Assert.True(cover.IsFrozen);
            for (var i = 3; i < px.Length; i += 4) Assert.Equal(255, px[i]);   // no see-through edges
            if (Environment.GetEnvironmentVariable("COVER_SHEET") is { } folder) Sheet(folder);
        });
    }

    private static void Sheet(string folder)
    {
        (string, string)[] songs = [("Night Drive", "Nobody"), ("Blinding Lights", "The Weeknd"), ("Save Your Tears", "The Weeknd"), ("夜に駆ける", "YOASOBI"), ("One", "U2"), ("Podcast 41", ""), ("Clair de Lune", "Debussy"), ("Resonance", "Home")];
        for (var i = 0; i < songs.Length; i++)
        {
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(MadeCover.Draw(songs[i].Item1, songs[i].Item2, 300)) } };
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, $"cover{i}.png"));
            png.Save(file);
        }
    }
}
