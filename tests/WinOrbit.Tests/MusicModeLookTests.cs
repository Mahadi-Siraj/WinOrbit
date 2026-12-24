using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class MusicEdgeTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void Starts_and_ends_in_the_same_corner(double share) => Assert.Equal(new Point(0, 0), MusicEdge.Along(share, 400, 200));

    [Fact]
    public void Goes_clockwise_round_all_four_sides()
    {
        Assert.Equal(new Point(400, 100), Round(500));
        Assert.Equal(new Point(200, 200), Round(800));
        Assert.Equal(new Point(0, 100), Round(1100));
        static Point Round(double along) { var p = MusicEdge.Along(along / 1200, 400, 200); return new(Math.Round(p.X, 6), Math.Round(p.Y, 6)); }
    }

    [Fact]
    public void Never_jumps_on_its_way_round()
    {
        var before = MusicEdge.Along(0, 1920, 1080);
        for (var i = 1; i <= 2000; i++)
        {
            var p = MusicEdge.Along(i / 2000.0, 1920, 1080);
            Assert.True((p - before).Length <= 3.01, $"{before} to {p}");
            before = p;
        }
    }

    [Fact]
    public void It_sets_off_with_a_leap_and_rolls_out_to_a_stop()
    {
        Assert.Equal(0, MusicEdge.Pace(0, true), 9);
        Assert.Equal(1, MusicEdge.Pace(1, true), 9);
        Assert.True(MusicEdge.Pace(0.6, true) > 1.4);
        for (var g = 0.05; g <= 1; g += 0.05) Assert.True(MusicEdge.Pace(g, false) > MusicEdge.Pace(g - 0.05, false), "rolling out it only gets slower");
    }

    [Fact]
    public void The_tail_ends_in_the_second_colour_where_the_cover_has_one()
    {
        Color red = Color.FromRgb(220, 60, 60), blue = Color.FromRgb(60, 90, 220);
        Assert.Equal(MusicEdge.Vivid(blue), MusicEdge.TailEnd(red, blue));
        Assert.NotEqual(MusicEdge.Vivid(red), MusicEdge.TailEnd(red, Color.FromRgb(230, 80, 70)));   // too alike: a neighbour instead
        Assert.NotEqual(Color.FromRgb(128, 128, 128), MusicEdge.TailEnd(red, Color.FromRgb(128, 128, 128)));
    }

    [Fact]
    public void A_window_without_a_size_is_no_problem() => Assert.Equal(new Point(0, 0), MusicEdge.Along(0.4, 0, 0));

    [Fact]
    public void Fades_from_nose_to_tail()
    {
        Assert.InRange(MusicEdge.Shine(0), 0.01, 0.5);
        for (var i = 3; i < MusicEdge.Lights; i++) Assert.InRange(MusicEdge.Shine(i), 0, MusicEdge.Shine(i - 1));
        Assert.True(MusicEdge.Shine(MusicEdge.Lights - 1) < 0.1);
    }

    [Fact]
    public void Grey_covers_keep_a_grey_light()
    {
        var grey = Color.FromRgb(200, 200, 200);
        Assert.Equal(grey, MusicEdge.Vivid(grey));
        Assert.NotEqual(Color.FromRgb(200, 180, 190), MusicEdge.Vivid(Color.FromRgb(200, 180, 190)));
    }
}

public class MusicOpeningTests
{
    [Theory]
    [InlineData("Top", 960, 0)]
    [InlineData("Bottom", 960, 1080)]
    [InlineData("Left", 0, 540)]
    [InlineData("Right", 1920, 540)]
    [InlineData("", 960, 0)]
    public void Comes_from_the_edge_the_island_lives_on(string edge, double x, double y) => Assert.Equal(new Point(x, y), MusicOpening.Edge(edge, 1920, 1080));

