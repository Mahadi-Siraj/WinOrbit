using System.Globalization;
using System.Windows;
using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>What people keep track of: the list and its order, goals, streaks, typed amounts and what each one says.</summary>
[Collection(DataFolderTests.Name)]
public class TrackerTests
{
    private static readonly DateTime Day = new(2026, 12, 24);   // a Thursday
    private static DayMark Mark(double amount, int day = 0, string? note = null) => new() { On = Day.AddDays(day).AddHours(12), Amount = amount, Note = note };
    private static DayKind Kind(string measure, double goal = 0, bool weekly = false, string unit = "", double least = 0) => new() { Id = "x", Name = "X", Measure = measure, Goal = goal, GoalMinutes = (int)goal, Weekly = weekly, Unit = unit, Least = least };
    private static TrackerState State(DayKind kind, params DayMark[] marks) => Trackers.Marked(kind, "X", marks, Day, _ => false);

    [Theory]
    [InlineData("auto", DayOfWeek.Monday, DayOfWeek.Monday)]
    [InlineData(null, DayOfWeek.Saturday, DayOfWeek.Saturday)]
    [InlineData("nonsense", DayOfWeek.Sunday, DayOfWeek.Sunday)]
    [InlineData("sunday", DayOfWeek.Monday, DayOfWeek.Sunday)]
    [InlineData("monday", DayOfWeek.Sunday, DayOfWeek.Monday)]
    [InlineData("saturday", DayOfWeek.Sunday, DayOfWeek.Saturday)]
    public void The_week_starts_where_you_say_or_where_windows_does(string? chosen, DayOfWeek region, DayOfWeek first) => Assert.Equal(first, Fmt.FirstDayOf(chosen, region));

    [Theory]
    [InlineData(DayOfWeek.Sunday, 20)]
    [InlineData(DayOfWeek.Monday, 21)]
    [InlineData(DayOfWeek.Saturday, 19)]
    public void The_week_row_is_the_whole_week_today_is_in(DayOfWeek first, int from)
    {
        var days = WeekBars.Days(Day.AddHours(15), first).ToList();
        Assert.Equal(Enumerable.Range(from, 7).Select(d => new DateTime(2026, 12, d)), days);
        Assert.Contains(Day, days);
    }

    [Fact]
    public void A_goal_turned_to_a_week_and_back_is_the_same_goal()
    {
        for (var day = 15; day <= 510; day += 15)
            Assert.Equal(day, WinOrbit.Day.TrackerDesk.SwitchedGoal(WinOrbit.Day.TrackerDesk.SwitchedGoal(day, true), false));
        Assert.Equal(15, WinOrbit.Day.TrackerDesk.SwitchedGoal(30, false));   // a small week is still a goal
        Assert.Equal(0, WinOrbit.Day.TrackerDesk.SwitchedGoal(0, true));
    }

    /// <summary>English, so that numbers read the same on every PC.</summary>
    private static void English(Action act)
    {
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        try { act(); } finally { CultureInfo.CurrentCulture = was; }
    }

    // ----- the list -----

    [Fact]
    public void Every_set_is_made_of_what_there_is()
    {
        Assert.Equal(Trackers.Ready.Length, Trackers.Ready.Select(k => k.Id).Distinct().Count());
        Assert.All(Trackers.Ready, k => Assert.Contains(k.Measure, Trackers.Measures));
        foreach (var (name, ids) in Trackers.Sets)
        {
            var s = new DaySettings();
            Trackers.Use(s, ids);
            Assert.Equal(ids, Trackers.Shown(s).Select(k => k.Id));
            Assert.True(ids.Length <= Trackers.Most, name);
        }
        Assert.Equal(Trackers.Sets[0].Ids, Trackers.Shown(new DaySettings()).Select(k => k.Id));   // a new list is the first set
    }

