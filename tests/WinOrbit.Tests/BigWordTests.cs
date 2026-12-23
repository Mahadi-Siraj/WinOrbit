using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class BigWordTests
{
    private static SungLine Line(double end, params (string Text, double At, double End)[] words) =>
        new(words[0].At, end, words.Select(w => new SungWord(w.Text, w.At, w.End)).ToArray(), true);

    [Fact]
    public void Each_word_waits_below_is_sung_then_stands_above_the_next()
    {
        var b = WordBeat.Plan([Line(4, ("one", 1, 1.5), ("two", 1.5, 2), ("three", 2, 2.6))]);
        Assert.Equal(0, b[0].Shown);                 // the first is announced a second early
        Assert.InRange(b[1].Shown, b[0].At, b[0].At + 0.2);   // the next is shown while this one is sung
        Assert.True(b[0].Rises);
        Assert.Equal(1.5, b[0].Leaves);
        Assert.Equal(b[1].Leaves, b[0].Gone);        // it stays above until the next one leaves the middle
        Assert.False(b[2].Rises);
        Assert.Equal(b[2].Leaves, b[1].Gone);        // the last two leave together
        Assert.Equal(b[2].Leaves, b[2].Gone);
    }

    [Fact]
    public void A_long_pause_empties_the_screen_and_the_next_word_comes_just_before_it_is_due()
    {
        var b = WordBeat.Plan([Line(3, ("wait", 1, 1.4)), Line(40, ("now", 30, 31))]);
        Assert.False(b[0].Rises);
        Assert.InRange(b[0].Leaves, 2.5, 5);
        Assert.InRange(b[1].Shown, 26, 29.5);
    }

    [Fact]
    public void Times_never_run_backwards_even_when_the_lyrics_do()
    {
        var b = WordBeat.Plan([Line(5, ("a", 2, 2), ("b", 2, 1), ("c", 1.5, 3), ("d", 3, 3.1))]);
        Assert.All(b, x => { Assert.True(x.Shown <= x.At); Assert.True(x.At <= x.Leaves); Assert.True(x.Leaves <= x.Gone); });
        Assert.Empty(WordBeat.Plan([]));
    }

    [Fact]
    public void Quick_words_share_the_screen_so_that_it_never_flashes()
    {
        var rap = Enumerable.Range(0, 60).Select(i => ("w" + i, i * 0.19, i * 0.19 + 0.19)).ToArray();
        var b = WordBeat.Plan([Line(6, rap[..30]), Line(12, rap[30..])]);
        for (var i = 1; i < b.Length; i++) Assert.True(b[i].At - b[i - 1].At >= 1 / 3.0, $"{b[i - 1].At} then {b[i].At}");
        Assert.Equal("w0 w1", b[0].Text);
        Assert.Equal(string.Join(" ", rap.Select(w => w.Item1)), string.Join(" ", b.Select(x => x.Text)));   // no word is lost
    }

    [Fact]
    public void A_short_last_word_stays_with_its_own_line()
    {
        var b = WordBeat.Plan([Line(2, ("all", 1, 1.5), ("night", 1.8, 2)), Line(4, ("We", 2, 2.5), ("go", 2.5, 3))]);
        Assert.Equal(["all night", "We", "go"], b.Select(x => x.Text));
    }

    [Theory]
    [InlineData(0.5, -1)]
    [InlineData(1, 0)]
    [InlineData(1.9, 0)]
    [InlineData(2, 1)]
    [InlineData(99, 1)]
    public void The_current_word_is_the_last_that_began(double at, int expected) =>
        Assert.Equal(expected, WordBeat.Current(WordBeat.Plan([Line(5, ("a", 1, 2), ("b", 2, 3))]), at));

    [Fact]
    public void A_long_word_is_made_to_fit()
    {
        Assert.Equal(300, BigWordStage.Fit(500, 300, 1000));
        Assert.Equal(150, BigWordStage.Fit(2000, 300, 1000));
        Assert.Equal(300, BigWordStage.Fit(0, 300, 1000));
    }
}
