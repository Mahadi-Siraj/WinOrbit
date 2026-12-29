using WinOrbit.Island;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

public class ControlTintTests
{
    private static readonly string[] Round = ["wifi", "bt", "airplane", "dnd"];
    private static readonly string[] Tiles = ["night", "dark", "saver", "power", "mic", "awake", "focus", "widgets"];

    [Fact]
    public void Round_buttons_have_a_colour_and_a_readable_glyph()
    {
        foreach (var id in Round)
        {
            var fill = ControlTint.Fill(id);
            Assert.NotNull(fill);
            Assert.True(ColorMath.Contrast(ControlTint.GlyphOn(fill!.Value), fill.Value) >= 3, id);
        }
    }

    [Fact]
    public void Tile_icons_read_on_a_white_tile()
    {
        var white = ColorMath.ForMode(ColorMath.Parse("#EEF1F5"), true);
        foreach (var id in Tiles)
            if (ControlTint.Icon(id) is { } c) Assert.True(ColorMath.Contrast(c, white) >= 3, id);
        Assert.True(ColorMath.Contrast(ControlTint.Sun, white) >= 3, "sun");
        Assert.Null(ControlTint.Icon("dark"));
    }

    [Fact]
    public void Coloured_icons_only_on_a_light_accent_and_when_wanted()
    {
        var white = ColorMath.Parse("#EEF1F5");
        Assert.True(ControlTint.TintIcons(white, true));
        Assert.False(ControlTint.TintIcons(white, false));
        Assert.False(ControlTint.TintIcons(ColorMath.Parse("#2463EB"), true));
        Assert.False(ControlTint.TintIcons(ColorMath.Parse("#1C2128"), true));
    }

    [Fact]
    public void Tile_corners_follow_height()
    {
        Assert.Equal(24, QuickTile.TileRadius(90));
        Assert.Equal(14, QuickTile.TileRadius(20));
        Assert.InRange(QuickTile.TileRadius(60), 20, 21);
    }

    [Fact]
    public void Opening_cascade_is_short_and_capped()
    {
        Assert.Equal(0, QuickIntro.DelayMs(0));
        Assert.True(QuickIntro.DelayMs(1) > 0);
        Assert.Equal(QuickIntro.DelayMs(14), QuickIntro.DelayMs(40));   // a long list never makes the last control wait
        Assert.True(QuickIntro.DelayMs(14) <= 320);
    }

    [Fact]
    public void Control_names_stay_on_for_old_settings()
    {
        Assert.True(new WinOrbit.Core.IslandSettings().ControlLabels);
        Assert.True(new WinOrbit.Core.IslandSettings().ColourfulControls);
    }
}

public class ControlCentrePiecesTests
{
    [Fact]
    public void A_lit_switch_is_white_with_an_icon_that_reads()
    {
        var accent = ColorMath.Parse("#2463EB");
        foreach (var id in new[] { "wifi", "bt", "airplane", "dnd", "sound", "night", "dark", "saver", "power", "mic", "awake", "focus", "widgets", "timer", "mixer" })
        {
            var (fill, icon) = ControlTint.Look(id, white: true, colourful: true, round: false, accent);
            Assert.Equal(ControlTint.Lit, fill);
            Assert.True(ColorMath.Contrast(icon!.Value, fill!.Value) >= 3, id);
        }
        Assert.Equal((ControlTint.Lit, ControlTint.Ink), ControlTint.Look("wifi", true, false, true, accent));   // no colours wanted: a black icon
    }

    [Fact]
    public void Without_white_the_own_colours_and_the_accent_are_back()
    {
        var accent = ColorMath.Parse("#2463EB");
        Assert.Equal((ControlTint.Fill("wifi"), null), ControlTint.Look("wifi", false, true, true, accent));
        Assert.Equal(((System.Windows.Media.Color?)null, (System.Windows.Media.Color?)null), ControlTint.Look("wifi", false, false, true, accent));
        Assert.Equal(((System.Windows.Media.Color?)null, (System.Windows.Media.Color?)null), ControlTint.Look("mic", false, true, false, accent));
        Assert.Equal(ControlTint.Icon("mic"), ControlTint.Look("mic", false, true, false, ColorMath.Parse("#EEF1F5")).Icon);   // on a white accent
    }

    [Theory]
    [InlineData(400, 326), InlineData(460, 366), InlineData(720, 596)]
    public void The_upper_half_fits_its_column_and_its_height(double width, double height)
    {
        var (slider, row) = IslandWindow.DeckSizes(width, height);
        var inside = width - 22;
        var column = (inside - 2 * slider - 3 * IslandWindow.PieceGap) / 2;
        Assert.True(slider >= 38);
        Assert.True(row >= 38);
        Assert.True(3 * row + 2 * IslandWindow.PieceGap <= column + 0.01);                      // three round buttons across
        Assert.True(3 * row + 2 * IslandWindow.PieceGap <= (height - 80) * 1.15 / 2.15 + 0.01);   // three rows down
        // The two sliders stand exactly over the last of the four tile columns.
        Assert.Equal((inside - 3 * IslandWindow.PieceGap) / 4, 2 * slider + IslandWindow.PieceGap, 6);
    }

    [Fact]
    public void The_glass_never_thins_out_while_it_comes_apart()
    {
        Assert.Equal((1.0, 0.0), IslandWindow.Parting(0));
        Assert.Equal((0.0, 1.0), IslandWindow.Parting(1));
        for (var a = 0.0; a <= 1; a += 0.05)
        {
            var (pane, pieces) = IslandWindow.Parting(a);
            Assert.True(Math.Max(pane, pieces) >= 0.8, $"{a}");
        }
    }

    [Fact]
    public void White_switches_are_the_default() => Assert.True(new WinOrbit.Core.IslandSettings().WhiteControls);
}
