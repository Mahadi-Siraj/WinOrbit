using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public sealed class ReachTests
{
    [Fact]
    public void A_network_that_just_connected_gets_a_moment()
    {
        var news = new ReachNews();
        Assert.Equal((true, null), news.Next(NetReach.Local, false));
        Assert.Equal((false, null), news.Next(NetReach.Online, false));     // it was only settling: no card at all
    }

    [Fact]
    public void Gone_is_said_once_and_so_is_back()
    {
        var news = new ReachNews();
        Assert.Equal((false, null), news.Next(NetReach.Online, false));
        Assert.Equal((true, null), news.Next(NetReach.Local, false));
        Assert.Equal((false, NetReach.Local), news.Next(NetReach.Local, true));
        Assert.Equal((false, null), news.Next(NetReach.Local, false));
        Assert.Equal((false, null), news.Next(NetReach.SignIn, true));
        Assert.Equal((false, NetReach.Online), news.Next(NetReach.Online, false));
        Assert.Equal((false, null), news.Next(NetReach.Online, false));
    }

    [Fact]
    public void A_lost_network_has_its_own_card()
    {
        var news = new ReachNews();
        news.Next(NetReach.Local, true);
        Assert.Equal((false, null), news.Next(NetReach.None, false));
        Assert.Equal((false, null), news.Next(NetReach.Online, false));     // "connected" says it
    }

    [Fact]
    public void A_sign_in_page_is_said_as_one() => Assert.Equal((false, NetReach.SignIn), new ReachNews().Next(NetReach.SignIn, true));

    [Fact]
    public void No_profile_is_no_network() => Assert.Equal(NetReach.None, ReachNews.Of(null));
}
