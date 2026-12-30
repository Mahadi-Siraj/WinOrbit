using System.Text.Json;
using WinOrbit.Core;

namespace WinOrbit.Services;

public enum ActivityState { Running, Attention, Done, Ended }

/// <summary>What the capsule shows on the right of an app's activity: nothing, a ring with a percentage, a short value or a countdown.</summary>
public enum ActivityLook { Text, Progress, Value, Countdown }

/// <summary>
/// One message about a live activity, as a script or app on this PC sent it through the local pipe:
/// <c>{"activity":"backup","state":"running","title":"Backup","text":"Photos","progress":0.42}</c>. Fields left out keep
/// what the activity already shows; sending <c>progress</c>, <c>value</c> or <c>until</c> switches the look to that one.
/// </summary>
public sealed record ActivityUpdate(string Id, ActivityState State, string? Title, string? Text, string? Icon, string? Tint,
    ActivityLook? Look, double Progress, string Value, DateTime Until)
{
    internal const int MaxId = 40, MaxTitle = 40, MaxText = 80, MaxValue = 16;
    internal static readonly TimeSpan MaxAhead = TimeSpan.FromHours(24);

    internal static readonly (ActivityState State, string Name)[] States =
        { (ActivityState.Running, "running"), (ActivityState.Attention, "attention"), (ActivityState.Done, "done"), (ActivityState.Ended, "ended") };

    /// <summary>The closed set of pictures an activity may use, by name. Nothing else (no images, files or links) is accepted.</summary>
    internal static readonly Dictionary<string, string> Icons = new()
    {
        ["info"] = "", ["done"] = "", ["warning"] = "", ["error"] = "", ["bell"] = "",
        ["sync"] = "", ["upload"] = "", ["download"] = "", ["build"] = "", ["timer"] = "",
        ["game"] = "", ["music"] = "", ["code"] = "", ["cloud"] = "", ["heart"] = "",
        ["print"] = "", ["mail"] = "", ["car"] = "", ["cafe"] = "", ["walk"] = "",
    };

    /// <summary>The closed set of colours, by name ("accent" follows your theme).</summary>
    internal static readonly string[] Tints = { "accent", "blue", "green", "orange", "red", "purple", "pink", "teal", "yellow" };

    /// <summary>
    /// Reads one pipe line. <paramref name="isActivity"/> says whether it was meant as an activity at all (it has an
    /// "activity" field); when it was but can't be used, <paramref name="error"/> says why. Text is cleaned to plain
    /// single-line text and cut to length; unknown icons and colours fall back to the defaults.
    /// </summary>
    internal static ActivityUpdate? Parse(string json, DateTime nowUtc, out bool isActivity, out string error)
    {
        isActivity = false;
        error = "";
        if (IslandPipe.Read(json, out error) is not { } doc) return null;
        using (doc)
        {
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("activity", out _)) return null;
            isActivity = true;
            string? Str(string name) => r.Text(name);
            double? Num(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;

            var id = IslandPipe.Clean(Str("activity"), MaxId);
            if (id.Length == 0) { error = "\"activity\" (a name for it) is required"; return null; }
            var stateName = (Str("state") ?? "running").Trim().ToLowerInvariant();
            if (!States.Any(s => s.Name == stateName)) { error = "\"state\" must be running, attention, done or ended"; return null; }
            var state = States.First(s => s.Name == stateName).State;

            var title = Str("title") is { } t ? IslandPipe.Clean(t, MaxTitle) : null;
            var text = Str("text") is { } x ? IslandPipe.Clean(x, MaxText) : null;
            var icon = Str("icon")?.Trim().ToLowerInvariant();
            if (icon is not null && !Icons.ContainsKey(icon)) icon = "info";
            var tint = Str("color")?.Trim().ToLowerInvariant();
            if (tint is not null && !Tints.Contains(tint)) tint = "accent";

            ActivityLook? look = null;
            double progress = 0;
            var value = "";
            var until = DateTime.MinValue;
            if (Num("progress") is { } p) { look = ActivityLook.Progress; progress = Math.Clamp(p > 1 && p <= 100 ? p / 100 : p, 0, 1); }
            else if (Num("until") is { } u)
            {
                // Unix seconds. Past times count as now; more than a day ahead is refused (a typo in milliseconds, say).
                DateTime at;
                try { at = DateTime.UnixEpoch.AddSeconds(u); } catch (ArgumentOutOfRangeException) { error = "\"until\" must be a time in Unix seconds, within the next 24 hours"; return null; }
                if (at - nowUtc > MaxAhead) { error = "\"until\" must be a time in Unix seconds, within the next 24 hours"; return null; }
                look = ActivityLook.Countdown;
                until = at < nowUtc ? nowUtc : at;
            }
            else if (Num("seconds") is { } secs && secs > 0)
            {
                if (secs > MaxAhead.TotalSeconds) { error = "\"seconds\" can be at most a day (86400)"; return null; }
                look = ActivityLook.Countdown;
                until = nowUtc.AddSeconds(secs);
            }
            else if (Str("value") is { } v)
            {
                value = IslandPipe.Clean(v, MaxValue);
                look = value.Length > 0 ? ActivityLook.Value : ActivityLook.Text;
            }
            return new ActivityUpdate(id, state, title, text, icon, tint, look, progress, value, until);
        }
    }
}

