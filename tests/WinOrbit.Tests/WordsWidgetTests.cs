using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Services;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

public class WordsWidgetTests
{
    private static SungWord W(string text, double at, double end) => new(text, at, end);
    private static SungLine Line(double end, bool exact, params SungWord[] words) => new(words[0].At, end, words, exact);

    // Two lines close together, then a long break before the third.
    private static readonly SungLine[] Song =
    {
        Line(13, true, W("Hold", 10, 10.5), W("the", 10.5, 11), W("light", 11, 12)),
        Line(40, true, W("Don't", 13, 13.5), W("fade", 13.5, 15)),
        Line(60, true, W("Again", 40, 41)),
    };

    private static void Is((int, int, double) want, (int Line, int Lit, double Wait) got)
    {
        Assert.Equal((want.Item1, want.Item2), (got.Line, got.Lit));
        Assert.Equal(want.Item3, got.Wait, 3);
    }

    [Fact]
    public void Words_light_up_one_by_one_and_it_sleeps_until_the_next()
    {
        Is((-1, 0, 8.8), WordsWidget.At(Song, 1));
        Is((0, 1, 0.3), WordsWidget.At(Song, 10.2));
        Is((0, 2, 0.1), WordsWidget.At(Song, 10.9));
        Is((0, 3, 1.6), WordsWidget.At(Song, 11.2));   // all lit: the next line is next
    }

    [Fact]
    public void A_line_is_there_a_moment_before_it_is_sung()
    {
        Is((0, 0, 0.1), WordsWidget.At(Song, 9.9));
        Is((1, 0, 0.1), WordsWidget.At(Song, 12.9));
        // But not before the last word of the line before it has been seen lit.
        SungLine[] quick = [Line(2, true, W("One", 1, 1.95), W("two", 1.95, 2)), Line(4, true, W("Three", 2, 3))];
        Is((0, 2, 0.02), WordsWidget.At(quick, 1.98));
        Is((1, 1, double.PositiveInfinity), WordsWidget.At(quick, 2));
    }

    [Fact]
    public void A_long_break_is_empty()
    {
        Is((1, 2, 1.5), WordsWidget.At(Song, 14.5));
        Is((-1, 0, 19.8), WordsWidget.At(Song, 20));
        Is((-1, 0, double.PositiveInfinity), WordsWidget.At(Song, 50));   // after the last line nothing is waited for
        Is((-1, 0, double.PositiveInfinity), WordsWidget.At([], 5));
    }

    [Fact]
    public void Lines_without_word_times_use_the_worked_out_ones()
    {
        SungLine[] song = [Line(4, false, W("Hold", 1, 1.5), W("the", 1.5, 2), W("light", 2, 3)), Line(8, false, W("Now", 4, 5))];
        Is((0, 0, 0.1), WordsWidget.At(song, 0.9));
        Is((0, 1, 0.5), WordsWidget.At(song, 1));
    }

    [Fact]
    public void A_word_is_full_before_the_next_one_starts()
    {
        var line = Line(4, true, W("Hold", 1, 1.3), W("the", 1.5, 1.6), W("light", 1.55, 3));
        Assert.Equal(0, WordsWidget.Pour(line, 0));
        Assert.Equal(0.3, WordsWidget.Pour(line, 1), 6);    // as long as it is sung
        Assert.Equal(0.05, WordsWidget.Pour(line, 2), 6);   // the next one is already here
        Assert.Equal(0.5, WordsWidget.Pour(line, 3), 6);    // a held word doesn't fill for ever
        Assert.Equal(0, WordsWidget.Pour(line, 4));
    }

    /// <summary>Followed from wake-up to wake-up, every word of the sample song is lit exactly on its moment.</summary>
    [Fact]
    public void Waking_only_when_told_misses_no_word()
    {
        var song = LyricTiming.Build(Island.SamplePlayer.SampleLyrics(), 120).ToList();
        var lit = new List<double>();
        double at = 0;
        var steps = 0;
        for (var (last, wait) = ((-1, 0), 0.0); !double.IsPositiveInfinity(wait) && steps < 1000; steps++)
        {
            at += wait + 1e-7;
            var now = WordsWidget.At(song, at);
            if (now.Lit > 0 && (now.Line, now.Lit) != last) lit.Add(at);
            (last, wait) = ((now.Line, now.Lit), now.Wait);
        }
        var words = song.SelectMany(l => l.Words).Select(w => w.At).ToList();
        Assert.Equal(words.Count, lit.Count);
        Assert.All(words.Zip(lit), p => Assert.Equal(p.First, p.Second, 3));
        Assert.True(steps < words.Count + song.Count * 3, "It wakes for more than words and lines.");
    }

