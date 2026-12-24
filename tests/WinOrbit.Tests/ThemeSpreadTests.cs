using System.Windows;
using System.Windows.Controls;
using WinOrbit.Design;
using WinOrbit.Shell;
using Xunit;

namespace WinOrbit.Tests;

public class ThemeSpreadTests
{
    private static readonly Rect Area = new(0, 0, 1180, 780);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1180, 780)]
    [InlineData(590, 390)]
    [InlineData(1100, 20)]
    public void The_circle_reaches_every_corner(double x, double y)
    {
        var from = new Point(x, y);
        var reach = ThemeSpread.Reach(from, Area);
        foreach (var corner in new[] { Area.TopLeft, Area.TopRight, Area.BottomLeft, Area.BottomRight })
            Assert.True((corner - from).Length < reach);
        Assert.True(reach < 1450);
    }

    [Fact]
    public void It_opens_all_the_way_and_never_goes_back()
    {
        Assert.Equal(0, ThemeSpread.Open(0, false), 6);
        Assert.Equal(1, ThemeSpread.Open(1, false), 6);
        Assert.Equal(1, ThemeSpread.Open(7, false), 6);
        for (var t = 0.0; t < 1; t += 0.05) Assert.True(ThemeSpread.Open(t + 0.05, false) >= ThemeSpread.Open(t, false));
    }

    [Fact]
    public void Undo_is_the_same_circle_closing()
    {
        for (var t = 0.0; t <= 1; t += 0.1) Assert.Equal(1 - ThemeSpread.Open(t, false), ThemeSpread.Open(t, true), 6);
    }

    [Fact]
    public void It_starts_at_the_pointer_or_at_the_control_with_the_keyboard()
    {
        var size = new Size(1000, 600);
        var focus = new Point(300, 200);
        Assert.Equal(new Point(40, 50), ThemeSpread.Start(false, new Point(40, 50), focus, size));
        Assert.Equal(focus, ThemeSpread.Start(true, new Point(40, 50), focus, size));
        Assert.Equal(focus, ThemeSpread.Start(false, new Point(-900, 50), focus, size));       // the pointer is elsewhere: a screen reader did it
        Assert.Equal(new Point(500, 300), ThemeSpread.Start(true, new Point(40, 50), null, size));
        Assert.Equal(new Point(500, 300), ThemeSpread.Start(true, new Point(40, 50), new Point(300, 4000), size));   // scrolled out of sight
    }

    [Fact]
    public void Near_widgets_come_first_and_none_waits_long()
    {
        Assert.Equal(0, ThemeSpread.Later(0));
        Assert.True(ThemeSpread.Later(300) < ThemeSpread.Later(900));
        Assert.Equal(ThemeSpread.Later(1600), ThemeSpread.Later(9000));
        Assert.True(ThemeSpread.Later(9000) <= 0.25);
    }

    [Fact]
    public void Colours_set_at_once_all_arrive_and_the_ones_taken_out_leave() => WpfTest.Run(() =>
    {
        var set = new ResourceDictionary();
        var text = new TextBlock();
        var inner = new Border { Child = text };
        inner.Resources.MergedDictionaries.Add(set);
        text.SetResourceReference(FrameworkElement.TagProperty, "Tag");
        text.SetResourceReference(TextBlock.TextProperty, "Words");
        ThemeEngine.Swap(set, d => { d["Tag"] = "settings"; d["Words"] = "one"; });
        Assert.Equal(("settings", "one"), ((string)text.Tag, text.Text));
        ThemeEngine.Swap(set, d => { d["Tag"] = "settings"; d["Words"] = "two"; });
        Assert.Equal("two", text.Text);
        ThemeEngine.Swap(set, null);
        Assert.Null(text.Tag);
        Assert.Equal("", text.Text);
    });
}
