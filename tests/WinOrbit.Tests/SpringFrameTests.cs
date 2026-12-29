using WinOrbit.Design;
using Xunit;

namespace WinOrbit.Tests;

public class SpringFrameTests
{
    private static double After(double frame, params double[] gaps)
    {
        var late = 0;
        var least = 0.0;
        foreach (var gap in gaps) Springs.Learn(ref frame, ref late, ref least, gap);
        return frame;
    }

    [Fact]
    public void A_single_late_frame_says_nothing_about_the_display() =>
        Assert.Equal(1 / 60.0, After(1 / 60.0, 0.1, 1 / 60.0, 0.05, 1 / 60.0), 4);

    [Fact]
    public void A_slower_display_is_learned_after_six_frames()
    {
        Assert.Equal(1 / 144.0, After(1 / 144.0, 1 / 60.0, 1 / 60.0, 1 / 60.0, 1 / 60.0, 1 / 60.0), 4);
        Assert.Equal(1 / 60.0, After(1 / 144.0, 1 / 60.0, 1 / 55.0, 1 / 60.0, 1 / 60.0, 1 / 50.0, 1 / 60.0), 4);
    }

    [Fact]
    public void A_faster_display_is_learned_too()
    {
        var gaps = new double[60];
        Array.Fill(gaps, 1 / 144.0);
        Assert.InRange(After(1 / 60.0, gaps), 1 / 145.0, 1 / 143.0);
    }

    [Fact]
    public void A_stall_never_makes_the_frame_longer_than_a_thirtieth() =>
        Assert.Equal(1 / 30.0, After(1 / 60.0, 1, 1, 1, 1, 1, 1), 4);

    [Fact]
    public void A_bounce_never_gives_a_size_below_zero()
    {
        Assert.Equal(0, Springs.Fit(System.Windows.FrameworkElement.HeightProperty, -0.27));
        Assert.Equal(0, Springs.Fit(System.Windows.FrameworkElement.WidthProperty, -4));
        Assert.Equal(12.5, Springs.Fit(System.Windows.FrameworkElement.HeightProperty, 12.5));
        Assert.Equal(-9, Springs.Fit(System.Windows.Media.TranslateTransform.YProperty, -9));   // a place may well be below zero
    }
}