    [Fact]
    public void The_lit_part_follows_the_words_through_the_line()
    {
        SungWord[] words = [W("no", 1, 2), W("no", 2, 3), W("not now", 3, 4)];
        Assert.Equal(0, SungText.Reach("no no not now", words, 0));
        Assert.Equal(2, SungText.Reach("no no not now", words, 1));
        Assert.Equal(5, SungText.Reach("no no not now", words, 2));   // the second "no", not the first again
        Assert.Equal(13, SungText.Reach("no no not now", words, 3));
        // Pieces of a language written without spaces.
        Assert.Equal(2, SungText.Reach("夜が明ける", [W("夜が", 1, 2), W("明ける", 2, 3)], 1));
    }

    [Fact]
    public void Letters_shrink_until_they_fit()
    {
        Assert.Equal(40, SungText.Fit(40, _ => true));
        Assert.InRange(SungText.Fit(40, s => s <= 30), 28, 30);
        Assert.Equal(13, SungText.Fit(40, _ => false));
        Assert.True(SungText.Usually(260) > SungText.Usually(128));
    }

    [Theory]
    [InlineData("Hold the light")]
    [InlineData("And I keep on running through the empty streets until the morning finds me")]
    [InlineData("سأبقى هنا")]
    [InlineData("سأبقى هنا حتى ينتهي الليل الطويل معك يا حبيبي وأغني لك")]
    public void A_line_sits_in_the_middle_whichever_way_it_reads(string line) => WpfTest.Run(() =>
    {
        var text = new SungText();
        text.Show(Line(9, true, LyricTiming.Split(line).Select(w => W(w, 1, 2)).ToArray()), 1);
        text.Measure(new Size(480, 128));
        text.Arrange(new Rect(0, 0, 480, 128));
        var ink = VisualTreeHelper.GetDrawing(text).Bounds;
        Assert.True(new Rect(0, 0, 480, 128).Contains(ink), $"Outside the widget: {ink}");
        Assert.InRange(ink.Left + ink.Width / 2, 232, 248);
    });

    [Theory]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, true, false, true, false)]
    [InlineData(false, false, true, false, false)]   // under Music Mode, on one of two screens
    [InlineData(false, true, true, false, true)]
    [InlineData(true, false, false, false, false)]
    [InlineData(true, true, false, false, true)]
    public void A_covered_widget_does_nothing_and_one_on_top_hides(bool paused, bool pinned, bool under, bool run, bool aside) =>
        Assert.Equal((run, aside), WidgetManager.Covered(paused, pinned, under));

    [Fact]
    public void It_says_why_there_is_nothing()
    {
        Assert.Contains("off", WordsWidget.Hint(online: false, playing: true, looking: false, found: false));
        Assert.Contains("Looking", WordsWidget.Hint(true, true, true, false));
        Assert.Contains("no timed words", WordsWidget.Hint(true, true, false, false));
        Assert.Contains("show here", WordsWidget.Hint(true, false, false, false));
        Assert.Contains("show here", WordsWidget.Hint(false, true, false, true));   // words of your own need nothing online
    }

    [Fact]
    public void It_is_one_button_for_a_screen_reader_that_says_the_line() => WpfTest.Run(() =>
    {
        var widget = new WordsWidget(new WidgetInstance { Kind = "words" });
        var peer = UIElementAutomationPeer.CreatePeerForElement(widget);
        Assert.Equal("Words", peer.GetName());
        Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
        Assert.NotNull(peer.GetPattern(PatternInterface.Invoke));
        widget.Start();   // a picture in the settings: a line of the sample song
        Assert.Equal("Stay right here, the night can wait", peer.GetName());
        widget.Stop();
    });
}
