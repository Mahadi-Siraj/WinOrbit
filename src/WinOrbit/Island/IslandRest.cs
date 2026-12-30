using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The island kept quiet, or out of sight, for a while. Quiet: cards that come by themselves (notifications,
/// downloads, a new song, connections, rain, water) stay away, and one line at the end says what there was. Timers,
/// reminders, calls, a low battery and answers to what you do yourself still show. Kept in memory: a restart ends it.
/// A call can keep it quiet too (opt-in), for as long as the microphone is in use.
/// </summary>
internal sealed class IslandRest(Func<DateTime>? clock = null)
{
    internal static readonly TimeSpan Longest = TimeSpan.FromHours(24);
    /// <summary>A call is over once the microphone has been free this long: push-to-talk lets go of it between sentences.</summary>
    internal static readonly TimeSpan CallTail = TimeSpan.FromSeconds(5);
    private readonly Func<DateTime> _now = clock ?? (() => DateTime.UtcNow);
    private readonly List<(string What, int Count)> _missed = [];
    private DateTime? _quiet, _away, _callOver;   // UTC, so that a change of clock or time zone doesn't stretch them
    private bool _call;

    internal bool Quiet => _quiet > _now() || InCall;
    private bool InCall => _call || _callOver > _now();
    internal bool Away => _away > _now();
    /// <summary>When it ends, in local time.</summary>
    internal DateTime? QuietUntil => _quiet > _now() ? _quiet?.ToLocalTime() : null;
    internal DateTime? AwayUntil => Away ? _away?.ToLocalTime() : null;
    /// <summary>How long until the next one ends.</summary>
    internal TimeSpan? Next => new[] { _quiet, _away, _callOver }.Min() is { } end ? end > _now() ? end - _now() : TimeSpan.Zero : null;

    internal event Action? Changed;
    /// <summary>One of them is over: what there was meanwhile ("" when nothing), and whether it was "Keep quiet" that ended. A call with nothing to tell ends in silence.</summary>
    internal event Action<string, bool>? Over;

    internal void KeepQuiet(DateTime until) { _quiet = End(until); Changed?.Invoke(); }
    internal void StepAway(DateTime until) { _away = End(until); Changed?.Invoke(); }
    /// <summary>The microphone is in use, or free again.</summary>
    internal void Call(bool on)
    {
        if (on == _call) return;
        _callOver = on ? null : _now() + CallTail;
        _call = on;
        Changed?.Invoke();
    }

    internal void EndQuiet() { if (_quiet is not null) Finish(quiet: true, away: false, call: false); }
    internal void ComeBack() { if (_away is not null) Finish(quiet: false, away: true, call: false); }

    /// <summary>Called when <see cref="Next"/> has passed.</summary>
    internal void Check() => Finish(_quiet <= _now(), _away <= _now(), _callOver <= _now());

    /// <summary>Whether this card stays away. It is then counted; <paramref name="count"/> is false on a second screen's island.</summary>
    internal bool Holds(string what, bool count = true)
    {
        if (!Quiet && !Away) return false;
        if (count) Note(what);
        return true;
    }

    /// <summary>For cards that Quiet lets through: counted only while there is no island to show them on.</summary>
    internal bool Misses(string what, bool count = true) => Away && Holds(what, count);

    private void Note(string what)
    {
        var at = _missed.FindIndex(m => m.What == what);
        if (at < 0) _missed.Add((what, 1)); else _missed[at] = (what, _missed[at].Count + 1);
    }

    private void Finish(bool quiet, bool away, bool call)
    {
        if (!quiet && !away && !call) return;
        if (quiet) _quiet = null;
        if (away) _away = null;
        if (call) _callOver = null;
        var line = "";
        if (_quiet is null && _away is null && !InCall) { line = Summary(_missed); _missed.Clear(); }   // several: tell it when the last one ends
        Changed?.Invoke();
        if (quiet || away || line.Length > 0) Over?.Invoke(line, quiet);
    }

    private DateTime End(DateTime until)
    {
        var end = until.Kind == DateTimeKind.Utc ? until : until.ToUniversalTime();
        return end > _now() + Longest ? _now() + Longest : end;
    }

    /// <summary>"4 notifications · 2 downloads": the three commonest, then how many more.</summary>
    internal static string Summary(IEnumerable<(string What, int Count)> missed)
    {
        var all = missed.OrderByDescending(m => m.Count).ToList();
        var more = all.Skip(3).Sum(m => m.Count);
        return string.Join(" · ", all.Take(3).Select(m => Said(m.What, m.Count))) + (more > 0 ? Lang.F($" · {more} more") : "");
    }

    private static string Said(string what, int n) => what switch
    {
        "notification" => n == 1 ? Lang.F($"{n} notification") : Lang.F($"{n} notifications"),
        "download" => n == 1 ? Lang.F($"{n} download") : Lang.F($"{n} downloads"),
        "connection" => n == 1 ? Lang.F($"{n} connection") : Lang.F($"{n} connections"),
        "update" => n == 1 ? Lang.F($"{n} update") : Lang.F($"{n} updates"),
        "reminder" => n == 1 ? Lang.F($"{n} reminder") : Lang.F($"{n} reminders"),
        "event" => n == 1 ? Lang.F($"{n} event") : Lang.F($"{n} events"),
        "call" => n == 1 ? Lang.F($"{n} call") : Lang.F($"{n} calls"),
        "app card" => n == 1 ? Lang.F($"{n} app card") : Lang.F($"{n} app cards"),
        "agent note" => n == 1 ? Lang.F($"{n} agent note") : Lang.F($"{n} agent notes"),
        "rain alert" => n == 1 ? Lang.F($"{n} rain alert") : Lang.F($"{n} rain alerts"),
        "glass of water" => n == 1 ? Lang.F($"{n} glass of water") : Lang.F($"{n} glasses of water"),
        "song" => n == 1 ? Lang.F($"{n} song") : Lang.F($"{n} songs"),
        "upkeep" => n == 1 ? Lang.F($"{n} note about this PC") : Lang.F($"{n} notes about this PC"),
        _ => $"{n} {what}{(n == 1 ? "" : "s")}"
    };

    /// <summary>The next seven in the morning that is at least two hours off.</summary>
    internal static DateTime Morning(DateTime now)
    {
        var seven = now.Date.AddHours(7);
        return seven >= now.AddHours(2) ? seven : seven.AddDays(1);
    }

    /// <summary>"14:05", "7 AM tomorrow".</summary>
    internal static string Said(DateTime until, DateTime now, bool h24) => Fmt.Said(until, h24) + (until.Date > now.Date ? Lang.T(" tomorrow") : "");
}
