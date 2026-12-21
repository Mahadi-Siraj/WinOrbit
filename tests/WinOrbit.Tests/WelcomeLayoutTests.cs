using WinOrbit.Core;
using WinOrbit.Shell.Pages;
using Xunit;

namespace WinOrbit.Tests;

public class WelcomeLayoutTests
{
    [Theory]
    [InlineData(420, true)]
    [InlineData(639, true)]
    [InlineData(640, false)]
    [InlineData(876, false)]
    public void Layout_choices_move_below_narrow_previews(double width, bool stacked)
        => Assert.Equal(stacked, WelcomeLayout.Stacked(width));

    [Fact]
    public void Returning_to_starter_restores_profile_visibility_and_independent_widget_copies()
    {
        var s = new AppSettings
        {
            ActiveSetId = "old", ActiveProfileId = "work", ActiveThemeId = "old-theme",
            Widgets = [new WidgetInstance { Kind = "clock", X = 27 }],
            Layout = { WidgetsVisible = false, MatchClockLettering = false },
            General = { LiquidGlass = false }, Island = { Glance = "clock" }
        };
        var original = new WelcomeLayout.Original(s);
        s.Widgets.Clear();
        s.ActiveProfileId = s.ActiveSetId = "";
        s.ActiveThemeId = "new";
        s.Layout.WidgetsVisible = s.Layout.MatchClockLettering = s.General.LiquidGlass = true;
        s.Island.Glance = "system";
        s.Island.ClipboardHistory = true;
        original.Restore(s);
        Assert.Equal("old", s.ActiveSetId);
        Assert.Equal("work", s.ActiveProfileId);
        Assert.Equal("old-theme", s.ActiveThemeId);
        Assert.Equal("clock", s.Island.Glance);
        Assert.False(s.Layout.WidgetsVisible);
        Assert.False(s.Layout.MatchClockLettering);
        Assert.False(s.General.LiquidGlass);
        Assert.True(s.Island.ClipboardHistory);
        Assert.Single(s.Widgets).X = 999;
        original.Restore(s);
        Assert.Equal(27, Assert.Single(s.Widgets).X);
    }
}