    [Fact]
    public void What_is_put_away_comes_back_as_it_was()
    {
        var s = new DaySettings();
        s.Kinds.First(k => k.Id == "work").Name = "Shop";
        Trackers.PutAway(s, "work");
        Trackers.PutAway(s, Trackers.Water);
        Assert.Equal(["study", "business"], Trackers.Shown(s).Select(k => k.Id));
        Trackers.Show(s, "work");
        Assert.Equal(["study", "business", "work"], Trackers.Shown(s).Select(k => k.Id));
        Assert.Equal("Shop", Trackers.Shown(s)[^1].Name);
        Trackers.Show(s, "work");
        Trackers.Show(s, "nothing like it");
        Assert.Equal(3, Trackers.Shown(s).Count);
    }

    [Fact]
    public void Adding_a_ready_one_leaves_the_pattern_alone()
    {
        var s = new DaySettings();
        Trackers.Show(s, "read");
        s.Kinds[^1].Goal = 99;
        Assert.Equal(20, Trackers.Ready.First(k => k.Id == "read").Goal);
    }

    [Fact]
    public void Moving_skips_what_is_away()
    {
        var s = new DaySettings();
        Trackers.PutAway(s, "work");
        Assert.True(Trackers.Move(s, "business", -1));
        Assert.Equal(["business", "study"], Trackers.Shown(s).Where(k => k.Id != Trackers.Water).Select(k => k.Id));
        Assert.False(Trackers.Move(s, "business", -1));
        Assert.False(Trackers.Move(s, "study", 1));
        Assert.False(Trackers.Move(s, "work", 1));
    }

    [Fact]
    public void A_colour_that_is_not_there_falls_back()
    {
        Assert.Equal("study", Trackers.ColourOf(null, "study"));
        Assert.Equal("music", Trackers.ColourOf([new() { Id = "a", Colour = "music" }], "a"));
        Assert.Equal("timer", Trackers.ColourOf([new() { Id = "a", Colour = "pink?" }], "a"));
        Assert.Equal("timer", Trackers.ColourOf([null!], "my-1234"));
        Assert.All(Trackers.Colours, c => Assert.Equal(c, Trackers.ColourOf([new() { Id = "a", Colour = c }], "a")));
    }

    [Theory]
    [InlineData(0, 3, 3)]
    [InlineData(1, 3, 2)]
    [InlineData(2, 3, 1)]
    [InlineData(0, 1, 3)]
    [InlineData(11, 12, 1)]
    [InlineData(-1, 3, 1)]
    [InlineData(-1, 1, 2)]
    public void The_first_of_the_list_stands_highest(int n, int of, double lane) => Assert.Equal(lane, Trackers.Lane(n, of), 6);

    // ----- goals and streaks -----

    [Theory]
    [InlineData(Trackers.Time, 120, false, false, 120)]
    [InlineData(Trackers.Time, 120, false, true, 60)]
    [InlineData(Trackers.Count, 5, false, true, 3)]
    [InlineData(Trackers.Count, 1, false, true, 1)]
    [InlineData(Trackers.Count, 5, true, true, 5)]     // a week is long enough to make up for a day
    [InlineData(Trackers.Steps, 40, false, true, 40)]
    [InlineData(Trackers.Count, -4, false, false, 0)]
    public void A_light_day_asks_for_half(string measure, double goal, bool weekly, bool light, double asks) => Assert.Equal(asks, Trackers.Goal(Kind(measure, goal, weekly), light));

    [Theory]
    [InlineData("1111", 4)]
    [InlineData("0111", 3)]     // today is not over yet
    [InlineData("1011", 3)]     // one missed day is forgiven
    [InlineData("1001", 1)]
    [InlineData("0011", 2)]
    [InlineData("0001", 0)]
    [InlineData("", 0)]
    public void Only_two_missed_days_in_a_row_end_a_streak(string days, int streak) =>
        Assert.Equal(streak, Trackers.Streak(d => (Day - d).Days is var n && n < days.Length && days[n] == '1', Day));

    [Fact]
    public void A_week_begins_where_it_does_here()
    {
        Assert.Equal(new DateTime(2026, 12, 21), Trackers.WeekOf(Day.AddHours(9), DayOfWeek.Monday));
        Assert.Equal(new DateTime(2026, 12, 20), Trackers.WeekOf(Day, DayOfWeek.Sunday));
        Assert.Equal(new DateTime(2026, 12, 19), Trackers.WeekOf(Day, DayOfWeek.Saturday));
        Assert.Equal(Day, Trackers.WeekOf(Day, DayOfWeek.Thursday));
    }

