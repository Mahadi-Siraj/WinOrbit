using System.Text.Json.Serialization;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>What a reminder is about. The number is what is saved.</summary>
public enum WaitKind { Leave = 0, Event = 1, Reminder = 2, Prayer = 3, Timer = 4, Day = 5, Water = 6 }

/// <summary>One reminder nobody has answered yet.</summary>
public sealed class WaitingItem
{
    public WaitKind Kind { get; set; }
    /// <summary>What it is about: the event's id, the tracker's kind, or how a timer ended. Together with the kind it is one thing, and one thing waits once.</summary>
    public string About { get; set; } = "";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    /// <summary>The moment it speaks of, local time: the event's start, or when the timer ended.</summary>
    public DateTime At { get; set => field = DateTime.SpecifyKind(value, DateTimeKind.Unspecified); }
    /// <summary>When it stops mattering by itself (a prayer: when the next one begins); null for never.</summary>
    public DateTime? Until { get; set => field = value is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Unspecified) : null; }
    /// <summary>Water: the glasses there were when it came.</summary>
    public int Count { get; set; }
    /// <summary>When it came, local time.</summary>
    public DateTime Came { get; set => field = DateTime.SpecifyKind(value, DateTimeKind.Unspecified); }

    /// <summary>Another number for every time something comes, so that each island knows what it has shown.</summary>
    [JsonIgnore] internal int Stamp { get; set; }
    /// <summary>It had its light and its sound, on whichever screen showed it first.</summary>
    [JsonIgnore] internal bool Announced { get; set; }

    internal bool Same(WaitingItem other) => Kind.Thing() == other.Kind.Thing() && About == other.About;
}

/// <summary>How things are now, for deciding whether a reminder still matters.</summary>
internal readonly record struct WaitWorld(DateTime Now, bool Events, Func<string, CalendarEvent?> Event, bool Water, int Glasses, int Goal, bool Prayers, string? Day, string? Timer);

/// <summary>
/// The reminders that stay until they are answered, one list for all kinds and every screen. It does nothing by itself:
/// no timer runs for it. It is looked through on the minute, when something is added and when something is answered.
/// </summary>
internal sealed class WaitingList(Func<List<WaitingItem>> kept, Action save)
{
    /// <summary>An event has no end in the calendar, so an hour after its start it counts as over.</summary>
    internal static readonly TimeSpan EventLength = TimeSpan.FromHours(1);
    private int _stamps;

    /// <summary>Something came, was answered, or no longer matters. UI thread.</summary>
    internal event Action? Changed;

    internal IReadOnlyList<WaitingItem> Items
    {
        get
        {
            var all = kept();
            foreach (var item in all) if (item.Stamp == 0) item.Stamp = ++_stamps;   // read from the file: it has no number yet
            return all;
        }
    }

    /// <summary>A reminder came. The same thing again takes the place of the older one.</summary>
    internal void Put(WaitingItem item)
    {
        kept().RemoveAll(item.Same);
        item.Stamp = ++_stamps;
        kept().Add(item);
        save();
        Changed?.Invoke();
    }

    /// <summary>Answered: this one goes, the others stay.</summary>
    internal void Answer(WaitingItem item)
    {
        if (kept().RemoveAll(k => k.Stamp == item.Stamp) == 0) return;
        save();
        Changed?.Invoke();
    }

    /// <summary>Drop what no longer matters.</summary>
    internal void Tidy(WaitWorld world)
    {
        if (kept().RemoveAll(k => Over(k, world)) == 0) return;
        save();
        Changed?.Invoke();
    }

    /// <summary>The switch went off: nothing waits any more.</summary>
    internal void Clear()
    {
        if (kept().Count == 0) return;
        kept().Clear();
        save();
        Changed?.Invoke();
    }

    internal static bool Over(WaitingItem item, WaitWorld w) => item.Until <= w.Now || item.Kind switch
    {
        WaitKind.Leave or WaitKind.Event => !w.Events || w.Event(item.About)?.Start != item.At || w.Now >= item.At + EventLength,
        WaitKind.Reminder => !w.Events || w.Event(item.About)?.Start != item.At,   // taken out of the calendar, or moved to another time
        WaitKind.Water => !w.Water || w.Glasses != item.Count || w.Glasses >= w.Goal || item.Came.Date != w.Now.Date,
        WaitKind.Prayer => !w.Prayers,
        WaitKind.Day => w.Day == item.About,          // it goes on already
        WaitKind.Timer => w.Timer == item.About,      // the next one runs
        _ => false
    };

