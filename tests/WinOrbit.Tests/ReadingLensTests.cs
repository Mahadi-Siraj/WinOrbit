using System.Text.Json;
using System.Windows;
using WinOrbit.Capture;
using WinOrbit.Core;
using Xunit;

namespace WinOrbit.Tests;

public class ReadingLensTests
{
    [Theory]
    [InlineData(700, 480, 372, 2.5)]
    [InlineData(0, 0, 372, 1.5)]          // the corner of the screen: half of the square hangs over the edge
    [InlineData(123.4, 56.7, 501.25, 7.3)]
    [InlineData(-900.5, 10, 372, 3)]      // a screen to the left of the main one
    public void The_middle_of_the_lens_is_what_lies_under_the_pointer(double x, double y, double across, double zoom)
    {
        var (view, pixels) = LensMath.Under(new Point(x, y), across, zoom);

        Assert.Equal(x, pixels.X + view.X + view.Width / 2, 6);
        Assert.Equal(y, pixels.Y + view.Y + view.Height / 2, 6);
        Assert.Equal(across / zoom, view.Width, 6);
        Assert.InRange(view.X, 0, 1);
        Assert.InRange(view.Y, 0, 1);
        Assert.True(view.Right <= pixels.Width && view.Bottom <= pixels.Height, "every pixel in view was fetched");
    }

    [Fact]
    public void Enlarging_more_never_needs_a_bigger_square()
    {
        for (var zoom = LensMath.LeastZoom; zoom < LensMath.MostZoom; zoom += 0.1)
            Assert.True(LensMath.Fetched(522, zoom) <= LensMath.Fetched(522, LensMath.LeastZoom));
    }

    [Fact]
    public void The_wheel_zooms_in_and_back_out_and_stops_at_both_ends()
    {
        Assert.Equal(3, LensMath.Turn(2.5, 120));
        Assert.True(LensMath.Turn(2.5, -120) < 2.5);
        var zoom = 2.5;
        for (var i = 0; i < 40; i++) { var next = LensMath.Turn(zoom, 120); Assert.True(next > zoom || zoom == LensMath.MostZoom); zoom = next; }
        Assert.Equal(LensMath.MostZoom, zoom);
        for (var i = 0; i < 40; i++) { var next = LensMath.Turn(zoom, -120); Assert.True(next < zoom || zoom == LensMath.LeastZoom); zoom = next; }
        Assert.Equal(LensMath.LeastZoom, zoom);
        Assert.Equal(LensMath.MostSize, LensMath.Grow(LensMath.MostSize, 120));
        Assert.Equal(LensMath.LeastSize, LensMath.Grow(LensMath.LeastSize, -120));
        Assert.Equal(330, LensMath.Grow(300, 120));
        // A touchpad sends a notch in many small parts.
        double parts = 2.5, wide = 300;
        for (var i = 0; i < 24; i++) { parts = LensMath.Turn(parts, 5); wide = LensMath.Grow(wide, 5); }
        Assert.Equal(3, parts, 6);
        Assert.Equal(330, wide, 6);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-4)]
    [InlineData(1000)]
    public void Odd_values_in_the_settings_file_still_give_a_lens(double odd)
    {
        Assert.InRange(LensMath.Zoom(odd), LensMath.LeastZoom, LensMath.MostZoom);
        Assert.InRange(LensMath.Size(odd), LensMath.LeastSize, LensMath.MostSize);
    }

    [Fact]
    public void The_flight_starts_at_the_island_and_ends_at_the_pointer()
    {
        Point island = new(960, 20), pointer = new(300, 700);
        Assert.Equal(0, LensMath.Flight(0, false), 6);
        Assert.Equal(1, LensMath.Flight(1, false), 6);
        Assert.Equal(0, LensMath.Flight(-1, true), 6);
        Assert.Equal(1, LensMath.Flight(3, true), 6);
        Assert.Equal(island, LensMath.Way(island, pointer, 0));
        Assert.True((LensMath.Way(island, pointer, 1) - pointer).Length < 0.001);
        for (var t = 0.0; t <= 1; t += 0.02) Assert.InRange(LensMath.Flight(t, false), 0, 1.12);   // a touch too far, no more
    }

    [Theory]
    [InlineData(10, 10, 100, 10, 10, 100, 100)]
    [InlineData(-40, 1050, 100, 0, 1050, 60, 30)]
    public void Only_what_is_on_the_screen_is_copied(int x, int y, int side, int px, int py, int w, int h) =>
        Assert.Equal(new Int32Rect(px, py, w, h), LensFeed.OnScreen(new Int32Rect(x, y, side, side), 1920, 1080));

    [Fact]
    public void A_square_beside_the_screen_copies_nothing()
    {
        Assert.True(LensFeed.OnScreen(new Int32Rect(1920, 0, 50, 50), 1920, 1080).IsEmpty);
        Assert.True(LensFeed.OnScreen(new Int32Rect(0, -60, 50, 50), 1920, 1080).IsEmpty);
    }

    [Fact]
    public void Settings_from_before_the_lens_still_load()
    {
        var old = JsonSerializer.Deserialize<CaptureSettings>("{}")!;
        Assert.Equal(2.5, old.LensZoom);
        Assert.Equal(300, old.LensSize);
        Assert.Equal("", new GeneralSettings().HotkeyLens);
    }
}
