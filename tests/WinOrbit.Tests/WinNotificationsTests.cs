using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class WinNotificationsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_first_look_only_learns_what_is_there()
    {
        var list = new[] { (1u, Now.AddSeconds(-5)), (2u, Now.AddSeconds(-2)) };
        Assert.Empty(WinNotifications.Fresh(list, new HashSet<uint>(), Now, first: true));
    }

    [Fact]
    public void New_ids_pop_up_oldest_first_but_old_news_does_not()
    {
        var list = new[] { (5u, Now.AddSeconds(-1)), (4u, Now.AddSeconds(-20)), (3u, Now.AddMinutes(-10)), (1u, Now.AddSeconds(-3)) };
        Assert.Equal(new uint[] { 4, 5 }, WinNotifications.Fresh(list, new HashSet<uint> { 1 }, Now, first: false));
    }

    [Fact]
    public void A_toast_reads_as_a_title_and_a_one_line_body()
    {
        Assert.Equal(("Alex", "Are we still on? · See you at 6"), WinNotifications.Texts(new[] { "Alex", "Are we still on?\r\n", "See you at 6" }));
        Assert.Equal(("Download finished", ""), WinNotifications.Texts(new[] { "  Download   finished ", "" }));
        Assert.Equal(("", ""), WinNotifications.Texts(Array.Empty<string>()));
        var (title, body) = WinNotifications.Texts(new[] { new string('t', 300), new string('b', 900) });
        Assert.True(title.Length <= 120 && title.EndsWith('…'));
        Assert.True(body.Length <= 400 && body.EndsWith('…'));
    }

    [Fact]
    public void Control_characters_and_runs_of_space_are_cleaned()
    {
        Assert.Equal("a b c", WinNotifications.Clean("\u0007a \t\n b   c\u0000"));
        Assert.Equal("", WinNotifications.Clean(null));
    }

    [Theory]
    [InlineData(5, false)]   // accepts notifications
    [InlineData(7, false)]
    [InlineData(1, true)]    // locked
    [InlineData(2, true)]    // busy (fullscreen)
    [InlineData(3, true)]    // fullscreen game
    [InlineData(4, true)]    // presentation
    [InlineData(6, true)]    // Do not disturb
    public void Windows_quiet_states_hold_pop_ups(int state, bool quiet) => Assert.Equal(quiet, WinNotifications.IsQuiet(state));

    [Fact]
    public void Muted_apps_quiet_time_and_WinOrbit_itself_do_not_pop_up()
    {
        var muted = new[] { "Teams", "Microsoft.Outlook_8wekyb3d8bbwe!App" };
        Assert.True(WinNotifications.ShouldShow("Discord", "com.squirrel.Discord.Discord", muted, quiet: false));
        Assert.False(WinNotifications.ShouldShow("teams", "x", muted, quiet: false));
        Assert.False(WinNotifications.ShouldShow("Outlook", "Microsoft.Outlook_8wekyb3d8bbwe!App", muted, quiet: false));
        Assert.False(WinNotifications.ShouldShow("Discord", "d", muted, quiet: true));
        Assert.False(WinNotifications.ShouldShow("WinOrbit", "", muted, quiet: false));
    }

    [Theory]
    [InlineData("Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", true)]
    [InlineData(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Discord\Discord.exe", true)]
    [InlineData("Claude_pzs8sxrjxfjjc!Claude", true)]
    [InlineData("", false)]
    [InlineData(@"C:\Windows\System32\cmd.exe", false)]           // a path, not an app id
    [InlineData("App\" /c calc", false)]                           // quotes and switches
    [InlineData(@"..\..\evil", false)]
    [InlineData(@"\\server\share\x.exe", false)]
    public void Only_plain_app_ids_are_opened(string appId, bool ok) => Assert.Equal(ok, WinNotifications.OpensByAppId(appId));

    [Fact]
    public void Windows_is_asked_often_only_when_it_does_not_push_and_pop_ups_can_show()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), WinNotifications.PollEvery(pushed: false, quiet: false));
        Assert.Equal(TimeSpan.FromSeconds(10), WinNotifications.PollEvery(pushed: false, quiet: true));
        Assert.Equal(TimeSpan.FromSeconds(60), WinNotifications.PollEvery(pushed: true, quiet: false));
    }

    [Fact]
    public void Times_read_short()
    {
        Assert.Equal("now", WinNotifications.When(Now.AddSeconds(-20), Now));
        Assert.Equal("4 min", WinNotifications.When(Now.AddMinutes(-4), Now));
        Assert.Equal("2 h", WinNotifications.When(Now.AddHours(-2.5), Now));
        Assert.Equal(3, WinNotifications.When(Now.AddDays(-3), Now).Length);
    }

    [Fact]
    public void The_card_hides_the_message_when_asked()
    {
        var n = new WinNote(1, "id", "Messages", "Alex", "See you at 6", Now);
        Assert.Equal(("Alex", "Messages · See you at 6"), WinNotifications.CardTexts(n, true));
        Assert.Equal(("Messages", "New notification"), WinNotifications.CardTexts(n, false));
        Assert.Equal(("Alex", "Messages"), WinNotifications.CardTexts(n with { Body = "" }, true));
    }
}

