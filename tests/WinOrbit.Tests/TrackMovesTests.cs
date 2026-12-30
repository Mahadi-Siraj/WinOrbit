using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public sealed class TrackMovesTests
{
    [Fact]
    public void Long_things_jump_further()
    {
        Assert.Equal((10, 10), TrackMoves.Jump(TimeSpan.FromMinutes(4)));
        Assert.Equal((10, 10), TrackMoves.Jump(TimeSpan.Zero));
        Assert.Equal((15, 30), TrackMoves.Jump(TimeSpan.FromMinutes(20)));
        Assert.Equal((15, 30), TrackMoves.Jump(TimeSpan.FromHours(3)));
    }

    [Fact]
    public void The_end_says_the_length_or_what_is_left()
    {
        TimeSpan length = new(0, 3, 40), at = new(0, 1, 10);
        Assert.Equal("3:40", TrackMoves.End(length, at, false));
        Assert.Equal("−2:30", TrackMoves.End(length, at, true));
        Assert.Equal("−0:00", TrackMoves.End(length, length + at, true));
        Assert.Equal("−1:10:00", TrackMoves.End(new(1, 20, 0), new(0, 10, 0), true));
    }

    [Theory]
    [InlineData("back 30", -30)]
    [InlineData("go back 1 min", -60)]
    [InlineData("skip back 1:30", -90)]
    [InlineData("Rewind 15 s", -15)]
    [InlineData("forward 30", 30)]
    [InlineData("fast forward 2 min", 120)]
    [InlineData("skip ahead 90", 90)]
    [InlineData("skip 45", 45)]
    [InlineData("forward by 1:00:00", 3600)]
    public void Moves_by_a_length(string said, int seconds) => Assert.Equal(new TrackMoves.Move(By: TimeSpan.FromSeconds(seconds)), TrackMoves.Parse(said));

    [Theory]
    [InlineData("jump to 12:30", 750)]
    [InlineData("go to 1:02:03", 3723)]
    [InlineData("skip to 5 min", 300)]
    [InlineData("start over", 0)]
    [InlineData("from the beginning", 0)]
    public void Moves_to_a_moment(string said, int seconds) => Assert.Equal(new TrackMoves.Move(To: TimeSpan.FromSeconds(seconds)), TrackMoves.Parse(said));

    [Theory]
    [InlineData("speed 1.5", 1.5)]
    [InlineData("speed 1,25x", 1.25)]
    [InlineData("playback speed to 2x", 2)]
    [InlineData("1.5x speed", 1.5)]
    [InlineData("normal speed", 1)]
    public void Sets_the_speed(string said, double rate) => Assert.Equal(new TrackMoves.Move(Rate: rate), TrackMoves.Parse(said));

    [Theory]
    [InlineData("")]
    [InlineData("back")]
    [InlineData("back 0")]
    [InlineData("backup 30")]
    [InlineData("forward")]
    [InlineData("go to 5")]
    [InlineData("go to london")]
    [InlineData("jump to 1:75")]
    [InlineData("skip song")]
    [InlineData("speed")]
    [InlineData("speed 9")]
    [InlineData("speed 0")]
    [InlineData("speed test")]
    [InlineData("need for speed")]
    [InlineData("speed \u0662")]                // other scripts' digits: a search, never a crash
    [InlineData("back \u09E9\u09E6")]
    [InlineData("jump to \u0661:\u0663\u0660")]
    [InlineData("jump to 1:3\u0660")]
    public void Leaves_other_words_alone(string said) => Assert.Null(TrackMoves.Parse(said));

    [Fact]
    public void A_jump_stays_inside()
    {
        TimeSpan length = TimeSpan.FromSeconds(200), at = TimeSpan.FromSeconds(20);
        Assert.Equal(TimeSpan.Zero, TrackMoves.Target(new(By: TimeSpan.FromSeconds(-30)), at, length));
        Assert.Equal(TimeSpan.FromSeconds(50), TrackMoves.Target(new(By: TimeSpan.FromSeconds(30)), at, length));
        Assert.Equal(TimeSpan.FromSeconds(199), TrackMoves.Target(new(To: TimeSpan.FromMinutes(12)), at, length));
        Assert.Equal(TimeSpan.Zero, TrackMoves.Target(new(To: TimeSpan.FromMinutes(1)), at, TimeSpan.Zero));
    }
}
