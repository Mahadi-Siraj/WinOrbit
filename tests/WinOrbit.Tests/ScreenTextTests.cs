using System.Windows;
using WinOrbit.Capture;
using Xunit;

namespace WinOrbit.Tests;

public class ScreenTextTests
{
    // Two lines of screen text, in picture pixels: "Hello world" at y 10-24, "second line here" at y 40-54.
    private static readonly ReadLine First = new(new[] { new ReadWord("Hello", new Rect(10, 10, 40, 14)), new ReadWord("world", new Rect(56, 10, 42, 14)) });
    private static readonly ReadLine Second = new(new[]
    {
        new ReadWord("second", new Rect(10, 40, 50, 14)), new ReadWord("line", new Rect(66, 40, 30, 14)), new ReadWord("here", new Rect(102, 40, 34, 14)),
    });
    private static readonly ReadLine[] Lines = { First, Second };

    [Fact]
    public void A_drag_works_in_any_direction_and_a_tiny_one_is_a_click()
    {
        Assert.Equal(new Rect(10, 20, 30, 40), ScreenText.Between(new Point(40, 60), new Point(10, 20)));
        Assert.True(ScreenText.IsClick(new Point(100, 100), new Point(103, 97)));
        Assert.False(ScreenText.IsClick(new Point(100, 100), new Point(106, 100)));
    }

    [Fact]
    public void A_word_is_taken_by_its_centre_or_by_most_of_it_but_not_by_brushing_its_edge()
    {
        var word = new Rect(100, 100, 40, 10);
        Assert.True(ScreenText.Takes(new Rect(115, 95, 10, 20), word));      // covers the centre
        Assert.True(ScreenText.Takes(new Rect(80, 90, 40, 30), word));       // half of it
        Assert.False(ScreenText.Takes(new Rect(80, 90, 25, 30), word));      // just its first few pixels
        Assert.False(ScreenText.Takes(new Rect(0, 0, 50, 50), word));        // nowhere near
        Assert.False(ScreenText.Takes(Rect.Empty, word));
    }

    [Fact]
    public void A_drag_picks_whole_words_line_by_line_and_skips_untouched_lines()
    {
        var picked = ScreenText.Picked(Lines, new Rect(60, 5, 80, 55));
        Assert.Equal(2, picked.Count);
        Assert.Equal("world", picked[0].Text);
        Assert.Equal("line here", picked[1].Text);
        Assert.Single(ScreenText.Picked(Lines, new Rect(0, 35, 200, 30)));
        Assert.Empty(ScreenText.Picked(Lines, new Rect(300, 300, 10, 10)));
    }

    [Fact]
    public void A_click_finds_the_nearest_line_even_slightly_off_the_text()
    {
        Assert.Same(First, ScreenText.LineAt(Lines, new Point(30, 17)));
        Assert.Same(Second, ScreenText.LineAt(Lines, new Point(120, 56), slack: 4));   // just below the text
        Assert.Null(ScreenText.LineAt(Lines, new Point(30, 32)));                     // the gap between lines
        Assert.Null(ScreenText.LineAt(Array.Empty<ReadLine>(), new Point(0, 0)));
    }

    [Fact]
    public void Picked_text_keeps_its_lines_or_joins_them_into_one()
    {
        Assert.Equal("Hello world" + Environment.NewLine + "second line here", ScreenText.Join(Lines));
        Assert.Equal("Hello world second line here", ScreenText.Join(Lines, oneLine: true));
        Assert.Equal("", ScreenText.Join(Array.Empty<ReadLine>()));
    }

    [Fact]
    public void The_close_read_covers_whole_words_with_a_margin_and_stays_inside_the_picture()
    {
        // The drag cut "world" in half; the area to read again takes all of it.
        var picked = ScreenText.Picked(Lines, new Rect(50, 8, 30, 18));
        var area = ScreenText.ReadArea(new Rect(50, 8, 30, 18), picked, 1920, 1080, margin: 6);
        Assert.True(area.X <= 56 - 6 && area.X + area.Width >= 98 + 6);
        var edge = ScreenText.ReadArea(new Rect(0, 0, 20, 20), Array.Empty<ReadLine>(), 1920, 1080);
        Assert.Equal(0, edge.X);
        Assert.Equal(0, edge.Y);
        Assert.True(ScreenText.ReadArea(new Rect(5000, 5000, 10, 10), Array.Empty<ReadLine>(), 1920, 1080).IsEmpty);
    }

    [Fact]
    public void The_close_read_takes_the_whole_line_so_no_edge_word_is_cut_but_keeps_only_what_the_drag_covered()
    {
        var sel = new Rect(5, 35, 60, 25);                         // "second" and the first pixels of "line"
        var picked = ScreenText.Picked(Lines, sel);
        Assert.Equal("second", Assert.Single(picked).Text);
        var area = ScreenText.ReadArea(sel, picked, 1920, 1080, margin: 0, allLines: Lines);
        Assert.True(area.X + area.Width >= 136);                   // read up to the end of "here"
        Assert.True(area.Y >= 30);                                 // but not the line above
        var grown = ScreenText.Grown(sel, picked);
        Assert.Equal("second", ScreenText.Join(ScreenText.Picked(Lines, grown)));   // "line" stays out
    }

    [Theory]
    [InlineData(300, 40, 2600, 3.0)]     // a line or two: tripled
    [InlineData(1400, 300, 2600, 1.857142857142857)]   // doubled would pass the recogniser's limit
    [InlineData(1000, 600, 2600, 2.0)]
    [InlineData(3000, 2000, 2600, 1.0)]  // never shrunk below its own size here (the reader scales it down itself)
    [InlineData(0, 0, 2600, 1.0)]
    public void Small_areas_are_enlarged_more_but_never_past_the_recogniser_limit(int w, int h, int max, double expected)
        => Assert.Equal(expected, ScreenText.CloseReadScale(w, h, max), 6);

    [Fact]
    public void The_island_says_how_much_was_copied_and_shows_the_start()
    {
        Assert.Equal(("Copied a word", "Hello"), ScreenText.Copied("Hello"));
        Assert.Equal(("Copied 2 words", "Hello world"), ScreenText.Copied("Hello world"));
        Assert.Equal("Copied 2 lines", ScreenText.Copied("Hello world\nsecond line").Title);
        var (_, preview) = ScreenText.Copied(new string('x', 100));
        Assert.EndsWith("…", preview);
        Assert.True(preview.Length <= 64);
    }
}
