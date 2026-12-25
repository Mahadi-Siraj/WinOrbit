using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class DesksTests
{
    private static readonly Native.RECT Work = new() { Left = 0, Top = 0, Right = 1920, Bottom = 1032 };
    private static Native.RECT R(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };

    [Theory]
    [InlineData("save desk study", "Save", "study")]
    [InlineData("Save this desk as Study time", "Save", "Study time")]
    [InlineData("save windows as “work”", "Save", "work")]
    [InlineData("save my layout", "Save", "")]
    [InlineData("save desk", "Save", "")]
    [InlineData("desk study", "Open", "study")]
    [InlineData("open desk  study", "Open", "study")]
    [InlineData("desk undo", "Undo", "")]
    public void Reads_what_was_asked(string query, string ask, string name) =>
        Assert.Equal((ask, name), (DeskCommand.Parse(query)?.Ask.ToString(), DeskCommand.Parse(query)?.Name));

    [Theory]
    [InlineData("")]
    [InlineData("desk")]
    [InlineData("desktop icons")]
    [InlineData("save")]
    [InlineData("save the date")]
    [InlineData("windows update")]
    public void Leaves_other_words_alone(string query) => Assert.Null(DeskCommand.Parse(query));

    [Fact]
    public void A_place_comes_back_to_the_pixel()
    {
        foreach (var r in new[] { R(0, 0, 960, 1032), R(-7, 0, 967, 1039), R(313, 127, 1111, 777) })
        {
            var p = WindowPlaces.Part(r, Work);
            var back = WindowPlaces.Pixels(new DeskWindow { X = p.X, Y = p.Y, Width = p.Width, Height = p.Height }, Work);
            Assert.Equal((r.Left, r.Top, r.Right, r.Bottom), (back.Left, back.Top, back.Right, back.Bottom));
        }
    }

    [Fact]
    public void Half_a_screen_is_half_of_a_larger_one()
    {
        var p = WindowPlaces.Part(R(960, 0, 1920, 1032), Work);
        var big = WindowPlaces.Pixels(new DeskWindow { X = p.X, Y = p.Y, Width = p.Width, Height = p.Height }, R(-2560, 100, 0, 1500));
        Assert.Equal((-1280, 100, 0, 1500), (big.Left, big.Top, big.Right, big.Bottom));
    }

    [Theory]
    [InlineData(40, 40, 0.5, 0.5)]
    [InlineData(-9, -9, 0.5, 0.5)]
    [InlineData(double.NaN, double.PositiveInfinity, double.NaN, -3)]
    [InlineData(0, 0, 900, 900)]
    public void Nonsense_from_a_file_still_leaves_something_to_grab(double x, double y, double w, double h)
    {
        var r = WindowPlaces.Pixels(new DeskWindow { X = x, Y = y, Width = w, Height = h }, Work);
        Assert.True(r.Left <= Work.Right - 100 && r.Right >= Work.Left + 100, $"{r.Left}..{r.Right}");
        Assert.True(r.Top >= Work.Top - 12 && r.Top <= Work.Bottom - 50 && r.Width is >= 120 and <= 2200 && r.Height >= 80);
    }

    [Theory]
    [InlineData(@"C:\Apps\Chat\app-1.2\Chat.exe", @"C:\Apps\Chat\app-1.3\chat.exe", true)]
    [InlineData(@"C:\One\bin\Setup.exe", @"C:\Two\bin\Setup.exe", false)]
    [InlineData(@"C:\A\a.exe", @"C:\A\b.exe", false)]
    [InlineData("Notes_8wek!App", "notes_8wek!app", true)]
    [InlineData("Notes_8wek!App", @"C:\Notes_8wek!App", false)]
    [InlineData("", "", true)]
    public void Knows_an_app_again_after_an_update(string a, string b, bool same) => Assert.Equal(same, WindowPlaces.Same(a, b));

    [Fact]
    public void Two_places_of_one_app_get_two_windows()
    {
        DeskWindow[] places = [new() { App = @"C:\n\n.exe" }, new() { App = @"C:\s\s.exe" }, new() { App = @"C:\n\n.exe" }, new() { App = @"C:\n\n.exe" }];
        var taken = new IntPtr[4];
        WindowPlaces.Match(places, taken, [new(5, @"C:\n\n.exe"), new(6, @"C:\x\x.exe"), new(7, @"C:\n\n.exe")]);
        Assert.Equal([5, 0, 7, 0], taken);
        WindowPlaces.Match(places, taken, [new(9, @"C:\s\s.exe"), new(7, @"C:\n\n.exe"), new(5, @"C:\n\n.exe")]);
        Assert.Equal([5, 9, 7, 0], taken);
    }

    [Fact]
    public void Saving_under_the_same_name_replaces_it_and_there_is_an_end()
    {
        var desks = new List<SavedDesk>();
        Assert.True(WindowPlaces.Keep(desks, new() { Name = "Study" }));
        Assert.True(WindowPlaces.Keep(desks, new() { Name = "study", Windows = [new()] }));
        Assert.Single(Assert.Single(desks).Windows);
        for (var i = 1; i < WindowPlaces.MostDesks; i++) Assert.True(WindowPlaces.Keep(desks, new() { Name = "n" + i }));
        Assert.False(WindowPlaces.Keep(desks, new() { Name = "one more" }));
        Assert.True(WindowPlaces.Keep(desks, new() { Name = "n1" }));
    }

    [Fact]
    public void A_free_name_and_finding_by_it()
    {
        SavedDesk[] desks = [new() { Name = "desk 1" }, new() { Name = "Study" }];
        Assert.Equal("Desk 2", DeskCommand.FreeName(desks));
        Assert.Same(desks[0], DeskCommand.Find("1", desks));
        Assert.Same(desks[1], DeskCommand.Find("STUDY", desks));
        Assert.Null(DeskCommand.Find("stud", desks));
    }

    [Fact]
    public void Only_programs_and_store_apps_are_opened()
    {
        Assert.True(WindowPlaces.Runs(@"C:\Apps\a.exe"));
        foreach (var no in new[] { "a.exe", @"C:\a.bat", @"C:\a.lnk", @"C:\a.exe"" /x", "", @"\\?\C:\a.exe" }) Assert.False(WindowPlaces.Runs(no), no);
        Assert.True(WindowPlaces.IsStoreApp("Microsoft.WindowsNotepad_8wekyb3d8bbwe!App"));
        foreach (var no in new[] { @"..\x!y", "a/b!c", "noid", "a!\" /select" }) Assert.False(WindowPlaces.IsStoreApp(no), no);
    }

    [Fact]
    public void A_backup_leaves_out_programs_on_other_computers()
    {
        List<SavedDesk> desks = [new() { Windows = [new() { App = @"\\pc\share\a.exe" }, new() { App = @"C:\a.exe" }, new() { App = "Notes_8wek!App" }, new() { App = @"\\mine\b.exe" }] }];
        Assert.Equal(1, WindowPlaces.DropRemote(desks, [new() { Windows = [new() { App = @"\\mine\b.exe" }] }]));
        Assert.Equal(3, desks[0].Windows.Count);
        Assert.Equal(0, WindowPlaces.DropRemote(null, []));
    }

    [Fact]
    public void Old_settings_have_no_desks_and_new_ones_come_back()
    {
        Assert.Empty(JsonSerializer.Deserialize<AppSettings>("{\"General\":{}}", Json.ReadOptions)!.General.Desks);
        var s = new AppSettings();
        s.General.Desks.Add(new() { Name = "Study", Windows = [new() { App = @"C:\a.exe", X = 0.25, Full = true }] });
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s, Json.ReadOptions), Json.ReadOptions)!.General.Desks;
        Assert.True(back[0].Windows[0] is { X: 0.25, Full: true });
    }

    [Fact]
    public void The_line_under_it_says_what_is_in_it()
    {
        static SavedDesk Of(params string[] names) => new() { Windows = [.. names.Select(n => new DeskWindow { Name = n })] };
        Assert.Equal("Nothing in it", DeskCommand.Says(Of()));
        Assert.Equal("Notes", DeskCommand.Says(Of("Notes", "Notes")));
        Assert.Equal("A, B and C", DeskCommand.Says(Of("A", "B", "C")));
        Assert.Equal("A, B and 3 more", DeskCommand.Says(Of("A", "B", "C", "D", "E")));
        Assert.Equal("All 3 windows are in their places", DeskCommand.Told(3, new([], [])));
        Assert.Equal("Chat and 1 more didn't open", DeskCommand.Told(3, new(["Chat", "Notes"], ["Tasks"])));
        Assert.Equal("Tasks wouldn't move", DeskCommand.Told(3, new([], ["Tasks"])));
    }

    [Fact]
    public void The_picture_keeps_every_pane_on_its_screen()
    {
        (string, Native.RECT, Native.RECT)[] screens = [("A", R(0, 0, 1920, 1080), R(0, 0, 1920, 1032)), ("B", R(1920, -200, 3000, 1720), R(1920, -200, 3000, 1720))];
        DeskWindow[] windows = [new() { Screen = "A", Full = true }, new() { Screen = "B", X = 0.9, Y = 0.9 }, new() { Screen = "gone", X = -0.4 }];
        var plan = DeskMap.Lay(windows, screens, 78, 44);
        Assert.Equal(2, plan.Screens.Count);
        foreach (var r in plan.Screens.Concat(plan.Panes)) Assert.True(r is { Left: >= -0.01, Top: >= -0.01, Right: <= 78.01, Bottom: <= 44.01 }, r.ToString());
        Assert.True(plan.Screens[0].Contains(plan.Panes[0]) && plan.Screens[1].Contains(plan.Panes[1]) && plan.Screens[0].Contains(plan.Panes[2]));
    }

    [Fact]
    public void Panes_fill_as_their_windows_land() => WpfTest.Run(() =>
    {
        var run = new WindowPlaces.Run(new SavedDesk { Name = "x", Windows = [new() { Name = "One" }, new() { Name = "Two", X = 0.5 }] });
        run.Landed[1] = true;
        var map = new DeskMap(run, 184, 104);
        var filled = map.Children.OfType<System.Windows.Controls.Border>().Where(b => b.RenderTransform is System.Windows.Media.ScaleTransform)
            .Select(b => ((System.Windows.Media.ScaleTransform)b.RenderTransform).ScaleX).ToArray();
        Assert.Equal([1.0, 0.0], filled);      // painted back to front
    });
}
