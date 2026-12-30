using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public sealed class ControlLayoutTests
{
    private static readonly string[] UsualSwitches = ["night", "dark", "saver", "power", "mic", "awake", "focus", "widgets"];

    /// <summary>Everything inside the grid, nothing on top of anything else, nothing twice.</summary>
    private static void Sound(List<Placed> layout)
    {
        Assert.Equal(layout.Count, layout.Select(p => p.Id).Distinct().Count());
        Assert.All(layout, p =>
        {
            Assert.InRange(p.Row, 0, ControlLayout.Rows - p.Tall);
            Assert.InRange(p.Column, 0, ControlLayout.Columns - p.Wide);
        });
        for (var i = 0; i < layout.Count; i++)
            for (var j = i + 1; j < layout.Count; j++) Assert.False(layout[i].Hits(layout[j]), $"{layout[i]} is on {layout[j]}");
    }

    private static Placed Of(List<Placed> layout, string id) => layout.Single(p => p.Id == id);
    private static List<Placed> Only(params Placed[] places) => [.. places];

    [Fact]
    public void Nothing_saved_is_the_usual_layout_with_no_hole()
    {
        foreach (var layout in new[] { ControlLayout.Read(null), ControlLayout.Read([]), ControlLayout.Read([null, new ControlPlace { Id = "from-a-newer-version" }]) })
        {
            Sound(layout);
            Assert.Equal(new[] { "wifi", "bt", "dnd", "airplane", "media", "brightness", "volume" }.Concat(UsualSwitches).Order(), layout.Select(p => p.Id).Order());
            Assert.Empty(ControlLayout.Free(layout));
        }
    }

    [Theory]
    [InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6), InlineData(7), InlineData(8), InlineData(12)]
    public void Switches_chosen_in_an_older_version_come_along_in_order_and_fill_the_grid(int count)
    {
        var chosen = ControlLayout.All.Skip(7).Reverse().Take(count).Select(c => c.Id).ToList();
        var layout = ControlLayout.Read(null, ["unknown", null, .. chosen, chosen[0]]);
        Sound(layout);
        chosen = [.. chosen.Take(8)];
        Assert.Equal(chosen, layout.Where(p => chosen.Contains(p.Id)).OrderBy(p => p.Row).ThenBy(p => p.Column).Select(p => p.Id));
        Assert.Equal(ControlLayout.RowsUsed(layout) * ControlLayout.Columns, layout.Sum(p => p.Units));
    }

    [Fact]
    public void Settings_saved_before_this_keep_loading()
    {
        var old = JsonSerializer.Deserialize<IslandSettings>("""{ "ControlTiles": ["lock", "mic"] }""")!;
        Assert.Empty(old.ControlLayout);
        var layout = ControlLayout.Read(old.ControlLayout, old.ControlTiles);
        Assert.Contains(layout, p => p.Id == "lock");
        Assert.DoesNotContain(layout, p => p.Id == "night");
    }

    [Fact]
    public void What_is_saved_comes_back_the_same()
    {
        var layout = ControlLayout.Resize(ControlLayout.Remove(ControlLayout.Usual(), "media")!, "night", ControlSize.Large)!;
        var saved = JsonSerializer.Deserialize<List<ControlPlace>>(JsonSerializer.Serialize(ControlLayout.Save(layout)));
        Assert.Equal(layout, ControlLayout.Read(saved));
        var settings = new IslandSettings { ControlLayout = saved! };
        Assert.Equal(layout, ControlLayout.Read(settings.ControlLayout));
    }

    [Fact]
    public void A_file_edited_by_hand_is_put_right()
    {
        ControlPlace P(string id, string? size, int row, int column) => new() { Id = id, Size = size!, Row = row, Column = column };
        var layout = ControlLayout.Read([P("wifi", "Large", 99, -4), P("bt", "large", 3, 0), P("bt", "Small", 0, 0), P("volume", "Large", -1, 5), P("lock", "huge", 0, 0), P("mic", null, 2, 2), P("night", "7", 1, 1)]);
        Sound(layout);
        Assert.Equal(["wifi", "bt", "volume", "lock", "mic", "night"], layout.Select(p => p.Id));
        Assert.Equal(new Placed("wifi", ControlSize.Large, 2, 0), layout[0]);
        Assert.Equal(ControlSize.Medium, layout[2].Size);   // no row is free for all of it
        Assert.All(layout.Skip(3), p => Assert.Equal(ControlSize.Small, p.Size));
    }

    [Fact]
    public void Moving_onto_a_free_place_stirs_nothing_else()
    {
        var layout = Only(new("lock", ControlSize.Small, 0, 0), new("mic", ControlSize.Medium, 1, 0));
        Assert.Equal(Only(new("lock", ControlSize.Small, 3, 5), layout[1]), ControlLayout.Move(layout, "lock", 3, 5));
        Assert.Equal(layout, ControlLayout.Move(layout, "lock", 0, 0));
        Assert.Equal(Only(layout[0], new("mic", ControlSize.Medium, 3, 4)), ControlLayout.Move(layout, "mic", 9, 9));   // dragged past the edge
    }

    [Fact]
    public void Two_of_a_size_change_places()
    {
        var layout = ControlLayout.Usual();
        var next = ControlLayout.Move(layout, "volume", 2, 0)!;
        Sound(next);
        Assert.Equal((2, 3), (Of(next, "brightness").Row, Of(next, "brightness").Column));
        Assert.Equal(layout.Where(p => p.Id is not ("volume" or "brightness")), next.Where(p => p.Id is not ("volume" or "brightness")));
    }

    [Fact]
    public void They_change_places_even_with_a_gap_nearer_by()
    {
        var layout = Only(new("lock", ControlSize.Small, 0, 0), new("mic", ControlSize.Small, 3, 5));
        Assert.Equal(Only(new("lock", ControlSize.Small, 3, 5), new("mic", ControlSize.Small, 0, 0)), ControlLayout.Move(layout, "lock", 3, 5));
    }

    [Fact]
    public void What_stands_in_the_way_goes_no_further_than_it_must()
    {
        var layout = Only(new("lock", ControlSize.Small, 0, 0), new("mic", ControlSize.Small, 0, 1), new("dark", ControlSize.Small, 3, 5));
        var next = ControlLayout.Resize(layout, "lock", ControlSize.Medium)!;
        Assert.Equal(new Placed("lock", ControlSize.Medium, 0, 0), next[0]);
        Assert.Equal(1, next[1].Away(layout[1]));
        Assert.Equal(layout[2], next[2]);
    }

    [Fact]
    public void A_change_there_is_no_room_for_is_refused()
    {
        var full = ControlLayout.Usual();
        Assert.Null(ControlLayout.Resize(full, "night", ControlSize.Medium));
        Assert.Null(ControlLayout.Add(full, "lock"));
        Assert.NotNull(ControlLayout.Resize(full, "media", ControlSize.Medium));   // smaller always works
    }

    [Fact]
    public void The_last_one_stays()
    {
        var one = Only(new Placed("lock", ControlSize.Small, 0, 0));
        Assert.Null(ControlLayout.Remove(one, "lock"));
        Assert.Single(ControlLayout.Remove(ControlLayout.Add(one, "mic")!, "lock")!);
    }

    [Fact]
    public void A_new_one_goes_where_you_ask_or_into_the_first_gap()
    {
        var layout = Only(new Placed("lock", ControlSize.Small, 0, 0));
        Assert.Equal(new Placed("mic", ControlSize.Small, 2, 3), ControlLayout.Add(layout, "mic", (2, 3))![^1]);
        Assert.Equal(new Placed("mic", ControlSize.Small, 0, 1), ControlLayout.Add(layout, "mic")![^1]);
        Assert.Equal(new Placed("volume", ControlSize.Medium, 0, 1), ControlLayout.Add(layout, "volume")![^1]);
        Assert.Equal(new Placed("volume", ControlSize.Medium, 3, 3), ControlLayout.Add(layout, "volume", (3, 5))![^1]);   // moved in from the edge
    }

    [Fact]
    public void The_next_size_goes_round()
    {
        var layout = Only(new Placed("lock", ControlSize.Small, 3, 5));
        var sizes = Enumerable.Range(0, 4).Select(_ => (layout = ControlLayout.NextSize(layout, "lock")!)[0].Size).ToList();
        Assert.Equal([ControlSize.Medium, ControlSize.Tall, ControlSize.Large, ControlSize.Small], sizes);
        Sound(layout);
    }

    [Theory]
    [InlineData("mic", 60, 60, "Small"), InlineData("mic", 125, 70, "Medium"), InlineData("mic", 120, 120, "Large"), InlineData("mic", 900, 900, "Large"), InlineData("mic", 62, 128, "Tall"), InlineData("volume", 70, 140, "Tall")]
    [InlineData("volume", 0, 0, "Small"), InlineData("volume", 200, 60, "Medium"), InlineData("volume", 400, 60, "Large")]
    public void Pulling_the_corner_picks_the_nearest_size(string id, double width, double height, string size) =>
        Assert.Equal(size, ControlLayout.Pulled(id, width, height, 60, 60).ToString());

    [Fact]
    public void An_upright_one_with_no_room_becomes_a_dot_and_an_old_name_still_reads()
    {
        ControlPlace P(string id, string size, int row, int column) => new() { Id = id, Size = size, Row = row, Column = column };
        var layout = ControlLayout.Read([P("volume", "Tall", 1, 5), P("mic", "tall", 3, 0), P("wifi", "Large", 0, 0)]);
        Sound(layout);
        Assert.Equal(new Placed("volume", ControlSize.Tall, 1, 5), layout[0]);
        Assert.Equal((1, 2), (layout[0].Wide, layout[0].Tall));
        Assert.Equal(new Placed("mic", ControlSize.Tall, 2, 0), layout[1]);   // moved in from the edge
        Assert.Equal(ControlSize.Large, layout[2].Size);
    }

    [Fact]
    public void Empty_rows_close_up()
    {
        var layout = Only(new("lock", ControlSize.Small, 1, 0), new("volume", ControlSize.Tall, 1, 3), new("mic", ControlSize.Medium, 3, 2));
        Assert.Equal(Only(new("lock", ControlSize.Small, 0, 0), new("volume", ControlSize.Tall, 0, 3), new("mic", ControlSize.Medium, 2, 2)), ControlLayout.Closed(layout));
        Assert.Equal(4, ControlLayout.RowsUsed(layout));
        Assert.Equal(1, ControlLayout.RowsUsed(Only(new Placed("lock", ControlSize.Small, 0, 5))));
        Assert.Equal(ControlLayout.Usual(), ControlLayout.Closed(ControlLayout.Usual()));
    }

    [Theory]
    [InlineData(1), InlineData(2), InlineData(3), InlineData(4)]
    public void Fitting_it_into_rows_keeps_what_was_always_there_and_leaves_no_hole(int rows)
    {
        var random = new Random(rows);
        for (var run = 0; run < 200; run++)
        {
            var layout = ControlLayout.Usual(ControlLayout.All.Skip(7).OrderBy(_ => random.Next()).Take(8).Select(c => c.Id));
            for (var step = 0; step < run % 12; step++) layout = ControlLayout.NextSize(layout, layout[random.Next(layout.Count)].Id) ?? layout;
            var fitted = ControlLayout.Into(layout, rows);
            Sound(fitted);
            Assert.True(ControlLayout.RowsUsed(fitted) <= rows);
            Assert.Contains(fitted, p => p.Id == "volume");
            Assert.Contains(fitted, p => p.Id == "brightness");
            if (rows > 1) Assert.All(new[] { "wifi", "bt", "airplane", "dnd", "media" }, id => Assert.Contains(fitted, p => p.Id == id));
            if (fitted.Count < layout.Count) Assert.Equal(rows * 6, fitted.Sum(p => p.Units));   // nothing goes while there is a place for it
        }
    }

    [Fact]
    public void Two_rows_stand_the_sliders_up()
    {
        var fitted = ControlLayout.Into(ControlLayout.Usual(), 2);
        Assert.Equal((ControlSize.Tall, ControlSize.Tall), (Of(fitted, "volume").Size, Of(fitted, "brightness").Size));
        Assert.Equal(new[] { 4, 5 }, new[] { Of(fitted, "volume").Column, Of(fitted, "brightness").Column }.Order());
        var usual = ControlLayout.Usual();
        Assert.Equal(usual.Sum(p => p.Units), ControlLayout.Into(usual, 4).Sum(p => p.Units));
    }

    [Fact]
    public void The_panel_is_as_tall_as_its_rows()
    {
        Assert.Equal(366, IslandWindow.ControlsPanel(366, 460, 4, true), 3);
        var (two, three) = (IslandWindow.ControlsPanel(366, 460, 2, true), IslandWindow.ControlsPanel(366, 460, 3, true));
        Assert.Equal(three - two, 366 - three, 3);
        Assert.InRange(IslandWindow.ControlsPanel(366, 460, 2, false), 180, two);
        Assert.True(IslandWindow.ControlsPanel(596, 400, 4, false) < 596);   // without text a tall narrow panel has round buttons, not stretched ones
    }

    /// <summary>Thousands of random edits, as a restless hand would make them: never an overlap, never one lost, and what you put down is where you put it.</summary>
    [Fact]
    public void No_run_of_edits_breaks_the_layout()
    {
        var random = new Random(20261230);
        var ids = ControlLayout.All.Select(c => c.Id).ToArray();
        for (var run = 0; run < 60; run++)
        {
            var layout = ControlLayout.Usual();
            for (var step = 0; step < 60; step++)
            {
                var id = layout[random.Next(layout.Count)].Id;
                var (row, column, size) = (random.Next(-1, 6), random.Next(-1, 8), (ControlSize)random.Next(4));
                var other = ids[random.Next(ids.Length)];
                var (next, expected) = random.Next(6) switch
                {
                    0 => (ControlLayout.Resize(layout, id, size), layout.Count),
                    1 => (ControlLayout.Remove(layout, id), layout.Count - 1),
                    2 when layout.All(p => p.Id != other) => (ControlLayout.Add(layout, other, step % 2 == 0 ? (Math.Clamp(row, 0, 3), Math.Clamp(column, 0, 5)) : null), layout.Count + 1),
                    3 => (ControlLayout.NextSize(layout, id), layout.Count),
                    _ => (ControlLayout.Move(layout, id, row, column), layout.Count),
                };
                if (next is null) continue;
                Sound(next);
                Assert.Equal(expected, next.Count);
                Assert.Equal(next, ControlLayout.Read(ControlLayout.Save(next)));
                layout = next;
            }
        }
    }

    [Fact]
    public void Where_there_is_a_gap_big_enough_a_new_one_always_fits()
    {
        var layout = ControlLayout.Usual();
        foreach (var p in layout.ToList())
        {
            if (ControlLayout.Remove(layout, p.Id) is not { } less) continue;
            Assert.NotNull(ControlLayout.Add(less, p.Id));
            Assert.NotNull(ControlLayout.Add(less, "lock"));
        }
    }

    [Fact]
    public void A_refused_profile_is_left_alone_for_an_hour_and_others_are_not()
    {
        var now = new DateTime(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);
        var no = new Dictionary<string, DateTime> { ["gaming"] = now + Services.ProfileService.RefusalLasts };
        Assert.True(Services.ProfileService.Refused(no, "gaming", now.AddMinutes(59)));
        Assert.False(Services.ProfileService.Refused(no, "gaming", now.AddHours(1)));
        Assert.False(Services.ProfileService.Refused(no, "study", now));
    }

    [Theory]
    [InlineData("photoshop.exe", "Photoshop is in front")]
    [InlineData("code", "Code is in front")]
    public void The_reason_names_the_app(string process, string reason) => Assert.Equal(reason, Services.ProfileService.AppReason(process));

    [Fact]
    public void Every_control_has_its_own_name() => Assert.Equal(ControlLayout.All.Length, ControlLayout.All.Select(c => c.Name).Distinct().Count());

    [Fact]
    public void After_a_removal_the_keyboard_goes_on_with_the_next_one_or_the_last()
    {
        var usual = ControlLayout.Usual().OrderBy(p => p.Row).ThenBy(p => p.Column).ToList();
        for (var i = 0; i < usual.Count; i++)
        {
            var left = ControlLayout.Remove(usual, usual[i].Id)!;
            Assert.Equal(usual[i + 1 < usual.Count ? i + 1 : i - 1].Id, ControlLayout.Next(left, usual[i]));
        }
    }

    /// <summary>A slider went missing where the free places did not lie next to each other.</summary>
    [Fact]
    public void Fewer_rows_never_cost_a_slider()
    {
        List<Placed> tight = [new("media", ControlSize.Large, 0, 0), new("wifi", ControlSize.Large, 0, 2), new("dnd", ControlSize.Tall, 0, 4), new("brightness", ControlSize.Small, 2, 0)];
        Assert.Contains(ControlLayout.Into(tight, 2), p => p.Id == "brightness");

        var random = new Random(20261230);
        for (var run = 0; run < 3000; run++)
        {
            var layout = ControlLayout.Usual();
            for (var step = 0; step < 25; step++)
                layout = ControlLayout.Resize(layout, layout[random.Next(layout.Count)].Id, (ControlSize)random.Next(4)) ?? (step % 4 == 0 && layout.FirstOrDefault(p => !p.IsSlider) is { Id: not null } first ? ControlLayout.Remove(layout, first.Id) : null) ?? layout;
            for (var rows = 1; rows <= ControlLayout.Rows; rows++)
            {
                var fewer = ControlLayout.Into(layout, rows);
                Assert.Equal(layout.Count(p => p.IsSlider), fewer.Count(p => p.IsSlider));
                Assert.True(ControlLayout.RowsUsed(fewer) <= rows);
                Assert.DoesNotContain(fewer, p => fewer.Any(o => o.Id != p.Id && o.Hits(p)));
            }
        }
    }

    /// <summary>The numbers in ControlsPanel are the margins in the window: buttons without text come out round.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Without_text_a_unit_is_as_tall_as_it_is_wide(int rows)
    {
        var height = IslandWindow.ControlsPanel(596, 460, rows, false);
        var grid = height - 24 - 38 - 10;                       // the margins of Expanded, its header, the margin of TabContent
        Assert.Equal(ControlGrid.Unit(460 - 28 + 6, ControlLayout.Columns), ControlGrid.Unit(grid, rows), 3);
    }
}
