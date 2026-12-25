using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public sealed class ControlTilesTests
{
    private static readonly string[] Usual = ["night", "dark", "saver", "power", "mic", "awake", "focus", "widgets"];

    [Fact]
    public void Nothing_saved_is_what_it_always_was()
    {
        Assert.Equal(Usual, ControlTiles.Shown(null));
        Assert.Equal(Usual, ControlTiles.Shown([]));
        Assert.Equal(Usual, ControlTiles.Shown(["from-a-newer-version", null]));
    }

    [Fact]
    public void A_saved_choice_keeps_its_order_and_drops_what_is_unknown_or_double() =>
        Assert.Equal(["lock", "mic"], ControlTiles.Shown(["lock", "x", null, "mic", "lock"]));

    [Fact]
    public void Never_more_than_eight() => Assert.Equal(8, ControlTiles.Shown(ControlTiles.All.Select(t => t.Id)).Count);

    [Fact]
    public void One_goes_and_another_takes_the_last_place()
    {
        Assert.Null(ControlTiles.With(null, "lock", true));                    // eight already
        var seven = ControlTiles.With(null, "dark", false)!;
        Assert.Equal(7, seven.Count);
        Assert.Equal("lock", ControlTiles.With(seven, "lock", true)![^1]);
        Assert.Null(ControlTiles.With(["lock"], "lock", false));               // an empty choice would bring all eight back
        Assert.Equal(["lock"], ControlTiles.With(["lock"], "lock", true));
    }

    [Fact]
    public void Every_tile_has_its_own_name() => Assert.Equal(ControlTiles.All.Length, ControlTiles.All.Select(t => t.Name).Distinct().Count());
}
