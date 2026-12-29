using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Island;
using WinOrbit.Services;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>What the day's views work out before they draw: the line, typed orders, the next event, hills and widgets.</summary>
public class DayViewTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 14, 0, 0);
    private static readonly List<DayKind> Kinds = [new() { Id = "study", Name = "Study" }, new() { Id = "work", Name = "Shop" }, new() { Id = "business", Name = "Side job" }];
    private static TimeSpan H(double h) => TimeSpan.FromHours(h);
    private static DayPiece Piece(string kind, double from, double to) => new(H(from), H(to), H(to - from), kind, new DaySpan { Kind = kind }, false);
    private static CalendarEvent Event(string title, int day, double? hour) => new() { Title = title, Date = Now.Date.AddDays(day), Time = hour is { } h ? H(h) : null };

    // ----- the line -----

    [Fact]
    public void The_line_starts_at_six_or_with_what_came_before()
    {
        Assert.Equal(6, DayLineMath.FirstHour([], H(14)));
        Assert.Equal(1, DayLineMath.FirstHour([H(1.5), H(9)], H(14)));
        Assert.Equal(3, DayLineMath.FirstHour([], H(3.2)));   // now is always on it
        Assert.Equal(0, DayLineMath.X(H(6), 6, 180));
        Assert.Equal(90, DayLineMath.X(H(15), 6, 180));
        Assert.Equal(180, DayLineMath.X(H(24), 6, 180));
        Assert.Equal(0, DayLineMath.X(H(2), 6, 180));
    }

    [Fact]
    public void Short_pieces_stay_visible_and_never_cover_each_other()
    {
        var list = DayLineMath.Stretches([Piece("study", 9, 9.01), Piece("work", 9.01, 9.02), Piece("study", 12, 14), Piece("work", 23.99, 24)], _ => 1, 6, 180);
        Assert.Equal(4, list.Count);
        Assert.All(list, s => Assert.True(s.To - s.From >= DayLineMath.Narrowest - 0.001));
        for (var i = 1; i < list.Count; i++) Assert.True(list[i].From >= list[i - 1].To - 0.001);
        Assert.True(list[^1].To <= 180);
    }

    [Theory]
    [InlineData(400, 3)]
    [InlineData(120, 6)]
    public void Hour_marks_do_not_crowd(double width, int step) =>
        Assert.All(DayLineMath.Hours(6, width).Zip(DayLineMath.Hours(6, width).Skip(1)), p => Assert.Equal(step, p.Second - p.First));

    [Fact]
    public void Hours_read_the_way_the_clock_does()
    {
        Assert.Equal(["0", "12", "21"], new[] { 0, 12, 21 }.Select(h => DayLineMath.HourName(h, true)));
        Assert.Equal(["12 AM", "12 PM", "9 PM"], new[] { 0, 12, 21 }.Select(h => DayLineMath.HourName(h, false)));
    }

    // ----- typed orders -----

    [Theory]
    [InlineData("water", DayAct.Water, "", 0)]
    [InlineData("  Drank a glass of   water ", DayAct.Water, "", 0)]
    [InlineData("study", DayAct.Start, "study", 0)]
    [InlineData("start shop", DayAct.Start, "work", 0)]        // the name you gave it
    [InlineData("start work", DayAct.Start, "work", 0)]        // and the one it came with
    [InlineData("side job 30m", DayAct.Start, "business", 30)]
    [InlineData("study 45", DayAct.Start, "study", 45)]
    [InlineData("study for 1h", DayAct.Start, "study", 60)]
    [InlineData("45 min study", DayAct.Start, "study", 45)]
    [InlineData("stop", DayAct.Stop, "", 0)]
    [InlineData("stop tracking", DayAct.Stop, "", 0)]
    [InlineData("stop study", DayAct.Stop, "study", 0)]
    internal void A_whole_line_can_be_an_order(string text, DayAct act, string kind, int minutes) =>
        Assert.Equal(new DayAsk(act, kind, minutes), DayWords.Read(text, Kinds, true));

    [Theory]
    [InlineData("")]
    [InlineData("study maths")]
    [InlineData("buy water")]
    [InlineData("water plants")]
    [InlineData("work 2026")]
    [InlineData("study 0")]
    [InlineData("stop by the shop")]
    [InlineData("start")]
    [InlineData("studying")]
    public void Anything_else_is_something_to_do(string text) => Assert.Null(DayWords.Read(text, Kinds, true));

    [Theory]
    [InlineData("study", "work")]               // the name on the screen counts, not what the kind was called once
    [InlineData("start study", "work")]
    [InlineData("school", "study")]
    [InlineData("work", "work")]                // its old name still works while no other kind has it
    [InlineData("start-up", "business")]
    [InlineData("start-up 45m", "business")]
    [InlineData("start start-up", "business")]
    public void Renamed_kinds_answer_to_their_names(string text, string kind)
    {
        var kinds = new List<DayKind> { new() { Id = "study", Name = "School" }, new() { Id = "work", Name = "Study" }, new() { Id = "business", Name = "Start-up" } };
        Assert.Equal(kind, DayWords.Read(text, kinds, false)?.Kind);
    }

    [Theory]
    [InlineData("study", "Study", false)]
    [InlineData("VS Code", "VS Code", false)]   // the program may be meant
    [InlineData("start vs code", "VS Code", true)]
    [InlineData("vs code 45m", "VS Code", true)]
    [InlineData("water", "", false)]
    [InlineData("a glass of water", "", true)]
    public void An_app_with_a_kinds_name_stays_first(string query, string name, bool sure) =>
        Assert.Equal(sure ? 10_000 : WinOrbit.Launcher.DayCommand.WordScore, WinOrbit.Launcher.DayCommand.Score(query, name));

    [Fact]
    public void Stop_alone_needs_something_that_runs() => Assert.Null(DayWords.Read("stop", Kinds, false));

    // ----- what is next -----

    [Fact]
    public void The_next_event_is_the_first_with_a_time_that_has_not_begun()
    {
        Assert.Null(DayNow.Next([Event("All day", 0, null), Event("Gone", 0, 9), Event("Far", 3, 9)], Now));
        Assert.Equal("Soon", DayNow.Next([Event("Tomorrow", 1, 9), Event("Soon", 0, 15), Event("Gone", 0, 9)], Now)!.Title);
        Assert.Equal("Just begun", DayNow.Next([Event("Just begun", 0, 13.95), Event("Soon", 0, 15)], Now)!.Title);
    }

    [Theory]
    [InlineData(0, 14.0, "now")]
    [InlineData(0, 14.5, "in 30 min")]
    [InlineData(0, 19.5, "19:30")]
    [InlineData(1, 9.0, "tomorrow 9:00")]
    public void When_it_is_reads_like_you_would_say_it(int day, double hour, string words) =>
        Assert.Equal(words.Replace("9:00", Fmt.Time(Now.Date.AddHours(9), true)), DayNow.When(Event("x", day, hour), Now, true));

    [Fact]
    public void The_sum_leaves_out_what_is_not_there()
    {
        Assert.Equal("", DayNow.Sum(TimeSpan.Zero, 1, false));
        Assert.Equal("1 h", DayNow.Sum(H(1), 0, false));
        Assert.Equal("1 h · streak of 3 days", DayNow.Sum(H(1), 3, false));
        Assert.Equal("streak 3", DayNow.Sum(TimeSpan.Zero, 3, true));
    }

    [Fact]
    public void Only_a_line_with_a_time_is_an_event()
    {
        Assert.Null(DayNow.Event("buy milk", Now));
        var ev = DayNow.Event("dentist tomorrow 3 PM", Now);
        Assert.Equal((Now.Date.AddDays(1), H(15)), (ev!.Date, ev.Time!.Value));
        Assert.Equal("dentist", ev.Title, ignoreCase: true);
    }

    [Theory]
    [InlineData("dentist")]
    [InlineData("zorb")]        // not a thing people plan, as far as the launcher knows
    public void A_time_that_has_passed_is_tomorrows(string title)
    {
        var ev = DayNow.Event($"{title} {Now.AddHours(-1):HH:mm}", Now);
        Assert.True(ev!.Start > Now, $"{ev.Start} is not after {Now}");
    }

    [Fact]
    public void Undo_puts_each_event_back_in_its_place()
    {
        CalendarEvent a = new() { Title = "a" }, b = new() { Title = "b" }, c = new() { Title = "c" }, d = new() { Title = "d" };
        List<CalendarEvent> all = [a, b, c, d];
        var back = WinOrbit.Day.DayBoard.Taken(all, [b, d]);
        Assert.Equal([a, c], all);
        back!();
        Assert.Equal([a, b, c, d], all);
        Assert.Null(WinOrbit.Day.DayBoard.Taken(all, [new() { Title = "x" }]));
        Assert.Equal(4, all.Count);
    }

    [Fact]
    public void What_you_type_never_moves_something_else_of_that_name()
    {
        var monday = Event("Gym", 4, 18);
        List<CalendarEvent> all = [monday];
        var typed = DayNow.Plan(all, "Gym", Now.Date.AddDays(1).AddHours(17), Now);
        Assert.Equal((2, Now.Date.AddDays(4)), (all.Count, monday.Date));
        // A task dropped twice on one day is one event; on another day it is another.
        Assert.Same(typed, DayNow.Plan(all, "gym", Now.Date.AddDays(1).AddHours(19), Now, dropped: true));
        Assert.Equal(H(19), typed.Time);
        DayNow.Plan(all, "Gym", Now.Date.AddDays(2).AddHours(19), Now, dropped: true);
        Assert.Equal(3, all.Count);
        Assert.Same(monday, DayNow.Plan(all, "Gym", Now.Date.AddDays(5).AddHours(8), Now, monday));
    }

    [Fact]
    public void A_time_alone_is_of_the_day_you_look_at()
    {
        var later = Now.Date.AddDays(3);
        Assert.Equal((later, H(15)), (DayNow.Event("dentist 3 PM", Now, later)!.Date, DayNow.Event("dentist 3 PM", Now, later)!.Time!.Value));
        Assert.True(DayNow.Event("dentist 3 PM", Now, Now.Date.AddDays(-3))!.Date >= Now.Date);
        Assert.Null(DayNow.Event("buy milk", Now, later));
    }

    // ----- the dashboard's size and veil -----

    [Fact]
    public void Everything_gets_smaller_until_it_fits()
    {
        Assert.Equal(1, Dashboard.Fitting(1, 1080, u => 900 * u));
        Assert.InRange(Dashboard.Fitting(1, 1000, u => 1200 * u), 0.78, 0.84);
        Assert.Equal(0.5, Dashboard.Fitting(1, 100, _ => 900));     // small, but never unreadable
    }

    [Theory]
    [InlineData("#FF101216", "#B4FFFFFF")]
    [InlineData("#FFF4F5F7", "#B0101216")]
    public void Quiet_words_read_on_any_wallpaper(string tint, string text)
    {
        static System.Windows.Media.Color C(string hex) => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        System.Windows.Media.Color ink = C(text), solid = System.Windows.Media.Color.FromRgb(ink.R, ink.G, ink.B), black = C("#FF000000"), white = C("#FFFFFFFF");
        var a = Dashboard.Veil(C(tint), ink, black, white);
        Assert.InRange(a, 0.5, 0.96);
        foreach (var wall in new[] { black, white })
        {
            var under = WinOrbit.Wallpaper.ColorMath.Lerp(wall, C(tint), a);
            Assert.True(WinOrbit.Wallpaper.ColorMath.Contrast(WinOrbit.Wallpaper.ColorMath.Lerp(under, solid, ink.A / 255.0), under) >= 4.5);
        }
    }

    // ----- hills and small widgets -----

    [Fact]
    public void A_hill_grows_to_its_goal_and_a_little_past_it()
    {
        static double Hill(TimeSpan time, int goal) => TrackerFace.Drawn(Trackers.Timed(new DayKind { Id = "study", GoalMinutes = goal }, "Study", _ => time, Now, false, false));
        Assert.Equal(0, Hill(TimeSpan.Zero, 60));
        Assert.True(Hill(TimeSpan.FromMinutes(1), 600) > 0.03);   // one minute already shows
        Assert.Equal(0.5, Hill(TimeSpan.FromMinutes(30), 60));
        Assert.Equal(TrackerFace.Top, Hill(H(9), 60));
        Assert.Equal(1, Hill(H(9), 0));                           // no goal, so nothing to pass
    }

    [Fact]
    public void The_now_widget_offers_what_you_did_last()
    {
        Assert.Equal("study", GlanceWidget.LastKind([], ["study", "work"]));
        Assert.Equal("", GlanceWidget.LastKind([new() { Kind = "work", End = Now }], []));   // nothing on the list measures time
        Assert.Equal("work", GlanceWidget.LastKind([new() { Kind = "work", End = Now }, new() { Kind = "study", End = Now.AddHours(-1) }, new() { Kind = "gone", End = Now.AddHours(1) }], ["study", "work"]));
    }

    [Fact]
    public void Every_small_day_widget_fits_the_size_it_comes_in()
    {
        var kind = WidgetCatalog.Find("glance")!;
        foreach (var (id, _, _, size, _) in GlanceWidget.Styles)
            Assert.True(WidgetSizes.Fitting(kind.MinWidth, kind.MinHeight).Any(s => s.Id == size), id);
        Assert.Contains(WidgetSizes.Fitting(WidgetCatalog.Find("day")!.MinWidth, WidgetCatalog.Find("day")!.MinHeight), s => s.Id == "m");
    }

    // ----- the capsule -----

    [Fact]
    public void A_playing_song_keeps_the_capsule_and_the_day_waits_beside_it()
    {
        Assert.Equal(("media", "day"), IslandWindow.Activities(false, false, false, false, 0, true, day: true, playing: true));
        Assert.Equal(("day", "media"), IslandWindow.Activities(false, false, false, false, 0, true, day: true, playing: false));
        Assert.Equal(("day", null), IslandWindow.Activities(false, false, false, false, 0, false, day: true, playing: false));
        Assert.Equal(("timer", "day"), IslandWindow.Activities(false, false, true, false, 0, false, day: true));
        Assert.True(IslandWindow.DayFirst(true, false, true));
        Assert.False(IslandWindow.DayFirst(true, true, true));
        Assert.False(IslandWindow.DayFirst(false, false, false));
    }

    [Fact]
    public void The_days_own_tasks_come_after_the_visible_lists()
    {
        var settings = new AppSettings();
        settings.Layout.WidgetsVisible = true;
        settings.Widgets.Add(new WidgetInstance { Id = "a", Kind = "tasks" });
        settings.Widgets.Add(new WidgetInstance { Id = "b", Kind = "tasks", Visible = false });
        var data = new UserData();
        data.Tasks["a"] = [new() { Text = "one" }];
        data.Tasks["b"] = [new() { Text = "hidden" }];
        data.Tasks[UserData.DayTasksKey] = [new() { Text = "two" }];
        Assert.Equal([("a", "one"), (null, "two")], TaskLists.Everything(settings, data).Select(t => (t.Widget?.Id, t.Task.Text)));
    }
}
