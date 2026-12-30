using WinOrbit.Widgets;
using Xunit;
using static WinOrbit.Widgets.Tidy;

namespace WinOrbit.Tests;

/// <summary>"Tidy up": columns of widgets with one width, even gaps and common lines.</summary>
public class TidyTests
{
    private static readonly Room Screen = new(0, 0, 1920, 1080);

    // A real desktop that had grown by hand: nearly straight, but every widget a little off.
    private static readonly Piece[] Grown =
    [
        new("calendar", 4, 28, 352, 236, 200, 180), new("day", 8, 288, 336, 336, 200, 200), new("agenda", 8, 640, 336, 160, 200, 120), new("quote", 8, 828, 344, 136, 200, 100),
        new("weather", 1568, 28, 344, 208, 160, 120), new("one", 1552, 280, 160, 160, 120, 120), new("two", 1732, 284, 160, 160, 120, 120), new("prayer", 1556, 484, 336, 160, 160, 120),
        new("system", 1544, 672, 348, 128, 200, 100), new("bin", 1636, 920, 256, 104, 120, 90), new("drives", 1720, 1016, 200, 64, 160, 60),
        new("clock", 784, 256, 336, 336), new("media", 696, 644, 512, 160), new("launcher", 464, 896, 1000, 156), new("text", 656, 104, 608, 100)
    ];

    private static Dictionary<string, Piece> Tidied(IEnumerable<Piece> pieces, Room? room = null) => Up([.. pieces], room ?? Screen, 16).ToDictionary(p => p.Id);

    [Fact]
    public void Each_side_gets_the_width_from_its_outermost_edge_to_the_other()
    {
        var t = Tidied(Grown);
        Assert.Equal(Grown.Length, t.Count);
        foreach (var id in new[] { "calendar", "day", "agenda", "quote" }) Assert.Equal((4, 356), (t[id].X, t[id].Right));
        foreach (var id in new[] { "weather", "prayer", "system", "bin", "drives" }) Assert.Equal((1544, 1916), (t[id].X, t[id].Right));   // clear of the very edge
    }

    [Fact]
    public void Widgets_next_to_each_other_share_the_width_and_stand_level()
    {
        var t = Tidied(Grown);
        Assert.Equal((1544, 1916), (t["one"].X, t["two"].Right));
        Assert.Equal(16, t["two"].X - t["one"].Right);
        Assert.Equal(t["one"].W, t["two"].W);
        Assert.Equal((t["one"].Y, t["one"].H), (t["two"].Y, t["two"].H));
    }

    [Fact]
    public void Gaps_are_even_and_both_sides_begin_and_end_on_one_line()
    {
        var t = Tidied(Grown);
        foreach (var column in new[] { new[] { "calendar", "day", "agenda", "quote" }, ["weather", "one", "prayer", "system", "bin", "drives"] })
            for (var i = 1; i < column.Length; i++) Assert.Equal(16, t[column[i]].Y - t[column[i - 1]].Bottom);
        Assert.Equal(28, t["calendar"].Y);
        Assert.Equal(28, t["weather"].Y);
        Assert.Equal(t["quote"].Bottom, t["drives"].Bottom);
    }

    [Fact]
    public void The_middle_keeps_its_sizes_and_only_lines_up_on_the_centre()
    {
        var t = Tidied(Grown);
        foreach (var p in Grown.Where(p => p.Id is "clock" or "media" or "launcher" or "text"))
        {
            Assert.Equal((p.Y, p.W, p.H), (t[p.Id].Y, t[p.Id].W, t[p.Id].H));
            Assert.Equal(960, t[p.Id].Middle);
        }
        Assert.Equal(700, Tidied([new("off", 700, 100, 200, 100)])["off"].X);   // on purpose off the centre: left alone
    }

    [Fact]
    public void Tidying_twice_changes_nothing_more()
    {
        var once = Up(Grown, Screen, 16);
        Assert.Equal(once.OrderBy(p => p.Id), Up(once, Screen, 16).OrderBy(p => p.Id));
    }

    [Fact]
    public void Widgets_on_top_of_each_other_come_apart()
    {
        var t = Tidied([new("a", 20, 100, 300, 200), new("b", 40, 120, 280, 200), new("c", 30, 110, 300, 200)]);
        var order = t.Values.OrderBy(p => p.Y).ToList();
        for (var i = 1; i < 3; i++) Assert.Equal(16, order[i].Y - order[i - 1].Bottom);
    }

    [Fact]
    public void A_tall_widget_beside_two_low_ones_ends_where_they_end()
    {
        var t = Tidied([new("tall", 20, 100, 160, 330), new("top", 200, 104, 160, 160), new("low", 198, 280, 160, 160)]);
        Assert.Equal(t["tall"].Y, t["top"].Y);
        Assert.Equal(t["tall"].Bottom, t["low"].Bottom);
        Assert.Equal(16, t["low"].Y - t["top"].Bottom);
        Assert.Equal(16, t["low"].X - t["tall"].Right);
    }

    [Fact]
    public void Two_columns_on_one_side_stay_two()
    {
        var t = Tidied([new("a", 1300, 100, 200, 200), new("b", 1310, 320, 220, 200), new("c", 1560, 90, 300, 300), new("d", 1550, 420, 300, 100)]);
        Assert.Equal((1300, 1534), (t["a"].X, t["a"].Right));   // the usual gap to the next column
        Assert.Equal((1300, 1534), (t["b"].X, t["b"].Right));
        Assert.Equal((1550, 1860), (t["c"].X, t["c"].Right));
        Assert.Equal((1550, 1860), (t["d"].X, t["d"].Right));
    }

