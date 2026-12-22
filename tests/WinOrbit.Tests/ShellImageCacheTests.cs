using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

public sealed class ShellImageCacheTests
{
    private static BitmapSource Image(int side) =>
        BitmapSource.Create(side, side, 96, 96, PixelFormats.Pbgra32, null, new byte[side * side * 4], side * 4);

    [Fact]
    public void Recently_used_images_survive_the_pixel_limit() => WpfTest.Run(() =>
    {
        var cache = new ShellImageCache(400, 2048);
        var first = Image(16);
        cache.Put("frequent", first, 0);
        cache.Put("old", Image(16), 0);
        Assert.True(cache.TryGet("frequent", 1, out var found));
        Assert.Same(first, found);
        cache.Put("new", Image(16), 2);
        Assert.True(cache.TryGet("frequent", 2, out _));
        Assert.False(cache.TryGet("old", 2, out _));
        Assert.Equal(2048, cache.PixelBytes);
        cache.Put("new", Image(32), 3);
        Assert.False(cache.TryGet("new", 3, out _));
        Assert.Equal(1024, cache.PixelBytes);
    });

    [Fact]
    public void Missing_images_are_bounded_and_retried_after_30_seconds()
    {
        var cache = new ShellImageCache(2, 1024);
        cache.Put("a", null, 100);
        cache.Put("b", null, 100);
        cache.Put("c", null, 100);
        Assert.False(cache.TryGet("a", 101, out _));
        Assert.True(cache.TryGet("b", 30_099, out var image));
        Assert.Null(image);
        Assert.False(cache.TryGet("b", 30_100, out _));
        Assert.Equal(0, cache.PixelBytes);
    }
}
