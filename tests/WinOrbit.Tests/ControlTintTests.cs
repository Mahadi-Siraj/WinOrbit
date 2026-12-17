using System.Windows.Media;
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
