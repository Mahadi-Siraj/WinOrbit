using WinOrbit.Core;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>Reminders that stay until they are answered.</summary>
public class WaitingListTests
{
    private static readonly DateTime Three = new(2026, 12, 29, 15, 0, 0);
    private readonly List<WaitingItem> _kept = [];
    private int _saved, _changed;
    private WaitingList List { get { if (field is null) { field = new WaitingList(() => _kept, () => _saved++); field.Changed += () => _changed++; } return field; } }

    private static WaitingItem Water(DateTime came, int had = 2) => new() { Kind = WaitKind.Water, At = came, Came = came, Count = had };
    private static WaitingItem Event(string id, DateTime at, WaitKind kind = WaitKind.Event) => new() { Kind = kind, About = id, Title = id, At = at, Came = at };
    private static WaitingItem Timer(DateTime at, string how = "Focus") => new() { Kind = WaitKind.Timer, About = how, At = at, Came = at };

    private static WaitWorld World(DateTime now, int glasses = 2, bool water = true, bool events = true, string? running = null, string? timer = null, params CalendarEvent[] calendar) =>
        new(now, events, id => calendar.FirstOrDefault(e => e.Id == id), water, glasses, 8, true, running, timer);
    private static CalendarEvent In(string id, DateTime at, bool reminder = false) => new() { Id = id, Title = id, Date = at.Date, Time = at.TimeOfDay, AtTimeOnly = reminder };

    private string[] Order(DateTime now) => [.. WaitingList.Ordered(_kept, now).Select(i => i.About.Length > 0 ? i.About : i.Kind.ToString())];

    [Fact]
    public void Two_at_once_both_wait_and_answering_one_leaves_the_other()
    {
        var water = Water(Three);
        var dentist = Event("Dentist", Three);
        List.Put(water); List.Put(dentist);
        Assert.Equal(["Dentist", "Water"], Order(Three));
        List.Answer(dentist);
        Assert.Same(water, Assert.Single(_kept));
        List.Answer(dentist);   // twice does nothing
        Assert.Equal((3, 3), (_saved, _changed));
    }

    [Fact]
    public void The_most_urgent_comes_first()
    {
        List.Put(Water(Three.AddMinutes(-30)));
        List.Put(Event("Soon", Three.AddMinutes(9)));
        List.Put(Timer(Three.AddMinutes(-1)));
        List.Put(Event("Train", Three.AddMinutes(20), WaitKind.Leave));
        List.Put(Event("Class", Three));
        Assert.Equal(["Class", "Train", "Focus", "Soon", "Water"], Order(Three));
        Assert.Equal(["Class", "Soon", "Train", "Focus", "Water"], Order(Three.AddMinutes(9)));   // what was soon is now
    }

    [Fact]
    public void Three_kinds_can_be_answered_in_any_order()
    {
        int[][] orders = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
        foreach (var order in orders)
        {
            _kept.Clear();
            WaitingItem[] all = [Water(Three), Event("Class", Three), Timer(Three)];
            foreach (var item in all) List.Put(item);
            for (var i = 0; i < 3; i++)
            {
                List.Answer(all[order[i]]);
                Assert.Equal(2 - i, _kept.Count);
                Assert.DoesNotContain(all[order[i]], _kept);
            }
        }
    }

    [Fact]
    public void The_same_thing_waits_once_and_two_events_stay_two()
    {
        List.Put(Water(Three)); List.Put(Water(Three.AddHours(1)));
        Assert.Equal(Three.AddHours(1), Assert.Single(_kept).Came);   // the later one took its place
        List.Put(Event("Class", Three)); List.Put(Event("Dentist", Three));
        List.Put(Event("Train", Three.AddMinutes(20), WaitKind.Leave)); List.Put(Event("Train", Three.AddMinutes(20)));
        Assert.Equal(4, _kept.Count);
    }

