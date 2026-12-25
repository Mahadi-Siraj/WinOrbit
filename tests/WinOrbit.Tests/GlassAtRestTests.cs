using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WinOrbit.Design;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>When live glass may be drawn on a sheet under its window, and where on it (GlassSurface.Rest.cs, GlassPlates.cs).</summary>
public class GlassAtRestTests
{
    [Fact]
    public void An_upright_glass_keeps_its_place_and_size() =>
        Assert.Equal(new Rect(10, 20, 300, 40), GlassSurface.Upright(new(10, 20), new(310, 20), new(10, 60)));

    [Theory]
    [InlineData(10, 20, 309, 25, 5, 60)]    // turned
    [InlineData(310, 20, 10, 20, 310, 60)]  // mirrored
    [InlineData(10, 60, 310, 60, 10, 20)]   // upside down
    [InlineData(10, 20, 10.4, 20, 10, 60)]  // no width to speak of
    [InlineData(10, 20, 310, 20, 10, 20)]   // no height
    [InlineData(10, 20, 310, 20, 14, 60)]   // slanted
    public void Any_other_stays_with_wpf(double x1, double y1, double x2, double y2, double x3, double y3) =>
        Assert.Null(GlassSurface.Upright(new(x1, y1), new(x2, y2), new(x3, y3)));

    [Fact]
    public void Only_a_plain_clip_round_the_whole_glass_is_no_clip()
    {
        var glass = new Rect(10, 10, 100, 50);
        Assert.True(GlassSurface.Holds(new RectangleGeometry(new Rect(0, 0, 200, 100)), glass));
        Assert.True(GlassSurface.Holds(new RectangleGeometry(new Rect(10.3, 10, 99.6, 50)), glass));   // half a pixel is rounding
        Assert.False(GlassSurface.Holds(new RectangleGeometry(new Rect(0, 0, 80, 100)), glass));
        Assert.False(GlassSurface.Holds(new RectangleGeometry(new Rect(0, 0, 200, 100), 12, 12), glass));
        Assert.False(GlassSurface.Holds(new EllipseGeometry(new Rect(-200, -200, 600, 600)), glass));
        Assert.False(GlassSurface.Holds(new RectangleGeometry(new Rect(0, 0, 200, 100), 0, 0, new TranslateTransform(60, 0)), glass));
        Assert.False(GlassSurface.Holds(Geometry.Empty, glass));
    }

    [Fact]
    public void A_background_round_the_glass_counts_only_when_it_can_be_seen() => WpfTest.Run(() =>
    {
        Assert.False(GlassSurface.Paints(new Grid()));
        Assert.False(GlassSurface.Paints(new Grid { Background = Brushes.Transparent }));
        Assert.False(GlassSurface.Paints(new Border { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) }));   // there for the clicks
        Assert.False(GlassSurface.Paints(new Grid { Background = new SolidColorBrush(Colors.Red) { Opacity = 0 } }));
        Assert.True(GlassSurface.Paints(new Grid { Background = Brushes.Black }));
        Assert.True(GlassSurface.Paints(new Border { Background = new LinearGradientBrush(Colors.Red, Colors.Blue, 0) }));
        Assert.True(GlassSurface.Paints(new Button { Background = Brushes.White }));
        Assert.False(GlassSurface.Paints(new Rectangle()));
    });

    [Fact]
    public void The_glass_is_placed_as_a_part_of_its_window() =>
        Assert.Equal(new Rect(0.1, 0.25, 0.5, 0.5), GlassSurface.Within(new(40, 50, 200, 100, new(200, 100), new(20)), 400, 200));

    [Fact]
    public void What_the_shader_reads_is_in_its_order()
    {
        // GlassPlate.fx: seven groups of four numbers, and a constant buffer's size must be a multiple of 16.
        Assert.Equal(7 * 16, Marshal.SizeOf<PlateLook>());
        var order = new[] { nameof(PlateLook.Place), nameof(PlateLook.View), nameof(PlateLook.Shape), nameof(PlateLook.Radii), nameof(PlateLook.Light), nameof(PlateLook.Lens), nameof(PlateLook.Pad) };
        for (var i = 0; i < order.Length; i++) Assert.Equal(i * 16, (int)Marshal.OffsetOf<PlateLook>(order[i]));
        Assert.Equal(new Vector4(1, 2, 3, 4), PlateLook.Of(new Rect(1, 2, 3, 4)));
        Assert.Equal(new Rect(0.25, 0.5, 0.125, 0), new PlateLook { View = new(0.25f, 0.5f, 0.125f, -1) }.Seen);
    }

    [Theory]
    [InlineData("Corners"), InlineData("Liquid"), InlineData("Curved")]
    public void Each_shader_comes_with_the_app(string name) => WpfTest.Run(() =>
    {
        using var s = Application.GetResourceStream(new Uri($"pack://application:,,,/WinOrbit;component/Design/Shaders/GlassPlate{name}.cso")).Stream;
        var head = new byte[4];
        s.ReadExactly(head);
        Assert.Equal("DXBC"u8.ToArray(), head);
    });

    /// <summary>The two ways take turns under one glass: whoever changes the lens for WPF must change it for the sheet too.</summary>
    [Fact]
    public void The_sheets_lens_is_the_lens_of_moving_glass()
    {
        static string Body(string file)
        {
            var dir = AppContext.BaseDirectory;
            while (!File.Exists(System.IO.Path.Combine(dir, "WinOrbit.sln"))) dir = System.IO.Path.GetDirectoryName(dir)!;
            return System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(System.IO.Path.Combine(dir, "src", "WinOrbit", "Design", "Shaders", file)), @"//.*|\s", "");
        }
        string sheet = Body("GlassPlate.fx"), moving = Body("LiquidLens.fx");
        foreach (var (from, to) in new[] { ("floatinner=1-edge;", "rgb+=(ign-0.5)/255;"), ("floatreach=", "floatsplit=light.w*edge;"), ("floatbevel=", "floatcurve=edge*edge;") })
        {
            string Part(string s) { var a = s.IndexOf(from, StringComparison.Ordinal); var b = s.IndexOf(to, Math.Max(a, 0), StringComparison.Ordinal); Assert.True(a >= 0 && b > a, from); return s[a..(b + to.Length)]; }
            Assert.Equal(Part(moving), Part(sheet));
        }
    }
}