    [Fact]
    public void The_star_starts_at_the_island_and_lands_in_the_middle()
    {
        Point from = new(960, 0), bend = new(700, 300), to = new(960, 572);
        Assert.Equal(from, MusicOpening.Along(from, bend, to, 0));
        Assert.Equal(to, MusicOpening.Along(from, bend, to, 1));
        Assert.True(MusicOpening.Along(from, bend, to, 0.5).X < 960);
    }

    [Fact]
    public void Is_over_in_about_a_second()
    {
        Assert.InRange(MusicOpening.Seconds, 0.8, 1.2);
        Assert.True(MusicOpening.Passed < MusicOpening.Lands && MusicOpening.Lands < MusicOpening.Seconds);
    }
}

public class MusicPickerTests
{
    private static readonly IReadOnlyList<SungLine> Lines = [Line(10, 12), Line(12, 14), Line(40, 43), Line(43, 45), Line(45, 47)];
    private static SungLine Line(double at, double end) => new(at, end, [], true);

    [Theory]
    [InlineData(11)]
    [InlineData(13)]
    [InlineData(39)]     // the next line is nearly here
    [InlineData(41)]
    public void Shows_the_song_while_it_is_sung(double at) => Assert.Equal(at, MusicPicker.Moment(Lines, at, true, 3));

    [Theory]
    [InlineData(2, true)]      // before the first word
    [InlineData(25, true)]     // between verses
    [InlineData(200, true)]    // after the last word
    [InlineData(11, false)]    // paused
    public void Shows_the_first_lines_when_nothing_is_sung(double at, bool playing)
    {
        for (var seconds = 0.0; seconds < 100; seconds += 7.3) Assert.InRange(MusicPicker.Moment(Lines, at, playing, seconds), 9.5, 46);
    }

    [Fact]
    public void No_lines_is_no_problem() => Assert.Equal(0, MusicPicker.Moment([], 5, true, 5));

    [Theory]
    [InlineData(752, 420, false)]    // the smallest window: they scroll
    [InlineData(1300, 600, true)]
    [InlineData(2600, 1200, true)]
    [InlineData(460, 900, false)]    // tall: they scroll
    [InlineData(400, 200, false)]    // no room: they scroll
    public void The_cards_fit(double room, double height, bool all)
    {
        var (columns, width) = MusicPicker.Grid(room, height, MusicLook.All.Length);
        Assert.InRange(width, 128, 264);
        Assert.True(columns * (width + 16) + 30 <= room + 0.01);
        if (all) Assert.True((MusicLook.All.Length + columns - 1) / columns * (width * 9 / 16 + 66) + 60 <= height + 0.01);
    }

    [Fact]
    public void A_still_card_shows_a_line_with_words() => Assert.InRange(MusicPicker.Picture(Lines), Lines[0].At, Lines[^1].End);
}

public class MusicModeSettingsTests
{
    [Fact]
    public void Older_settings_get_the_defaults()
    {
        var s = JsonSerializer.Deserialize<AppSettings>("""{"MusicMode":{"Style":"lines"},"General":{}}""")!;
        Assert.Equal("lines", s.MusicMode.Style);
        Assert.True(s.MusicMode.Enabled);
        Assert.True(s.MusicMode.EdgeLight);
        Assert.False(s.MusicMode.Lite);
        Assert.Equal(0, s.MusicMode.Offset);
        Assert.Equal("", s.General.HotkeyMusic);
    }

    [Fact]
    public void Timing_for_every_song_adds_to_the_song_s_own()
    {
        var m = new MusicModeSettings { Offset = 0.2 };
        m.SetNudge("a", 0.3);
        Assert.Equal(0.5, m.ShiftFor("a"), 6);
        Assert.Equal(0.2, m.ShiftFor("b"), 6);
        m.Offset = 99;
        Assert.Equal(2, m.ShiftFor("b"));
        m.Offset = double.NaN;
        Assert.Equal(0, m.ShiftFor("b"));
    }
}