    [Fact]
    public void Water_goes_with_a_glass_logged_anywhere_the_goal_the_switch_or_a_new_day()
    {
        var item = Water(Three);
        Assert.False(WaitingList.Over(item, World(Three.AddHours(5))));                 // no time limit
        Assert.True(WaitingList.Over(item, World(Three.AddMinutes(1), glasses: 3)));
        Assert.True(WaitingList.Over(Water(Three, had: 8), World(Three, glasses: 8)));
        Assert.True(WaitingList.Over(item, World(Three, water: false)));
        Assert.False(WaitingList.Over(item, World(Three.Date.AddDays(1).AddSeconds(-1))));
        Assert.True(WaitingList.Over(item, World(Three.Date.AddDays(1))));              // midnight
    }

    [Fact]
    public void An_event_goes_when_it_is_over_and_a_reminder_stays_past_midnight()
    {
        var late = Three.Date.AddHours(23.5);
        CalendarEvent party = In("Party", late), call = In("Call", late, reminder: true);
        Assert.False(WaitingList.Over(Event("Party", late), World(late.AddMinutes(59), calendar: party)));
        Assert.True(WaitingList.Over(Event("Party", late), World(late.AddMinutes(60), calendar: party)));
        Assert.False(WaitingList.Over(Event("Call", late, WaitKind.Reminder), World(late.AddDays(2), calendar: call)));
        Assert.True(WaitingList.Over(Event("Call", late, WaitKind.Reminder), World(late)));                                  // deleted
        Assert.True(WaitingList.Over(Event("Party", late), World(late, calendar: In("Party", late.AddHours(1)))));          // moved
        Assert.True(WaitingList.Over(Event("Party", late), World(late, events: false, calendar: party)));
        Assert.False(WaitingList.Over(Timer(late), World(late.AddDays(1))));
    }

    [Fact]
    public void What_expired_while_you_were_away_is_gone_and_the_rest_waits()
    {
        List.Put(Event("Class", Three)); List.Put(Water(Three)); List.Put(Event("Call", Three, WaitKind.Reminder));
        List.Tidy(World(Three.AddHours(2), calendar: [In("Class", Three), In("Call", Three, true)]));
        Assert.Equal(["Call", "Water"], Order(Three.AddHours(2)));
        var before = _changed;
        List.Tidy(World(Three.AddHours(2), calendar: [In("Class", Three), In("Call", Three, true)]));
        Assert.Equal(before, _changed);   // nothing to say, nothing to save
    }

    [Fact]
    public void A_tracked_activity_that_runs_again_needs_no_answer()
    {
        var item = new WaitingItem { Kind = WaitKind.Day, About = "study", At = Three, Came = Three };
        Assert.False(WaitingList.Over(item, World(Three, running: "sport")));
        Assert.True(WaitingList.Over(item, World(Three, running: "study")));
    }

    [Fact]
    public void Nothing_shows_while_the_island_is_busy_locked_in_a_game_or_held_back_and_all_of_it_afterwards()
    {
        List.Put(Water(Three)); List.Put(Event("Class", Three));
        HashSet<int> told = [];
        Assert.Equal((WaitingList.Show.Nothing, null), WaitingList.Next(_kept, told, Three, free: false, back: false));
        // Back after being away: one summary.
        Assert.Equal(WaitingList.Show.Summary, WaitingList.Next(_kept, told, Three, free: true, back: true).What);
        // Here all along: one after another, each once.
        var (what, first) = WaitingList.Next(_kept, told, Three, free: true, back: false);
        Assert.Equal((WaitingList.Show.Card, "Class"), (what, first!.About));
        told.Add(first.Stamp);
        Assert.Equal(WaitKind.Water, WaitingList.Next(_kept, told, Three, true, back: true).Item!.Kind);
        Assert.Equal(WaitingList.Show.Card, WaitingList.Next(_kept, told, Three, true, back: true).What);   // a single one is its own card
        told.Add(_kept[0].Stamp);
        Assert.Equal(WaitingList.Show.Nothing, WaitingList.Next(_kept, told, Three, true, false).What);
        List.Put(Water(Three.AddHours(1)));   // a later one is news again
        Assert.Equal(WaitingList.Show.Card, WaitingList.Next(_kept, told, Three, true, false).What);
    }

