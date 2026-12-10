using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

public class PaletteThemeTests
{
    private static IEnumerable<Theme> PaletteLooks => Presets.All.Where(t => Presets.Palettes.Contains(t.Id));

    [Fact]
    public void Every_palette_is_a_built_in_look_that_is_offered()
    {
        Assert.Equal(7, Presets.Palettes.Count);
        var offered = Presets.Offered(Presets.All, "").Select(t => t.Id).ToHashSet();
        Assert.All(Presets.Palettes, id => Assert.Contains(id, offered));
        Assert.All(PaletteLooks, t =>
        {
            Assert.False(t.AccentFromWallpaper);
            Assert.False(t.Gradient.FromWallpaper);
            Assert.Equal(3, t.Gradient.Stops.Count);
        });
    }

    [Fact]
    public void Each_palettes_own_text_is_used_in_both_modes()
    {
        foreach (var t in PaletteLooks)
        {
            var dark = ThemeEngine.TextColour(t.TextDark, true, ColorMath.Parse(t.Dark.Tint), out var ownDark);
            Assert.True(ownDark, t.Id + " dark text");
            Assert.Equal(ColorMath.Parse(t.TextDark), dark);
            ThemeEngine.TextColour(t.TextLight, false, ColorMath.Parse(t.Light.Tint), out var ownLight);
            Assert.True(ownLight, t.Id + " light text");
        }
    }

    [Fact]
    public void Palette_accents_stand_out_from_their_background()
    {
        foreach (var t in PaletteLooks)
        {
            var darkAccent = ColorMath.ForMode(ColorMath.Parse(t.AccentDark), true);
            Assert.True(ColorMath.Contrast(darkAccent, ColorMath.Parse(t.Dark.Tint)) >= 3, t.Id + " dark accent");
            if (t.Mode == ThemeMode.Dark) continue;
            var lightAccent = ColorMath.ForMode(ColorMath.Parse(t.AccentLight), false);
            Assert.True(ColorMath.Contrast(lightAccent, ColorMath.Parse(t.Light.Tint)) >= 3, t.Id + " light accent");
        }
    }

    [Theory]
    [InlineData("", true)]                // no colour of its own
    [InlineData("#555555", true)]         // too faint on a dark tint
    [InlineData("#101010", true)]         // dark text in dark mode
    [InlineData("#80FFFFFF", true)]       // see-through
    [InlineData("nonsense", false)]
    public void A_text_colour_that_would_not_read_falls_back_to_winorbits_own(string hex, bool dark)
    {
        var tint = dark ? Color.FromRgb(0x1E, 0x1E, 0x2E) : Color.FromRgb(0xEF, 0xF1, 0xF5);
        var c = ThemeEngine.TextColour(hex, dark, tint, out var own);
        Assert.False(own);
        Assert.Equal(dark ? Color.FromRgb(0xF5, 0xF7, 0xFB) : Color.FromRgb(0x10, 0x16, 0x22), c);
    }

    [Fact]
    public void Themes_saved_before_palettes_keep_winorbits_own_text()
    {
        var json = """{"Id":"mine","Name":"Mine","AccentDark":"#7FB5FF"}""";
        var t = System.Text.Json.JsonSerializer.Deserialize<Theme>(json)!;
        Assert.Equal("", t.TextDark);
        Assert.Equal("", t.TextLight);
        Assert.Equal("#ABCDEF", new Theme { TextDark = "#ABCDEF" }.Clone().TextDark);
    }
}
