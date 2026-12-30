using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>When lines come and go, and what each look makes of them.</summary>
public class MusicSceneTests
{
    private static IReadOnlyList<SungLine> Song(double apart, params string[] lines) =>
        LyricTiming.Build(lines.Select((l, i) => new LyricLine(TimeSpan.FromSeconds(1 + i * apart), l)).ToList(), 1 + lines.Length * apart + 5);

    private static readonly IReadOnlyList<SungLine> Sample = LyricTiming.Build(SamplePlayer.SampleLyrics(), 120);

    [Fact]
    public void Every_look_has_its_own_name_and_an_unknown_one_becomes_the_first()
    {
        Assert.Equal(MusicLook.All.Length, MusicLook.All.Select(l => l.Id).Distinct().Count());
        Assert.Equal("terminal", MusicLook.Find("terminal").Id);
        Assert.Equal("constellation", MusicLook.Find("from-the-future").Id);
        Assert.Equal("constellation", MusicLook.Find(null).Id);
    }

    [Fact]
    public void The_record_has_each_word_under_the_needle_when_it_is_sung()
    {
        var ends = Sample.Select(l => l.Words.Select((_, k) => (k * 0.3, k * 0.3 + 0.25)).ToArray()).ToArray();
        var plan = GrooveTurn.Plan(Sample, ends, out var starts);
        for (var i = 0; i < Sample.Count; i++)
            for (var k = 0; k < Sample[i].Words.Count; k++)
                Assert.InRange(GrooveTurn.At(plan, Sample[i].Words[k].At), starts[i] + ends[i][k].Item1 - 0.2, starts[i] + ends[i][k].Item2 + 0.2);
        var last = double.NegativeInfinity;
        for (var at = -5.0; at < 130; at += 0.05)
        {
            var turned = GrooveTurn.At(plan, at);
            Assert.True(turned >= last - 1e-9, "a record never turns back");
            last = turned;
        }
        Assert.Equal(0, GrooveTurn.At([], 5));
    }

    [Fact]
    public void The_records_last_line_fades_before_it_is_taken_away() => WpfTest.Run(() =>
    {
        var song = Song(4, "One line", "And the last");
        var stage = new GrooveStage();
        stage.Measure(new Size(1280, 720));
        stage.Arrange(new Rect(0, 0, 1280, 720));
        stage.Show(song);
        var turn = SceneTiming.Turn(song, 1);
        double Shown(double at) { stage.Update(at); return ((ContainerVisual)VisualTreeHelper.GetChild(stage, VisualTreeHelper.GetChildrenCount(stage) - 1)).Opacity; }
        Assert.Equal(1, Shown(turn - 0.1), 3);
        Assert.InRange(Shown(turn + 0.3), 0.1, 0.6);
        Assert.InRange(Shown(turn + 0.59), 0, 0.01);
        stage.Update(turn + 0.61);
        Assert.Equal(3, VisualTreeHelper.GetChildrenCount(stage));   // the record, its label and the needle
    });

    [Theory]
    [InlineData(0, 1)] [InlineData(1.4, 1)] [InlineData(-0.9, 1)] [InlineData(-1.3, 0)] [InlineData(5.2, 0)] [InlineData(-5.2, 0)]
    public void Words_stay_clear_of_the_song_card(double angle, double shown) => Assert.Equal(shown, GrooveStage.Clear(angle), 6);

    [Fact]
    public void Letters_that_join_stay_together()
    {
        Assert.True(GrooveStage.Separable("don’t"));
        Assert.True(GrooveStage.Separable("夜に"));
        Assert.False(GrooveStage.Separable("مرحبا"));
        Assert.False(GrooveStage.Separable("नमस्ते"));
        Assert.False(GrooveStage.Separable(""));
    }

    [Fact]
    public void Lines_take_turns()
    {
        foreach (var lines in new[] { Sample, Song(0.4, "Quick one", "Quick two", "Quick three"), Song(20, "One", "Two") })
            for (var i = 0; i < lines.Count; i++)
            {
                double comes = SceneTiming.Comes(lines, i), turn = SceneTiming.Turn(lines, i);
                Assert.True(comes <= lines[i].At, "a line is there before its first word");
                Assert.True(turn >= lines[i].At, "and stays until it has begun");
                if (i + 1 < lines.Count) Assert.True(turn <= SceneTiming.Comes(lines, i + 1), "and is on its way out when the next one comes");
            }
    }