public class IslandLayoutTests
{
    [Theory]
    [InlineData(460, 290, 460, 290)]
    [InlineData(100, 100, 400, 250)]       // too small for the tabs' layouts
    [InlineData(5000, 5000, 720, 520)]
    [InlineData(double.NaN, double.PositiveInfinity, 460, 290)]   // a hand-edited settings file
    [InlineData(543.4, 333.6, 543, 334)]
    public void The_open_size_stays_in_range(double w, double h, double ew, double eh) =>
        Assert.Equal((ew, eh), WinOrbit.Island.IslandWindow.PanelSize(w, h));

    [Fact]
    public void The_window_always_holds_the_open_panel_and_control_centre()
    {
        Assert.Equal((560.0, 420.0), WinOrbit.Island.IslandWindow.WindowSize(460, 290));
        var (w, h) = WinOrbit.Island.IslandWindow.WindowSize(720, 520);
        Assert.True(w >= 720 + 40 && h >= 520 + 76 + 20);
    }

    [Fact]
    public void Tabs_follow_your_order_and_new_ones_keep_their_usual_place_after()
    {
        var tabs = new List<string> { "media", "system", "controls", "focus", "notes" };
        Assert.Equal(tabs, WinOrbit.Island.IslandWindow.Ordered(tabs, Array.Empty<string>()));
        Assert.Equal(new[] { "notes", "media", "system", "controls", "focus" }, WinOrbit.Island.IslandWindow.Ordered(tabs, new[] { "notes", "media" }));
        Assert.Equal(new[] { "focus", "media", "system", "controls", "notes" }, WinOrbit.Island.IslandWindow.Ordered(tabs, new[] { "gone", "focus" }));
    }
}

public class IslandTabFitTests
{
    [Fact]
    public void Media_artwork_is_standard_at_the_standard_size_and_grows_with_room()
    {
        Assert.Equal(96, WinOrbit.Island.IslandWindow.MediaArt(290).Art);
        Assert.Equal(96, WinOrbit.Island.IslandWindow.MediaArt(250).Art);
        var big = WinOrbit.Island.IslandWindow.MediaArt(400);
        Assert.True(big.Art > 130 && big.Title > 17);
        Assert.Equal(180, WinOrbit.Island.IslandWindow.MediaArt(520).Art);
    }

    [Fact]
    public void The_focus_ring_grows_but_never_crowds_the_controls_beside_it()
    {
        Assert.Equal(140, WinOrbit.Island.IslandWindow.FocusRing(290, 460));
        Assert.Equal(124, WinOrbit.Island.IslandWindow.FocusRing(520, 420));     // narrow: the buttons beside it need the room
        Assert.Equal(207, WinOrbit.Island.IslandWindow.FocusRing(400, 620));
    }
}

public class TwoActivitiesTests
{
    [Fact]
    public void The_capsule_takes_the_most_important_and_the_bubble_the_next()
    {
        Assert.Equal(((string?)null, (string?)null), WinOrbit.Island.IslandWindow.Activities(false, false, false, false, 0, false));
        Assert.Equal(("media", (string?)null), WinOrbit.Island.IslandWindow.Activities(false, false, false, false, 0, true));
        Assert.Equal(("timer", "media"), WinOrbit.Island.IslandWindow.Activities(false, false, true, false, 0, true));
        Assert.Equal(("call", "timer"), WinOrbit.Island.IslandWindow.Activities(false, true, true, true, 0, true));
        Assert.Equal(("download", "media"), WinOrbit.Island.IslandWindow.Activities(false, false, false, true, 0, true));
        // A screen recording outranks everything: its stop button must always be in reach.
        Assert.Equal(("rec", "call"), WinOrbit.Island.IslandWindow.Activities(true, true, true, false, 0, true));
        Assert.Equal(("rec", "media"), WinOrbit.Island.IslandWindow.Activities(true, false, false, false, 0, true));
        // Activities from scripts and apps come after a download and before music; two of them fill both places.
        Assert.Equal(("app", "media"), WinOrbit.Island.IslandWindow.Activities(false, false, false, false, 1, true));
        Assert.Equal(("app", "app2"), WinOrbit.Island.IslandWindow.Activities(false, false, false, false, 3, true));
        Assert.Equal(("timer", "app"), WinOrbit.Island.IslandWindow.Activities(false, false, true, false, 1, true));
    }

    [Fact]
    public void The_bubble_keeps_its_gap_while_the_capsule_bulges_or_squashes()
    {
        Assert.Equal(0, WinOrbit.Island.IslandWindow.Overhang(1, 250));
        Assert.Equal(5, WinOrbit.Island.IslandWindow.Overhang(1.04, 250), 6);
        Assert.Equal(-5, WinOrbit.Island.IslandWindow.Overhang(0.96, 250), 6);
        Assert.Equal(0, WinOrbit.Island.IslandWindow.Overhang(double.NaN, 250));
    }

    [Fact]
    public void The_bubble_opens_its_own_tab_only_if_you_keep_it()
    {
        Assert.Equal("media", WinOrbit.Island.IslandWindow.SecondTab("media", new[] { "media", "focus" }));
        Assert.Equal("focus", WinOrbit.Island.IslandWindow.SecondTab("timer", new[] { "media", "focus" }));
        Assert.Null(WinOrbit.Island.IslandWindow.SecondTab("timer", new[] { "media" }));
        Assert.Null(WinOrbit.Island.IslandWindow.SecondTab("download", new[] { "media", "focus" }));
        Assert.Null(WinOrbit.Island.IslandWindow.SecondTab(null, new[] { "media" }));
    }
}
