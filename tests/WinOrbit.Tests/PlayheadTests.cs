using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public sealed class PlayheadTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 4, 10, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset At(double s) => T0.AddSeconds(s);
    private static TimeSpan S(double s) => TimeSpan.FromSeconds(s);
    private static readonly Playhead.Report First = new(S(5), T0);
    private static readonly Playhead Playing = new Playhead().Next(null, First, 1, true, T0);

    [Fact]
    public void Goes_on_between_reports()
    {
        Assert.Equal(S(8), Playing.Now(At(3)));
        Assert.Equal(S(5), Playing.Now(At(-3)));   // a clock put back never runs it backwards
        Assert.Equal(S(5), (Playing with { Playing = false }).Now(At(3)));
        Assert.Equal(S(5), (Playing with { When = default }).Now(At(3)));
    }

    [Fact]
    public void A_jump_is_not_undone_by_the_old_report()
    {
        var jumped = Playing with { At = S(40), When = At(3) };
        var faster = jumped.Next(First, First, 1.5, true, At(5));   // the player says its new speed, but not yet its position
        Assert.Equal(S(42), faster.Now(At(5)));
        Assert.Equal(S(45), faster.Now(At(7)));
        Assert.Equal(S(41), faster.Next(First, new(S(41), At(7)), 1.5, true, At(7)).Now(At(7)));   // a new report counts
    }

    [Fact]
    public void Pausing_keeps_the_place_and_the_pause_is_not_played()
    {
        var paused = Playing.Next(First, First, 1, false, At(10));
        Assert.Equal(S(15), paused.Now(At(60)));
        Assert.Equal(S(17), paused.Next(First, First, 1, true, At(100)).Now(At(102)));
    }

    [Fact]
    public void Waiting_for_more_of_the_song_stands_still()
    {
        var waiting = Playing.Next(First, First, 0, true, At(10));
        Assert.Equal(S(15), waiting.Now(At(20)));
        Assert.Equal(S(16), waiting.Next(First, First, 1, true, At(20)).Now(At(21)));
    }

    [Fact]
    public void Another_player_with_the_same_report_starts_afresh() =>
        Assert.Equal(S(5), (Playing with { At = S(90) }).Next(null, First, 1, true, T0).Now(T0));

    [Fact]
    public void A_player_that_never_says_when_is_not_carried_on()
    {
        var never = new Playhead().Next(null, new(S(7), default), 1, true, T0);
        Assert.Equal(S(7), never.Now(At(50)));
        Assert.Equal(S(7), never.Next(new(S(7), default), new(S(7), default), 1, false, At(60)).Now(At(90)));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(-1.0, 1)]
    [InlineData(0.0, 0)]
    [InlineData(1.5, 1.5)]
    public void Odd_speeds_count_as_normal(double? said, double rate) => Assert.Equal(rate, Playhead.Sane(said));
}
