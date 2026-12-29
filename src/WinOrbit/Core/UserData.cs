using System.Text.Json.Serialization;

namespace WinOrbit.Core;

public sealed class TaskItem
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
    /// <summary>When it was put first; null for one that waits its turn.</summary>
    public DateTime? First { get; set; }
}

public sealed class FocusSession
{
    public DateTime Start { get; set; }
    public int Minutes { get; set; }
    public string Label { get; set; } = "Focus";
}

/// <summary>Time spent on one kind of thing. Both times are UTC, so a change of the clocks cannot bend it.</summary>
public sealed class DaySpan
{
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    /// <summary>The id of a "time" tracker; its name is in <see cref="DaySettings"/>.</summary>
    public string Kind { get; set; } = "";
}

/// <summary>The kind that is running now.</summary>
public sealed class DayRun
{
    public string Kind { get; set; } = "";
    public DateTime Start { get; set; }
    /// <summary>The last moment WinOrbit knows it was running (UTC). After a crash or a night asleep the time ends here.</summary>
    public DateTime Seen { get; set; }
    /// <summary>It runs and pauses with a focus block.</summary>
    public bool Timed { get; set; }
}

/// <summary>One thing you keep track of: what it is called, what is measured, and how much of it there should be (0 = no goal).</summary>
public sealed class DayKind
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The goal of a "time" tracker.</summary>
    public int GoalMinutes { get; set; }
    /// <summary>"time", "count" (how many), "tick" (done or not), "steps" (so many of a whole), "number" (a value you write down) or "money".</summary>
    public string Measure { get; set; } = "time";
    /// <summary>The goal of the others: how many, how often a week, the whole, the value aimed at, what should be left of a month's money.</summary>
    public double Goal { get; set; }
    /// <summary>With a weekly goal: the least that is still fine (minutes for "time"). 0 = none.</summary>
    public double Least { get; set; }
    /// <summary>The goal is for a week instead of a day.</summary>
    public bool Weekly { get; set; }
    /// <summary>Pages, kg, €…</summary>
    public string Unit { get; set; } = "";
    /// <summary>The id of one of the island's own colours; empty: the usual one.</summary>
    public string Colour { get; set; } = "";
    /// <summary>Put away: not shown, but everything it kept is still there.</summary>
    public bool Away { get; set; }

    internal DayKind Copy() => (DayKind)MemberwiseClone();
}

/// <summary>Something noted for a tracker. How many, ticks and steps have one of these a day, values and money one for each entry.</summary>
public sealed class DayMark
{
    /// <summary>On the wall clock: kept without a time zone, or the mark would move to another day on a journey.</summary>
    public DateTime On { get; set => field = DateTime.SpecifyKind(value, DateTimeKind.Unspecified); }
    public double Amount { get; set; }
    public string? Note { get; set; }
}

/// <summary>An event added in the island's calendar. Stays on this PC.</summary>
public sealed class CalendarEvent
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    /// <summary>The day (date part only), wherever you are.</summary>
    public DateTime Date { get; set => field = DateTime.SpecifyKind(value, DateTimeKind.Unspecified); }
    /// <summary>Start time, or null for an all-day event.</summary>
    public TimeSpan? Time { get; set; }
    public string Title { get; set; } = "";
    /// <summary>The event's UID when it came from an imported .ics file (re-importing replaces it); null when typed in.</summary>
    public string? Uid { get; set; }
    /// <summary>The .ics file name it was imported from; null when typed in.</summary>
    public string? Source { get; set; }
    /// <summary>A reminder set from the launcher ("remind me in 20 min to …"): one card at the time, no 10-minute heads-up.</summary>
    public bool AtTimeOnly { get; set; }
    /// <summary>Minutes it takes to get there; 0 = none. With travel, the island counts down to the leaving time instead of the start.</summary>
    public int TravelMinutes { get; set; }
    /// <summary>Whether the dashboard counts down to it. Null: it decides, by whether the event comes round again and again.</summary>
    public bool? Countdown { get; set; }

    [JsonIgnore] public DateTime? Start => Time is { } t ? Date.Date + t : null;
}

