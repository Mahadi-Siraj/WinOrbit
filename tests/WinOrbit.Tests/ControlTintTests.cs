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
            var (fill, icon) = ControlTint.Look(id, white: true, colourful: true, accent);
            Assert.Equal(ControlTint.Lit, fill);
            Assert.True(ColorMath.Contrast(icon!.Value, fill!.Value) >= 3, id);
        }
        Assert.Equal((ControlTint.Lit, ControlTint.Ink), ControlTint.Look("wifi", true, false, accent));   // no colours wanted: a black icon
    }

    [Fact]
    public void Without_white_the_own_colours_and_the_accent_are_back()
    {
        var accent = ColorMath.Parse("#2463EB");
        Assert.Equal((ControlTint.Fill("wifi"), null), ControlTint.Look("wifi", false, true, accent));
        Assert.Equal(((System.Windows.Media.Color?)null, (System.Windows.Media.Color?)null), ControlTint.Look("wifi", false, false, accent));
        Assert.Equal(((System.Windows.Media.Color?)null, (System.Windows.Media.Color?)null), ControlTint.Look("mic", false, true, accent));
        Assert.Equal(ControlTint.Icon("mic"), ControlTint.Look("mic", false, true, ColorMath.Parse("#EEF1F5")).Icon);   // on a white accent
    }

    [Theory]
    [InlineData(true, true), InlineData(true, false), InlineData(false, true), InlineData(false, false)]
    public void The_level_of_a_slider_shows_on_dark_and_on_light_glass(bool colourful, bool dark) =>
        Assert.True(ColorMath.Contrast(ControlTint.Level(colourful, dark), ColorMath.Parse(dark ? "#232226" : "#D2D3DC")) >= 2.8);

    [Fact]
    public void Big_and_small_pieces_turn_the_same_curve() =>
        Assert.Equal(ControlGrid.Radius(64, 1), ControlGrid.Radius(2 * 64 + ControlGrid.Gap, 2));

    [Theory]
    [InlineData(140, 62), InlineData(120, 50), InlineData(180, 118)]
    public void The_disc_in_a_pill_leaves_room_for_the_words(double width, double height)
    {
        var (disc, inset) = QuickSwitch.DiscIn(width, height);
        Assert.Equal(height, disc + 2 * inset, 6);   // the same space above and below
        Assert.InRange(disc, height * 0.4, width * 0.37);
    }

    [Theory]
    [InlineData(50, 50, 200, 75), InlineData(50, -50, 200, 25), InlineData(90, 100, 200, 100), InlineData(10, -100, 200, 0), InlineData(30, 40, 0, 30)]
    public void Dragging_a_slider_follows_the_hand(double from, double dragged, double length, double level) =>
        Assert.Equal(level, PillSlider.DragLevel(from, dragged, length));

    [Fact]
    public void Only_a_press_on_the_track_goes_there()
    {
        Assert.True(PillSlider.OnTrack(100, 4, 200));
        Assert.True(PillSlider.OnTrack(-4, 0, 200));
        Assert.False(PillSlider.OnTrack(100, 20, 200));   // the name above it
        Assert.False(PillSlider.OnTrack(230, 0, 200));    // the icon beside it
        Assert.False(PillSlider.OnTrack(0, 0, 0));        // not laid out yet
    }

    [Fact]
    public void White_switches_are_the_default() => Assert.True(new WinOrbit.Core.IslandSettings().WhiteControls);
}
