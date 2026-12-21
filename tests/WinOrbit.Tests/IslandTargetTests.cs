using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class IslandTargetTests
{
    private static readonly string[] Tabs = ["media", "focus", "controls", "agents", "shelf"];

    [Fact]
    public void Activity_and_destination_agree_for_every_combination()
    {
        for (int flags = 0; flags < 16; flags++)
        {
            var kind = IslandTarget.Select((flags & 8) != 0, (flags & 4) != 0, (flags & 2) != 0, (flags & 1) != 0);
            var target = new IslandTarget(kind);
            Assert.Equal(flags switch { >= 8 => "controls", >= 4 => "focus", >= 2 => "shelf", 1 => "media", _ => "agents" },
                target.Destination(Tabs, "shelf", waiting: true));
            if (flags is 2 or 3) Assert.Equal(ActivityKind.Download, kind);
        }
    }

    [Fact]
    public void Hidden_destination_does_not_expose_a_disabled_tab()
    {
        Assert.Equal("shelf", new IslandTarget(ActivityKind.Media).Destination(["shelf"], "media", true));
        Assert.Equal("focus", new IslandTarget(ActivityKind.Card, 1, "focus").Destination(Tabs, "shelf", true));
    }

    [Fact]
    public void Replacements_invalidate_a_press_even_when_the_same_file_or_song_returns()
    {
        var card = new IslandTarget(ActivityKind.Card, 1);
        Assert.NotEqual(card, new IslandTarget(ActivityKind.Card, 2));
        Assert.NotEqual(card, new IslandTarget(ActivityKind.Idle));
        Assert.NotEqual(new IslandTarget(ActivityKind.Media, 1), new IslandTarget(ActivityKind.Media, 2));
        Assert.NotEqual(new IslandTarget(ActivityKind.Download, Name: "one"), new IslandTarget(ActivityKind.Download, Name: "two"));
    }
}