    /// <summary>
    /// 0 for what has to be done now (leave, an event or a reminder whose time has come, a prayer), then what ended, then
    /// what starts soon, then water.
    /// </summary>
    internal static int Rank(WaitingItem item, DateTime now) => item.Kind switch
    {
        WaitKind.Leave or WaitKind.Prayer => 0,
        WaitKind.Event or WaitKind.Reminder => item.At <= now.AddMinutes(1) ? 0 : 2,
        WaitKind.Timer or WaitKind.Day => 1,
        _ => 3
    };

    /// <summary>Most urgent first, and among equals the one whose moment came first.</summary>
    internal static List<WaitingItem> Ordered(IEnumerable<WaitingItem> items, DateTime now) => [.. items.OrderBy(i => Rank(i, now)).ThenBy(i => i.At).ThenBy(i => i.Stamp)];

    internal enum Show { Nothing, Card, Summary }

    /// <summary>
    /// What an island shows now of the ones it has not shown to anybody yet. One at a time; but after you were away several
    /// come together as one card, not as a row of them.
    /// </summary>
    internal static (Show What, WaitingItem? Item) Next(IReadOnlyList<WaitingItem> items, IReadOnlySet<int> told, DateTime now, bool free, bool back)
    {
        if (!free) return (Show.Nothing, null);
        var untold = Ordered(items.Where(i => !told.Contains(i.Stamp)), now);
        return untold.Count == 0 ? (Show.Nothing, null) : (back && untold.Count > 1 ? Show.Summary : Show.Card, untold[0]);
    }

    /// <summary>
    /// What it says now: an event that is still to come, one that has begun, and an ending with the time it was at once
    /// that is more than a few minutes ago.
    /// </summary>
    internal static (string Title, string Detail) Words(WaitingItem item, DateTime now, bool h24, int glasses, int goal)
    {
        var at = Fmt.Exact(item.At, h24);
        if (item.At.Date != now.Date) at = $"{Fmt.On(item.At, "ddd d MMM")}, {at}";
        var minutes = (int)Math.Ceiling((item.At - now).TotalMinutes - 0.05);
        return item.Kind switch
        {
            WaitKind.Leave when now < item.At => (Lang.T("Time to leave"), $"{item.Title} · {at}"),
            WaitKind.Leave or WaitKind.Event => (item.Title,
                minutes >= 2 ? Lang.F($"In {minutes} minutes · {at}") : now < item.At ? Lang.F($"In a minute · {at}")
                : now - item.At < TimeSpan.FromMinutes(2) ? Lang.F($"Now · {at}") : Lang.F($"Started at {at}")),
            WaitKind.Reminder => (item.Title, Lang.F($"Reminder · {at}")),
            WaitKind.Water => (Lang.T("Time for some water"), Lang.F($"{glasses} of {goal} glasses today")),
            WaitKind.Prayer => (item.Title, at),
            WaitKind.Day => (item.Title, item.Detail),   // its title has the time
            _ => (item.Title, now - item.At < TimeSpan.FromMinutes(5) ? item.Detail : $"{at} · {item.Detail}")
        };
    }

    /// <summary>
    /// An event or reminder whose moment passed while nobody ran the clock: the PC slept or WinOrbit was closed since
    /// <paramref name="looked"/>. An event that is over by now isn't one; a reminder is, for a week.
    /// </summary>
    internal static bool Missed(CalendarEvent e, DateTime looked, DateTime now) =>
        e.Start is { } start && start > looked && start <= now && now - start < (e.AtTimeOnly ? TimeSpan.FromDays(7) : EventLength);
}

internal static class WaitKinds
{
    /// <summary>Time to leave for an event and its start are one thing.</summary>
    internal static WaitKind Thing(this WaitKind kind) => kind == WaitKind.Leave ? WaitKind.Event : kind;
}
