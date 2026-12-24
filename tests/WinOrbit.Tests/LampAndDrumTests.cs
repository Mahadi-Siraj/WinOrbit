using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class LampAndDrumTests
{
    private const double Turn = 0.46;
    private static readonly WordBeat[] Beats = WordBeat.Plan(LyricTiming.Build(SamplePlayer.SampleLyrics(), 120));

    [Fact]
    public void The_wheel_shows_the_word_that_is_sung()
    {
        Assert.NotEmpty(Beats);
        for (var i = 0; i < Beats.Length - 1; i++)
        {
            var at = Beats[i].At + 0.18;
            Assert.InRange(DrumStage.Facing(Beats, at, Turn), i - 0.3, i + 0.3);
        }
    }

    [Fact]
    public void The_wheel_never_jumps_even_when_the_words_come_fast()
    {
        var rap = Enumerable.Range(0, 60).Select(i => new SungWord("w" + i, i * 0.17, i * 0.17 + 0.17)).ToArray();
        foreach (var beats in new[] { Beats, WordBeat.Plan([new SungLine(0, 11, rap, true)]) })
        {
            var before = DrumStage.Facing(beats, -1, Turn);
            for (var at = -1.0; at < 14; at += 0.002)
            {
                var now = DrumStage.Facing(beats, at, Turn);
                Assert.True(Math.Abs(now - before) < 0.06, $"{before} to {now} at {at}");
                before = now;
            }
        }
    }

    [Fact]
    public void With_reduced_motion_the_wheel_steps_from_word_to_word()
    {
        Assert.Equal(-1, DrumStage.Facing(Beats, Beats[0].At - 1, 0));
        for (var i = 0; i < Beats.Length; i++) Assert.Equal(i, DrumStage.Facing(Beats, Beats[i].At, 0));
        Assert.Equal(-1, DrumStage.Facing([], 5, Turn));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(60, 0.5)]
    [InlineData(-60, 0.5)]
    [InlineData(90, 0)]
    [InlineData(170, 0)]   // the back of the wheel is never seen
    public void Things_get_flatter_towards_the_rim(double angle, double left) => Assert.Equal(left, DrumStage.Flat(angle), 6);

    [Theory]
    [InlineData(10, 10)]
    [InlineData(200, -28)]
    [InlineData(-200, 28)]
    [InlineData(2290, 10)]
    public void The_marks_go_round_for_ever(double angle, double same) => Assert.Equal(same, DrumStage.Around(angle, 228), 6);

    [Fact]
    public void The_spilling_colours_start_over_without_a_seam()
    {
        byte[] cover = [1, 1, 1, 255, 2, 2, 2, 255, 3, 3, 3, 255, /* second row */ 4, 4, 4, 255, 5, 5, 5, 255, 6, 6, 6, 255];
        var loop = MusicBackdrop.Loop(cover, 3, 2);
        Assert.Equal([1, 2, 3, 3, 2, 1, 1, 2, 3, 4, 5, 6, 6, 5, 4, 4, 5, 6], loop.Where((_, i) => i % 4 == 0).Select(b => (int)b));
    }

    [Fact]
    public void The_clock_stays_until_the_lamp_hangs_there() => WpfTest.Run(() =>
    {
        SungLine line = new(10, 14, [new SungWord("Hello", 10, 11), new SungWord("you", 11, 12)], true);
        var stage = new LampStage { Accent = Colors.Orange };
        stage.Measure(new Size(1280, 720));
        stage.Arrange(new Rect(0, 0, 1280, 720));
        stage.Show([line]);
        stage.Update(2);
        Assert.False(stage.Covers);
        stage.Update(10.5);
        Assert.True(stage.Covers);
    });

    [Fact]
    public void The_light_is_strongest_in_the_middle_and_ends_softly()
    {
        Assert.Equal(1, LampStage.Lit(0));
        Assert.Equal(0, LampStage.Lit(1));
        Assert.Equal(0, LampStage.Lit(-7));
        for (var x = 0.0; x < 1; x += 0.05) Assert.True(LampStage.Lit(x) > LampStage.Lit(x + 0.05));
    }

    [Theory]
    [InlineData(0, 500, 0)]
    [InlineData(500, 500, -45)]   // to the right is anticlockwise for something that hangs
    [InlineData(-500, 500, 45)]
    public void The_lamp_leans_towards_its_word(double across, double down, double angle) => Assert.Equal(angle, LampStage.Lean(across, down), 6);

    [Theory]
    [InlineData("Night,", true)]
    [InlineData("the stars", true)]
    [InlineData("LOVE!", true)]
    [InlineData("table", false)]
    [InlineData("glove", false)]
    [InlineData("", false)]
    [InlineData("...", false)]
    public void A_word_has_a_picture_only_when_it_means_it(string text, bool has) => Assert.Equal(has, WordPicture.Path(text) is not null);

    [Fact]
    public void Every_picture_can_be_drawn_and_no_word_has_two()
    {
        foreach (var (path, words) in WordPicture.Known)
        {
            var box = Geometry.Parse(path).Bounds;
            Assert.True(box is { Left: >= 0, Top: >= 0, Right: <= 24, Bottom: <= 24 }, $"{words[0]}: {box}");
        }
        var all = WordPicture.Known.SelectMany(k => k.Words).ToArray();
        Assert.Equal(all.Length, all.Distinct().Count());
    }
}
