using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class WinNotificationsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Each_notification_is_read_once_except_the_newest_few()
    {
        var asked = new List<uint>();
        WinNote? Read(uint id) { asked.Add(id); return id == 7 ? null : new WinNote(id, "app", "App", "Title " + id, "", Now.AddMinutes(-id)); }
        (uint, DateTimeOffset, uint)[] Listed(params uint[] ids) => [.. ids.Select(id => (id, Now.AddMinutes(-id), id))];

        var first = WinNotifications.ReadNew(Listed(1, 2, 3, 4, 5, 6, 7), new Dictionary<(uint, DateTimeOffset), WinNote>(), Read);
        Assert.Equal(6, first.Count);   // 7 says nothing
        Assert.Equal(7, asked.Count);

        asked.Clear();
        var second = WinNotifications.ReadNew(Listed(6, 5, 4, 3, 2, 1), first, Read);
        Assert.Equal(new uint[] { 1, 2, 3 }, asked);
        Assert.Equal(first.Values.OrderBy(n => n.Id), second.Values.OrderBy(n => n.Id));

        asked.Clear();
        Assert.Equal(5, WinNotifications.ReadNew(Listed(1, 2, 3, 4, 6), first, Read).Count);   // dismissed: gone here too

        asked.Clear();   // sent again under the same id: read again, wherever it is in the list
        WinNotifications.ReadNew([.. Listed(1, 2, 3, 4), (5u, Now.AddMinutes(-9), 5u)], first, Read);
        Assert.Contains(5u, asked);
    }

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
    public void Do_not_disturb_is_read_from_a_Windows_that_tells()
    {
        var mode = WinOrbit.Interop.Toasts.Mode();
        if (mode is not null) Assert.InRange(mode.Value, 0, 2);
        else Assert.False(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100));
    }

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

    [Fact]
    public void More_from_the_same_chat_counts_on_one_card()
    {
        var one = new WinNote(1, "id", "Messages", "Alex", "Hi", Now);
        var two = one with { Id = 2, Body = "Are you there?", At = Now.AddSeconds(3) };
        var pile = WinNotifications.Join([], one, true);
        pile = WinNotifications.Join(pile, two, true);
        Assert.Equal([two, one], pile);
        Assert.Equal(("Alex", "Messages · 2 new · Are you there?"), WinNotifications.CardTexts(pile[0], true, pile.Count));
        Assert.Equal(("Messages", "2 new notifications"), WinNotifications.CardTexts(pile[0], false, pile.Count));
        Assert.Equal(2, WinNotifications.Join(pile, two with { Body = "Are you there??" }, true).Count);   // the app changed it: not a third
        var late = one with { Id = 3, At = Now.AddSeconds(-5) };
        Assert.Equal([two, one, late], WinNotifications.Join(pile, late, true));   // the newest stays in front
        var other = one with { Id = 4, Title = "Sam" };
        Assert.Equal([other], WinNotifications.Join(pile, other, true));
        Assert.Equal(3, WinNotifications.Join(pile, other, false).Count);   // no names on show: one card for the app
        Assert.Single(WinNotifications.Join(pile, one with { Id = 5, AppId = "mail", App = "Mail" }, false));
    }

    [Fact]
    public void The_tab_keeps_a_chat_together_at_the_place_of_its_newest()
    {
        var a = new WinNote(1, "id", "Messages", "Alex", "Hi", Now);
        var mail = new WinNote(2, "mail", "Mail", "Invoice", "", Now.AddMinutes(-1));
        WinNote[] list = [a, mail, a with { Id = 3, Body = "Hey" }, a with { Id = 4, Title = "Sam" }, a with { Id = 5 }];
        Assert.Equal([[1u, 3, 5], [2u], [4u]], WinNotifications.Piles(list, true).Select(p => p.Select(n => n.Id).ToArray()));
        Assert.Equal([[1u, 3, 4, 5], [2u]], WinNotifications.Piles(list, false).Select(p => p.Select(n => n.Id).ToArray()));
        Assert.Empty(WinNotifications.Piles([], true));
        Assert.Equal(["Hi", "Hey"], WinNotifications.Lines(WinNotifications.Piles(list, true)[0]));   // the same words once
        Assert.Empty(WinNotifications.Lines([mail]));
        Assert.Equal(3, WinNotifications.Lines(Enumerable.Range(0, 9).Select(i => a with { Body = "m" + i })).Length);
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
        Assert.Equal((null, null), WinOrbit.Island.IslandWindow.Activities(false, false, false, false, 0, false));
        Assert.Equal(("media", null), WinOrbit.Island.IslandWindow.Activities(false, false, false, false, 0, true));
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
