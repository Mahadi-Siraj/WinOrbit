using WinOrbit.Island;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

public class IslandRestTests
{
    private static readonly DateTime Start = new(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Quiet_holds_cards_and_says_at_the_end_what_there_was()
    {
        var now = Start;
        var rest = new IslandRest(() => now);
        var told = new List<string>();
        rest.Over += (line, _) => told.Add(line);
        Assert.False(rest.Holds("notification"));
        rest.KeepQuiet(now.AddHours(1));
        Assert.Equal(TimeSpan.FromHours(1), rest.Next);
        Assert.True(rest.Holds("notification"));
        Assert.True(rest.Holds("notification", count: false));   // the second screen's island
        Assert.True(rest.Holds("notification"));
        Assert.True(rest.Holds("download"));
        Assert.False(rest.Misses("reminder"));   // a reminder still shows
        now = now.AddMinutes(59);
        rest.Check();
        Assert.True(rest.Quiet);
        Assert.Empty(told);
        now = now.AddMinutes(1);
        rest.Check();
        Assert.False(rest.Quiet);
        Assert.Null(rest.Next);
        Assert.Equal(["2 notifications · 1 download"], told);
        rest.KeepQuiet(now.AddHours(1));
        rest.EndQuiet();
        Assert.Equal("", told[^1]);   // the count began again
        rest.EndQuiet();
        Assert.Equal(2, told.Count);
    }

    [Fact]
    public void Only_the_end_of_quiet_says_that_quiet_is_over()
    {
        var now = Start;
        var rest = new IslandRest(() => now);
        var told = new List<bool>();
        rest.Over += (_, quiet) => told.Add(quiet);
        rest.StepAway(now.AddHours(1));
        rest.ComeBack();
        rest.KeepQuiet(now.AddHours(1));
        rest.EndQuiet();
        Assert.Equal([false, true], told);
    }

    [Fact]
    public void Hidden_counts_reminders_too_and_the_last_to_end_tells()
    {
        var now = Start;
        var rest = new IslandRest(() => now);
        var told = new List<string>();
        rest.Over += (line, _) => told.Add(line);
        rest.StepAway(now.AddHours(1));
        rest.KeepQuiet(now.AddHours(2));
        Assert.True(rest.Away && rest.Quiet);
        Assert.True(rest.Misses("reminder"));
        rest.ComeBack();
        Assert.False(rest.Away);
        Assert.Equal([""], told);
        now = now.AddHours(5);   // the PC slept through it
        Assert.Equal(TimeSpan.Zero, rest.Next);
        rest.Check();
        Assert.Equal("1 reminder", told[^1]);
    }

    [Fact]
    public void A_call_keeps_it_quiet_until_the_microphone_has_been_free_a_moment()
    {
        var now = Start;
        var rest = new IslandRest(() => now);
        var told = new List<string>();
        rest.Over += (line, _) => told.Add(line);
        rest.Call(false);
        Assert.False(rest.Quiet);
        rest.Call(true);
        Assert.True(rest.Quiet && rest.Holds("notification"));
        Assert.Null(rest.QuietUntil);   // nobody knows when a call ends
        Assert.Null(rest.Next);
        now = now.AddHours(30);
        rest.Check();
        Assert.True(rest.Quiet);
        rest.Call(false);   // push-to-talk
        Assert.Equal(IslandRest.CallTail, rest.Next);
        now = now.AddSeconds(3);
        rest.Check();
        Assert.True(rest.Quiet);
        rest.Call(true);
        now = now.AddSeconds(20);
        rest.Check();
        Assert.True(rest.Quiet && rest.Holds("download"));
        rest.Call(false);
        now += IslandRest.CallTail;
        rest.Check();
        Assert.False(rest.Quiet);
        Assert.Null(rest.Next);
        Assert.Equal(["1 notification · 1 download"], told);
    }

    [Fact]
    public void A_call_with_nothing_to_tell_ends_in_silence_and_does_not_end_your_own_quiet()
    {
        var now = Start;
        var rest = new IslandRest(() => now);
        var told = new List<string>();
        rest.Over += (line, _) => told.Add(line);
        rest.Call(true);
        rest.Call(false);
        now += IslandRest.CallTail;
        rest.Check();
        Assert.Empty(told);
        rest.KeepQuiet(now.AddHours(1));
        rest.Call(true);
        rest.Holds("song");
        rest.Call(false);
        now += IslandRest.CallTail;
        rest.Check();
        Assert.True(rest.Quiet);
        Assert.Empty(told);
        rest.Call(true);
        rest.EndQuiet();
        Assert.True(rest.Quiet);   // the call still has it
        Assert.Equal([""], told);
        rest.Call(false);
        now += IslandRest.CallTail;
        rest.Check();
        Assert.Equal("1 song", told[^1]);
    }

    [Fact]
    public void No_rest_is_longer_than_a_day()
    {
        var rest = new IslandRest(() => Start);
        rest.StepAway(Start.AddDays(9));
        Assert.Equal(IslandRest.Longest, rest.Next);
    }

    [Fact]
    public void The_summary_names_the_three_commonest()
    {
        Assert.Equal("", IslandRest.Summary([]));
        Assert.Equal("1 note about this PC", IslandRest.Summary([("upkeep", 1)]));
        Assert.Equal("2 notes about this PC", IslandRest.Summary([("upkeep", 2)]));
        Assert.Equal("4 notifications · 3 downloads · 2 connections · 2 more", IslandRest.Summary([("update", 1), ("download", 3), ("notification", 4), ("connection", 2), ("reminder", 1)]));
    }

    [Theory]
    [InlineData(1, 0, 10)]
    [InlineData(5, 0, 10)]
    [InlineData(5, 1, 11)]
    [InlineData(6, 30, 11)]
    [InlineData(22, 0, 11)]
    public void Morning_is_seven_and_never_just_a_moment_away(int hour, int minute, int day) =>
        Assert.Equal(new DateTime(2026, 3, day, 7, 0, 0), IslandRest.Morning(new DateTime(2026, 3, 10, hour, minute, 0)));

    [Theory]
    [InlineData("quiet 2h", false, "2026-03-10 17:30")]
    [InlineData("Quiet for an hour", false, "2026-03-10 16:30")]
    [InlineData("be quiet for half an hour", false, "2026-03-10 16:00")]
    [InlineData("quiet 45", false, "2026-03-10 16:15")]
    [InlineData("quiet until 6pm", false, "2026-03-10 18:00")]
    [InlineData("quiet until 6", false, "2026-03-10 18:00")]
    [InlineData("quiet until tomorrow", false, "2026-03-11 07:00")]
    [InlineData("quiet till tomorrow 9am", false, "2026-03-11 09:00")]
    [InlineData("hide island 30 min", true, "2026-03-10 16:00")]
    [InlineData("hide the dynamic island until 15:45", true, "2026-03-10 15:45")]
    public void Understands_how_long(string typed, bool hide, string until) =>
        Assert.Equal(new RestCommand.Command(hide, DateTime.ParseExact(until, "yyyy-MM-dd HH:mm", null)), RestCommand.Parse(typed, new DateTime(2026, 3, 10, 15, 30, 0)));

    [Theory]
    [InlineData("quiet")]
    [InlineData("quiet place 2")]
    [InlineData("a quiet place")]
    [InlineData("quiet 0")]
    [InlineData("quiet 30h")]
    [InlineData("quiet until friday")]
    [InlineData("hide widgets 2h")]
    [InlineData("hide island")]
    [InlineData("quiet 99999999999999999999h")]
    public void Leaves_other_words_alone(string typed) => Assert.Null(RestCommand.Parse(typed, new DateTime(2026, 3, 10, 15, 30, 0)));

    [Fact]
    public void Says_when_it_ends()
    {
        var now = new DateTime(2026, 3, 10, 15, 30, 0);
        Assert.Equal("16:30", IslandRest.Said(now.AddHours(1), now, true));
        Assert.Equal("7 AM tomorrow", IslandRest.Said(IslandRest.Morning(now), now, false));
    }
}
