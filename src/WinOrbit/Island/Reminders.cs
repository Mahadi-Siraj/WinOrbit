using WinOrbit.Core;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// Hands everything that asks you something to the one <see cref="WaitingList"/>: water, events, time to leave, prayers,
/// timers that ended and tracked time that ended while the PC slept. The islands show what is on it
/// (IslandWindow.Waiting.cs). It has no timer of its own: the islands' clocks call <see cref="Look"/> on the minute.
/// </summary>
internal sealed class Reminders
{
    private readonly Dictionary<(string, string), (DateTime, DateTime)> _left = [];

    /// <summary>"Keep reminders until I answer". Off: cards come and go as they always did.</summary>
    internal static bool Keep => Hub.Settings.Island is { Enabled: true, KeepReminders: true };
    private static UserData Data => Hub.Store.Data;

    internal WaitingList List { get; } = new(() => Data.Waiting, () => Hub.Store.SaveData());

    internal Reminders(System.Windows.Threading.Dispatcher ui)
    {
        Hub.Day.Thirsty += () => { if (Keep) Put(new() { Kind = WaitKind.Water, At = DateTime.Now, Count = Hub.Day.Sips(DateTime.Now).Count }); };
        Hub.Day.EndedAway += (span, longest) =>
        {
            if (!Keep) return;
            var (title, detail) = IslandWindow.DayEndedText(span.Kind, span.End.ToLocalTime(), longest);
            Put(new() { Kind = WaitKind.Day, About = span.Kind, Title = title, Detail = detail, At = DateTime.Now });
        };
        Hub.Timers.Completed += mode =>
        {
            if (!Keep || Hub.Island.Windows.Any(w => w.ShowingTimer)) return;   // you are looking at it
            var (title, detail) = IslandWindow.TimerDoneText(mode, Hub.Timers.Total, Hub.Timers.BreakMinutes, Hub.Timers.MinutesToday, Hub.Timers.Label);
            Put(new() { Kind = WaitKind.Timer, About = TimerId(mode, Hub.Timers.Label), Title = title, Detail = detail, At = Hub.Timers.Ended });
        };
        // The next one runs: what the last one's end asked is answered.
        Hub.Timers.Changed += () => { if (Hub.Timers.Running && List.Items.Any(i => i.Kind == WaitKind.Timer)) Tidy(); };
        // A glass, a deleted event, a kind that goes on, another goal: seen at once, not on the next minute.
        Hub.Day.Changed += Tidy;
        Hub.Store.DataChanged += () => { if (ui.CheckAccess()) Tidy(); else ui.BeginInvoke(Tidy); };
    }

    /// <summary>A break and a focus block take turns, so the later one is all that matters. Countdowns go by their names.</summary>
    internal static string TimerId(TimerMode mode, string? label) => mode == TimerMode.Countdown ? "countdown " + label : "focus";

    private void Put(WaitingItem item) { item.Came = DateTime.Now; List.Put(item); }

    internal void Tidy() { if (List.Items.Count > 0) List.Tidy(World(DateTime.Now)); }

    private static WaitWorld World(DateTime now)
    {
        var timers = Hub.Timers;
        return new(now, Hub.Settings.Island.EventReminders, id => Data.Events.FirstOrDefault(e => e.Id == id),
            Hub.Settings.Day is { Water: true, WaterEvery: > 0 }, Hub.Day.Sips(now).Count, Hub.Day.WaterGoal,
            Hub.Settings.Prayer.Remind && AddOns.IsOn(AddOns.Prayer), Hub.Day.Run?.Kind, timers.Running ? TimerId(timers.Mode, timers.Label) : null);
    }

    /// <summary>The switch, or the island, went on or off.</summary>
    internal void Apply()
    {
        if (Keep) { Tidy(); return; }
        if (Hub.Settings.Island.KeepReminders) return;   // only the island is off, by hand or by a profile: what waits stays
        List.Clear();
        Data.RemindersLooked = null;
    }

    /// <summary>On the minute, and when the screen is back: what the calendar has now, and what passed while the PC slept.</summary>
    internal void Look(DateTime now)
    {
        if (!Keep) return;
        var looked = Data.RemindersLooked is { } l && l < now ? l : now;
        Data.RemindersLooked = now;   // written with the next thing that is saved
        foreach (var old in Data.RemindersSaid.Where(s => s.Value < now.AddDays(-1)).Select(s => s.Key).ToList()) Data.RemindersSaid.Remove(old);
        if (Hub.Settings.Island.EventReminders)
            foreach (var e in Data.Events.ToList())
            {
                var due = IslandWindow.ReminderDue(e, now);
                var missed = due is null && WaitingList.Missed(e, looked, now);
                if (due is null && !missed || !New(Data.RemindersSaid, _left, e, due ?? "now", DateTime.UtcNow, TimeZoneInfo.Local)) continue;
                Put(new() { Kind = due == "leave" ? WaitKind.Leave : e.AtTimeOnly ? WaitKind.Reminder : WaitKind.Event, About = e.Id, Title = e.Title, At = e.Start!.Value });
            }
        if (Hub.Settings.Prayer.Remind && AddOns.IsOn(AddOns.Prayer) && Prayers.Around(now) is ({ } last, var next) && PrayerDue(last.At, looked, now)
            && Data.RemindersSaid.TryAdd($"prayer {last.At:s}", last.At))
            Put(new() { Kind = WaitKind.Prayer, Title = PrayerTimes.Name(last.Prayer, last.At.DayOfWeek), At = last.At, Until = next?.At });
        Tidy();
    }

    /// <summary>The prayer whose time it is: it began in the last minutes, or while nobody ran the clock. The next one has not begun.</summary>
    internal static bool PrayerDue(DateTime began, DateTime looked, DateTime now) => IslandWindow.PrayerDue(began, now, default) || began > looked && began <= now;

    /// <summary>
    /// Whether this wasn't said yet, a restart in between included. An event moved to another time is said again. After
    /// "Time to leave" the start says nothing more: by then you are on your way.
    /// </summary>
    internal static bool New(Dictionary<string, DateTime> said, Dictionary<(string, string), (DateTime, DateTime)> left, CalendarEvent e, string due, DateTime utcNow, TimeZoneInfo zone)
    {
        var (id, start) = ($"{e.Id} {e.Start:s} ", e.Start!.Value);
        if (due == "leave")
        {
            var before = left.Keys.Any(k => k.Item1 == e.Id);   // told in this run: it speaks again when the leaving time moves later
            if (!LeaveBy.Fresh(left, e, "", utcNow, zone) || !said.TryAdd(id + "leave", start) && !before) return false;
            said[id + "now"] = start;
            return true;
        }
        if (due == "now") said[id + "soon"] = start;
        return said.TryAdd(id + due, start);
    }

    /// <summary>WinOrbit closes: what comes from now on is found at the next start.</summary>
    internal void Close()
    {
        if (!Keep || Hub.Store.DataUnread) return;
        Data.RemindersLooked = DateTime.Now;
        Hub.Store.SaveData();
    }
}
