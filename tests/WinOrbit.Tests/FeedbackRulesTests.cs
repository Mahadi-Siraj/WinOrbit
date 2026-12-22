using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class FeedbackRulesTests
{
    [Fact]
    public void Old_settings_do_not_suddenly_light_the_screen()
    {
        var f = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}")!.Feedback;
        Assert.False(f.Glow || f.OnStart || f.OnWake || f.Checklist || f.Music);
        Assert.InRange(f.Strength, 10, 100);
    }

    [Fact]
    public void Green_is_for_full_charge_and_unplugging_at_full_is_quiet()
    {
        Assert.Equal(GlowCue.Charging, FeedbackRules.PowerSource(true, 63));
        Assert.Equal(GlowCue.Full, FeedbackRules.PowerSource(true, 100));
        Assert.Equal(GlowCue.Disconnected, FeedbackRules.PowerSource(false, 99));
        Assert.Null(FeedbackRules.PowerSource(false, 100));
        Assert.Null(FeedbackRules.PowerSource(false, null));
        Assert.Null(FeedbackRules.PowerSource(false, 255));
        Assert.Equal(GlowCue.Full, FeedbackRules.Charge(98, 100, true));
        Assert.Null(FeedbackRules.Charge(100, 100, true));
        Assert.Null(FeedbackRules.Charge(99, 100, false));
    }

    [Fact]
    public void Battery_warnings_require_a_valid_downward_crossing_while_unplugged()
    {
        Assert.Equal(GlowCue.Low, FeedbackRules.Charge(21, 20, false));
        Assert.Equal(GlowCue.Low, FeedbackRules.Charge(28, 18, false));
        Assert.Equal(GlowCue.Low, FeedbackRules.Charge(11, 9, false));
        Assert.Null(FeedbackRules.Charge(20, 19, false));
        Assert.Null(FeedbackRules.Charge(19, 20, false));
        Assert.Null(FeedbackRules.Charge(21, 20, true));
        Assert.Null(FeedbackRules.Charge(21, 20, null));
        Assert.Null(FeedbackRules.Charge(255, 20, false));
        Assert.Null(FeedbackRules.Charge(50, -1, false));
    }

    [Fact]
    public void Any_blocker_is_enough_to_suppress_a_glow()
    {
        Assert.True(FeedbackRules.CanShow(true, false, null, false, false, false, false));
        for (int i = 0; i < 7; i++)
            Assert.False(FeedbackRules.CanShow(i != 0, i == 1, i == 2 ? 0 : 1, i == 3, i == 4, i == 5, i == 6));
    }

    [Fact]
    public void Bursts_are_coalesced_but_low_battery_and_full_charge_can_interrupt_music()
    {
        var gate = new GlowLimiter();
        Assert.True(gate.Accept(GlowCue.Music, 0));
        Assert.True(gate.Accept(GlowCue.Low, 70));
        Assert.False(gate.Accept(GlowCue.Connected, 110));
        Assert.False(gate.Accept(GlowCue.Low, 130));
        Assert.True(gate.Accept(GlowCue.Connected, 2400));
        Assert.False(gate.Accept(GlowCue.Music, 5000));
        Assert.True(gate.Accept(GlowCue.Music, 8000));
        Assert.True(gate.Accept(GlowCue.Full, 8010));
    }

    [Fact]
    public void Daily_check_only_counts_active_task_widgets_without_inventing_deadlines()
    {
        var now = new DateTime(2026, 3, 31, 18, 0, 12);
        var s = new AppSettings { Widgets = [
            new() { Id = "tasks", Kind = "tasks" },
            new() { Id = "hidden", Kind = "tasks", Visible = false },
            new() { Id = "clock", Kind = "clock" }
        ] };
        var f = s.Feedback;
        var data = new UserData { Tasks = {
            ["tasks"] = [new() { Text = "Open" }, new() { Text = "Done", Done = true }, new() { Text = "  " }],
            ["hidden"] = [new() { Text = "Hidden" }],
            ["clock"] = [new() { Text = "Not a task widget" }],
            ["deleted"] = [new() { Text = "Old" }]
        } };
        f.Checklist = true;
        Assert.False(FeedbackRules.CheckDue(f, now, null));
        f.Glow = true;
        Assert.True(FeedbackRules.CheckDue(f, now, null));
        Assert.False(FeedbackRules.CheckDue(f, now, now.Date));
        Assert.False(FeedbackRules.CheckDue(f, now.AddMinutes(-1), null));
        Assert.True(FeedbackRules.CheckDue(f, now.AddMinutes(1), null));   // busy, locked or asleep at 18:00: still due
        Assert.True(FeedbackRules.CheckDue(f, now.Date.AddHours(23.9), null));
        Assert.False(FeedbackRules.CheckDue(f, now.Date.AddHours(23.9), now.Date));   // once a day
        Assert.False(FeedbackRules.CheckDue(f, now.Date.AddDays(1), null));   // yesterday's check is not replayed
        Assert.True(FeedbackRules.CheckDue(f, now.AddDays(1), now.Date));
        Assert.Equal(1, FeedbackRules.OpenTasks(s, data));
        s.Layout.WidgetsVisible = false;
        Assert.Equal(0, FeedbackRules.OpenTasks(s, data));
    }
}