/// <summary>A live activity on the island that a script or app on this PC runs. Kept in memory only.</summary>
public sealed class AppActivity
{
    public required string Sender { get; init; }
    public required string Id { get; init; }
    public ActivityState State { get; set; }
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Icon { get; set; } = "info";
    public string Tint { get; set; } = "accent";
    public ActivityLook Look { get; set; }
    public double Progress { get; set; }
    public string Value { get; set; } = "";
    public DateTime Until { get; set; }
    public DateTime Started { get; init; }
    public DateTime Updated { get; set; }

    public string Glyph => ActivityUpdate.Icons.TryGetValue(Icon, out var g) ? g : ActivityUpdate.Icons["info"];

    /// <summary>What the capsule shows on the right: "42%", the value, or the time left.</summary>
    public string Trailing(DateTime nowUtc) => Look switch
    {
        ActivityLook.Progress => $"{Math.Floor(Progress * 100):0}%",
        ActivityLook.Value => Value,
        ActivityLook.Countdown => Left(Until - nowUtc),
        _ => "",
    };

    /// <summary>A countdown as a clock: 9:05, 1:02:00; never below 0:00.</summary>
    internal static string Left(TimeSpan t) => Fmt.Clock(TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds)));

    /// <summary>When this countdown began: an activity can run one after the other.</summary>
    internal DateTime? CountsFrom { get; set; }

    /// <summary>How full the ring is: the progress, or for a countdown how much of its time is left.</summary>
    public double Ring(DateTime nowUtc) => Look switch
    {
        ActivityLook.Progress => Progress,
        ActivityLook.Countdown when Until > (CountsFrom ?? Started) => Math.Clamp((Until - nowUtc).TotalSeconds / (Until - (CountsFrom ?? Started)).TotalSeconds, 0, 1),
        _ => 1,
    };
}

/// <summary>
/// The live activities apps run through the pipe: at most two per program and four in all, each owned by the program
/// that started it (one program can't change another's, even with the same name). An activity nobody updates for ten
/// minutes ends by itself, and a countdown soon after it has run out. Nothing is written to disk.
/// </summary>
public sealed class ActivityBoard
{
    internal const int PerSender = 2, Total = 4;
    internal static readonly TimeSpan Idle = TimeSpan.FromMinutes(10), RunOut = TimeSpan.FromSeconds(30);

    private readonly List<AppActivity> _items = new();
    public IReadOnlyList<AppActivity> Items => _items;

