using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class UpkeepTests
{
    private const long GB = 1L << 30;
    private static WhatsWrong.Drive C(long free) => new("C:", free * GB, 500 * GB);
    private static WhatsWrong.Drive D(long free) => new("D:", free * GB, 500 * GB);

    [Fact]
    public void A_full_drive_is_said_once_until_it_had_room()
    {
        List<string> told = [];
        Assert.Null(Upkeep.Next(told, [C(200)], false));
        Assert.Equal("C:", Upkeep.Next(told, [C(4)], false));
        Assert.Null(Upkeep.Next(told, [C(3)], false));
        Assert.Null(Upkeep.Next(told, [C(27)], false));      // just over the limit is not room yet
        Assert.Null(Upkeep.Next(told, [C(4)], false));
        Assert.Null(Upkeep.Next(told, [C(90)], false));
        Assert.Equal("C:", Upkeep.Next(told, [C(4)], false));
    }

    [Fact]
    public void One_thing_at_a_time_and_the_fullest_drive_first()
    {
        List<string> told = [];
        Assert.Equal("D:", Upkeep.Next(told, [C(8), D(2)], true));
        Assert.Equal("C:", Upkeep.Next(told, [C(8), D(2)], true));
        Assert.Equal(Upkeep.Restart, Upkeep.Next(told, [C(8), D(2)], true));
        Assert.Null(Upkeep.Next(told, [C(8), D(2)], true));
        Assert.Null(Upkeep.Next(told, [C(8)], false));       // restarted, and D: is unplugged
        Assert.Null(Upkeep.Next(told, [C(8), D(2)], false));
        Assert.Equal(Upkeep.Restart, Upkeep.Next(told, [C(8), D(2)], true));
    }

    [Theory]
    [InlineData(500, 24, true, false)]
    [InlineData(500, 27, false, false)]
    [InlineData(500, 60, false, true)]
    [InlineData(32, 4, true, false)]       // a small drive: fifteen in a hundred
    [InlineData(32, 6, false, false)]
    [InlineData(32, 12, false, true)]
    public void Between_low_and_roomy_nothing_changes(long total, long free, bool low, bool roomy)
    {
        var d = new WhatsWrong.Drive("C:", free * GB, total * GB);
        Assert.Equal((low, roomy), (d.Low, d.Roomy));
    }
}
