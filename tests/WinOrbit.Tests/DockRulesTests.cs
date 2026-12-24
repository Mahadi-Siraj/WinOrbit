using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.AppDock;
using WinOrbit.Interop;
using Xunit;

namespace WinOrbit.Tests;

public class DockRulesTests
{
    private static DockWindowInfo Win(int h, string key, string exe = "") => new(h, key, exe, key + " window");
    private static DockPin Pin(string id, string path = "") => new() { AppId = id, Path = path };
    private static string Keys(IEnumerable<DockItem> items) => string.Join(" ", items.Select(i => i.Key + ":" + i.Windows.Count));

    [Theory]
    [InlineData(true, false, 0, false, true, true)]
    [InlineData(false, false, 0, false, true, false)]                          // not shown
    [InlineData(true, true, 0, false, true, false)]                            // a sleeping Store app, or another desktop
    [InlineData(true, false, 0, true, true, false)]                            // a dialog
    [InlineData(true, false, 0, false, false, false)]                          // nothing to call it
    [InlineData(true, false, DockRules.ToolWindow, false, true, false)]
    [InlineData(true, false, DockRules.NoActivate, false, true, false)]
    [InlineData(true, false, DockRules.AppWindow, true, true, true)]           // asks for a button, though it has an owner
    [InlineData(true, false, DockRules.AppWindow | DockRules.NoActivate, false, true, true)]
    public void Only_windows_with_a_taskbar_button_belong(bool visible, bool cloaked, long style, bool owned, bool titled, bool belongs) =>
        Assert.Equal(belongs, DockRules.Belongs(visible, cloaked, style, owned, titled));

    [Fact]
    public void The_most_exact_name_groups_a_window()
    {
        Assert.Equal("Own.Id", DockRules.GroupKey("Own.Id", "App.Id", @"C:\A.exe"));
        Assert.Equal("App.Id", DockRules.GroupKey(" ", "App.Id", @"C:\A.exe"));
        Assert.Equal(@"c:\a.exe", DockRules.GroupKey(null, "", @"C:\A.exe"));
        Assert.Equal("", DockRules.GroupKey(null, null, null));
    }

    [Fact]
    public void Pins_come_first_and_running_apps_keep_their_places()
    {
        DockPin[] pins = [Pin("Mail"), Pin("", @"C:\Edit.exe")];
        var first = DockRules.Merge(pins, [Win(1, "Notes"), Win(2, @"c:\edit.exe", @"C:\Edit.exe"), Win(3, "Music")], [], []);
        Assert.Equal(@"Mail:0 C:\Edit.exe:1 Notes:1 Music:1", Keys(first));
        // Windows lists the front window first, so the order it gives changes with every click. The dock's does not.
        var then = DockRules.Merge(pins, [Win(4, "Paint"), Win(3, "Music"), Win(5, "music"), Win(1, "Notes")], first, []);
        Assert.Equal(@"Mail:0 C:\Edit.exe:0 Notes:1 Music:2 Paint:1", Keys(then));
        Assert.Equal(@"Mail:0 C:\Edit.exe:0 Paint:1", Keys(DockRules.Merge(pins, [Win(4, "Paint"), Win(3, "Music")], then, ["MUSIC"])));
    }

    [Fact]
    public void A_click_opens_shows_or_minimises_and_never_minimises_several()
    {
        Assert.Equal(DockClick.Launch, DockRules.OnClick([], 7));
        Assert.Equal(DockClick.Front, DockRules.OnClick([Win(1, "A")], 7));
        Assert.Equal(DockClick.Minimise, DockRules.OnClick([Win(7, "A")], 7));
        Assert.Equal(DockClick.Choose, DockRules.OnClick([Win(7, "A"), Win(8, "A")], 7));
    }

    [Theory]
    [InlineData(10, 40, 1000, 40, false)]
    [InlineData(25, 40, 1000, 32, false)]
    [InlineData(60, 40, 1000, 24, true)]
    [InlineData(0, 40, 1000, 40, false)]
    public void Icons_shrink_before_the_dock_scrolls(int count, double icon, double available, double size, bool scrolls) =>
        Assert.Equal((size, scrolls), DockRules.Fit(count, icon, 8, available));

    [Theory]
    [InlineData("Bottom", -1160, 1012)]
    [InlineData("Top", -1160, 8)]
    [InlineData("Left", -1912, 510)]
    [InlineData("Right", -408, 510)]
    public void It_sits_in_the_middle_of_its_edge_on_a_screen_to_the_left(string edge, int x, int y) =>
        Assert.Equal((x, y), DockRules.Spot(edge, new Native.RECT { Left = -1920, Top = 0, Right = 0, Bottom = 1080 }, 400, 60, 8));

    [Fact]
    public void A_preview_keeps_the_windows_shape_and_is_never_blown_up()
    {
        Assert.Equal((240, 135), DockRules.FitPicture(1920, 1080, 240, 160));
        Assert.Equal((80, 160), DockRules.FitPicture(500, 1000, 240, 160));
        Assert.Equal((100, 50), DockRules.FitPicture(100, 50, 240, 160));
        Assert.Equal((0, 0), DockRules.FitPicture(0, 50, 240, 160));
    }

    [Fact]
    public void Pins_move_and_bad_places_change_nothing()
    {
        DockPin[] pins = [Pin("A"), Pin("B"), Pin("C")];
        string Order(int from, int to) => string.Concat(DockRules.Reorder(pins, from, to).Select(p => p.AppId));
        Assert.Equal("BCA", Order(0, 2));
        Assert.Equal("CAB", Order(2, 0));
        Assert.Equal("ABC", Order(0, 3));
        Assert.Equal("ABC", Order(-1, 1));
    }

    [Fact]
    public void Only_whole_windows_wake_the_dock()
    {
        Assert.True(DockRules.Interesting(0x8002, 0, 0));
        Assert.False(DockRules.Interesting(0x8002, -4, 0));
        Assert.False(DockRules.Interesting(0x0003, 0, 1));
        Assert.False(DockRules.Interesting(0x800B, 0, 0));     // moving a window is no news
    }

    [Fact]
    public void Old_settings_load_with_the_dock_off()
    {
        var old = JsonSerializer.Deserialize<AppSettings>("{}")!;
        Assert.False(old.Dock.Enabled);
        Assert.Empty(old.Dock.Pins);
    }
}
