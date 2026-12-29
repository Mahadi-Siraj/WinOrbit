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

public class TextContrastTests
{
    private static Color Over(Color fg, double alpha, Color bg) => Color.FromRgb(
        (byte)Math.Round(fg.R * alpha + bg.R * (1 - alpha)),
        (byte)Math.Round(fg.G * alpha + bg.G * (1 - alpha)),
        (byte)Math.Round(fg.B * alpha + bg.B * (1 - alpha)));

    private static IEnumerable<(string Name, Color Bg)> Backgrounds(Color tint, bool dark)
    {
        yield return ("window", tint);
        yield return ("card", Over(Colors.White, ThemeEngine.CardOpacity(dark), tint));
    }

    public static TheoryData<string, bool> Looks()
    {
        var data = new TheoryData<string, bool>();
        foreach (var t in Presets.All)
        {
            data.Add(t.Id, true);
            if (t.Mode != ThemeMode.Dark) data.Add(t.Id, false);
        }
        return data;
    }

    [Fact]
    public void Small_text_gets_stronger_on_clear_glass_over_the_opposite_wallpaper()
    {
        Color light = Color.FromRgb(0x10, 0x16, 0x22), tint = Color.FromRgb(0xF6, 0xF8, 0xFC), grey = Color.FromRgb(0xB0, 0xB0, 0xB2);
        var plain = ThemeEngine.TextAlphas(light, tint, false);
        var clear = ThemeEngine.TextAlphas(light, tint, false, grey);
        Assert.True(ColorMath.Contrast(Over(light, clear.Faint, grey), grey) >= 4.5 && clear.Faint > plain.Faint);
        Assert.Equal(plain, ThemeEngine.TextAlphas(light, tint, false, tint));   // thick glass keeps its levels
        var hopeless = ThemeEngine.TextAlphas(light, tint, false, Color.FromRgb(0x50, 0x50, 0x50));
        Assert.True(hopeless.Faint < hopeless.Secondary && hopeless.Secondary < 1);   // still a smaller voice than the title
    }

    [Theory]
    [MemberData(nameof(Looks))]
    public void The_faintest_text_reads_on_a_gradient_of_any_colour(string id, bool dark)
    {
        var look = Presets.All.First(t => t.Id == id);
        var tint = ColorMath.Parse(dark ? look.Dark.Tint : look.Light.Tint, dark ? Color.FromRgb(0x12, 0x15, 0x1C) : Color.FromRgb(0xF6, 0xF8, 0xFC));
        var text = ThemeEngine.TextColour(dark ? look.TextDark : look.TextLight, dark, tint, out _);
        var faint = ThemeEngine.TextAlphas(text, tint, dark).Faint;
        for (var hue = 0; hue < 360; hue += 15)
            foreach (var saturation in new[] { 0, 0.4, 1.0 })
            {
                var stop = ThemeEngine.GradientShade(tint, ColorMath.FromHsl(hue, saturation, 0.6), dark, text.Alpha(faint));
                Assert.True(ColorMath.Contrast(Over(text, faint, stop), stop) >= 4.45, $"{id}, {(dark ? "dark" : "light")}, {hue}°, {saturation}: {ColorMath.Contrast(Over(text, faint, stop), stop):0.00}");
            }
    }

    [Theory]
    [MemberData(nameof(Looks))]
    public void Every_text_colour_keeps_4_5_to_1_contrast(string id, bool dark)
    {
        var look = Presets.All.First(t => t.Id == id);
        var tint = ColorMath.Parse(dark ? look.Dark.Tint : look.Light.Tint, dark ? Color.FromRgb(0x12, 0x15, 0x1C) : Color.FromRgb(0xF6, 0xF8, 0xFC));
        var text = ThemeEngine.TextColour(dark ? look.TextDark : look.TextLight, dark, tint, out _);
        var (danger, good, warn) = ThemeEngine.StatusColours(dark, tint);
        var (secondary, faint) = ThemeEngine.TextAlphas(text, tint, dark);
        var colours = new (string, Color, double)[]
        {
            ("text", text, 1), ("secondary", text, secondary), ("faint", text, faint),
            ("danger", danger, 1), ("good", good, 1), ("warn", warn, 1),
        };
        var failures = new List<string>();
        foreach (var (bgName, bg) in Backgrounds(tint, dark))
            foreach (var (name, c, alpha) in colours)
            {
                var ratio = ColorMath.Contrast(Over(c, alpha, bg), bg);
                if (ratio < 4.5) failures.Add($"{name} on {bgName}: {ratio:0.00}");
            }
        Assert.True(failures.Count == 0, $"{id} {(dark ? "dark" : "light")}: " + string.Join(", ", failures));
    }

    [Fact]
    public void Standard_looks_keep_their_designed_levels_and_faint_text_stays_quieter()
    {
        var (sd, fd) = ThemeEngine.TextAlphas(Color.FromRgb(0xF5, 0xF7, 0xFB), Color.FromRgb(0x12, 0x15, 0x1C), true);
        var (sl, fl) = ThemeEngine.TextAlphas(Color.FromRgb(0x10, 0x16, 0x22), Color.FromRgb(0xF6, 0xF8, 0xFC), false);
        Assert.Equal(0.70, sd, 2);
        Assert.Equal(0.68, sl, 2);
        Assert.InRange(fd, 0.50, 0.56);   // raised a little from the old 0.46
        Assert.InRange(fl, 0.60, 0.64);   // raised from the old 0.48
        Assert.True(fd < sd && fl < sl);
        // The standard red, green and amber already pass, so they are unchanged.
        Assert.Equal(Color.FromRgb(0xC4, 0x2B, 0x1C), ThemeEngine.StatusColours(false, Color.FromRgb(0xF6, 0xF8, 0xFC)).Danger);
    }
}
