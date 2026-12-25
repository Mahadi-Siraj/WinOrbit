using System.Windows;
using System.Windows.Controls;
using WinOrbit.Design;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>The launcher growing out of the island: where it starts, how much window it needs, and where it ends up.</summary>
public sealed class LauncherStageTests
{
    private static readonly Rect Screen = new(0, 0, 1920, 1080), Panel = new(640, 216, 640, 420);

    [Fact]
    public void It_starts_as_the_capsule_and_ends_as_the_panel()
    {
        var capsule = new Rect(860, 10, 200, 36);
        Assert.Equal(capsule, LauncherStage.Between(capsule, Panel, 0, 0));
        Assert.Equal(Panel, LauncherStage.Between(capsule, Panel, 1, 1));
    }

    [Fact]
    public void The_middle_moves_by_itself_and_the_size_never_goes_negative()
    {
        var capsule = new Rect(860, 10, 200, 36);
        var landed = LauncherStage.Between(capsule, Panel, 1, 0);
        Assert.Equal(new Point(Panel.X + Panel.Width / 2, Panel.Y + Panel.Height / 2), new Point(landed.X + landed.Width / 2, landed.Y + landed.Height / 2));
        Assert.Equal(200, landed.Width);
        var under = LauncherStage.Between(capsule, Panel, 0, -3);
        Assert.True(under.Width >= 1 && under.Height >= 1);
    }

    [Fact]
    public void Without_an_island_to_see_there_is_nowhere_to_come_from()
    {
        Assert.Null(LauncherStage.Start(null, Screen));
        Assert.Null(LauncherStage.Start(new Rect(860, -50, 200, 36), Screen));     // tucked away above the edge
        Assert.Null(LauncherStage.Start(new Rect(-60, 400, 40, 200), Screen));     // and on the left
        Assert.Null(LauncherStage.Start(new Rect(860, 10, 0, 0), Screen));
        Assert.Equal(new Rect(2780, 10, 200, 36), LauncherStage.Start(new Rect(2780, 10, 200, 36), new Rect(1920, 0, 1920, 1080)));
    }

    [Fact]
    public void An_open_island_panel_sends_only_its_middle()
    {
        var start = LauncherStage.Start(new Rect(730, 10, 460, 290), Screen)!.Value;
        Assert.Equal(LauncherStage.Most, start.Size);
        Assert.Equal(960, start.X + start.Width / 2);
        Assert.Equal(155, start.Y + start.Height / 2);
    }

    [Theory]
    [InlineData(860, 10, 200, 36)]      // top
    [InlineData(860, 1030, 200, 36)]    // bottom
    [InlineData(10, 440, 40, 200)]      // left
    [InlineData(1870, 440, 40, 200)]    // right
    public void The_window_has_room_for_the_whole_way(double x, double y, double w, double h)
    {
        var island = new Rect(x, y, w, h);
        var window = LauncherStage.Window(island, Panel.TopLeft, Panel.Width, 30);
        Assert.True(window.Contains(island));
        Assert.True(window.Contains(new Rect(Panel.X, Panel.Y, Panel.Width, 0)));
        Assert.True(window.Left <= Panel.X - 30 && window.Right >= Panel.Right + 30);
    }

    [Fact]
    public void The_panel_grows_and_shrinks_with_what_is_found() => WpfTest.Run(() =>
    {
        var glass = new GlassSurface();
        var rows = new Border { Height = 100 };
        var stage = new LauncherStage(glass, new StackPanel { Children = { rows } }, 640, 30, 66);
        stage.Set(null, Panel.TopLeft);
        var host = new Grid { Children = { stage } };
        foreach (var height in new[] { 100, 400, 150, 420 })
        {
            rows.Height = height;
            host.Measure(new Size(2000, 2000));
            host.Arrange(new Rect(0, 0, 2000, 2000));
            host.UpdateLayout();
            Assert.Equal(new Size(640, height), glass.RenderSize);
        }
    });

    [Fact]
    public void The_panel_ends_up_in_the_same_place_with_or_without_an_island() => WpfTest.Run(() =>
    {
        var glass = new GlassSurface();
        var text = new Border { Height = 300 };
        var stage = new LauncherStage(glass, text, 640, 30, 66);
        foreach (Rect? from in new Rect?[] { null, new Rect(860, 10, 200, 36), new Rect(10, 440, 40, 200), new Rect(860, 1030, 200, 36) })
        {
            var window = stage.Set(from, Panel.TopLeft);
            stage.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            stage.Arrange(new Rect(stage.DesiredSize));
            var at = glass.TranslatePoint(new Point(), stage);
            Assert.Equal(Panel.TopLeft, window.TopLeft + (Vector)at);
            Assert.Equal(new Size(640, 300), glass.RenderSize);
            Assert.True(stage.DesiredSize.Height >= at.Y + 330);
            if (from is { } f) Assert.True(new Rect(window.TopLeft, stage.DesiredSize).Contains(f));
        }
    });
}
