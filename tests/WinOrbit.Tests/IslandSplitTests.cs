using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class IslandSplitTests
{
    [Fact]
    public void Fully_inside_the_capsule_nothing_moves()
    {
        var (shift, centre, grown) = IslandWindow.SplitPlacement(-38, 38, 240);
        Assert.Equal(0, shift, 6);
        Assert.Equal(0, grown, 6);
        // The bubble's centre sits just inside the capsule's end.
        Assert.Equal(240 / 2.0 - 38 / 2.0, centre, 6);
    }

    [Fact]
    public void At_rest_the_pair_is_centred_with_the_gap_between()
    {
        const double along = 120, pill = 260, gap = IslandWindow.GapAtRest;
        var (shift, centre, grown) = IslandWindow.SplitPlacement(gap, along, pill);
        Assert.Equal(1, grown, 6);
        var pillLeft = shift - pill / 2;
        var pillRight = shift + pill / 2;
        var satLeft = centre - along / 2;
        var satRight = centre + along / 2;
        Assert.Equal(gap, satLeft - pillRight, 6);
        Assert.Equal(0, (pillLeft + satRight) / 2, 6);   // the pair as a whole stays in the middle
    }

    [Fact]
    public void Words_show_only_when_they_fit_beside_the_capsule()
    {
        Assert.True(IslandWindow.SatelliteWidth(90, 38, 300) > 38);
        Assert.Equal(38, IslandWindow.SatelliteWidth(90, 38, 80));    // no room: a round icon bubble
        Assert.Equal(38, IslandWindow.SatelliteWidth(400, 38, 900));  // never a long banner
        Assert.Equal(0, IslandWindow.SatelliteWidth(90, 38, 300) % 2); // even, so its content centres on whole pixels
    }

    [Fact]
    public void Neck_thins_as_they_part_and_is_gone_at_its_reach()
    {
        var touching = IslandWindow.NeckWaist(0, 19);
        var near = IslandWindow.NeckWaist(5, 19);
        var far = IslandWindow.NeckWaist(IslandWindow.NeckReach, 19);
        Assert.True(touching > near && near > 0);
        Assert.Equal(0, far);
        Assert.True(touching < 19);   // always a waist, never wider than the glass
        Assert.Equal(touching, IslandWindow.NeckWaist(-20, 19));   // overlapping: full neck
    }

    [Fact]
    public void A_bubble_at_rest_has_no_neck_even_while_its_spring_settles()
    {
        Assert.Equal(0, IslandWindow.NeckWaist(IslandWindow.GapAtRest, 19));
        Assert.Equal(0, IslandWindow.NeckWaist(IslandWindow.GapAtRest - 0.5, 19));
    }

    [Theory]
    [InlineData(1, 39, 1, 39, 220, 20, 19)]      // top or bottom, the capsule: its whole rounded end
    [InlineData(10, 30, 1, 39, 21, 20, 10)]      // a bubble still small: from its own middle, no thicker than it
    [InlineData(1, 221, 1, 39, 38, 20, 19)]      // left, a round bubble under a wide capsule: over the bubble, not the capsule's middle
    [InlineData(300, 520, 482, 520, 38, 501, 19)] // the same on the right
    [InlineData(1, 221, 1, 161, 38, 81, 19)]     // left, a bubble with words: the middle of what they share
    [InlineData(1, 39, 1, 221, 38, 20, 19)]      // and seen from the round bubble
    public void The_neck_joins_the_two_where_they_meet_on_every_edge(double from, double to, double otherFrom, double otherTo, double along, double mid, double half)
    {
        var end = IslandWindow.NeckEnd(from, to, otherFrom, otherTo, along);
        Assert.Equal(mid, end.Mid, 6);
        Assert.Equal(half, end.Half, 6);
    }
}

public class IslandTabRowTests
{
    [Fact]
    public void All_thirteen_tabs_fit_beside_the_pin_settings_and_collapse_buttons()
    {
        for (var width = 400; width <= 720; width += 20)
            for (var count = 1; count <= 13; count++)
            {
                var available = width - 134;
                var (pad, size) = IslandWindow.TabFit(available, count);
                Assert.True(count * (size + 2 * pad + 4) <= available, $"{count} tabs overflow at {width} px");
                Assert.InRange(size, 11, 14);
            }
    }

    [Fact]
    public void Few_tabs_keep_full_size_icons_and_roomy_padding()
    {
        Assert.Equal((11.0, 14.0), IslandWindow.TabFit(326, 4));
        Assert.Equal((3.0, 14.0), IslandWindow.TabFit(326, 13));   // a full bar at the standard size: tighter padding, same icons
        Assert.True(IslandWindow.TabFit(266, 13).IconSize < 14);     // a narrow panel: slightly smaller icons, never under the buttons
    }
}
