using WinOrbit.Core;
using Xunit;

namespace WinOrbit.Tests;

public class SongShapeTests
{
    /// <summary>Invented lines, four seconds apart; a number is a pause in seconds.</summary>
    private static List<SungLine> Song(params object[] parts)
    {
        var lines = new List<SungLine>();
        var at = 10.0;
        foreach (var part in parts)
        {
            if (part is int pause) { at += pause; continue; }
            var words = ((string)part).Split(' ');
            var step = 3.0 / words.Length;
            lines.Add(new SungLine(at, at + 4, words.Select((w, i) => new SungWord(w, at + i * step, at + (i + 1) * step)).ToList(), false));
            at += 4;
        }
        return lines;
    }

    private static readonly object[] Verse1 = ["Paper boats on a kitchen floor", "Seven keys and a missing door", "I was counting the tiles again", "Waiting on a bus at ten"];
    private static readonly object[] Verse2 = ["Lemon peel in a coffee cup", "Every window is painted shut", "You were drawing a map of rain", "Folding it up into a plane"];
    private static readonly object[] Good = ["Oh turn the harbour lights around", "We never learned to touch the ground", "Oh turn them round"];

    [Fact]
    public void The_lines_that_return_are_the_chorus()
    {
        var song = Song([.. Verse1, .. Good, .. Verse2, .. Good, 20, .. Good]);
        var chorus = SongShape.Chorus(song);
        Assert.Equal(3, chorus.Count);
        Assert.Equal([song[4].At, song[11].At, song[14].At], chorus.Select(c => c.Start));
        Assert.All(chorus, c => Assert.InRange(c.End - c.Start, 10, 12));
    }

    [Fact]
    public void A_changed_word_and_words_in_brackets_do_not_hide_it()
    {
        object[] last = ["Oh, turn the harbour lights around!", "We never learned to leave the ground (no no)", "Oh turn them round"];
        Assert.Equal(2, SongShape.Chorus(Song([.. Verse1, .. Good, .. Verse2, .. last])).Count);
    }

    [Fact]
    public void Sung_twice_in_a_row_it_is_one_stretch()
    {
        var chorus = SongShape.Chorus(Song([.. Good, .. Verse1, .. Good, .. Good]));
        Assert.Equal(2, chorus.Count);
        Assert.True(chorus[1].End - chorus[1].Start > 20);
    }

    [Fact]
    public void A_song_where_nothing_returns_has_none()
    {
        Assert.Empty(SongShape.Chorus(Song([.. Verse1, .. Verse2])));
        Assert.Empty(SongShape.Chorus([]));
        Assert.Empty(SongShape.Chorus(Song(["Hey", "Hey", 30, "Hey", 30, "Hey"])));                       // a shout, not a chorus
        Assert.Empty(SongShape.Chorus(Song([.. Verse1, 20, "Waiting on a bus at ten", .. Verse2])));        // one line, once more
    }

    [Fact]
    public void One_long_line_that_keeps_coming_back_counts()
    {
        const string hook = "All the clocks are running home tonight";
        Assert.Equal(3, SongShape.Chorus(Song([hook, .. Verse1, hook, .. Verse2, hook])).Count);
    }

    [Fact]
    public void Next_goes_on_from_chorus_to_chorus_and_round_again()
    {
        SongShape.Part[] chorus = [new(40, 60), new(100, 120)];
        Assert.Equal(40 - SongShape.Lead, SongShape.Next(chorus, 0));
        Assert.Equal(100 - SongShape.Lead, SongShape.Next(chorus, 40 - SongShape.Lead));   // pressed twice
        Assert.Equal(100 - SongShape.Lead, SongShape.Next(chorus, 50));
        Assert.Equal(40 - SongShape.Lead, SongShape.Next(chorus, 110));
        Assert.Null(SongShape.Next([], 5));
        Assert.Equal(0, SongShape.Next([new(0.2, 9)], 50));
    }

    [Fact]
    public void Marks_move_with_the_words_and_stay_on_the_bar()
    {
        SongShape.Part[] chorus = [new(40, 60), new(190, 230)];
        Assert.Equal([(0.25, 0.35), (1.0, 1.0)], SongShape.Marks(chorus, 10, 200).Append((1.0, 1.0)));
        Assert.Equal((0.95, 1.0), SongShape.Marks(chorus, 0, 200)[1]);
        Assert.Empty(SongShape.Marks(chorus, 0, 0));
    }

    [Fact]
    public void A_very_long_text_is_quick()
    {
        var song = Song(Enumerable.Range(0, 400).Select(i => (object)$"line {i % 37} of a text that goes on {i % 11}").ToArray());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        SongShape.Chorus(song);
        Assert.True(clock.ElapsedMilliseconds < 1500, $"{clock.ElapsedMilliseconds} ms");
    }
}
