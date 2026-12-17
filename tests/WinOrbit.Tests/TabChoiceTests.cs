using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class TabChoiceTests
{
    private static readonly string[] All = IslandWindow.TabList.Select(t => t.Id).ToArray();

    [Fact]
    public void Moving_a_tab_puts_it_where_it_was_dropped()
    {
        var order = new[] { "media", "system", "controls", "focus" };
        Assert.Equal(new[] { "controls", "media", "system", "focus" }, TabChoice.Moved(order, "controls", 0));
        Assert.Equal(new[] { "system", "controls", "media", "focus" }, TabChoice.Moved(order, "media", 2));
        Assert.Equal(new[] { "system", "controls", "focus", "media" }, TabChoice.Moved(order, "media", 99));   // clamped
        Assert.Equal(order, TabChoice.Moved(order, "nope", 1));
    }

    [Fact]
    public void A_few_tabs_are_roomy_and_every_tab_is_cramped()
    {
        Assert.Equal(TabChoice.Room.Roomy, TabChoice.RoomFor(298, 5));
        Assert.Equal(TabChoice.Room.Cramped, TabChoice.RoomFor(298, All.Length));
        Assert.True(TabChoice.RoomFor(298, 9) >= TabChoice.RoomFor(298, 6));   // more tabs never feel roomier
        Assert.Contains("cramped", TabChoice.RoomText(14, TabChoice.Room.Cramped));
        Assert.Equal("1 tab · roomy", TabChoice.RoomText(1, TabChoice.Room.Roomy));
    }

    [Fact]
    public void Presets_use_real_tabs_and_never_turn_on_ai_chat()
    {
        foreach (var (name, _, ids) in TabChoice.Presets)
        {
            Assert.NotEmpty(ids);
            Assert.All(ids, id => Assert.Contains(id, All));
            Assert.DoesNotContain("ai", ids);
            Assert.False(string.IsNullOrWhiteSpace(name));
        }
        Assert.True(TabChoice.NeedsSetup("ai"));
        Assert.False(TabChoice.NeedsSetup("media"));
    }
}