    // ----- marks -----

    [Fact]
    public void Counting_never_goes_below_nothing()
    {
        var marks = Trackers.Noted(Trackers.Count, [Mark(2)], -5, Day, null);
        Assert.Empty(marks);
        marks = Trackers.Noted(Trackers.Tick, [Mark(1)], 1, Day, null);
        Assert.Equal(1, Assert.Single(marks).Amount);
        // Yesterday's steps can be taken back today, but not more than there are.
        marks = Trackers.Noted(Trackers.Steps, [Mark(3, -1)], -5, Day, null);
        Assert.Equal(0, marks.Sum(m => m.Amount));
        Assert.Equal(2, Trackers.Noted(Trackers.Number, [Mark(70)], 71, Day, " after lunch ").Count);
        Assert.Equal("after lunch", Trackers.Noted(Trackers.Money, [], 71, Day, " after lunch ")[0].Note);
    }

    [Fact]
    public void Damaged_marks_go_and_old_ones_stay()
    {
        var all = new Dictionary<string, List<DayMark>> { ["a"] = [Mark(1, -900), null!, Mark(double.NaN), Mark(1, 40)], ["b"] = null!, ["c"] = [], ["d"] = [.. Enumerable.Range(0, Trackers.KeepMarks + 5).Select(n => Mark(n))] };
        Assert.True(Trackers.Prune(all, Day) > 0);
        Assert.Equal(["a", "d"], all.Keys.Order());
        Assert.Single(all["a"]);
        Assert.Equal((Trackers.KeepMarks, 5.0), (all["d"].Count, all["d"][0].Amount));
        Assert.Equal(0, Trackers.Prune(all, Day));
    }

    // ----- what they say -----

    [Fact]
    public void Each_kind_says_where_it_stands() => English(() =>
    {
        var gym = State(Kind(Trackers.Tick, 3, true), Mark(1, -1), Mark(1, -3), Mark(1, -8));
        Assert.Equal(("2/3", false), (gym.Big, gym.Done));
        Assert.Equal(7, gym.Week.Length);
        Assert.True(gym.Week[gym.DayOfWeek - 1]);
        Assert.False(gym.Week[gym.DayOfWeek]);
        Assert.True(State(Kind(Trackers.Tick), Mark(1)).Done);

        var pages = State(Kind(Trackers.Count, 20, unit: "pages"), Mark(5));
        Assert.Equal(("5", "of 20 pages", 0.25), (pages.Big, pages.Under, pages.Level));

        var course = State(Kind(Trackers.Steps, 40, unit: "lessons"), Mark(8, -20), Mark(2), Mark(5, 1));
        Assert.Equal(("10/40", "lessons · 2 today"), (course.Big, course.Under));   // what comes later is not there yet

        var weight = State(Kind(Trackers.Number, 70, unit: "kg"), Mark(72, -7), Mark(71.5));
        Assert.Equal(("71.5 kg", "−0.5 since the last · aim: 70 kg"), (weight.Big, weight.Under));
        Assert.Equal([72, 71.5], weight.Values);
        Assert.Equal("–", State(Kind(Trackers.Number)).Big);

        var money = State(Kind(Trackers.Money, unit: "€"), Mark(900, -40), Mark(1200, -2), Mark(-300.5));
        Assert.Equal(("€899.50", 1200, 300.5), (money.Big, money.In, money.Out));   // last month is not this one
    });

    [Fact]
    public void A_week_adds_up_to_the_day_you_look_at() => English(() =>
    {
        var time = Trackers.Timed(Kind(Trackers.Time, 600, true, least: 300), "Study", d => d <= Day.AddDays(1) ? TimeSpan.FromHours(1) : TimeSpan.Zero, Day, false, false);
        Assert.Equal(0.4, time.Level, 6);   // Monday to Thursday
        Assert.Equal(0.5, time.Least);
        Assert.False(time.Done);
        var count = State(Kind(Trackers.Count, 10, true), Mark(3, -1), Mark(4), Mark(50, -5), Mark(50, 1));
        Assert.Equal("7", count.Big);
    });

