using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public sealed class EchoesTests
{
    [Theory]
    [InlineData("Oh, oh, oh", "0 1 2")]
    [InlineData("na na na na na na", "0 1 2 3 3 3")]
    [InlineData("let it go, let it go", "0 0 0 1 1 1")]
    [InlineData("let it go let it go let it go", "0 0 0 1 1 1 2 2 2")]
    [InlineData("you and you", "0 0 0")]
    [InlineData("I will, I will rock you", "0 0 1 1 0 0")]
    [InlineData("one two three", "0 0 0")]
    [InlineData("- - -", "0 0 0")]
    [InlineData("oh - oh", "0 0 1")]
    [InlineData("é É", "0 1")]
    [InlineData("", "0")]
    public void It_counts_what_is_sung_again(string line, string expected) =>
        Assert.Equal(expected, string.Join(' ', Echoes.Count(line.Split(' '))));

    [Fact]
    public void Quick_words_shown_together_count_as_what_they_hold()
    {
        Assert.Equal([1, 3, 0], Echoes.Count(["oh, oh", "oh oh oh", "yeah"]));
        Assert.Equal([2], Echoes.Count(["uh-uh-uh"]));
        Assert.Empty(Echoes.Count([]));
    }

    [Fact]
    public void A_ring_starts_and_ends_unseen_and_later_ones_are_fainter()
    {
        foreach (var x in new[] { -1.0, 0, 1, 2 }) Assert.Equal((0, 0), Echoes.Ring(x, 0));
        for (var x = 0.05; x < 1; x += 0.05)
        {
            Assert.InRange(Echoes.Ring(x, 0).Strength, 0.0001, 0.75);
            Assert.True(Echoes.Ring(x, 2).Strength < Echoes.Ring(x, 0).Strength);
            Assert.True(Echoes.Ring(x + 0.04, 0).Grown > Echoes.Ring(x, 0).Grown);
        }
    }

    private static readonly SungLine[] Song = [new(1, 5, [new("Oh,", 1, 1.5), new("oh,", 1.6, 2.1), new("oh,", 2.2, 2.7), new("baby", 2.8, 3.6)], true), new(5, 9, [new("one", 5, 6), new("more", 6, 7)], true)];

    /// <summary>How long the look may sleep at a moment: nothing at all while a ring is on its way.</summary>
    private static double Wait(LyricStage stage, double at)
    {
        stage.Measure(new Size(1280, 720));
        stage.Arrange(new Rect(0, 0, 1280, 720));
        stage.Show(Song);
        return stage.Update(at);
    }

    [Fact]
    public void The_looks_ring_after_a_word_sung_again_and_then_rest() => WpfTest.Run(() =>
    {
        // 3.25: every word is lit, only the last "oh" (2.2) still rings.
        Assert.Equal(0, Wait(new LinesStage(), 3.25));
        Assert.True(Wait(new LinesStage(), 4) > 0);
        Assert.True(Wait(new LinesStage { Still = true }, 3.25) > 0);
        Assert.True(Wait(new LinesStage { Lite = true }, 3.25) > 0);
    });
}