public class DailyCheckTests
{
    [Fact]
    public void A_check_is_finished_only_when_it_was_shown_or_nothing_is_open()
    {
        var said = new List<string>();
        Assert.False(FeedbackRules.Check(2, text => { said.Add(text); return false; }));   // the island was busy: try again
        Assert.True(FeedbackRules.Check(1, text => { said.Add(text); return true; }));
        Assert.Equal(["2 tasks still open", "1 task still open"], said);
        Assert.True(FeedbackRules.Check(0, _ => throw new InvalidOperationException("nothing to say")));
    }

    [Fact]
    public void The_last_check_survives_a_restart_and_older_data_has_none()
    {
        var day = new DateTime(2026, 3, 31);
        var data = System.Text.Json.JsonSerializer.Deserialize<UserData>(System.Text.Json.JsonSerializer.Serialize(new UserData { CheckedOn = day }))!;
        Assert.Equal(day, data.CheckedOn);
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<UserData>("{}")!.CheckedOn);
    }
}

public class GreetingQueueTests
{
    [Fact]
    public void Start_and_wake_have_independent_defaults_and_single_line_unicode_text()
    {
        Assert.Equal("Good morning", FeedbackRules.Greeting(false, null, 9));
        Assert.Equal("Good afternoon", FeedbackRules.Greeting(false, "", 12));
        Assert.Equal("Good evening", FeedbackRules.Greeting(false, " ", 20));
        Assert.Equal("Welcome back", FeedbackRules.Greeting(true, "", 9));
        Assert.Equal("Hello Maya", FeedbackRules.Greeting(true, " Hello\n Maya ", 9));
        var text = new string('a', 47) + "🌅";
        Assert.Equal(text, FeedbackRules.Greeting(true, text + "b", 9));
    }

    [Fact]
    public void Wait_for_unlock_and_consume_resume_once_even_after_repeated_notifications()
    {
        var q = new GreetingQueue();
        Assert.Null(q.Take(0, false));
        Assert.True(q.Request(true, 100));
        Assert.Null(q.Take(1300, true));
        Assert.False(q.Request(true, 1500));
        Assert.True(q.Take(8000, false));
        Assert.Null(q.Take(9000, false));
        Assert.True(q.Request(true, 50000));
        Assert.Null(q.Take(660000, false));
        Assert.False(q.Pending);
    }

    [Fact]
    public void Startup_does_not_require_wake_and_disabling_cancels_the_pending_message()
    {
        var q = new GreetingQueue();
        q.Request(false, 0);
        Assert.False(q.Take(1200, false));
        q.Request(true, 5000);
        q.Clear();
        Assert.Null(q.Take(6500, false));
    }
}
