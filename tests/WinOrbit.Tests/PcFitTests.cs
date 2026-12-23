using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class PcFitTests
{
    [Theory]
    [InlineData(3.9, 4, 2, true, "Light")]       // an old laptop
    [InlineData(5.8, 8, 2, false, "Light")]      // 6 GB, as Windows reports it
    [InlineData(7.8, 4, 2, false, "Light")]      // 8 GB and two cores
    [InlineData(31.9, 16, 0, false, "Light")]    // no graphics card to draw with, such as over remote desktop
    [InlineData(7.8, 8, 2, false, "Balanced")]
    [InlineData(31.9, 16, 2, true, "Balanced")]  // a strong laptop still has a battery to look after
    [InlineData(15.9, 12, 2, false, "Full")]
    public void Picks_what_suits_the_PC(double gb, int threads, int graphics, bool battery, string level) =>
        Assert.Equal(level, PcFit.Detect(new PcFacts(gb, threads, graphics, battery)).ToString());

    [Fact]
    public void A_choice_wins_and_nonsense_does_not()
    {
        var strong = new PcFacts(32, 16, 2, false);
        Assert.Equal(Effort.Light, PcFit.Pick("Light", strong));
        Assert.Equal(Effort.Full, PcFit.Pick("Auto", strong));
        Assert.Equal(Effort.Full, PcFit.Pick("2", strong with { }));
        Assert.Equal(Effort.Full, PcFit.Pick("turbo", strong));
    }

    [Fact]
    public void Every_level_saves_on_battery_and_light_always_does()
    {
        Assert.False(PcFit.Saves(Effort.Full, true, 0));
        Assert.False(PcFit.Saves(Effort.Balanced, null, null));   // not known yet
        Assert.True(PcFit.Saves(Effort.Full, false, 0));
        Assert.True(PcFit.Saves(Effort.Full, true, 1));
        Assert.True(PcFit.Saves(Effort.Light, true, 0));
    }

    [Fact]
    public void A_new_install_is_solid_black_and_fits_the_PC()
    {
        Assert.Equal("amoled-black", ThemeEngine.FirstLook);
        var small = new AppSettings(); small.Widgets.Add(new WidgetInstance { Kind = "clock" }); small.Widgets.Add(new WidgetInstance { Kind = "system" });
        PcFit.Fresh(small, new PcFacts(3.9, 2, 2, true));
        Assert.True(small.General.LowMemoryMode);
        Assert.False(small.General.CurvedGlass);
        Assert.Equal("clock", Assert.Single(small.Widgets).Kind);
        var strong = new AppSettings(); strong.Widgets.Add(new WidgetInstance { Kind = "system" });
        PcFit.Fresh(strong, new PcFacts(16, 12, 2, false));
        Assert.False(strong.General.LowMemoryMode);
        Assert.True(strong.General.CurvedGlass);
        Assert.Single(strong.Widgets);
        Assert.Equal("Auto", new AppSettings().General.Effort);   // older settings files fit themselves too
    }
}
