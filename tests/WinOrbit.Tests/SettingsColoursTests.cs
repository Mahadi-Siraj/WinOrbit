using System.Windows.Media;
using WinOrbit.Design;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

public class SettingsColoursTests
{
    private static readonly Color Dark = Color.FromRgb(0x12, 0x15, 0x1C), Light = Color.FromRgb(0xF6, 0xF8, 0xFC);

    [Theory]
    [InlineData("#EEF1F5")]
    [InlineData("#1C2128")]
    [InlineData("#FFFFFF")]
    [InlineData("#8A8D91")]
    public void Without_a_colour_the_settings_are_green_and_readable(string chosen)
    {
        foreach (var dark in new[] { true, false })
        {
            var tint = dark ? Dark : Light;
            // As the theme hands it over: already lit for the mode.
            var own = SettingsColours.Accent(ColorMath.ForMode(ColorMath.Parse(chosen), dark), dark, tint);
            Assert.NotNull(own);
            var (hue, saturation, _) = ColorMath.ToHsl(own!.Value);
            Assert.InRange(hue, 110, 160);
            Assert.True(saturation > 0.4);
            Assert.True(ColorMath.Contrast(own.Value, tint) >= 4.5);
            Assert.True(ColorMath.Contrast(own.Value, SurfaceTokens.OnAccent(own.Value)) >= 4.5);
        }
    }

    [Fact]
    public void A_chosen_colour_stays()
    {
        foreach (var preset in AccentPresets.All.Where(p => p.Name != "White"))
        {
            Assert.Null(SettingsColours.Accent(ColorMath.ForMode(ColorMath.Parse(preset.Dark), true), true, Dark));
            Assert.Null(SettingsColours.Accent(ColorMath.ForMode(ColorMath.Parse(preset.Light), false), false, Light));
        }
    }

    [Fact]
    public void Icons_have_the_colour_of_their_subject()
    {
        Assert.Equal("T.Icon.Blue", SettingsColours.Icon(Glyph.Wifi));
        Assert.Equal("T.Icon.Green", SettingsColours.Icon(Glyph.Battery));
        Assert.Equal("T.Icon.Pink", SettingsColours.Icon(Glyph.Music));
        Assert.Equal("T.Text2", SettingsColours.Icon("?"));
        foreach (var (key, colour) in SettingsColours.Icons)
        {
            Assert.True(ColorMath.Contrast(ThemeEngine.Readable(colour, true, Dark), Dark) >= 4.5, key);
            Assert.True(ColorMath.Contrast(ThemeEngine.Readable(colour, false, Light), Light) >= 4.5, key);
        }
    }
}
