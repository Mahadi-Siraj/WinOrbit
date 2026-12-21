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
    public void A_failure_keeps_other_rows_working_and_dismissal_stops_at_the_visible_limit()
    {
        var removed = new List<uint>();
        var failed = WinNotifications.DismissMatching(Enumerable.Range(1, 35).Select(i => Note((uint)i)), Note,
            id => { if (id == 2) throw new UnauthorizedAccessException(); removed.Add(id); });
        Assert.Equal(1, failed);
        Assert.Equal(29, removed.Count);
        Assert.Equal(30u, removed.Last());
    }
}