    [Fact]
    public void A_long_pause_clears_the_screen_and_a_short_one_does_not()
    {
        var far = Song(20, "Hold the light", "Let it fade");
        var pause = LyricTiming.Pause(far, 0);
        Assert.NotNull(pause);
        Assert.Equal(far[1].At, pause.Value.Next);
        Assert.Equal(pause.Value.From, SceneTiming.Turn(far, 0));
        Assert.Null(LyricTiming.Pause(Song(4, "Hold the light", "Let it fade"), 0));
        Assert.Null(LyricTiming.Pause(far, 1));
        Assert.Null(LyricTiming.Pause(far, -1));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 2)]
    [InlineData(9, 3)]
    [InlineData(3, 6)]
    public void Rows_are_even_and_in_order(int words, int most)
    {
        var widths = Enumerable.Range(0, words).Select(i => 40.0 + i * 37 % 90).ToArray();
        var rows = SceneTiming.Rows(widths, 10, most);
        Assert.Equal(words, rows.Length);
        Assert.Equal(0, rows[0]);
        Assert.InRange(rows[^1], 0, most - 1);
        for (var i = 1; i < words; i++) Assert.InRange(rows[i] - rows[i - 1], 0, 1);
    }

    [Theory]
    [InlineData("the", true)]
    [InlineData("I’m", true)]
    [InlineData("and,", true)]
    [InlineData("light", false)]
    [InlineData("夜空", false)]
    [InlineData("", false)]
    public void Little_words_are_known(string word, bool little) => Assert.Equal(little, SceneTiming.Filler(word));

    [Fact]
    public void Every_line_has_something_large()
    {
        var words = Song(4, "so it is")[0].Words;
        Assert.Contains(true, SceneTiming.Large(words));
        Assert.All(Sample, l => Assert.Contains(true, SceneTiming.Large(l.Words)));
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(1.1)]
    [InlineData(4)]
    public void Posters_hold_every_word_and_never_flash(double apart)
    {
        var lines = Song(apart, "Run it run it back", "So it is", "Never gonna stop the fire in my hands", "Oh", "No no no no");
        var posters = SlamPoster.Plan(lines);
        for (var i = 0; i < posters.Length; i++)
        {
            Assert.True(posters[i].KeyAt >= posters[i].At);
            Assert.True(posters[i].Gone >= posters[i].At);
            if (i > 0) Assert.True(posters[i].KeyAt - posters[i - 1].KeyAt >= SlamPoster.Fastest - 1e-9);
        }
        string Sorted(IEnumerable<string> words) => string.Join(' ', words.SelectMany(w => w.Split(' ')).Order(StringComparer.Ordinal));
        Assert.Equal(Sorted(lines.SelectMany(l => l.Words).Select(w => w.Text)), Sorted(posters.SelectMany(p => p.Tags.Select(t => t.Text).Append(p.Text))));
    }

    [Fact]
    public void The_poster_up_is_the_last_one_begun()
    {
        var posters = SlamPoster.Plan(Sample);
        Assert.Equal(-1, SlamPoster.Current(posters, 0));
        for (var i = 0; i < posters.Length; i++) Assert.Equal(i, SlamPoster.Current(posters, posters[i].At));
        Assert.Empty(SlamPoster.Plan([]));
    }

    [Theory]
    [InlineData("Streetlights waking one by one")]
    [InlineData("Supercalifragilisticexpialidocious antidisestablishmentarianism tonight")]
    [InlineData("夜空に星が光る")]
    [InlineData("أنا هنا والليل طويل")]
    [InlineData("तेरे बिना ज़िंदगी से कोई")]
    [InlineData("Party 🎉👩‍👩‍👧 é")]
    public void The_board_holds_the_line_without_overlaps(string text)
    {
        var (flaps, rows) = DepartureBoard.Set(Song(4, text)[0].Words);
        var taken = new HashSet<(int, int)>();
        foreach (var f in flaps)
        {
            Assert.InRange(f.Row, 0, rows - 1);
            for (var c = f.Column; c < f.Column + f.Span; c++) { Assert.InRange(c, 0, DepartureBoard.Columns - 1); Assert.True(taken.Add((f.Row, c))); }
        }
        if (DepartureBoard.Apart(text)) Assert.Equal(new StringInfo(text.Replace(" ", "")).LengthInTextElements, flaps.Count);
    }

    [Fact]
    public void Arabic_reads_from_the_right_on_the_board()
    {
        var first = DepartureBoard.Set(Song(4, "أنا هنا")[0].Words).Flaps;
        Assert.True(first[0].Column > first[1].Column);
    }

    [Fact]
    public void A_pause_clears_the_board()
    {
        var (pages, rows) = DepartureBoard.Pages(Song(20, "One", "Two"));
        Assert.Equal([1, 0, 1, 0], pages.Select(p => Math.Min(1, p.Flaps.Count)));
        Assert.Equal(pages.Select(p => p.From).Order(), pages.Select(p => p.From));
        Assert.Equal(DepartureBoard.FewestRows, rows);
        Assert.Empty(DepartureBoard.Pages([]).Pages);
    }

    [Fact]
    public void Letters_are_typed_in_order_and_finish_before_the_word_does()
    {
        Assert.Equal(0, TerminalStage.Typed(6, -0.01, 1));
        Assert.Equal(1, TerminalStage.Typed(6, 0, 1));
        var last = 0;
        for (var t = 0.0; t <= 1; t += 0.01) { var now = TerminalStage.Typed(6, t, 1); Assert.True(now >= last); last = now; }
        Assert.Equal(6, TerminalStage.Typed(6, 0.4, 1));
        Assert.Equal(6, TerminalStage.Typed(6, 0.12, 0.2));
        Assert.Equal("02:05", TerminalStage.Stamp(125.7));
    }
}
