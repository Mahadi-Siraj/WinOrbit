using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>Pictures from the Windows shell must come out the right way up: covers are stored top row first, icons bottom row first.</summary>
public class ShellImageTests
{
    private static Color At(BitmapSource image, double x, double y)
    {
        var px = new byte[4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new System.Windows.Int32Rect((int)(x * image.PixelWidth), (int)(y * image.PixelHeight), 1, 1), px, 4, 0);
        return Color.FromArgb(px[3], px[2], px[1], px[0]);
    }

    [Fact]
    public void A_picture_is_shown_the_right_way_up() => WpfTest.Run(() =>
    {
        var folder = Directory.CreateTempSubdirectory("winorbit-thumb-").FullName;
        try
        {
            var path = Path.Combine(folder, "cover.png");
            const int size = 400;
            var pixels = new byte[size * size * 4];
            for (var i = 0; i < size * size; i++)
            {
                pixels[i * 4 + (i < size * size / 2 ? 2 : 0)] = 255;   // red above, blue below
                pixels[i * 4 + 3] = 255;
            }
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4)));
            using (var file = File.Create(path)) png.Save(file);

            var shown = Assert.IsAssignableFrom<BitmapSource>(AppIcons.Thumbnail(path));
            var top = At(shown, 0.5, 0.1);
            var bottom = At(shown, 0.5, 0.9);
            Assert.True(top.R > 200 && top.B < 60, $"top is {top}");
            Assert.True(bottom.B > 200 && bottom.R < 60, $"bottom is {bottom}");
        }
        finally { Directory.Delete(folder, true); }
    });

    [Fact]
    public void An_icon_is_shown_the_right_way_up_and_keeps_its_transparency() => WpfTest.Run(() =>
    {
        // Compare with the same icon drawn by GDI+, which knows which way up it is.
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        var shown = Assert.IsAssignableFrom<BitmapSource>(AppIcons.ForFile(exe, 32));
        using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exe)!;
        var expected = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        double same = 0, flipped = 0;
        for (var y = 0.05; y < 1; y += 0.1)
            for (var x = 0.05; x < 1; x += 0.1)
            {
                var want = At(expected, x, y);
                same += Apart(want, At(shown, x, y));
                flipped += Apart(want, At(shown, x, 1 - y));
            }
        Assert.True(same < flipped, $"right way up {same:0}, upside down {flipped:0}");
        Assert.Contains(Enumerable.Range(0, 100), i => At(shown, i % 10 / 10.0, i / 10 / 10.0).A < 20);

        static double Apart(Color a, Color b) => Math.Abs(a.R * a.A - b.R * b.A) / 255.0 + Math.Abs(a.G * a.A - b.G * b.A) / 255.0 + Math.Abs(a.B * a.A - b.B * b.A) / 255.0;
    });
}
