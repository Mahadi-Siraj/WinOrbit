using WinOrbit.Core;
using WinOrbit.Design;
using Xunit;

namespace WinOrbit.Tests;

public class StarAskTests
{
    private static readonly DateTime Start = new(2026, 12, 29, 21, 30, 0);
    private static GeneralSettings Here(DateTime? since = null) => new() { WelcomeDone = true, StarSince = since ?? Start.Date };

    [Fact]
    public void Counting_starts_with_the_first_start_and_stays_there()
    {
        var g = new GeneralSettings();
        Assert.True(StarAsk.Begin(g, Start));
        Assert.Equal(Start.Date, g.StarSince);
        Assert.False(StarAsk.Begin(g, Start.AddDays(3)));
        Assert.Equal(Start.Date, g.StarSince);
    }

    [Fact]
    public void A_clock_that_was_ahead_doesnt_put_it_off_for_ever()
    {
        var g = Here(Start.AddYears(5));
        Assert.True(StarAsk.Begin(g, Start));
        Assert.Equal(Start.Date, g.StarSince);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(400, true)]
    public void It_waits_a_few_days(int days, bool due) => Assert.Equal(due, StarAsk.Due(Here(), Start.AddDays(days)));

    [Fact]
    public void It_asks_once_and_never_before_the_setup_is_done()
    {
        var later = Start.AddDays(30);
        var g = Here();
        g.StarAsked = true;
        Assert.False(StarAsk.Due(g, later));
        Assert.False(StarAsk.Begin(g, later));
        Assert.False(StarAsk.Due(new GeneralSettings { StarSince = Start.Date }, later));
        Assert.False(StarAsk.Due(new GeneralSettings { WelcomeDone = true }, later));
    }

    [Fact]
    public void A_reset_or_a_restored_backup_doesnt_ask_again()
    {
        var asked = Here();
        asked.StarAsked = true;
        var fresh = new GeneralSettings();
        StarAsk.Keep(asked, fresh);
        Assert.True(fresh.StarAsked);
        Assert.Equal(asked.StarSince, fresh.StarSince);

        var restored = new AppSettings { General = { WelcomeDone = true } };
        DataBackup.KeepAccess(restored, new AppSettings { General = asked });
        Assert.False(StarAsk.Due(restored.General, Start.AddDays(30)));

        // The backup's own answer counts too.
        StarAsk.Keep(new GeneralSettings(), asked);
        Assert.True(asked.StarAsked);
    }

    [Fact]
    public void The_moon_passes_in_front_and_behind_and_ends_where_it_began()
    {
        Assert.True(StarMark.Moon(0.3).Front);
        Assert.False(StarMark.Moon(0.8).Front);
        Assert.Equal(StarMark.Moon(0).At.X, StarMark.Moon(1).At.X, 6);
    }
}
