using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Capture;
using Xunit;

namespace WinOrbit.Tests;

public class ColourPickTests
{
    private static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);

    [Theory]
    [InlineData("hex", "#0A84FF")]
    [InlineData("rgb", "rgb(10, 132, 255)")]
    [InlineData("hsl", "hsl(210, 100%, 52%)")]
    [InlineData("nonsense", "#0A84FF")]   // from a settings file changed by hand
    public void A_colour_is_written_the_way_asked(string format, string expected)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("de-DE");
            Assert.Equal(expected, ColourName.Write(Hex("#0A84FF"), format));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void The_format_key_goes_round_and_recovers()
    {
        Assert.Equal(["rgb", "hsl", "hex"], new[] { "hex", "rgb", "hsl" }.Select(ColourName.Next));
        Assert.Equal("hex", ColourName.Next("nonsense"));
    }

    [Theory]
    [InlineData("#000000", "black")]
    [InlineData("#FFFFFF", "white")]
    [InlineData("#FEFEFE", "white")]
    [InlineData("#808080", "grey")]
    [InlineData("#202020", "near black")]
    [InlineData("#F4F4F2", "off-white")]
    [InlineData("#8C847A", "warm grey")]
    [InlineData("#FF0000", "bright red")]
    [InlineData("#5B3A1E", "brown")]
    [InlineData("#143C42", "very dark teal")]
    [InlineData("#FFC0CB", "pink")]
    [InlineData("#F5E6C8", "cream")]
    public void A_colour_has_a_plain_name(string colour, string name) => Assert.Equal(name, ColourName.Words(Hex(colour)));

    [Fact]
    public void Every_colour_gets_a_name()
    {
        for (var r = 0; r < 256; r += 15)
            for (var g = 0; g < 256; g += 15)
                for (var b = 0; b < 256; b += 15)
                {
                    var name = ColourName.Words(Color.FromRgb((byte)r, (byte)g, (byte)b));
                    Assert.True(name.Length is > 2 and < 24 && name == name.Trim(), $"{r},{g},{b}: '{name}'");
                }
    }

    [Fact]
    public void Contrast_is_rounded_down_so_a_near_miss_never_looks_like_a_pass()
    {
        Assert.Equal("21.0 : 1 · easy to read", ColourName.Reads(Colors.Black, Colors.White));
        Assert.Equal("1.0 : 1 · hard to read", ColourName.Reads(Colors.White, Colors.White));
        Assert.Equal("4.4 : 1 · only for large text", ColourName.Reads(Hex("#777777"), Colors.White));   // 4.48
    }

    [Fact]
    public void Kept_colours_are_copied_a_line_each_and_none_twice()
    {
        Assert.Equal("#FF0000", ColourPick.Lines([], Colors.Red, "hex"));
        Assert.Equal(string.Join(Environment.NewLine, "#FF0000", "#0000FF"), ColourPick.Lines([Colors.Red, Colors.Blue], Colors.Red, "hex"));
    }

    [Fact]
    public void The_label_stays_on_the_screen()
    {
        var (screen, label) = (new Size(1000, 600), new Size(200, 60));
        Assert.Equal(new Point(400, 390), ColourOverlay.LabelAt(new(500, 300), label, screen, 90));
        Assert.Equal(new Point(400, 430), ColourOverlay.LabelAt(new(500, 580), label, screen, 90));   // above, near the bottom
        Assert.Equal(8, ColourOverlay.LabelAt(new(2, 300), label, screen, 90).X);
        Assert.Equal(792, ColourOverlay.LabelAt(new(998, 300), label, screen, 90).X);
    }

    [Fact]
    public void The_pixels_round_a_point_are_the_right_ones_also_in_a_corner()
    {
        // Each pixel says where it is: red = x, green = y.
        var all = new byte[8 * 6 * 4];
        for (var i = 0; i < 48; i++) (all[i * 4 + 2], all[i * 4 + 1]) = ((byte)(i % 8 + 1), (byte)(i / 8 + 1));
        var picture = BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgr32, null, all, 32);

        static (int X, int Y) At(int p) => ((p >> 16 & 255) - 1, (p >> 8 & 255) - 1);
        var inside = ColourOverlay.Around(picture, 4, 3, 3);
        Assert.Equal((4, 3), At(inside[4]));
        Assert.Equal((3, 2), At(inside[0]));
        Assert.Equal((5, 4), At(inside[8]));

        var corner = ColourOverlay.Around(picture, 7, 5, 5);
        Assert.Equal((7, 5), At(corner[12]));
        Assert.Equal((5, 3), At(corner[0]));
        Assert.Equal(0, corner[24]);   // beyond the screen

        Assert.Equal((0, 0), At(ColourOverlay.Around(picture, 0, 0, 5)[12]));
    }
}
