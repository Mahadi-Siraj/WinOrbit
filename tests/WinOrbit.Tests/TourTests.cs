using System.Windows;
using WinOrbit.Core;
using WinOrbit.Shell;
using Xunit;

namespace WinOrbit.Tests;

public class TourTests
{
    private static readonly Size Window = new(880, 580), Card = new(336, 230);

    [Fact]
    public void The_card_stays_whole_and_off_what_it_explains()
    {
        foreach (var spot in new[] { new Rect(20, 60, 220, 40), new Rect(20, 520, 220, 40), new Rect(270, 6, 308, 34), new Rect(300, 540, 308, 34) })
        {
            var at = new Rect(Tour.Place(spot, Card, Window), Card);
            Assert.True(new Rect(Window).Contains(at), $"{spot} -> {at}");
            Assert.False(at.IntersectsWith(spot), $"{spot} -> {at}");
        }
        Assert.Equal(new Point(272, 175), Tour.Place(Rect.Empty, Card, Window));
    }

    [Fact]
    public void The_light_closes_where_it_was_and_opens_where_it_goes()
    {
        var spot = new Rect(10, 20, 100, 40);
        Assert.Equal(new Rect(60, 40, 0, 0), Tour.Between(spot, Rect.Empty, 1));
        Assert.Equal(spot, Tour.Between(Rect.Empty, spot, 1));
        Assert.True(Tour.Between(Rect.Empty, Rect.Empty, 0.5).IsEmpty);
        Assert.True(Tour.Between(spot, new Rect(0, 0, 10, 10), 1.3).Width >= 0);   // a spring may go past its end
    }

    [Fact]
    public void The_tour_leaves_out_an_island_that_is_off_and_names_the_shortcuts_in_use()
    {
        var s = new AppSettings();
        s.General.HotkeyLauncher = "Ctrl+Alt+K";
        var all = Tour.Places(s, _ => null, null!);
        Assert.Contains(all, x => x.Title == "Your island");
        Assert.Contains(all, x => x.Keys == "Ctrl+Alt+K");
        s.Island.Enabled = false;
        Assert.DoesNotContain(Tour.Places(s, _ => null, null!), x => x.Title == "Your island");
    }
}
