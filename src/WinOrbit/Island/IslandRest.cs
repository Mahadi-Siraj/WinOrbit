using System.Globalization;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The island kept quiet, or out of sight, for a while. Quiet: cards that come by themselves (notifications,
/// downloads, a new song, connections, rain, water) stay away, and one line at the end says what there was. Timers,
/// reminders, calls, a low battery and answers to what you do yourself still show. Kept in memory: a restart ends it.
/// </summary>
internal sealed class IslandRest(Func<DateTime>? clock = null)
{
    internal static readonly TimeSpan Longest = TimeSpan.FromHours(24);
    private readonly Func<DateTime> _now = clock ?? (() => DateTime.UtcNow);
    private readonly List<(string What, int Count)> _missed = [];
    private DateTime? _quiet, _away;   // UTC, so that a change of clock or time zone doesn't stretch them

    internal bool Quiet => _quiet > _now();
    internal bool Away => _away > _now();
    /// <summary>When it ends, in local time.</summary>
    internal DateTime? QuietUntil => Quiet ? _quiet?.ToLocalTime() : null;
    internal DateTime? AwayUntil => Away ? _away?.ToLocalTime() : null;
    /// <summary>How long until the next one ends.</summary>
    internal TimeSpan? Next => new[] { _quiet, _away }.Min() is { } end ? end > _now() ? end - _now() : TimeSpan.Zero : null;

    internal event Action? Changed;
    /// <summary>One of them is over: what there was meanwhile ("" when nothing).</summary>
    internal event Action<string>? Over;

    internal void KeepQuiet(DateTime until) { _quiet = End(until); Changed?.Invoke(); }
    internal void StepAway(DateTime until) { _away = End(until); Changed?.Invoke(); }
    internal void EndQuiet() { if (_quiet is not null) Finish(quiet: true, away: false); }
    internal void ComeBack() { if (_away is not null) Finish(quiet: false, away: true); }

    /// <summary>Called when <see cref="Next"/> has passed.</summary>
    internal void Check() => Finish(_quiet is not null && !Quiet, _away is not null && !Away);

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

    private void Finish(bool quiet, bool away)
    {
        if (!quiet && !away) return;
        if (quiet) _quiet = null;
        if (away) _away = null;
        var line = "";
        if (_quiet is null && _away is null) { line = Summary(_missed); _missed.Clear(); }   // both: tell it when the last one ends
        Changed?.Invoke();
        Over?.Invoke(line);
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
        return string.Join(" · ", all.Take(3).Select(m => $"{m.Count.ToString(CultureInfo.InvariantCulture)} {(m.Count == 1 ? m.What : Many(m.What))}")) + (more > 0 ? $" · {more} more" : "");
    }

    private static string Many(string what) => what.EndsWith('y') ? what[..^1] + "ies" : what + "s";

    /// <summary>The next seven in the morning that is at least two hours off.</summary>
    internal static DateTime Morning(DateTime now)
    {
        var seven = now.Date.AddHours(7);
        return seven >= now.AddHours(2) ? seven : seven.AddDays(1);
    }

    /// <summary>"14:05", "7:00 am tomorrow".</summary>
    internal static string Said(DateTime until, DateTime now, bool h24) => Fmt.Said(until, h24) + (until.Date > now.Date ? " tomorrow" : "");
}
