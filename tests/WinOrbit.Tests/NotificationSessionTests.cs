using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class NotificationSessionTests
{
    private static WinNote Note(uint id) => new(id, "app", "Messages", "First", "Body", DateTimeOffset.UnixEpoch);

    [Fact]
    public void Dismiss_keeps_new_changed_missing_and_reused_ids_out_of_the_batch()
    {
        var shown = Enumerable.Range(1, 6).Select(i => Note((uint)i)).ToArray();
        var current = new Dictionary<uint, WinNote>
        {
            [1] = Note(1), [2] = Note(2) with { Body = "Edited" },
            [3] = Note(3) with { At = DateTimeOffset.UtcNow }, [4] = Note(4) with { AppId = "other" },
            [5] = Note(5) with { Title = "Changed" }, [7] = Note(7)
        };
        var removed = new List<uint>();
        Assert.Equal(0, WinNotifications.DismissMatching(shown, id => current.GetValueOrDefault(id), removed.Add));
        Assert.Equal([1u], removed);
    }

    [Fact]
    public void One_confirmation_covers_every_listed_item_and_a_failure_keeps_the_others_working()
    {
        var removed = new List<uint>();
        var failed = WinNotifications.DismissMatching(Enumerable.Range(1, 95).Select(i => Note((uint)i)), Note,
            id => { if (id == 2) throw new UnauthorizedAccessException(); removed.Add(id); });
        Assert.Equal(1, failed);
        Assert.Equal(94, removed.Count);
        Assert.Equal(95u, removed.Last());
    }

    [Fact]
    public void Clearing_stops_when_notifications_are_switched_off_meanwhile()
    {
        var removed = new List<uint>();
        WinNotifications.DismissMatching(Enumerable.Range(1, 95).Select(i => Note((uint)i)), Note, removed.Add, () => removed.Count < 10);
        Assert.Equal(10, removed.Count);
    }

    [Fact]
    public void The_question_says_how_many_and_how_many_are_out_of_sight()
    {
        Assert.Equal("Clear all 95 notifications?", WinNotifications.ClearQuestion(95).Title);
        Assert.Contains("including 65 older ones not shown here", WinNotifications.ClearQuestion(95).Message);
        Assert.DoesNotContain("not shown", WinNotifications.ClearQuestion(30).Message);
        Assert.Equal("Clear 1 notification?", WinNotifications.ClearQuestion(1).Title);
    }
}
