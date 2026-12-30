using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class AppActivityParseTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private static ActivityUpdate? Parse(string json, out bool isActivity, out string error) => ActivityUpdate.Parse(json, Now, out isActivity, out error);

    [Fact]
    public void A_progress_update_reads_with_its_title_text_icon_and_colour()
    {
        var u = Parse("""{"activity":"backup","state":"running","title":"Backup","text":"Photos","icon":"cloud","color":"teal","progress":0.42}""", out var isActivity, out _);
        Assert.True(isActivity);
        Assert.NotNull(u);
        Assert.Equal(("backup", ActivityState.Running, "Backup", "Photos", "cloud", "teal"), (u!.Id, u.State, u.Title, u.Text, u.Icon, u.Tint));
        Assert.Equal(ActivityLook.Progress, u.Look);
        Assert.Equal(0.42, u.Progress, 3);
    }

    [Fact]
    public void Progress_can_be_a_fraction_or_a_percentage_and_is_kept_between_0_and_1()
    {
        Assert.Equal(0.5, Parse("""{"activity":"a","progress":50}""", out _, out _)!.Progress, 3);
        Assert.Equal(1, Parse("""{"activity":"a","progress":250}""", out _, out _)!.Progress);
        Assert.Equal(0, Parse("""{"activity":"a","progress":-3}""", out _, out _)!.Progress);
    }

    [Fact]
    public void Other_messages_are_not_activities()
    {
        Assert.Null(Parse("""{"title":"Backup done"}""", out var isActivity, out _));
        Assert.False(isActivity);
        Assert.Null(Parse("""{"agent":"claude","session":"1","state":"working"}""", out isActivity, out _));
        Assert.False(isActivity);
    }

    [Theory]
    [InlineData("""{"activity":""}""", "\"activity\"")]
    [InlineData("""{"activity":"a","state":"paused"}""", "\"state\"")]
    [InlineData("""{"activity":"a","seconds":100000}""", "\"seconds\"")]
    [InlineData("not json", "not valid JSON")]
    public void Bad_activities_are_refused_with_the_reason(string json, string reason)
    {
        Assert.Null(Parse(json, out _, out var error));
        Assert.Contains(reason, error);
    }

    [Fact]
    public void A_countdown_takes_unix_seconds_or_seconds_from_now_within_a_day()
    {
        var unix = (long)(Now.AddMinutes(5) - DateTime.UnixEpoch).TotalSeconds;
        var u = Parse($$"""{"activity":"pizza","until":{{unix}}}""", out _, out _)!;
        Assert.Equal((ActivityLook.Countdown, Now.AddMinutes(5)), (u.Look!.Value, u.Until));
        Assert.Equal(Now.AddSeconds(90), Parse("""{"activity":"tea","seconds":90}""", out _, out _)!.Until);
        // Milliseconds by mistake lands years ahead: refused instead of a countdown that never ends.
        Assert.Null(Parse($$"""{"activity":"pizza","until":{{unix * 1000}}}""", out _, out var error));
        Assert.Contains("24 hours", error);
        // A time already past counts down from zero.
        Assert.Equal(Now, Parse("""{"activity":"late","until":1000}""", out _, out _)!.Until);
    }

    [Fact]
    public void Text_is_cleaned_and_cut_and_unknown_icons_and_colours_fall_back()
    {
        var u = Parse("""{"activity":"a‮b","title":"Line\none","value":"312 / 740 files and more","icon":"https://x/y.png","color":"#ff0000"}""", out _, out _)!;
        Assert.Equal("ab", u.Id);
        Assert.Equal("Line one", u.Title);
        Assert.Equal(ActivityUpdate.MaxValue, u.Value.Length);
        Assert.EndsWith("…", u.Value);
        Assert.Equal(("info", "accent"), (u.Icon, u.Tint));
    }

    [Fact]
    public void Fields_left_out_stay_unknown_so_an_update_keeps_what_was_shown()
    {
        var u = Parse("""{"activity":"a"}""", out _, out _)!;
        Assert.Equal(ActivityState.Running, u.State);
        Assert.Null(u.Title);
        Assert.Null(u.Text);
        Assert.Null(u.Icon);
        Assert.Null(u.Look);
    }
}

