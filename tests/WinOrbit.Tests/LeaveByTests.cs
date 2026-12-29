using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class LeaveByTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc, London = TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time");

    private static CalendarEvent Ev(string start, int travel = 0, string title = "Dentist")
    {
        var at = DateTime.Parse(start, System.Globalization.CultureInfo.InvariantCulture);
        return new() { Date = at.Date, Time = at.TimeOfDay, Title = title, TravelMinutes = travel };
    }

    private static DateTime Z(string utc) => DateTime.SpecifyKind(DateTime.Parse(utc, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);
    private static int? Left(CalendarEvent e, string utc, TimeZoneInfo zone) => LeaveBy.Next([e], Z(utc), zone)?.Minutes;

    [Fact]
    public void The_countdown_shows_for_the_last_half_hour()
    {
        var e = Ev("2026-12-29 16:00", 20);   // leave 15:40
        Assert.Null(Left(e, "2026-12-29 15:09", Utc));
        Assert.Equal(30, Left(e, "2026-12-29 15:10", Utc));
        Assert.Equal(12, Left(e, "2026-12-29 15:28", Utc));
        Assert.Equal(12, Left(e, "2026-12-29 15:28:01", Utc));     // the clock wakes a little after the minute
        Assert.Equal(1, Left(e, "2026-12-29 15:39", Utc));
        Assert.Equal(1, Left(e, "2026-12-29 15:39:58", Utc));      // a running timer looks every second
        Assert.Null(Left(e, "2026-12-29 15:40", Utc));             // the card's turn
        Assert.Null(Left(Ev("2026-12-29 16:00"), "2026-12-29 15:50", Utc));
    }

    [Fact]
    public void The_nearest_leaving_time_counts_not_the_nearest_start()
    {
        var near = Ev("2026-12-29 16:00", 5, "Near");
        var far = Ev("2026-12-29 16:30", 45, "Far");               // leave 15:45, before the other's 15:55
        Assert.Equal("Far", LeaveBy.Next([near, far], Z("2026-12-29 15:40"), Utc)?.Event.Title);
        Assert.Equal("Near", LeaveBy.Next([near, far], Z("2026-12-29 15:46"), Utc)?.Event.Title);
    }

    /// <summary>Every minute of the day through the real rule, the way the island's clock does it.</summary>
    private static List<string> CardsOn(CalendarEvent e)
    {
        var said = new HashSet<string>();
        var cards = new List<string>();
        for (var t = e.Start!.Value.AddHours(-20); t < e.Start.Value.AddHours(3); t = t.AddMinutes(1))
            if (IslandWindow.ReminderDue(e, DateTime.SpecifyKind(t, DateTimeKind.Local)) is { } due && said.Add(due)) cards.Add($"{due} {t:HH:mm}");
        return cards;
    }

    /// <summary>The same day through the reminders that stay, minute by minute, asleep between two of them if asked.</summary>
    private static List<string> KeptOn(CalendarEvent e, Dictionary<string, DateTime> said, string from, string until, string? sleeps = null, string? wakes = null)
    {
        var left = new Dictionary<(string, string), (DateTime, DateTime)>();
        var cards = new List<string>();
        var looked = DateTime.Parse(from);
        for (var t = looked; t <= DateTime.Parse(until); t = t.AddMinutes(1))
        {
            if (sleeps is not null && t >= DateTime.Parse(sleeps) && t < DateTime.Parse(wakes!)) continue;
            var due = IslandWindow.ReminderDue(e, DateTime.SpecifyKind(t, DateTimeKind.Local));
            if ((due is not null || WaitingList.Missed(e, looked, t)) && Reminders.New(said, left, e, due ?? "now", DateTime.SpecifyKind(t, DateTimeKind.Local).ToUniversalTime(), TimeZoneInfo.Local)) cards.Add($"{due ?? "missed"} {t:HH:mm}");
            looked = t;
        }
        return cards;
    }

    [Fact]
    public void After_time_to_leave_the_start_says_nothing_and_a_restart_repeats_nothing()
    {
        const string From = "2026-12-29 14:00", Until = "2026-12-29 17:30";
        var trip = Ev("2026-12-29 16:00", 20);
        var said = new Dictionary<string, DateTime>();
        Assert.Equal(["leave 15:40"], KeptOn(trip, said, From, Until));
        Assert.Empty(KeptOn(trip, said, "2026-12-29 15:50", Until));                                 // WinOrbit restarted on the way
        Assert.Equal(["missed 16:20"], KeptOn(trip, [], From, Until, "2026-12-29 15:30", "2026-12-29 16:20"));   // slept through both

        var talk = Ev("2026-12-29 16:00");
        said = [];
        Assert.Equal(["soon 15:50", "now 15:59"], KeptOn(talk, said, From, Until));
        Assert.Empty(KeptOn(talk, said, "2026-12-29 15:55", Until));
        talk.Time = new TimeSpan(17, 0, 0);                                                          // moved: said again
        Assert.Equal(["soon 16:50", "now 16:59"], KeptOn(talk, said, "2026-12-29 16:05", Until));
    }

    [Fact]
    public void With_travel_there_is_one_card_and_it_is_the_leaving_one()
    {
        Assert.Equal(["soon 15:50", "now 15:59"], CardsOn(Ev("2026-12-29 16:00")));   // as before
        foreach (var travel in new[] { 5, 10, 20, 90 })            // also when leaving is at or after the usual heads-up
            Assert.Equal([$"leave {new DateTime(2026, 12, 29, 16, 0, 0).AddMinutes(-travel):HH:mm}"], CardsOn(Ev("2026-12-29 16:00", travel)));
        Assert.Equal(["leave 23:40"], CardsOn(Ev("2026-12-30 00:20", 40)));           // across midnight
    }

    [Fact]
    public void The_card_may_come_late_but_not_after_the_start()
    {
        var e = Ev("2026-12-29 16:00", 20);
        Assert.False(LeaveBy.Due(e, Z("2026-12-29 15:39"), Utc));
        Assert.True(LeaveBy.Due(e, Z("2026-12-29 15:39:59"), Utc));   // a timer that wakes a moment early
        Assert.True(LeaveBy.Due(e, Z("2026-12-29 15:49"), Utc));      // the island was open
        Assert.True(LeaveBy.Due(e, Z("2026-12-29 15:58"), Utc));      // the PC slept; with travel there is no other card
        Assert.False(LeaveBy.Due(e, Z("2026-12-29 16:00"), Utc));
        Assert.True(LeaveBy.Due(Ev("2026-12-29 16:00", 5), Z("2026-12-29 15:59"), Utc));
        Assert.False(LeaveBy.Due(Ev("2026-12-29 16:00", 5), Z("2026-12-29 16:00"), Utc));
    }

    [Fact]
    public void Changing_the_travel_time_after_the_card_brings_another_only_for_a_later_leave()
    {
        var told = new Dictionary<(string, string), (DateTime, DateTime)>();
        bool Fresh(CalendarEvent ev, string at, string screen = "1") => LeaveBy.Fresh(told, ev, screen, Z("2026-12-29 " + at), Utc);
        var e = Ev("2026-12-29 16:00", 20);
        Assert.True(Fresh(e, "15:40:00"));
        Assert.False(Fresh(e, "15:40:00"));                           // waking up can tick the clock twice
        Assert.True(Fresh(e, "15:40:01", "2"));                       // both screens at once
        Assert.False(Fresh(e, "15:41:00"));
        Assert.False(Fresh(e, "15:43:00", "3"));                      // a screen that came later
        e.TravelMinutes = 30;
        Assert.False(Fresh(e, "15:44:00"));
        e.TravelMinutes = 10;
        Assert.True(Fresh(e, "15:50:00"));
    }

    [Fact]
    public void All_day_events_and_reminders_have_no_leaving_time()
    {
        var allDay = new CalendarEvent { Date = new DateTime(2026, 12, 29), Title = "Bins", TravelMinutes = 20 };
        var reminder = Ev("2026-12-29 16:00", 20);
        reminder.AtTimeOnly = true;
        foreach (var e in new[] { allDay, reminder })
        {
            Assert.Null(LeaveBy.At(e, Utc));
            Assert.Null(Left(e, "2026-12-29 15:35", Utc));
        }
        Assert.Null(IslandWindow.ReminderDue(allDay, new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Local)));
    }

    [Fact]
    public void Travel_counts_real_minutes_when_the_clocks_change()
    {
        // 28 March 2027 in London: 01:00 becomes 02:00. An hour before 02:30 is 00:30.
        Assert.Equal(Z("2027-03-28 00:30"), LeaveBy.At(Ev("2027-03-28 02:30", 60), London));
        Assert.Equal(20, Left(Ev("2027-03-28 02:30", 60), "2027-03-28 00:10", London));
        Assert.Equal(Z("2027-03-28 01:30"), LeaveBy.Utc(new DateTime(2027, 3, 28, 1, 30, 0), London));      // 01:30 is skipped: half an hour on
        // 31 October 2027: 02:00 becomes 01:00 again. An hour before 02:30 is the second 01:30.
        Assert.Equal(Z("2027-10-31 01:30"), LeaveBy.At(Ev("2027-10-31 02:30", 60), London));
        Assert.Null(Left(Ev("2027-10-31 02:30", 60), "2027-10-31 00:30", London));                          // the first 01:30 is an hour too soon
        Assert.Equal(Z("2027-10-31 00:30"), LeaveBy.Utc(new DateTime(2027, 10, 31, 1, 30, 0), London));     // twice: the first, never late
    }

    [Fact]
    public void A_timer_that_runs_past_the_leaving_time_is_noticed()
    {
        var now = Z("2026-12-29 15:20");
        (string, string)? Hit(string ends, params CalendarEvent[] all) =>
            LeaveBy.Overrun(all, Z("2026-12-29 " + ends), now, Utc) is { } o ? (o.Event.Title, $"{o.By:HH:mm}") : null;
        var travel = Ev("2026-12-29 16:00", 20);
        Assert.Equal(("Dentist", "15:40"), Hit("15:50", travel));
        Assert.Null(Hit("15:40:30", travel));                         // the same minute on both sides says nothing
        Assert.Null(Hit("15:35", travel));
        Assert.Null(Hit("15:50", Ev("2026-12-29 16:00")));            // without travel the start counts
        Assert.Equal(("Dentist", "16:00"), Hit("16:05", Ev("2026-12-29 16:00")));
        Assert.Null(Hit("15:50", Ev("2026-12-29 15:00")));            // already begun
        Assert.Null(Hit("15:50", Ev("2026-12-29 15:30", 20)));        // should have left already
        Assert.Null(Hit("23:50", new CalendarEvent { Date = new DateTime(2026, 12, 29), Title = "Bins" }));
        Assert.Equal(("Dentist", "15:40"), Hit("17:00", Ev("2026-12-29 15:45", 0, "Call"), travel));   // the first one to matter
        Assert.Equal(("Late", "00:10"), LeaveBy.Overrun([Ev("2026-12-30 00:10", 0, "Late")], Z("2026-12-30 00:30"), Z("2026-12-29 23:40"), Utc) is { } n ? (n.Event.Title, $"{n.By:HH:mm}") : default);
    }

    [Fact]
    public void The_line_about_it_is_short()
    {
        DateTime ends = new(2026, 12, 29, 15, 50, 0), by = new(2026, 12, 29, 15, 40, 0);
        Assert.Equal("Focus ends 15:50, you leave 15:40", LeaveBy.OverrunLine(TimerMode.Focus, ends, by, true, true));
        Assert.Equal("Timer ends 15:50, event starts 15:40", LeaveBy.OverrunLine(TimerMode.Countdown, ends, by, false, true));
    }

    [Fact]
    public void Calls_and_recordings_stay_above_it()
    {
        Assert.Equal(("leave", "timer"), IslandWindow.Activities(false, false, true, true, 1, true, true));
        Assert.Equal(("call", "leave"), IslandWindow.Activities(false, true, true, true, 1, true, true));
        Assert.Equal(("rec", "call"), IslandWindow.Activities(true, true, false, false, 0, false, true));
        Assert.Equal("calendar", IslandWindow.SecondTab("leave", ["media", "calendar"]));
    }

    [Fact]
    public void Clicks_go_through_the_travel_times_and_back_to_none()
    {
        var seen = new List<int>();
        var m = 0;
        do seen.Add(m = LeaveBy.Step(m)); while (m > 0);
        Assert.Equal([5, 10, 15, 20, 30, 45, 60, 90, 0], seen);
        Assert.Equal(30, LeaveBy.Step(25));                           // a typed length goes on to the next
        Assert.Equal(0, LeaveBy.Step(150));
        Assert.Equal(["5 min", "1 h", "1 h 30 min"], new[] { 5, 60, 90 }.Select(Fmt.Length));
    }

    [Fact]
    public void Old_events_load_without_travel_and_new_ones_keep_it()
    {
        var old = JsonSerializer.Deserialize<UserData>("""{"Events":[{"Id":"a","Date":"2026-12-29T00:00:00","Time":"16:00:00","Title":"Dentist"}]}""")!;
        Assert.Equal(0, old.Events[0].TravelMinutes);
        old.Events[0].TravelMinutes = 20;
        Assert.Equal(20, JsonSerializer.Deserialize<UserData>(JsonSerializer.Serialize(old))!.Events[0].TravelMinutes);
        Assert.Null(LeaveBy.At(Ev("2026-12-29 16:00", -5), Utc));     // a file edited by hand
    }

    [Fact]
    public void Importing_a_calendar_again_keeps_the_travel_time()
    {
        CalendarEvent In(string start, string uid) { var e = Ev(start); e.Uid = uid; return e; }
        var all = new List<CalendarEvent> { In("2026-12-29 16:00", "once"), In("2026-12-29 09:00", "weekly"), In("2027-01-05 09:00", "weekly") };
        all[0].TravelMinutes = 20;
        all[2].TravelMinutes = 10;
        var (moved, kept) = (all[0].Id, all[1].Id);
        IcsImport.Merge(all, [In("2026-12-30 11:00", "once"), In("2026-12-29 09:00", "weekly"), In("2027-01-05 09:30", "weekly"), In("2027-01-12 09:00", "weekly")]);
        Assert.Equal([20, 0, 10, 0], all.Select(e => e.TravelMinutes));   // "once" moved to another day
        Assert.Equal((false, true), (all[0].Id == moved, all[1].Id == kept));   // an unchanged event is still the one its card was shown for
    }
}