    [Fact]
    public void Amounts_look_like_what_they_are() => English(() =>
    {
        Assert.Equal(["€400", "−€12.50", "1,400 kr", "£5"], new[] { Trackers.Cash(400, "€"), Trackers.Cash(-12.5, "€"), Trackers.Cash(1400, "kr"), Trackers.Cash(5, "") });
        Assert.Equal(["82%", "71.5 kg", "3"], new[] { Trackers.With(82, "%"), Trackers.With(71.5, " kg "), Trackers.With(3, "") });
    });

    // ----- typed amounts -----

    [Theory]
    [InlineData("12", 12, "")]
    [InlineData("+1,200 pay", 1200, "pay")]
    [InlineData("-8.50 lunch", -8.5, "lunch")]
    [InlineData("−3", -3, "")]
    [InlineData("71,5 kg", 71.5, "kg")]
    [InlineData("€ 5 tea", 5, "tea")]
    [InlineData("5€ tea", 5, "tea")]
    [InlineData("1,234,567", 1234567, "")]
    [InlineData("1,234.5", 1234.5, "")]
    [InlineData("0.125", 0.125, "")]
    [InlineData("1'200 rent", 1200, "rent")]
    [InlineData("1200'5", 1200, "'5")]
    [InlineData("1 200", 1, "200")]          // not how English parts thousands
    [InlineData("\u0661\u0662", 12, "")]
    [InlineData("\u0661\u066B\u0665 km", 1.5, "km")]
    public void An_amount_reads_as_it_is_meant(string text, double amount, string note) => English(() => Assert.Equal((amount, note), Trackers.Read(text)));

    [Theory]
    [InlineData("1 200 rent", 1200, "rent")]
    [InlineData("12\u202F500,50", 12500.5, "")]
    [InlineData("5 100m runs", 5, "100m runs")]
    [InlineData("2 3 4", 2, "3 4")]
    [InlineData("1234 567", 1234, "567")]
    public void A_space_parts_thousands_where_it_is_written_so(string text, double amount, string note)
    {
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        try { Assert.Equal((amount, note), Trackers.Read(text)); } finally { CultureInfo.CurrentCulture = was; }
    }

    [Theory]
    [InlineData("")]
    [InlineData("lunch 5")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("99999999999999999999")]
    public void Without_a_number_in_front_there_is_none(string text) => English(() => Assert.Null(Trackers.Read(text)));

    [Fact]
    public void Money_without_a_sign_was_spent() => English(() =>
    {
        Assert.Equal((-8.5, "lunch"), Trackers.Read(Kind(Trackers.Money, unit: "kr"), "8.50 kr lunch"));
        Assert.Equal((1200.0, "pay"), Trackers.Read(Kind(Trackers.Money), "+1200 pay"));
        Assert.Equal((71.0, ""), Trackers.Read(Kind(Trackers.Number, unit: "kg"), "71kg"));
        Assert.Equal((3.0, "pagesix"), Trackers.Read(Kind(Trackers.Count, unit: "pages"), "3 pagesix"));   // the unit is a whole word
    });

    [Fact]
    public void A_goal_may_be_nothing_but_not_a_word() => English(() =>
    {
        Assert.Equal(0, TrackerDesk.Amount("  "));
        Assert.Equal(12.5, TrackerDesk.Amount("12.5"));
        Assert.Null(TrackerDesk.Amount("many"));
        Assert.Null(TrackerDesk.Amount("-3"));
        Assert.Equal(10, TrackerDesk.Amount("10 pages"));
        Assert.Equal(3, TrackerDesk.Amount("3 L", "l"));
        Assert.Null(TrackerDesk.Amount("5k"));
        Assert.Null(TrackerDesk.Amount("1 200"));
    });

    // ----- typed orders -----