public class ActivityBoardTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private static ActivityUpdate Run(string id, double? progress = null, string? title = null, ActivityState state = ActivityState.Running) =>
        new(id, state, title, null, null, null, progress is null ? null : ActivityLook.Progress, progress ?? 0, "", default);

    [Fact]
    public void Updates_change_the_same_activity_and_keep_what_they_leave_out()
    {
        var b = new ActivityBoard();
        Assert.Equal("ok", b.Apply("python", Run("backup", 0.1, "Backup"), Now));
        Assert.Equal("ok", b.Apply("python", Run("backup", 0.6), Now.AddSeconds(1)));
        var a = Assert.Single(b.Items);
        Assert.Equal(("Backup", 0.6), (a.Title, a.Progress));
        Assert.Equal("60%", a.Trailing(Now));
    }

    [Fact]
    public void A_program_cannot_change_another_programs_activity_with_the_same_name()
    {
        var b = new ActivityBoard();
        b.Apply("python", Run("backup", 0.1, "Backup"), Now);
        b.Apply("node", Run("backup", 0.9, "Fake"), Now);
        Assert.Equal(2, b.Items.Count);
        Assert.Equal(0.1, b.Items.Single(x => x.Sender == "python").Progress);
        b.Apply("node", Run("backup", state: ActivityState.Ended), Now);
        Assert.Equal("python", Assert.Single(b.Items).Sender);
    }

    [Fact]
    public void Each_program_gets_two_and_the_island_four()
    {
        var b = new ActivityBoard();
        Assert.Equal("ok", b.Apply("a", Run("1"), Now));
        Assert.Equal("ok", b.Apply("a", Run("2"), Now));
        Assert.StartsWith("busy", b.Apply("a", Run("3"), Now));
        Assert.Equal("ok", b.Apply("b", Run("1"), Now));
        Assert.Equal("ok", b.Apply("c", Run("1"), Now));
        Assert.StartsWith("busy", b.Apply("d", Run("1"), Now));
        Assert.Equal("ok", b.Apply("a", Run("1", 0.5), Now));   // updating one you have is always fine
    }

    [Fact]
    public void Done_leaves_with_a_note_and_ended_leaves_quietly()
    {
        var b = new ActivityBoard();
        var finished = new List<AppActivity>();
        b.Finished += finished.Add;
        b.Apply("a", Run("build", 0.5, "Build"), Now);
        b.Apply("a", Run("build", title: "Build passed", state: ActivityState.Done), Now);
        Assert.Empty(b.Items);
        Assert.Equal("Build passed", Assert.Single(finished).Title);
        b.Apply("a", Run("x", 0.5), Now);
        b.Apply("a", Run("x", state: ActivityState.Ended), Now);
        Assert.Empty(b.Items);
        Assert.Single(finished);
        // "done" for something never started still shows its note when it has a title.
        b.Apply("a", Run("quick", title: "Exported", state: ActivityState.Done), Now);
        Assert.Equal(2, finished.Count);
    }

    [Fact]
    public void Attention_is_announced_once_and_shown_first()
    {
        var b = new ActivityBoard();
        var asked = 0;
        b.NeedsYou += _ => asked++;
        b.Apply("a", Run("one"), Now);
        b.Apply("a", Run("two"), Now.AddSeconds(1));
        Assert.Equal("two", Shown(b)[0].Id);   // the newest first
        b.Apply("a", Run("one", state: ActivityState.Attention), Now.AddSeconds(2));
        b.Apply("a", Run("one", state: ActivityState.Attention), Now.AddSeconds(3));
        Assert.Equal(1, asked);
        Assert.Equal(new[] { "one", "two" }, Shown(b).Select(a => a.Id));
    }

    [Fact]
    public void An_activity_nobody_updates_for_ten_minutes_ends_by_itself()
    {
        var b = new ActivityBoard();
        b.Apply("a", Run("old"), Now);
        b.Apply("a", Run("new"), Now.AddMinutes(9));
        Assert.True(b.Prune(Now.AddMinutes(10.5)));
        Assert.Equal("new", Assert.Single(b.Items).Id);
        // A fresh start after the cap was full works once the stale one is gone.
        Assert.Equal("ok", b.Apply("a", Run("again"), Now.AddMinutes(10.6)));
    }

    [Fact]
    public void A_countdown_stays_until_it_has_run_out_and_a_second_one_starts_with_a_full_ring()
    {
        var b = new ActivityBoard();
        ActivityUpdate Count(int minutes, DateTime at) => Run("tea") with { Look = ActivityLook.Countdown, Until = at.AddMinutes(minutes) };
        b.Apply("a", Count(60, Now), Now);
        Assert.False(b.Prune(Now.AddMinutes(59)));
        b.Apply("a", Count(30, Now.AddMinutes(30)), Now.AddMinutes(30));                      // the same end, sent again
        Assert.Equal(0.5, Shown(b)[0].Ring(Now.AddMinutes(30)), 3);
        b.Apply("a", Count(5, Now.AddMinutes(59)), Now.AddMinutes(59));                       // the break after the work
        Assert.Equal(1, Shown(b)[0].Ring(Now.AddMinutes(59)), 3);
        Assert.False(b.Prune(Now.AddMinutes(64)));
        Assert.True(b.Prune(Now.AddMinutes(65)));
    }

    [Fact]
    public void A_countdown_reads_as_a_clock_and_its_ring_empties()
    {
        var a = new AppActivity { Sender = "a", Id = "tea", Started = Now, Look = ActivityLook.Countdown, Until = Now.AddMinutes(4) };
        Assert.Equal("4:00", a.Trailing(Now));
        Assert.Equal("1:00", a.Trailing(Now.AddMinutes(3)));
        Assert.Equal("0:00", a.Trailing(Now.AddMinutes(9)));
        Assert.Equal(0.5, a.Ring(Now.AddMinutes(2)), 3);
        Assert.Equal("1:02:05", AppActivity.Left(TimeSpan.FromSeconds(3725)));
        Assert.Equal("0:01", AppActivity.Left(TimeSpan.FromSeconds(0.2)));
    }

    [Fact]
    public void Activity_colours_read_as_text_on_light_glass()
    {
        foreach (var c in new[] { System.Windows.Media.Color.FromRgb(0x40, 0xC8, 0xE0), System.Windows.Media.Color.FromRgb(0xFF, 0xD6, 0x0A), System.Windows.Media.Color.FromRgb(0x0A, 0x84, 0xFF) })
            Assert.True(WinOrbit.Wallpaper.ColorMath.Contrast(WinOrbit.Island.IslandWindow.ReadableOnLight(c), System.Windows.Media.Colors.White) >= 4.5);
    }

    private static List<AppActivity> Shown(ActivityBoard b) => [.. ActivityBoard.Order(b.Items)];

    [Theory]
    [InlineData(ActivityState.Ended)]
    [InlineData(ActivityState.Done)]
    public void What_ran_out_is_told_also_when_the_update_changes_nothing(ActivityState state)
    {
        var b = new ActivityBoard();
        b.Apply("a", Run("tea") with { Look = ActivityLook.Countdown, Until = Now.AddMinutes(1) }, Now);
        var told = 0;
        b.Changed += () => told++;
        Assert.Equal("ok", b.Apply("a", Run("tea", state: state) with { Title = null }, Now.AddSeconds(95)));
        Assert.Equal((1, 0), (told, b.Items.Count));
    }

    [Fact]
    public void What_ran_out_is_told_also_when_the_answer_is_busy()
    {
        var b = new ActivityBoard();
        b.Apply("a", Run("tea") with { Look = ActivityLook.Countdown, Until = Now.AddMinutes(1) }, Now);
        for (var i = 0; i < ActivityBoard.PerSender; i++) b.Apply("b", Run("job" + i), Now);
        var told = 0;
        b.Changed += () => told++;
        Assert.StartsWith("busy", b.Apply("b", Run("more"), Now.AddSeconds(95)));
        Assert.Equal((1, ActivityBoard.PerSender), (told, b.Items.Count));
    }
}