    /// <summary>The list or something shown in it changed.</summary>
    public event Action? Changed;
    /// <summary>An activity finished ("done"): the island shows a short note, then it leaves.</summary>
    public event Action<AppActivity>? Finished;
    /// <summary>An activity just started asking for attention.</summary>
    public event Action<AppActivity>? NeedsYou;

    /// <summary>As the capsule and the bubble take them: those that need you, then the most recently started.</summary>
    internal static IEnumerable<AppActivity> Order(IEnumerable<AppActivity> items) =>
        items.OrderByDescending(a => a.State == ActivityState.Attention).ThenByDescending(a => a.Started);

    /// <summary>Applies one update and says what to answer the sender: "ok" or "busy: …".</summary>
    public string Apply(string sender, ActivityUpdate u, DateTime nowUtc)
    {
        // What ran out here is told below, also when the update itself changes nothing.
        var gone = Prune(nowUtc, raise: false);
        var a = _items.FirstOrDefault(x => x.Id == u.Id && string.Equals(x.Sender, sender, StringComparison.OrdinalIgnoreCase));
        if (u.State is ActivityState.Ended or ActivityState.Done)
        {
            if (a is null)
            {
                // A "done" for something never shown still deserves its note, as long as it carries a title.
                if (u.State == ActivityState.Done && u.Title is { Length: > 0 })
                    Finished?.Invoke(Fill(new AppActivity { Sender = sender, Id = u.Id, Started = nowUtc }, u, nowUtc));
                if (gone) Changed?.Invoke();
                return "ok";
            }
            _items.Remove(a);
            if (u.State == ActivityState.Done) Finished?.Invoke(Fill(a, u, nowUtc));
            Changed?.Invoke();
            return "ok";
        }
        if (a is null)
        {
            var busy = _items.Count(x => string.Equals(x.Sender, sender, StringComparison.OrdinalIgnoreCase)) >= PerSender ? $"busy: a program can run {PerSender} live activities at once; end one first"
                : _items.Count >= Total ? $"busy: the island already shows {Total} live activities" : null;
            if (busy is not null)
            {
                if (gone) Changed?.Invoke();
                return busy;
            }
            a = new AppActivity { Sender = sender, Id = u.Id, Started = nowUtc, Title = u.Id };
            _items.Add(a);
        }
        var wasAttention = a.State == ActivityState.Attention;
        Fill(a, u, nowUtc);
        Changed?.Invoke();
        if (a.State == ActivityState.Attention && !wasAttention) NeedsYou?.Invoke(a);
        return "ok";
    }

    private static AppActivity Fill(AppActivity a, ActivityUpdate u, DateTime nowUtc)
    {
        a.State = u.State;
        if (u.Title is { Length: > 0 } t) a.Title = t;
        if (u.Text is not null) a.Text = u.Text;
        if (u.Icon is not null) a.Icon = u.Icon;
        if (u.Tint is not null) a.Tint = u.Tint;
        if (u.Look is { } look)
        {
            // "25 minutes left" sent again a minute later as "24" is the same countdown.
            if (look == ActivityLook.Countdown && (a.Look != look || (a.Until - u.Until).Duration() > TimeSpan.FromSeconds(2))) a.CountsFrom = nowUtc;
            a.Look = look;
            a.Progress = u.Progress;
            a.Value = u.Value;
            a.Until = u.Until;
        }
        a.Updated = nowUtc;
        return a;
    }

    /// <summary>Ends activities that haven't been updated for <see cref="Idle"/>, and countdowns once they have run out. True when any left.</summary>
    public bool Prune(DateTime nowUtc, bool raise = true)
    {
        var n = _items.RemoveAll(a => a.Look == ActivityLook.Countdown ? nowUtc - a.Until > RunOut : nowUtc - a.Updated > Idle);
        if (n > 0 && raise) Changed?.Invoke();
        return n > 0;
    }

    public void Clear() { if (_items.Count == 0) return; _items.Clear(); Changed?.Invoke(); }
}