    [Fact]
    public void Trackers_answer_to_their_names()
    {
        List<DayKind> kinds = [new() { Id = "read", Name = "Reading", Measure = Trackers.Count, Goal = 20, Unit = "pages" }, new() { Id = "gym", Name = "Gym", Measure = Trackers.Tick }, new() { Id = "money", Name = "Money", Measure = Trackers.Money }];
        Assert.Equal((DayAct.Note, "gym"), DayWords.Read("gym", kinds, false) is { } gym ? (gym.Act, gym.Kind) : default);
        var read = DayWords.Read("reading 12", kinds, false)!;
        Assert.Equal((DayAct.Note, "read", 12.0), (read.Act, read.Kind, read.Amount));
        var spent = DayWords.Read("money 8.50 lunch", kinds, false)!;
        Assert.Equal((-8.5, "lunch"), (spent.Amount, spent.Note));
        Assert.Null(DayWords.Read("reading about ships", kinds, false));
        Assert.Null(DayWords.Read("water", kinds, false, water: false));
        // A time of day is an event, not an amount.
        kinds.Add(new() { Id = "sleep", Name = "Sleep", Measure = Trackers.Number, Unit = "h" });
        foreach (var at in new[] { "sleep 10 PM", "sleep 10pm", "sleep 10:30", "sleep 10 p.m.", "money 5 pm talk", "sleep 9 am tomorrow" }) Assert.Null(DayWords.Read(at, kinds, false));
        Assert.Equal(7.5, DayWords.Read("sleep 7.5 h", kinds, false)!.Amount);
        Assert.Equal("amber beads", DayWords.Read("money 5 amber beads", kinds, false)!.Note);
    }

    // ----- old files, and the desk -----

