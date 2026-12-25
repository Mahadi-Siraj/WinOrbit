using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;
using static WinOrbit.Launcher.WhatsWrong;

namespace WinOrbit.Tests;

public sealed class WhatsWrongTests
{
    private const long GB = 1L << 30;

    [Theory]
    [InlineData("no sound", (int)With.Sound)]
    [InlineData("Why is there no sound?", (int)With.Sound)]
    [InlineData("sound not working", (int)With.Sound)]
    [InlineData("my headphones don’t work", (int)With.Sound)]
    [InlineData("can't hear anything", (int)With.Sound)]
    [InlineData("fix my audio", (int)With.Sound)]
    [InlineData("mic not working", (int)With.Microphone)]
    [InlineData("they cant hear me", (int)With.Microphone)]
    [InlineData("no internet", (int)With.Internet)]
    [InlineData("wifi doesnt work", (int)With.Internet)]
    [InlineData("wi-fi is slow", (int)With.Internet)]
    [InlineData("pc slow", (int)With.Slow)]
    [InlineData("why is my pc so slow", (int)With.Slow)]
    [InlineData("memory full", (int)With.Slow)]
    [InlineData("disk full", (int)With.Space)]
    [InlineData("low disk space", (int)With.Space)]
    [InlineData("free up space", (int)With.Space)]
    [InlineData("what's wrong", (int)With.Everything)]
    [InlineData("pc health", (int)With.Everything)]
    [InlineData("check my pc", (int)With.Everything)]
    public void It_understands_a_complaint(string typed, int with) => Assert.Equal((With)with, Read(typed));

    [Theory]
    [InlineData("sound")]
    [InlineData("the sound of silence")]
    [InlineData("disk")]
    [InlineData("no man's sky")]
    [InlineData("audio recorder")]
    [InlineData("memory game")]
    [InlineData("wrong turn")]
    [InlineData("internet explorer")]
    [InlineData("")]
    public void It_leaves_names_alone(string typed) => Assert.Null(Read(typed));

    private static AppVolume.App App(string name, double volume = 1, bool muted = false, bool active = false) => new(name, name, null, volume, muted, active, false);

    [Fact]
    public void Muted_sound_comes_before_everything_else()
    {
        var found = Pick(Sound(0.4, true, ("Speakers", 1), [App("Player", muted: true)]));
        Assert.Equal(["The sound is muted", "Player is muted"], found.Select(f => f.Title));
        Assert.Contains("40%", found[0].Under);
    }

    [Fact]
    public void A_volume_of_nothing_and_an_app_turned_down_are_found() =>
        Assert.Equal(["The volume is at 0%", "Player is turned all the way down"], Pick(Sound(0, false, null, [App("Player", 0), App("Other")])).Select(f => f.Title));

    [Fact]
    public void Muted_and_at_nothing_is_one_fix()
    {
        var one = Assert.Single(Pick(Sound(0, true, ("Speakers", 0), [])));
        Assert.Equal(("The sound is muted, and at 0%", "Enter turns it on again, at 30%"), (one.Title, one.Under));
    }

    [Fact]
    public void With_nothing_wrong_it_says_where_the_sound_goes()
    {
        var one = Assert.Single(Pick(Sound(0.4, false, ("Headphones", 2), [App("Player")])));
        Assert.False(one.Bad);
        Assert.Equal("Sound plays on Headphones, at 40%", one.Title);
        Assert.StartsWith("There are 2 more", one.Under);
    }

    [Fact]
    public void Without_speakers_there_is_one_answer() => Assert.True(Assert.Single(Sound(null, false, null, [])).Bad);

    [Fact]
    public void The_microphone_is_missing_muted_or_on() =>
        Assert.Equal([true, true, false], new bool?[] { null, true, false }.Select(m => Assert.Single(Microphone(m)).Bad));

    [Fact]
    public void Each_kind_of_no_internet_has_its_own_answer()
    {
        Assert.Contains("isn't connected", Internet(NetReach.None, null, false, null)[0].Title);
        Assert.Contains("Home, but there is no internet", Internet(NetReach.Local, "Home", true, 5)[0].Title);
        Assert.Contains("sign in", Internet(NetReach.SignIn, "Hotel", true, 5)[0].Title);
        Assert.Contains("1 of 5", Internet(NetReach.Online, "Home", true, 1)[0].Title);
        Assert.False(Internet(NetReach.Online, "Home", true, 4)[0].Bad);
        Assert.Equal("Windows is online through the network", Internet(NetReach.Online, " ", false, null)[0].Title);
    }

    [Fact]
    public void A_slow_pc_has_reasons_in_order()
    {
        Drive low = new("C:", 4 * GB, 476 * GB), fine = new("D:", 200 * GB, 900 * GB);
        var found = Pick(Slow(0.91, ("Browser", 5 * GB), [fine, low], TimeSpan.FromDays(12.5), true));
        Assert.Equal(["Memory is 91% full", "Windows is waiting for a restart", "C: is almost full: 4.0 GB left"], found.Select(f => f.Title));
        Assert.StartsWith("Browser uses about 5.0 GB", found[0].Under);
        Assert.Contains("12 days", Assert.Single(Pick(Slow(0.4, null, [fine], TimeSpan.FromDays(12.5), false))).Title);
        Assert.Equal("Nothing stands out", Assert.Single(Pick(Slow(0.4, null, [fine], TimeSpan.FromDays(1), false))).Title);
    }

    [Theory]
    [InlineData(4, 476, true)]
    [InlineData(40, 476, false)]
    [InlineData(80, 2000, true)]
    [InlineData(6, 32, false)]
    [InlineData(4, 32, true)]
    public void A_drive_is_low_by_share_and_by_size(long free, long total, bool low) => Assert.Equal(low, new Drive("C:", free * GB, total * GB).Low);

    [Fact]
    public void Many_processes_of_one_name_are_one_app()
    {
        Assert.Equal(("Browser", 6), Biggest([("browser", 2), ("Editor", 5), ("Browser", 4), ("Memory Compression", 99)]));
        Assert.Null(Biggest([]));
    }

    [Fact]
    public void The_troubleshooters_come_last_and_nothing_is_asked_without_a_complaint()
    {
        Assert.Empty(Items("sound"));
        var items = Items("disk full").ToList();
        Assert.Equal("Windows' own troubleshooters", items[^1].Title);
        Assert.Equal(items.Count, items.Select(i => i.Key).Distinct().Count());
        Assert.Equal(items.OrderByDescending(i => i.Score), items);
    }
}