    [Fact]
    public void An_event_or_reminder_that_passed_while_the_PC_slept_is_found()
    {
        Assert.True(WaitingList.Missed(In("Class", Three), Three.AddMinutes(-30), Three.AddMinutes(40)));
        Assert.False(WaitingList.Missed(In("Class", Three), Three.AddMinutes(-30), Three.AddMinutes(60)));   // over
        Assert.False(WaitingList.Missed(In("Class", Three), Three, Three.AddMinutes(10)));                   // looked at in its minute
        Assert.True(WaitingList.Missed(In("Call", Three, true), Three.AddMinutes(-30), Three.AddDays(2)));
        Assert.False(WaitingList.Missed(In("Call", Three, true), Three.AddMinutes(-30), Three.AddDays(8)));
        Assert.False(WaitingList.Missed(new CalendarEvent { Date = Three.Date }, Three.AddDays(-1), Three)); // all day
    }

    [Fact]
    public void What_waits_survives_a_restart()
    {
        List.Put(Event("Class", Three)); List.Put(Water(Three));
        var again = System.Text.Json.JsonSerializer.Deserialize<List<WaitingItem>>(System.Text.Json.JsonSerializer.Serialize(_kept))!;
        var list = new WaitingList(() => again, () => { });
        Assert.Equal([(WaitKind.Event, "Class", Three), (WaitKind.Water, "", Three)], again.Select(i => (i.Kind, i.About, i.At)));
        Assert.Equal(2, list.Items.Select(i => i.Stamp).Distinct().Count());
        list.Put(Timer(Three));
        Assert.Equal(3, again.Select(i => i.Stamp).Distinct().Count());
    }

    [Fact]
    public void An_ended_timer_needs_no_answer_once_the_next_one_runs()
    {
        Assert.False(WaitingList.Over(Timer(Three), World(Three, timer: "Tea")));
        Assert.True(WaitingList.Over(Timer(Three), World(Three, timer: "Focus")));
    }

    [Fact]
    public void Switched_off_nothing_waits()
    {
        List.Put(Water(Three)); List.Put(Timer(Three));
        List.Clear(); List.Clear();
        Assert.Empty(_kept);
        Assert.Equal(3, _changed);
    }

    [Theory]
    [InlineData(-10, "Dentist", "In 10 minutes · 3:00 PM")]
    [InlineData(-1, "Dentist", "In a minute · 3:00 PM")]
    [InlineData(1, "Dentist", "Now · 3:00 PM")]
    [InlineData(12, "Dentist", "Started at 3:00 PM")]
    public void An_event_says_whether_it_has_begun(int minutes, string title, string detail) =>
        Assert.Equal((title, detail), WaitingList.Words(Event("Dentist", Three), Three.AddMinutes(minutes), false, 0, 8));

    [Fact]
    public void Every_kind_says_what_it_is_about_and_when()
    {
        (string, string) Say(WaitingItem item, double minutes, bool h24 = false) => WaitingList.Words(item, Three.AddMinutes(minutes), h24, 2, 8);
        Assert.Equal(("Time to leave", "Train · 3:00 PM"), Say(Event("Train", Three, WaitKind.Leave), -20));
        Assert.Equal(("Train", "Started at 15:00"), Say(Event("Train", Three, WaitKind.Leave), 5, true));     // too late to leave in time
        Assert.Equal(("Call", "Reminder · 3:00 PM"), Say(Event("Call", Three, WaitKind.Reminder), 30));
        Assert.EndsWith(", 3:00 PM", Say(Event("Call", Three, WaitKind.Reminder), 24 * 60).Item2);             // another day: which one
        Assert.Equal(("Time for some water", "2 of 8 glasses today"), Say(Water(Three), 90));
        var tea = Timer(Three, "Tea"); (tea.Title, tea.Detail) = ("Tea", "10 min finished");
        Assert.Equal(("Tea", "10 min finished"), Say(tea, 1));
        Assert.Equal(("Tea", "3:00 PM · 10 min finished"), Say(tea, 30));
        Assert.Equal(("Study ended 2 PM", "The PC was asleep"), Say(new() { Kind = WaitKind.Day, Title = "Study ended 2 PM", Detail = "The PC was asleep", At = Three }, 90));
    }
}
