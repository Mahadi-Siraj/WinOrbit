using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class LetGoTests
{
    private const double Wide = 1920, Floor = 940;

    private static LooseWord[] Many(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new LooseWord(200 + i * 331 % 1500, 120 + i * 173 % 640, 40 + i * 37 % 160, 14 + i * 11 % 40, 0))];

    [Fact]
    public void A_lone_word_lands_flat_on_the_floor()
    {
        var word = new LooseWord(900, 300, 120, 40, 0);
        var to = LetGo.Plan([word], Wide, Floor)[0];
        Assert.Equal(Floor - 40, to.Y, 3);
        Assert.Equal(0, to.Angle, 6);
        Assert.InRange(to.End, 0.3, 1.1);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(9)]
    [InlineData(40)]
    public void Nothing_leaves_the_screen_or_leans_too_far_and_all_is_over_in_time(int count)
    {
        var words = Many(count);
        var to = LetGo.Plan(words, Wide, Floor);
        for (var i = 0; i < count; i++)
        {
            Assert.InRange(to[i].X - words[i].HalfWidth, -0.01, Wide);
            Assert.InRange(to[i].X + words[i].HalfWidth, 0, Wide + 0.01);
            Assert.True(to[i].Y >= words[i].Y, "a word never goes up");
            Assert.True(to[i].Y + words[i].HalfHeight <= Floor + 0.01, "a word never goes through the floor");
            Assert.InRange(to[i].Angle, -LetGo.MostLean, LetGo.MostLean);
            Assert.True(LetGo.Wait + to[i].End < 1.5);
        }
        Assert.Equal(to, LetGo.Plan(words, Wide, Floor));
    }

    [Fact]
    public void Words_lie_on_each_other_and_not_in_each_other()
    {
        LooseWord[] words = [new(900, 700, 150, 40, 0), new(900, 400, 150, 40, 0), new(900, 100, 150, 40, 0)];
        var to = LetGo.Plan(words, Wide, Floor);
        Assert.True(to[1].Y + 80 <= to[0].Y + 1);
        Assert.True(to[2].Y + 80 <= to[1].Y + 1);
    }

    [Fact]
    public void A_poster_in_front_of_another_falls_too()
    {
        LooseWord[] words = [new(960, 500, 400, 160, 6), new(960, 470, 300, 150, -5)];
        var to = LetGo.Plan(words, Wide, Floor);
        Assert.Equal(Floor - 160, to[0].Y, 3);
        Assert.Equal(Floor - 150, to[1].Y, 3);
    }

    [Fact]
    public void A_word_half_on_another_leans_towards_its_free_end()
    {
        LooseWord[] words = [new(600, 800, 100, 30, 0), new(720, 300, 110, 20, 0)];
        Assert.InRange(LetGo.Plan(words, Wide, Floor)[1].Angle, 1, LetGo.MostLean);
    }

    [Fact]
    public void A_word_already_below_the_line_stays_where_it_is()
    {
        var word = new LooseWord(1000, Floor - 5, 80, 30, 3);
        var to = LetGo.Plan([word], Wide, Floor)[0];
        Assert.Equal((word.X, word.Y, word.Angle), (to.X, to.Y, to.Angle));
        Assert.Equal(0, LetGo.Pose(word, to, 1).Y, 6);
    }

    [Fact]
    public void It_starts_at_home_ends_at_rest_and_comes_all_the_way_back()
    {
        var words = Many(12);
        var to = LetGo.Plan(words, Wide, Floor);
        for (var i = 0; i < words.Length; i++)
        {
            Assert.Equal((0, 0, 0), LetGo.Pose(words[i], to[i], 0));
            var end = LetGo.Pose(words[i], to[i], 5);
            Assert.Equal(to[i].X, words[i].X + end.X, 6);
            Assert.Equal(to[i].Y, words[i].Y + end.Y, 6);
            Assert.Equal(to[i].Angle, words[i].Angle + end.Turn, 6);
            // The bounce goes up, never into what it landed on.
            for (var t = 0.0; t < 1.5; t += 0.01) Assert.True(LetGo.Pose(words[i], to[i], t).Y <= to[i].Y - words[i].Y + 1e-6);
        }
        Assert.Equal(1, LetGo.Lifted(0));
        Assert.Equal(0, LetGo.Lifted(LetGo.Rise));
    }

    [Fact]
    public void A_narrow_window_and_a_word_wider_than_it_are_fine()
    {
        var to = LetGo.Plan([new(150, 100, 400, 40, 0), new(20, 40, 60, 20, 0)], 300, 400);
        Assert.Equal(150, to[0].X);
        Assert.InRange(to[1].X, 60, 240);
        Assert.Empty(LetGo.Plan([], 300, 400));
    }
}