    [Fact]
    public void An_old_list_keeps_its_names_and_goals()
    {
        var s = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{"Day":{"Kinds":[{"Id":"study","Name":"School","GoalMinutes":90},{"Id":"work","Name":"Work","GoalMinutes":0}],"WaterGoal":6}}""")!;
        Assert.Equal(["School", "Work"], Trackers.Shown(s.Day).Take(2).Select(k => k.Name));
        Assert.All(s.Day.Kinds, k => Assert.Equal(Trackers.Time, k.Measure));
        Assert.Equal(6, Trackers.Glass(s.Day).Goal);
        Assert.True(s.Day.Water);
    }

    [Theory]
    [InlineData(1, 500, 1, 1)]
    [InlineData(4, 600, 4, 1)]
    [InlineData(6, 600, 3, 2)]
    [InlineData(12, 700, 4, 3)]
    [InlineData(5, 320, 2, 3)]
    [InlineData(0, 600, 1, 1)]
    public void Trackers_share_the_shelf(int n, double width, int columns, int rows) => Assert.Equal((columns, rows), Dashboard.Shelves(n, width));

    [Fact]
    public void Every_tracker_can_be_drawn_pressed_and_asked_about() => SettingsDesk.Run(() =>
    {
        foreach (var kind in Trackers.Ready.Append(Trackers.Glass(Hub.Settings.Day)))
        {
            Hub.Day.Arrange(s => Trackers.Show(s, kind.Id));
            foreach (var size in Enum.GetValues<TileSize>())
            {
                var tile = new TrackerTile(kind, size) { Ask = _ => { } };
                tile.Show(DateTime.Today);
                tile.Measure(new Size(200, 180));
                tile.Arrange(new Rect(0, 0, 200, 180));
                Assert.NotEqual("", System.Windows.Automation.AutomationProperties.GetName(tile));
            }
            Assert.NotEqual("", TrackerDesk.Act(kind));
            Assert.NotEqual("", TrackerDesk.Hint(kind));
            var button = new KindButton(kind, true, 21);
            button.Show();
            Assert.StartsWith(Hub.Day.State(kind, DateTime.Today).Name, System.Windows.Automation.AutomationProperties.GetName(button));
        }
    });

    [Fact]
    public void Marks_are_kept_undone_and_deleted() => SettingsDesk.Run(() =>
    {
        var day = Hub.Day;
        day.Arrange(s => Trackers.Use(s, ["gym", "read", "money"]));
        var gym = day.Kind("gym");
        Assert.True(day.Press(gym, DateTime.Today));
        Assert.Equal(1, day.State(gym, DateTime.Today).Level * 3, 6);
        Assert.True(day.Press(gym, DateTime.Today));   // a second press takes it back
        Assert.Equal(0, day.State(gym, DateTime.Today).Level);
        Assert.False(day.Press(day.Kind("money"), DateTime.Today));
        Assert.Null(TrackerDesk.Take(day.Kind("money"), DateTime.Today, "lunch"));
        Assert.NotNull(TrackerDesk.Take(day.Kind("money"), DateTime.Today, "8.50 lunch"));
        Assert.Equal("lunch", day.LastNote(day.Kind("money"), DateTime.Today)!.Note);
        day.Undo();
        Assert.Null(day.LastNote(day.Kind("money"), DateTime.Today));
        day.Note(day.Kind("read"), 4, DateTime.Today.AddDays(-1));
        Assert.True(day.Used("read"));
        day.Arrange(s => Trackers.PutAway(s, "read"));
        day.Undo();
        Assert.Contains("read", day.Shown.Select(k => k.Id));
        day.Delete("read");
        Assert.False(day.Used("read"));
        Assert.DoesNotContain("read", day.Shown.Select(k => k.Id));
    });

    /// <summary>A press by mistake, taken back, leaves nothing behind: what the tracker measures can still be chosen.</summary>
    [Fact]
    public void A_press_taken_back_was_never_there() => SettingsDesk.Run(() =>
    {
        var day = Hub.Day;
        day.Arrange(s => Trackers.Use(s, ["gym", "money"]));
        day.Press(day.Kind("gym"), DateTime.Today);
        Assert.True(day.Used("gym"));
        day.Press(day.Kind("gym"), DateTime.Today);
        Assert.False(day.Used("gym"));
        day.Undo();
        Assert.True(day.Used("gym"));
        day.Note(day.Kind("money"), 5, DateTime.Today);
        day.Forget(day.Kind("money"), day.LastNote(day.Kind("money"), DateTime.Today)!);
        Assert.False(day.Used("money"));
        day.Undo();
        Assert.Equal(5, day.LastNote(day.Kind("money"), DateTime.Today)!.Amount);
    });

    [Fact]
    public void An_event_that_was_moved_made_or_removed_can_be_put_back() => SettingsDesk.Run(() =>
    {
        var events = Hub.Store.Data.Events;
        events.Clear();
        var today = DateTime.Today;
        CalendarEvent first = new() { Title = "First", Date = today.AddDays(1), Time = TimeSpan.FromHours(9) }, last = new() { Title = "Last", Date = today.AddDays(2) };
        events.AddRange([first, last]);
        DayBoard.Plan("First", today.AddDays(1).AddHours(15), first);
        Assert.Equal(TimeSpan.FromHours(15), first.Time);
        Hub.Day.Undo();
        Assert.Equal(TimeSpan.FromHours(9), first.Time);
        DayBoard.Remove(first);
        Assert.Equal([last], events);
        Hub.Day.Undo();
        Assert.Equal([first, last], events);
        DayBoard.Plan("New", today.AddDays(1).AddHours(12));
        Assert.Equal(3, events.Count);
        Hub.Day.Undo();
        Assert.Equal([first, last], events);
        // An import replaces its events; the one with the same id is the one that is meant.
        var again = new CalendarEvent { Id = first.Id, Title = "First", Date = first.Date, Time = first.Time };
        events[0] = again;
        DayBoard.Remove(first);
        Assert.Equal([last], events);
        Hub.Day.Undo();
        Assert.Equal([again, last], events);
    });

    [Fact]
    public void Putting_away_what_runs_stops_it() => SettingsDesk.Run(() =>
    {
        Hub.Day.Arrange(s => Trackers.Use(s, ["study", "work"]));
        Hub.Day.Start("study");
        Hub.Day.Arrange(s => Trackers.PutAway(s, "work"));
        Assert.Equal("study", Hub.Day.Run?.Kind);
        Hub.Day.Arrange(s => Trackers.PutAway(s, "study"));
        Assert.Null(Hub.Day.Run);
    });

    [Fact]
    public void What_has_no_time_any_more_stops_too() => SettingsDesk.Run(() =>
    {
        Hub.Day.Arrange(s => Trackers.Use(s, ["study", "work"]));
        Hub.Day.Start("study");
        Hub.Day.Arrange(s => s.Kinds.First(k => k?.Id == "study")!.Measure = Trackers.Tick);
        Assert.Null(Hub.Day.Run);
        Hub.Day.Start("work");
        Assert.True(Hub.Day.Used("work"));
        Hub.Day.Delete("work");
        Assert.Null(Hub.Day.Run);
        Assert.False(Hub.Day.Used("work"));
    });

    [Fact]
    public void Only_what_a_day_gave_can_be_taken_back() => SettingsDesk.Run(() =>
    {
        var day = Hub.Day;
        day.Arrange(s => Trackers.Use(s, ["read"]));
        day.Arrange(s => { var read = s.Kinds.First(k => k?.Id == "read")!; (read.Measure, read.Weekly, read.Goal) = (Trackers.Count, true, 10); });
        var kind = day.Kind("read");
        DateTime today = DateTime.Today, before = today.AddDays(-1);
        day.Note(kind, 2, before);
        Assert.True(day.CanTake(kind, before));
        Assert.False(day.CanTake(kind, today));      // the week has two, today has none
        day.Note(kind, 1, today);
        day.Note(kind, -1, today);
        day.Note(kind, -1, today);                   // nothing left: this changes nothing, so Undo is still about the one before
        day.Undo();
        Assert.True(day.CanTake(kind, today));
    });

    [Fact]
    public void A_line_goes_to_the_day_you_look_at() => SettingsDesk.Run(() =>
    {
        Hub.Day.Arrange(s => Trackers.Use(s, ["read"]));
        var before = DateTime.Today.AddDays(-2);
        DayBoard.Add("reading 12", before);
        Assert.Equal(12, Trackers.On(Hub.Store.Data.Marks["read"], before));
        Assert.Equal(0, Trackers.On(Hub.Store.Data.Marks["read"], DateTime.Today));
        DayBoard.Add("reading 5", DateTime.Today.AddDays(3));   // nobody has read anything on a day to come
        Assert.Equal(5, Trackers.On(Hub.Store.Data.Marks["read"], DateTime.Today));
    });

    [Fact]
    public void A_mark_and_an_event_keep_their_day_wherever_you_are()
    {
        var on = new DateTime(2026, 12, 24, 0, 30, 0, DateTimeKind.Local);
        foreach (var json in new[] { System.Text.Json.JsonSerializer.Serialize(new DayMark { On = on }), System.Text.Json.JsonSerializer.Serialize(new CalendarEvent { Date = on.Date }) })
        {
            Assert.Contains("2026-12-24T00:", json);
            Assert.DoesNotContain("+", json);
            Assert.DoesNotContain("Z\"", json);
        }
    }
}

/// <summary>The dates the dashboard counts down to, and the order of what is to be done.</summary>
public class RunwayTests
{
    private static readonly DateTime Today = new(2026, 12, 24);
    private static CalendarEvent On(string title, int days, bool? count = null, double? hour = null) => new() { Title = title, Date = Today.AddDays(days), Countdown = count, Time = hour is { } h ? TimeSpan.FromHours(h) : null };
    private static string[] Titles(params CalendarEvent[] events) => [.. RunwayMath.Dates(events, Today.AddHours(15)).Select(d => $"{d.Event.Title} {d.Days}")];

    [Fact]
    public void What_comes_once_is_counted_and_what_comes_round_is_not()
    {
        Assert.Equal(["Exam 9", "Trip 40"], Titles(On("Trip", 40), On("Exam", 9), On("Gone", -1), On("Now", 0), On("Tomorrow", 1), On(" ", 5), On("Some year", 400)));
        Assert.Empty(Titles(On("Piano", 2), On("piano ", 9), On("Piano", 16)));
        Assert.Equal(["Fair 3"], Titles(On("Fair", 3), On("Fair", 4), On("Fair", 5)));          // three days of one thing
        Assert.Equal(["Retake 3"], Titles(On("Retake", 3), On("Retake", 30)));
        Assert.Empty(Titles(On("Holiday", -1), On("Holiday", 0), On("Holiday", 1), On("Holiday", 2), On("Holiday", 3)));   // it has begun
        Assert.Empty(Titles(On("Fair", 1), On("Fair", 2), On("Fair", 3)));                       // tomorrow hangs on the day's line
        Assert.Empty(Titles([.. Enumerable.Range(2, 20).Select(d => On("Stand-up", d, hour: 9))]));
        Assert.Empty(Titles([.. new[] { 4, 5, 6, 7, 8, 11, 12, 13, 14, 15 }.Select(d => On("Shift", d, hour: 9))]));
        Assert.Equal(["Long trip 5"], Titles([.. Enumerable.Range(5, 20).Select(d => On("Long trip", d))]));
        Assert.Empty(Titles(new CalendarEvent { Title = "Call back", Date = Today.AddDays(4), Time = TimeSpan.FromHours(9), AtTimeOnly = true }));
    }

    [Fact]
    public void You_have_the_last_word()
    {
        Assert.Equal(["Tomorrow 1", "Piano 9"], Titles(On("Tomorrow", 1, true), On("Piano", 2), On("Piano", 9, true), On("Piano", 16), On("Exam", 12, false)));
        var shown = RunwayMath.Shown(RunwayMath.Dates([On("a", 3), On("b", 5), On("c", 90, true)], Today), 2);
        Assert.Equal(["a", "c"], shown.Select(d => d.Event.Title));
        Assert.Empty(RunwayMath.Shown(shown, -1));
    }

    [Fact]
    public void A_thing_of_several_days_is_counted_or_not_as_one()
    {
        CalendarEvent[] fair = [On("Fair", 3), On("fair ", 4), On("Fair", 5), On("Fair", 30)];
        Assert.Equal(3, RunwayMath.Whole(fair, fair[1]).Count);
        RunwayMath.Count(fair, fair[1], false, Today);
        Assert.Equal(["Fair 30"], Titles(fair));     // the next one is another
        RunwayMath.Count(fair, fair[2], true, Today);
        Assert.Contains("Fair 3", Titles(fair));
        CalendarEvent[] begun = [On("Trip", -1), On("Trip", 0), On("Trip", 1), On("Trip", 2)];
        RunwayMath.Count(begun, begun[3], true, Today);
        Assert.Equal(["Trip 2"], Titles(begun));
    }

    [Fact]
    public void Near_days_take_most_of_the_road()
    {
        Assert.Equal((0, 1), (RunwayMath.At(0, 100), RunwayMath.At(100, 100)));
        Assert.True(RunwayMath.At(20, 100) > 0.5);
        Assert.Equal(0, RunwayMath.At(3, 0));
        Assert.True(RunwayMath.Size(0) > RunwayMath.Size(1));
    }

    [Fact]
    public void Three_dates_close_together_are_a_crowd()
    {
        Assert.Equal([(9, 12, 3)], RunwayMath.Crowded([40, 12, 9, 11, 3]));
        Assert.Empty(RunwayMath.Crowded([1, 2, 6, 7]));
        Assert.Equal([(1, 1, 3), (20, 26, 3)], RunwayMath.Crowded([1, 1, 1, 20, 23, 26]));
    }

    [Fact]
    public void The_last_day_and_a_half_is_told_in_hours()
    {
        Assert.Equal("18", RunwayMath.Left(On("Exam", 1, hour: 9), 1, Today.AddHours(15)).Figure);
        Assert.Equal("1", RunwayMath.Left(On("Fair", 1), 1, Today.AddHours(15)).Figure);
        Assert.Equal("9", RunwayMath.Left(On("Exam", 9, hour: 9), 9, Today.AddHours(15)).Figure);
    }

    [Fact]
    public void What_you_put_first_is_first()
    {
        TaskItem[] tasks = [new() { Text = "done", Done = true, First = Today }, new() { Text = "a" }, new() { Text = "b", First = Today }, new() { Text = "c" }, new() { Text = "d", First = Today.AddHours(1) }];
        Assert.Equal(["d", "b", "a", "c", "done"], TaskLists.InOrder(tasks, t => t).Select(t => t.Text));
    }

    [Fact]
    public void A_new_copy_of_a_calendar_file_keeps_what_you_chose()
    {
        List<CalendarEvent> all = [new() { Uid = "x", Title = "Exam", Date = Today.AddDays(5), Countdown = false }];
        IcsImport.Merge(all, [new() { Uid = "x", Title = "Exam", Date = Today.AddDays(6) }]);
        Assert.False(Assert.Single(all).Countdown);
    }
}
