using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class MediaTests
{
    [Fact]
    public void A_player_that_reports_no_time_is_not_centuries_into_the_song()
    {
        Assert.Equal(default, MediaService.Reported(DateTimeOffset.FromFileTime(0)));
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(now, MediaService.Reported(now));
    }
}
