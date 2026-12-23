using System.Windows;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class ConstellationMapTests
{
    private static MapWord Word(string text, double seconds, double u)
    {
        var size = ConstellationMap.WordSize(seconds, u);
        return new MapWord(text.Length * size * 0.56, size, text.Length * 15 * u * 0.56);
    }

    private static MapWord[] Words(string line, double u) => line.Split(' ').Select((w, i) => Word(w, 0.25 + i * 0.37 % 1, u)).ToArray();
    private static Rect Card(double w, double h) => new(w * 0.034, h * 0.95 - 74, 280, 74);

    public static TheoryData<double, double, string> Cases()
    {
        var data = new TheoryData<double, double, string>();
        foreach (var (w, h) in new[] { (1920.0, 1080.0), (1360.0, 800.0), (3440.0, 1440.0), (1080.0, 1920.0), (960.0, 600.0), (640.0, 480.0) })
            foreach (var line in new[] { "Stay", "I left the window open for the rain", "and every light came in instead", "a a a a a a a a a",
                "extraordinarily misunderstood transcontinental responsibilities notwithstanding incomprehensibly uncharacteristically internationalization everything",
                "Rindfleischetikettierungsüberwachungsaufgabenübertragungsgesetz now" })
                data.Add(w, h, line);
        return data;
    }

    [Theory, MemberData(nameof(Cases))]
    public void Words_never_cover_each_other_or_leave_the_screen(double w, double h, string line)
    {
        var u = ConstellationMap.Unit(w, h);
        var words = Words(line, u);
        for (var seed = 0u; seed < 40; seed++)
        {
            var stars = ConstellationMap.Place(words, w, h, Card(w, h), seed, rightToLeft: seed % 5 == 0);
            Check(words, stars, w, h, u);
        }
    }

    private static void Check(MapWord[] words, MapStar[] stars, double w, double h, double u)
    {
        var screen = new Rect(0, 0, w, h);
        for (var i = 0; i < stars.Length; i++)
        {
            var (word, ring) = ConstellationMap.BigSpace(stars[i], words[i], u);
            Assert.True(screen.Contains(word), $"word {i} leaves the screen: {word}");
            Assert.False(word.IntersectsWith(Card(w, h)), $"word {i} runs into the song card");
            for (var j = 0; j < i; j++)
            {
                var label = ConstellationMap.SmallSpace(stars[j], words[j], u);
                Assert.False(label.IntersectsWith(word), $"word {i} covers label {j}");
                Assert.False(label.IntersectsWith(ConstellationMap.SmallSpace(stars[i], words[i], u)), $"labels {i} and {j} touch");
            }
        }
    }

    [Fact]
    public void Ordinary_lines_are_drawn_full_size_and_not_in_rows()
    {
        var full = 0;
        for (var seed = 0u; seed < 100; seed++)
            if (ConstellationMap.Place(Words("I left the window open for the rain", 1.35), 1920, 1080, Card(1920, 1080), seed).All(s => s.Big == 1)) full++;
        Assert.True(full >= 95, $"{full} of 100 at full size");
    }

    [Fact]
    public void The_same_line_always_draws_the_same_shape()
    {
        var words = Words("we are living in the golden hour", 1);
        var seed = ConstellationMap.Seed("We are living in the golden hour");
        Assert.Equal(seed, ConstellationMap.Seed("we are living, in the golden hour!"));
        Assert.Equal(ConstellationMap.Place(words, 1360, 800, default, seed), ConstellationMap.Place(words, 1360, 800, default, seed));
        Assert.NotEqual(ConstellationMap.Place(words, 1360, 800, default, seed), ConstellationMap.Place(words, 1360, 800, default, ConstellationMap.Seed("another line")));
    }

    [Fact]
    public void Nothing_to_place_and_impossible_sizes_do_not_fail()
    {
        Assert.Empty(ConstellationMap.Place([], 1360, 800, default, 1));
        Assert.Single(ConstellationMap.Place([new MapWord(10, 10, 5)], 0, 0, default, 1));
        Assert.Single(ConstellationMap.Place([new MapWord(1e6, 1e4, 1e5)], 1360, 800, default, 1));
    }

    [Fact]
    public void Longer_words_are_bigger_within_limits()
    {
        Assert.Equal(46, ConstellationMap.WordSize(0.05, 1));
        Assert.Equal(104, ConstellationMap.WordSize(9, 1));
        Assert.InRange(ConstellationMap.WordSize(0.6, 1), 60, 80);
    }

    [Fact]
    public void Lines_through_a_word_are_noticed()
    {
        var r = new Rect(10, 10, 10, 10);
        Assert.True(ConstellationMap.Crosses(new(0, 0), new(30, 30), r));
        Assert.False(ConstellationMap.Crosses(new(0, 0), new(30, 5), r));
        Assert.False(ConstellationMap.Crosses(new(0, 0), new(5, 5), r));
        Assert.True(ConstellationMap.Crosses(new(15, 0), new(15, 40), r));
    }
}
