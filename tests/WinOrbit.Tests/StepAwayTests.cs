using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class StepAwayTests
{
    [Theory]
    [InlineData(5, 0, 300)]
    [InlineData(5, 240, 60)]
    [InlineData(5, 300, 0)]
    [InlineData(1, 9000, 0)]
    public void It_waits_for_what_is_left(int minutes, double idle, double left) =>
        Assert.Equal(left, StepAway.Left(minutes, TimeSpan.FromSeconds(idle)).TotalSeconds);

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, false, false)]    // a game or a film
    [InlineData(false, true, false, false)]    // a video in a window, a call, a presentation
    [InlineData(false, false, true, false)]    // the sleep timer is turning the lights down
    public void It_stays_away_when_someone_may_be_watching(bool full, bool watching, bool asleep, bool opens) => Assert.Equal(opens, StepAway.MayOpen(full, watching, asleep));

    [Theory]
    [InlineData(0, 0, false, false)]
    [InlineData(0, 0, true, true)]      // a key or a click
    [InlineData(3, -2, true, false)]    // the desk shook
    [InlineData(40, 0, true, true)]
    [InlineData(0, -13, true, true)]
    public void A_hand_is_told_from_a_shaking_desk(int dx, int dy, bool input, bool back) => Assert.Equal(back, StepAway.IsBack(dx, dy, input));

    [Fact]
    public void The_count_goes_on_when_Windows_starts_counting_over()
    {
        Assert.Equal(1000, StepAway.Since(uint.MaxValue - 499, 500).TotalMilliseconds);
        Assert.Equal(0, StepAway.Since(600, 500).TotalMilliseconds);   // input came in between the two questions
    }

    [Fact]
    public void It_is_off_until_chosen_and_odd_values_are_tamed()
    {
        Assert.Equal(0, new MusicModeSettings().WhenAway);
        Assert.Equal(0, JsonSerializer.Deserialize<MusicModeSettings>("{\"WhenAway\":-4}")!.WhenAway);
        Assert.Equal(60, JsonSerializer.Deserialize<MusicModeSettings>("{\"WhenAway\":9999}")!.WhenAway);
        Assert.Contains(0, StepAway.Choices);
    }

    [Fact]
    public void The_clock_wanders_only_a_little()
    {
        var all = Enumerable.Range(0, 1440).Select(MusicMode.Wander).ToList();
        Assert.All(all, t => Assert.True(Math.Abs(t.X) <= 9 && Math.Abs(t.Y) <= 6));
        Assert.True(all.Select(t => (t.X, t.Y)).Distinct().Count() > 100);
        for (var i = 1; i < 1440; i++) Assert.True(Math.Abs(all[i].X - all[i - 1].X) <= 5 && Math.Abs(all[i].Y - all[i - 1].Y) <= 5);
    }
}