/// <summary>User content (notes, tasks, session history). Local only.</summary>
public sealed class UserData
{
    public Dictionary<string, string> Notes { get; set; } = new();
    public Dictionary<string, List<TaskItem>> Tasks { get; set; } = new();
    private static readonly string[] Filled = ["mine", "text", "date", "items", "folder"];

    /// <summary>Somebody put something in this widget: a note, tasks, a text, a day, or a list of pictures or apps.</summary>
    internal bool HasWords(WidgetInstance widget) => Filled.Any(o => widget.Opt(o).Length > 0) || Notes.TryGetValue(widget.Id, out var note) && !string.IsNullOrWhiteSpace(note) || Tasks.TryGetValue(widget.Id, out var tasks) && tasks is { Count: > 0 };
    public List<FocusSession> Sessions { get; set; } = new();
    /// <summary>Clipboard items the user pinned (text only). Unpinned history lives in memory and is never written to disk.</summary>
    public List<string> ClipPins { get; set; } = new();
    /// <summary>How often each launcher result was opened, to rank favourites first. Stays on this PC.</summary>
    public Dictionary<string, int> LaunchCounts { get; set; } = new();
    /// <summary>Drives (and the restart) the island has already spoken about, see <c>Services.Upkeep</c>.</summary>
    public List<string> UpkeepTold { get; set; } = new();
    /// <summary>When each launcher result was last opened (UTC), so old favourites fade behind what you use now. Stays on this PC.</summary>
    public Dictionary<string, DateTime> LaunchedAt { get; set; } = new();
    /// <summary>How often each of them was opened in each three hours of the day, so the launcher can offer it at its time. Stays on this PC.</summary>
    public Dictionary<string, int[]> LaunchParts { get; set; } = new();
    /// <summary>Events added in the island's calendar.</summary>
    public List<CalendarEvent> Events { get; set; } = new();
    /// <summary>Reminders not answered yet. Stays on this PC.</summary>
    public List<Services.WaitingItem> Waiting { get; set; } = new();
    /// <summary>Up to when the calendar was looked through for reminders, so that one whose moment passed while the PC was asleep or off is found.</summary>
    public DateTime? RemindersLooked { get; set; }
    /// <summary>What was already said today, with the moment it was about, so that a restart doesn't say it again. Stays on this PC.</summary>
    public Dictionary<string, DateTime> RemindersSaid { get; set; } = new();
    /// <summary>The shelf's own files that were dragged out with "Use once", and when: they are tidied away a day later.</summary>
    public Dictionary<string, DateTime> ShelfUsed { get; set; } = new();
    /// <summary>What's parked on the island's file shelf: paths to your files (never copies) and dropped text. Stays on this PC.</summary>
    public List<Services.ShelfItem> Shelf { get; set; } = new();
    /// <summary>The day the daily checklist last ran, so a restart doesn't repeat it. Stays on this PC.</summary>
    public DateTime? CheckedOn { get; set; }
    /// <summary>The volume before the sleep timer began to fade, in case the PC goes off before it is back.</summary>
    public Services.SoundBefore? VolumeBeforeSleep { get; set; }

    /// <summary>Tracked time, oldest first, up to 400 days back. Stays on this PC.</summary>
    public List<DaySpan> Spans { get; set; } = new();
    public DayRun? Run { get; set; }
    /// <summary>Glasses of water: for each day ("2026-12-24") the minutes after midnight they were drunk at. Stays on this PC.</summary>
    public Dictionary<string, List<int>> Water { get; set; } = new();
    /// <summary>What was noted for the other trackers, by their id. Stays on this PC.</summary>
    public Dictionary<string, List<DayMark>> Marks { get; set; } = new();
    /// <summary>Days on which half the goal was enough ("2026-12-24").</summary>
    public List<string> LightDays { get; set; } = new();

    [JsonIgnore] public const string IslandNoteKey = "island";
    /// <summary>The task list of the day when no Tasks widget is on the desktop.</summary>
    [JsonIgnore] public const string DayTasksKey = "day";
}
