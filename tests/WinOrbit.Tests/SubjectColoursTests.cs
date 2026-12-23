using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

public class SubjectColoursTests
{
    private static readonly Color Green = Color.FromRgb(0x30, 0xD1, 0x58), Blue = Color.FromRgb(0x0A, 0x84, 0xFF);

    [Fact]
    public void A_white_accent_never_makes_the_sound_white()
    {
        Assert.Equal(Green, SubjectColours.Pick(null, Green, Colors.White, colourful: false));
        Assert.Equal(Green, SubjectColours.Pick(null, Green, Colors.White, colourful: true));
        Assert.Equal("T.Own.sound", SubjectColours.KeyFor(Glyph.Volume));
        Assert.Equal("T.Own.sound", SubjectColours.KeyFor(Glyph.Mute));
        Assert.Equal(Green, SubjectColours.All.Single(s => s.Id == "sound").Colour);
    }

    [Fact]
    public void Own_colours_off_takes_an_accent_that_has_a_colour() =>
        Assert.Equal(Blue, SubjectColours.Pick(null, Green, Blue, colourful: false));

    [Fact]
    public void A_choice_wins()
    {
        Assert.Equal(Color.FromRgb(1, 2, 3), SubjectColours.Pick("#010203", Green, Blue, true));
        Assert.Equal(Colors.White, SubjectColours.Pick("accent", Green, Colors.White, true));
        Assert.Equal(Green, SubjectColours.Pick("nonsense", Green, Blue, true));
        Assert.Equal(Green, SubjectColours.Pick("", Green, Blue, true));
    }

    [Fact]
    public void The_control_centre_keeps_the_accent_until_a_colour_is_chosen()
    {
        var s = new GeneralSettings();
        Assert.Equal("T.Accent", SubjectColours.ControlKey(s, "sound"));
        SubjectColours.Choose(s, "sound", "#FF0000");
        Assert.Equal("T.Own.sound", SubjectColours.ControlKey(s, "sound"));
        SubjectColours.Choose(s, "sound", null);
        Assert.Empty(s.SubjectColours);
    }

    [Fact]
    public void Every_colour_reads_on_dark_and_light_glass()
    {
        foreach (var (dark, tint) in new[] { (true, Color.FromRgb(0x12, 0x15, 0x1C)), (false, Color.FromRgb(0xF6, 0xF8, 0xFC)) })
            foreach (var s in SubjectColours.All)
                Assert.True(ColorMath.Contrast(ThemeEngine.Readable(s.Colour, dark, tint), tint) >= 4.5, s.Id);
        Assert.Equal(SubjectColours.All.Length, SubjectColours.All.Select(s => s.Id).Distinct().Count());
    }
}