    [Theory]
    [InlineData(1080)]
    [InlineData(1032)]   // with a taskbar
    [InlineData(800)]
    [InlineData(500)]    // far too little room: as low as the widgets go, never lower
    public void Everything_stays_as_big_as_it_must_be_and_on_the_screen_if_it_can(double bottom)
    {
        var t = Tidied(Grown, Screen with { Bottom = bottom });
        foreach (var p in Grown.Where(p => p.MinW > 0)) Assert.True(t[p.Id].W >= p.MinW && t[p.Id].H >= p.MinH, p.Id);
        if (bottom >= 800) Assert.All(t.Values.Where(p => p.MinW > 0), p => Assert.InRange(p.Bottom, 0, bottom - Edge));
        foreach (var a in t.Values.Where(p => p.MinW > 0))
            foreach (var b in t.Values.Where(p => p.MinW > 0 && p.Id != a.Id))
                Assert.False(a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom, $"{a.Id} lies over {b.Id}");
    }

    [Fact]
    public void A_column_too_narrow_for_its_pair_grows_away_from_the_edge()
    {
        var t = Tidied([new("over", 1700, 10, 210, 80), new("a", 1700, 100, 100, 100, 150, 80), new("b", 1810, 100, 100, 100, 150, 80)]);
        Assert.Equal((1910, 150, 150), (t["b"].Right, t["a"].W, t["b"].W));
        Assert.Equal(16, t["b"].X - t["a"].Right);
    }

    [Fact]
    public void Columns_that_ran_into_each_other_come_apart()
    {
        var t = Tidied([new("outer", 0, 100, 300, 300, 200), new("inner", 280, 100, 200, 300, 200)]);
        Assert.Equal((4, 300), (t["outer"].X, t["outer"].Right));
        Assert.Equal((316, 516), (t["inner"].X, t["inner"].Right));
    }

    [Fact]
    public void Nothing_to_tidy_is_fine()
    {
        Assert.Empty(Up([], Screen, 16));
        Assert.Equal(new Piece("only", 1600, 50, 200, 100), Tidied([new("only", 1600, 50, 200, 100)])["only"]);
    }

    private static bool Over(Piece a, Piece b) => Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X) > 0.5 && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y) > 0.5;

    private static void Sound(Piece[] before, Room room)
    {
        var after = Up(before, room, 16);
        Assert.Equal(before.Select(p => p.Id), after.Select(p => p.Id));
        for (var i = 0; i < before.Length; i++)
            for (var j = i + 1; j < before.Length; j++)
                Assert.False(Over(after[i], after[j]) && !Over(before[i], before[j]), $"{after[i]} is over {after[j]}, from {string.Join(", ", before)}");
        if (!before.Any(p => before.Any(o => o.Id != p.Id && Over(o, p)))) Assert.Equal(after, Up(after, room, 16));   // a second press changes nothing
    }

    [Fact]
    public void A_wider_column_never_goes_over_a_widget_beside_it() => Sound(
        [new("quote", 16, 60, 512, 160, 200, 100), new("calendar", 16, 236, 336, 336, 200, 200), new("playing", 368, 236, 336, 160, 200, 120)], new(0, 0, 1280, 672));

    [Fact]
    public void A_pair_stays_a_pair_however_wide_its_column_gets()
    {
        Piece[] before = [new("quote", 16, 60, 512, 160, 200, 100), new("one", 16, 236, 160, 160, 120, 120), new("two", 192, 236, 160, 160, 120, 120)];
        Sound(before, new(0, 0, 1080, 1920));
        var t = Tidied(before, new(0, 0, 1080, 1920));
        Assert.Equal((t["quote"].X, t["quote"].Right), (t["one"].X, t["two"].Right));
    }

    [Fact]
    public void Widgets_that_are_off_the_screen_come_back_onto_it()
    {
        var t = Tidied([new("gone", 3000, 1500, 336, 160, 200, 120), new("here", 1560, 60, 336, 160, 200, 120)]);
        Assert.All(t.Values, p => Assert.True(p.X >= 0 && p.Right <= 1920 && p.Y >= 0 && p.Bottom <= 1080));
        Assert.Equal((t["here"].X, t["here"].Right), (t["gone"].X, t["gone"].Right));
    }

    /// <summary>Thousands of desktops as people make them, on big and small screens, landscape and portrait.</summary>
    [Fact]
    public void No_desktop_gets_a_new_overlap_and_a_second_press_changes_nothing()
    {
        var random = new Random(20261230);
        Room[] rooms = [Screen, new(0, 0, 1280, 672), new(0, 0, 1080, 1920), new(0, 48, 2560, 1440), new(0, 0, 1536, 816)];
        for (var run = 0; run < 4000; run++)
        {
            var room = rooms[run % rooms.Length];
            List<Piece> pieces = [];
            for (var tries = 0; tries < 3 + run % 14; tries++)
            {
                double w = random.Next(10, 66) * 8, h = random.Next(8, 44) * 8;
                if (w > room.Right - room.Left || h > room.Bottom - room.Top) continue;
                var p = new Piece($"w{tries}", room.Left + random.Next((int)(room.Right - room.Left - w)), room.Top + random.Next((int)(room.Bottom - room.Top - h)), w, h, Math.Min(w, 120), Math.Min(h, 60));
                if (run % 5 == 0 || !pieces.Any(o => Over(o, p))) pieces.Add(p);
            }
            Sound([.. pieces], room);
        }
    }
}
