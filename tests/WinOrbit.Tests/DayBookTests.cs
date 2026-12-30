using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public class DayBookTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly DateTime Day = new(2026, 12, 24);
    private static DateTime At(int hour, int minute = 0, int day = 24) => new(2026, 12, day, hour, minute, 0, DateTimeKind.Utc);
    private static DaySpan Span(string kind, DateTime from, DateTime to) => new() { Kind = kind, Start = from, End = to };
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void A_day_shows_its_own_part_of_a_night_shift()
    {
        var night = new[] { Span("work", At(23), At(2, 30, 25)) };
        var first = Assert.Single(DayMath.Pieces(night, null, [], Day, At(12, 0, 26), Utc));
        Assert.Equal((Min(23 * 60), Min(24 * 60), Min(60)), (first.From, first.To, first.Length));
        var second = Assert.Single(DayMath.Pieces(night, null, [], Day.AddDays(1), At(12, 0, 26), Utc));
        Assert.Equal((TimeSpan.Zero, Min(150)), (second.From, second.To));
        Assert.Empty(DayMath.Pieces(night, null, [], Day.AddDays(2), At(12, 0, 26), Utc));
    }

    [Fact]
    public void The_real_time_counts_when_the_clocks_change()
    {
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        // 25 October 2026: 03:00 goes back to 02:00, so 01:00 to 04:00 on the wall is four hours.
        var from = new DateTime(2026, 10, 24, 23, 0, 0, DateTimeKind.Utc);
        var piece = Assert.Single(DayMath.Pieces([Span("work", from, from.AddHours(4))], null, [], new(2026, 10, 25), from.AddDays(1), berlin));
        Assert.Equal((TimeSpan.FromHours(1), TimeSpan.FromHours(4), TimeSpan.FromHours(4)), (piece.From, piece.To, piece.Length));
    }

    [Fact]
    public void What_runs_now_is_part_of_the_day()
    {
        var piece = Assert.Single(DayMath.Pieces([], new DayRun { Kind = "study", Start = At(9), Seen = At(9) }, [], Day, At(9, 42), Utc));
        Assert.True(piece.Live);
        Assert.Equal(Min(42), piece.Length);
    }

    [Fact]
    public void A_focus_block_never_counts_twice()
    {
        var focus = new[] { new FocusSession { Start = At(9, 30), Minutes = 50 } };
        // 9:30 to 10:20, of which study already has 9:00 to 10:00.
        var pieces = DayMath.Pieces([Span("study", At(9), At(10))], null, focus, Day, At(12), Utc);
        Assert.Equal(Min(80), DayMath.Time(pieces));
        Assert.Equal(Min(20), DayMath.Time(pieces, DayMath.Focus));
        // A block that belongs to a kind is not shown a second time.
        focus[0].Label = "study";
        Assert.Equal(Min(60), DayMath.Time(DayMath.Pieces([Span("study", At(9), At(10))], null, focus, Day, At(12), Utc)));
    }

    [Fact]
    public void Cutting_leaves_the_parts_around()
    {
        var left = DayMath.Left(At(9), At(12), [(At(10), At(10, 30)), (At(10, 15), At(11)), (At(8), At(9, 10)), (At(13), At(14))]);
        Assert.Equal([(At(9, 10), At(10)), (At(11), At(12))], left);
        Assert.Empty(DayMath.Left(At(9), At(10), [(At(8), At(11))]));
    }

    [Fact]
    public void Today_adds_to_a_streak_and_cannot_break_it()
    {
        var minutes = new Dictionary<DateTime, int> { [Day.AddDays(-1)] = 30, [Day.AddDays(-2)] = 10, [Day.AddDays(-3)] = 9, [Day.AddDays(-4)] = 60 };
        TimeSpan Time(DateTime d) => Min(minutes.GetValueOrDefault(d));
        Assert.Equal(3, DayMath.Streak(Time, Day));   // nine minutes are a missed day, and one of those is forgiven
        minutes[Day] = 15;
        Assert.Equal(4, DayMath.Streak(Time, Day));
        minutes.Remove(Day.AddDays(-2));
        Assert.Equal(2, DayMath.Streak(Time, Day));   // two in a row are not
        Assert.Equal(DayMath.KeepDays, DayMath.Streak(_ => Min(60), Day));   // it ends somewhere
    }

    [Theory]
    [InlineData(30, 31, null)]        // a minute later: still going
    [InlineData(30, 39, null)]        // WinOrbit restarted
    [InlineData(30, 41, 30)]          // the PC slept: it ended when that began
    [InlineData(0, 300, 0)]
    [InlineData(719, 721, 720)]       // forgotten: twelve hours at most
    [InlineData(800, 801, 720)]
    public void A_run_ends_when_the_pc_was_away(int seen, int now, int? ended)
    {
        var run = new DayRun { Kind = "work", Start = At(0), Seen = At(0).AddMinutes(seen) };
        Assert.Equal(ended is { } e ? At(0).AddMinutes(e) : null, DayMath.EndedAt(run, At(0).AddMinutes(now)));
    }

    [Fact]
    public void Water_is_only_asked_for_by_day_and_until_there_was_enough()
    {
        var day = Day.AddHours(9);
        Assert.Null(DayMath.Thirst(day, null, day, 0, 0, 8));
        Assert.Null(DayMath.Thirst(day, null, day, 60, 8, 8));
        Assert.Equal(day.AddHours(1), DayMath.Thirst(day, null, day, 60, 0, 8));
        Assert.Equal(day.AddMinutes(80), DayMath.Thirst(day.AddMinutes(30), day.AddMinutes(20), day, 60, 1, 8));
        Assert.Null(DayMath.Thirst(Day.AddHours(21.5), null, Day.AddHours(21.5), 60, 0, 8));
        Assert.Null(DayMath.Thirst(Day.AddHours(23.5), null, Day.AddHours(23.5), 60, 0, 8));
        Assert.Null(DayMath.Thirst(Day.AddHours(3), null, Day.AddHours(3), 60, 0, 8));
        Assert.Equal(day, DayMath.Thirst(day, day.AddHours(-3), Day, 60, 1, 8));   // long due: now
    }

    [Theory]
    [InlineData(-3, "0 min", "0m")]
    [InlineData(42.9, "42 min", "42m")]
    [InlineData(65, "1 h 5 min", "1h 05")]
    [InlineData(720, "12 h", "12h 00")]
    public void Lengths_read_naturally(double minutes, string words, string number)
    {
        Assert.Equal(words, DayMath.Long(Min(minutes)));
        Assert.Equal(number, DayMath.Short(Min(minutes)));
    }

    [Fact]
    public void Old_and_damaged_days_go()
    {
        var data = new UserData
        {
            Spans = [Span("work", At(9), At(10)), Span("work", At(9).AddDays(-500), At(10).AddDays(-500)), Span("work", At(11), At(10)), Span("", At(9), At(10)), null!],
            Water = new() { ["2026-12-24"] = [500], ["2020-01-01"] = [500], ["2026-12-23"] = [] }
        };
        Assert.True(DayMath.Prune(data, At(12)));
        Assert.Single(data.Spans);
        Assert.Equal(["2026-12-24"], data.Water.Keys);
        Assert.False(DayMath.Prune(data, At(12)));
    }

    // ----- the service -----

    private static UserData Data => Hub.Store.Data;
    private static DayBook Book => Hub.Day;
    private static void Back(double minutes) { Data.Run!.Start = Data.Run.Start.AddMinutes(-minutes); Data.Run.Seen = Data.Run.Start; }

    [Fact]
    public void One_kind_runs_at_a_time() => SettingsDesk.Run(() =>
    {
        var changes = 0;
        Book.Changed += () => changes++;
        Book.Toggle("study");
        Back(30);
        Book.Toggle("work");
        Assert.Equal("work", Data.Run!.Kind);
        Assert.Equal(30, Assert.Single(Data.Spans).End.Subtract(Data.Spans[0].Start).TotalMinutes, 1);
        Book.Toggle("work");                    // seconds long: a wrong press
        Assert.Null(Data.Run);
        Assert.Single(Data.Spans);
        Assert.Equal(3, changes);
    });

    [Fact]
    public void A_short_pause_joins_up() => SettingsDesk.Run(() =>
    {
        Data.Spans.Add(Span("study", DateTime.UtcNow.AddMinutes(-31), DateTime.UtcNow.AddMinutes(-6)));
        Book.Start("study");
        Back(5);
        Book.Stop();
        Assert.Equal(31, (Assert.Single(Data.Spans).End - Data.Spans[0].Start).TotalMinutes, 1);
    });

    [Fact]
    public void A_focus_block_and_its_kind_go_together() => SettingsDesk.Run(() =>
    {
        Hub.Timers.FocusMinutes = 25;
        Book.StartFor("study", 45);
        Assert.True(Hub.Timers.Running);
        Assert.Equal((TimerMode.Focus, 45.0, 25), (Hub.Timers.Mode, Hub.Timers.Total.TotalMinutes, Hub.Timers.FocusMinutes));
        Assert.True(Data.Run is { Kind: "study", Timed: true });
        Back(20);
        Hub.Timers.Stop();                      // paused
        Assert.Null(Data.Run);
        Assert.Single(Data.Spans);
        Hub.Timers.Start();
        Assert.Equal("study", Data.Run?.Kind);
        Book.Stop();                            // stopping the kind ends its block
        Assert.False(Hub.Timers.IsActive);
        Hub.Timers.Start();                     // a focus block of its own
        Assert.Null(Data.Run);
    });

    [Fact]
    public void Resetting_the_timer_lets_go_of_the_kind() => SettingsDesk.Run(() =>
    {
        Book.StartFor("work", 30);
        Hub.Timers.Reset();
        Assert.Null(Data.Run);
        Hub.Timers.Start();
        Assert.Null(Data.Run);
    });

    [Fact]
    public void Another_kind_takes_over_from_a_block() => SettingsDesk.Run(() =>
    {
        Book.StartFor("study", 45);
        Back(10);
        Book.Start("work");
        Assert.False(Hub.Timers.IsActive);
        Assert.True(Data.Run is { Kind: "work", Timed: false });
        Assert.Equal("study", Assert.Single(Data.Spans).Kind);
        Book.StartFor("study", 45);
        Assert.Equal("study", Data.Run!.Kind);
    });

    [Fact]
    public void A_restart_goes_on_and_a_night_does_not() => SettingsDesk.Run(() =>
    {
        var now = DateTime.UtcNow;
        Data.Run = new DayRun { Kind = "work", Start = now.AddMinutes(-40), Seen = now.AddMinutes(-2) };
        Book.Load(now);
        Assert.NotNull(Data.Run);
        Data.Run.Seen = now.AddHours(-9);
        Data.Run.Start = now.AddHours(-10);
        Book.Load(now);
        Assert.Null(Data.Run);
        Assert.Equal(60, (Assert.Single(Data.Spans).End - Data.Spans[0].Start).TotalMinutes, 1);
        // Its focus block is gone after a restart, and so is the time that went with it.
        Data.Run = new DayRun { Kind = "study", Start = now.AddMinutes(-20), Seen = now.AddMinutes(-1), Timed = true };
        Book.Load(now);
        Assert.Null(Data.Run);
        Assert.Equal(2, Data.Spans.Count);
    });

    [Fact]
    public void Sleep_ends_the_time_and_says_so() => SettingsDesk.Run(() =>
    {
        DaySpan? told = null;
        Book.EndedAway += (s, longest) => { told = s; Assert.False(longest); };
        Book.Start("work");
        Back(30);
        Book.Tick(DateTime.UtcNow);
        Assert.NotNull(Data.Run);
        Book.Tick(DateTime.UtcNow.AddHours(8));
        Assert.Null(Data.Run);
        Assert.Equal(30, (told!.End - told.Start).TotalMinutes, 1);
    });

    [Fact]
    public void A_block_that_runs_out_books_its_own_time() => SettingsDesk.Run(() =>
    {
        Book.StartFor("study", 45);
        Hub.Timers.Ago(Min(45.5));              // it ran out half a minute ago
        Data.Run!.Start = Data.Run.Start.AddMinutes(-45.5);
        Book.Due = Book.Due.AddMinutes(-45.5);
        Hub.Timers.OnTick();
        Assert.Null(Data.Run);
        Assert.Equal(45, (Assert.Single(Data.Spans).End - Data.Spans[0].Start).TotalMinutes, 1);
        Assert.Equal("study", Assert.Single(Data.Sessions).Label);
        Assert.Equal(TimerMode.Break, Hub.Timers.Mode);
        Assert.Equal(45, DayMath.Time(DayMath.Pieces(Data.Spans, null, Data.Sessions, Data.Spans[0].Start.Date, DateTime.UtcNow, Utc), "study").TotalMinutes
            + DayMath.Time(DayMath.Pieces(Data.Spans, null, Data.Sessions, Data.Spans[0].Start.Date.AddDays(1), DateTime.UtcNow, Utc), "study").TotalMinutes, 1);
    });

    [Theory]
    [InlineData(0)]                             // the block runs out
    [InlineData(1)]                             // or stop is pressed before the first tick
    [InlineData(2)]                             // or another kind
    public void A_night_asleep_is_not_study(int how) => SettingsDesk.Run(() =>
    {
        Book.StartFor("study", 45);
        Hub.Timers.Ago(TimeSpan.FromHours(8));
        Data.Run!.Start = Data.Run.Start.AddHours(-8);
        Book.Due = Book.Due.AddHours(-8);
        Book.Seen = Data.Run.Start.AddMinutes(10);
        if (how == 0) Hub.Timers.OnTick(); else if (how == 1) Book.Stop(); else Book.Start("work");
        Assert.Equal(10, (Assert.Single(Data.Spans).End - Data.Spans[0].Start).TotalMinutes, 1);
    });

    [Fact]
    public void Twelve_hours_awake_is_another_reason_than_sleep() => SettingsDesk.Run(() =>
    {
        bool? longest = null;
        Book.EndedAway += (_, l) => longest = l;
        Book.Start("work");
        Data.Run!.Start = Data.Run.Start.AddHours(-12);
        Book.Tick(DateTime.UtcNow);
        Assert.True(longest);
        Assert.Equal(12, (Assert.Single(Data.Spans).End - Data.Spans[0].Start).TotalHours, 2);
    });

    [Fact]
    public void What_ended_while_WinOrbit_was_closed_is_told_once() => SettingsDesk.Run(() =>
    {
        var told = new List<DaySpan>();
        Book.EndedAway += (s, _) => told.Add(s);
        var now = DateTime.UtcNow;
        Data.Run = new DayRun { Kind = "work", Start = now.AddHours(-15), Seen = now.AddHours(-14) };
        Book.Load(now);
        Assert.Empty(told);                     // nobody could show it yet
        Book.TellEnded();
        Book.TellEnded();
        Assert.Equal(60, (Assert.Single(told).End - told[0].Start).TotalMinutes, 1);
        Data.Run = new DayRun { Kind = "work", Start = now.AddDays(-5), Seen = now.AddDays(-5).AddHours(1) };
        Book.Load(now);
        Book.TellEnded();
        Assert.Single(told);                    // last week is no news
    });

    [Fact]
    public void Undo_never_takes_later_time_with_it() => SettingsDesk.Run(() =>
    {
        var span = Span("work", DateTime.UtcNow.AddMinutes(-90), DateTime.UtcNow.AddMinutes(-61));
        Data.Spans.Add(span);
        Book.Start("study");
        Back(60);
        Book.Change(span, "study");
        Book.Stop();
        Assert.Equal(90, (Assert.Single(Data.Spans).End - span.Start).TotalMinutes, 1);
        Assert.False(Book.CanUndo);
    });

    [Fact]
    public void Only_a_real_absence_starts_the_water_wait_anew() => SettingsDesk.Run(() =>
    {
        var at = DateTime.Now.AddHours(-3);
        Book.Awake = at;
        Book.Away(false, at.AddMinutes(10));    // dimmed and back
        Book.Away(true, at.AddMinutes(20));
        Book.Away(false, at.AddMinutes(21));    // locked for a minute
        Assert.Equal(at, Book.Awake);
        Book.Away(true, at.AddMinutes(30));
        Book.Away(true, at.AddMinutes(40));     // locked, then the screen off
        Book.Away(false, at.AddMinutes(50));
        Assert.True(Book.Awake > at);
    });

    [Theory]
    [InlineData(14, 0, 14, 0, true)]
    [InlineData(14, 0, 14, 1, true)]
    [InlineData(10, 0, 14, 0, false)]           // slept through it
    [InlineData(21, 30, 23, 0, false)]          // the time zone changed
    [InlineData(22, 0, 22, 0, false)]
    [InlineData(6, 30, 6, 30, false)]
    public void A_late_reminder_is_no_reminder(int dueHour, int dueMinute, int hour, int minute, bool goes) =>
        Assert.Equal(goes, DayMath.OnTime(Day.AddHours(dueHour).AddMinutes(dueMinute), Day.AddHours(hour).AddMinutes(minute)));

    [Fact]
    public void Every_correction_can_be_undone() => SettingsDesk.Run(() =>
    {
        var span = Span("study", At(9), At(10));
        Data.Spans.Add(span);
        Book.Shorten(span, 15);
        Assert.Equal(At(9, 45), span.End);
        Book.Undo();
        Assert.Equal(At(10), span.End);
        Book.Shorten(span, 90);
        Assert.Equal(At(9, 1), span.End);       // something always stays
        Book.Undo();
        Book.Change(span, "work");
        Assert.Equal("work", span.Kind);
        Book.Undo();
        Book.Remove(span);
        Assert.Empty(Data.Spans);
        Book.Undo();
        Assert.Same(span, Assert.Single(Data.Spans));
        Assert.Equal("study", span.Kind);
        Assert.False(Book.CanUndo);
    });

    [Fact]
    public void A_glass_and_back() => SettingsDesk.Run(() =>
    {
        Assert.Empty(Book.Sips(DateTime.Now));
        Assert.False(Book.InUse);
        Book.Sip();
        Book.Sip();
        Assert.Equal(2, Book.Sips(DateTime.Now).Count);
        Assert.True(Book.InUse);
        Book.Unsip();
        Book.Unsip();
        Book.Unsip();
        Assert.Empty(Data.Water);
        for (var i = 0; i < 100; i++) Book.Sip();
        Assert.Equal(DayMath.MostSips, Book.Sips(DateTime.Now).Count);
    });

    [Fact]
    public void Half_the_water_is_enough_on_a_light_day_everywhere() => SettingsDesk.Run(() =>
    {
        var s = Hub.Settings.Day;
        (s.WaterGoal, s.WaterEvery) = (8, 60);
        for (var i = 0; i < 4; i++) Book.Sip();
        Assert.Equal(8, Book.WaterGoal);
        Book.SetLight(DateTime.Today, true);
        Assert.Equal((4, true), (Book.WaterGoal, Book.State(Book.Kind(Trackers.Water), DateTime.Today).Done));
        // No reminder is planned for the rest of the day.
        Assert.True((bool)typeof(DayBook).GetField("_morning", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(Book)!);
        Book.SetLight(DateTime.Today, false);
        Assert.Equal((8, 8), (Book.WaterGoal, s.WaterGoal));
        s.WaterEvery = 0;
        Book.PlanWater();
    });

    [Fact]
    public void Old_files_load_with_an_empty_day()
    {
        var data = System.Text.Json.JsonSerializer.Deserialize<UserData>("{}")!;
        Assert.Empty(data.Spans);
        Assert.Empty(data.Water);
        Assert.Null(data.Run);
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}")!;
        Assert.Equal(["study", "work", "business"], settings.Day.Kinds.Select(k => k.Id));
        Assert.Equal((8, 0), (settings.Day.WaterGoal, settings.Day.WaterEvery));
        Assert.DoesNotContain("day", settings.Island.Modules);
    }

    [Fact]
    public void A_damaged_list_of_kinds_does_no_harm()
    {
        var s = new DaySettings { Kinds = [null!, new() { Id = "work", Name = "Job" }] };
        Assert.Equal(["work", "water"], Trackers.Shown(s).Select(k => k.Id));
        Assert.False(Trackers.Move(s, "work", 1));
        Trackers.Use(s, ["study", "work"]);
        Assert.Equal(["Study", "Job"], Trackers.Shown(s).Select(k => k.Name));
        Assert.Equal("work", WinOrbit.Day.DayWords.Read("job", s.Kinds, false)?.Kind);
    }
}
