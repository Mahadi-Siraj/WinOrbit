using WinOrbit.Island;
using Xunit;
using static WinOrbit.Island.IslandWindow;

namespace WinOrbit.Tests;

public class IslandPressAndDragTests
{
    [Theory]
    [InlineData(4, 4, false, true, nameof(PressTarget.Card))]      // click the card that was pressed
    [InlineData(4, 4, true, true, nameof(PressTarget.Card))]       // drag its file
    [InlineData(4, 4, false, false, nameof(PressTarget.Island))]   // a plain card opens the island
    [InlineData(4, 4, true, false, nameof(PressTarget.Island))]    // and moves with it
    [InlineData(0, 0, false, false, nameof(PressTarget.Island))]
    [InlineData(4, 5, false, true, nameof(PressTarget.Nothing))]   // another card took its place
    [InlineData(4, 5, true, true, nameof(PressTarget.Nothing))]
    [InlineData(4, 0, false, false, nameof(PressTarget.Nothing))]  // it closed
    [InlineData(0, 5, false, true, nameof(PressTarget.Nothing))]   // a card arrived under a press on the capsule
    [InlineData(0, 5, true, true, nameof(PressTarget.Island))]     // which can still be moved, without taking the card's file
    public void A_press_acts_only_on_the_card_it_began_on(int pressed, int showing, bool drag, bool acts, string expected) =>
        Assert.Equal(expected, PressOn(pressed, showing, drag, acts).ToString());

    [Fact]
    public void A_drag_that_leaves_gives_back_the_tab_and_pin_from_before_it()
    {
        var visit = new DragVisit();
        visit.Enter("media", true);
        visit.Enter("shelf", true);     // the next part of the island: the shelf and the temporary pin are ours, not the user's
        Assert.True(visit.Leave());
        visit.Enter("shelf", true);
        Assert.Null(visit.Left());      // only crossed to another part
        Assert.True(visit.Leave());
        visit.Over();
        Assert.Null(visit.Left());
        Assert.True(visit.Leave());
        Assert.Equal(("media", true), visit.Left());
        Assert.Null(visit.Left());      // once
        Assert.False(visit.Leave());    // a drag the island ignores changes nothing

        visit.Enter("notes", false);    // a new drag remembers afresh
        Assert.Equal(("notes", false), visit.Take());
        Assert.False(visit.Leave());
    }
}
