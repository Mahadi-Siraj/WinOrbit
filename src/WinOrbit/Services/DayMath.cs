using System.Globalization;
using WinOrbit.Core;
using WinOrbit.Day;

namespace WinOrbit.Services;

/// <summary>One stretch of a day's tracked time, on the wall clock. <paramref name="Length"/> is the real time, also when the clocks change.</summary>
internal sealed record DayPiece(TimeSpan From, TimeSpan To, TimeSpan Length, string Kind, DaySpan? Span = null, bool Live = false);

/// <summary>The sums behind the day line. Spans are kept in UTC, a day is always the one on the wall.</summary>
internal static class DayMath
{
    /// <summary>A finished focus block that belongs to no kind.</summary>
    internal const string Focus = "focus";
    /// <summary>The PC slept or was off for longer than this: the time ends at the last moment it was awake.</summary>
    internal static readonly TimeSpan Gap = TimeSpan.FromMinutes(10);
    /// <summary>Nobody works longer in one go; somebody forgot to press stop.</summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromHours(12);
    /// <summary>Shorter than this was a wrong press.</summary>
    internal static readonly TimeSpan Shortest = TimeSpan.FromMinutes(1);
    internal const int KeepDays = 400, MostSips = 60;
    /// <summary>Tracked time that makes a day count for the streak.</summary>
    internal static readonly TimeSpan StreakTime = TimeSpan.FromMinutes(10);

    internal static string Key(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static List<DayPiece> Pieces(IEnumerable<DaySpan> spans, DayRun? run, IEnumerable<FocusSession> focus, DateTime day, DateTime utcNow, TimeZoneInfo zone)
    {
        day = day.Date;
        var from = Island.LeaveBy.Utc(day, zone);
        var to = Island.LeaveBy.Utc(day.AddDays(1), zone);
        var list = new List<DayPiece>();
        var taken = new List<(DateTime From, DateTime To)>();

        void Add(DateTime a, DateTime b, string kind, DaySpan? span, bool live)
        {
            if (a < from) a = from;
            if (b > to) b = to;
            if (b <= a) return;
            list.Add(new(Wall(a), b == to ? TimeSpan.FromHours(24) : Wall(b), b - a, kind, span, live));
        }
        TimeSpan Wall(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, zone).TimeOfDay;

        foreach (var s in spans)
        {
            Add(s.Start, s.End, s.Kind, s, false);
            taken.Add((s.Start, s.End));
        }
        if (run is not null)
        {
            Add(run.Start, utcNow, run.Kind, null, true);
            taken.Add((run.Start, utcNow));
        }
        // A focus block during study is study. Only what is left over stands on its own.
        foreach (var f in focus)
        {
            if (f.Label != "Focus") continue;   // a kind's own block: its time is in the spans
            var start = f.Start.Kind == DateTimeKind.Utc ? f.Start : Island.LeaveBy.Utc(f.Start, zone);
            var end = start.AddMinutes(Math.Clamp(f.Minutes, 0, 24 * 60));
            if (end <= from || start >= to) continue;
            foreach (var (a, b) in Left(start, end, taken))
                if (b - a >= Shortest) Add(a, b, Focus, null, false);
        }
        return list.OrderBy(p => p.From).ThenBy(p => p.To).ToList();
    }

    /// <summary>What remains of a stretch once the others are cut out of it.</summary>
    internal static List<(DateTime From, DateTime To)> Left(DateTime from, DateTime to, IEnumerable<(DateTime From, DateTime To)> others)
    {
        var left = new List<(DateTime, DateTime)>();
        foreach (var (a, b) in others.Where(o => o.To > from && o.From < to).OrderBy(o => o.From))
        {
            if (a > from) left.Add((from, a));
            if (b > from) from = b;
            if (from >= to) return left;
        }
        left.Add((from, to));
        return left;
    }

    internal static TimeSpan Time(IEnumerable<DayPiece> pieces, string? kind = null) =>
        pieces.Where(p => kind is null || p.Kind == kind).Aggregate(TimeSpan.Zero, (sum, p) => sum + p.Length);

    /// <summary>Days with time on them, see <see cref="Trackers.Streak"/>.</summary>
    internal static int Streak(Func<DateTime, TimeSpan> time, DateTime today) => Trackers.Streak(d => time(d) >= StreakTime, today);

    /// <summary>
    /// What a run that was going at <paramref name="run"/>.Seen has become: still going, or ended. A PC that was away
    /// (asleep, off, WinOrbit closed) counts until it went; one that was never stopped ends at the longest time.
    /// </summary>
    internal static DateTime? EndedAt(DayRun run, DateTime utcNow)
    {
        if (run.Seen - run.Start >= Longest) return run.Start + Longest;
        if (utcNow - run.Seen > Gap) return run.Seen < run.Start ? run.Start : run.Seen;
        return utcNow - run.Start >= Longest ? run.Start + Longest : null;
    }

    /// <summary>When to say it is time for some water; null when it is not wanted (off, enough for today, night).</summary>
    internal static DateTime? Thirst(DateTime now, DateTime? last, DateTime awake, int every, int count, int goal)
    {
        if (every <= 0 || goal > 0 && count >= goal) return null;
        var since = last is { } l && l > awake ? l : awake;
        var at = since.AddMinutes(every);
        if (at < now) at = now;
        return at.TimeOfDay >= TimeSpan.FromHours(7) && at.TimeOfDay < TimeSpan.FromHours(22) && at.Date == now.Date ? at : null;
    }

    /// <summary>Whether a reminder planned for <paramref name="due"/> goes off when it should: by day and not long after.</summary>
    internal static bool OnTime(DateTime due, DateTime now) => now - due < TimeSpan.FromMinutes(2) && due - now < TimeSpan.FromMinutes(2) && now.Hour is >= 7 and < 22;

    /// <summary>"0 min", "42 min", "1 h 5 min", "12 h".</summary>
    internal static string Long(TimeSpan t) => Fmt.Length((int)Math.Max(0, t.TotalMinutes));

    /// <summary>For a big number: "42m", "1h 05".</summary>
    internal static string Short(TimeSpan t)
    {
        var m = (int)Math.Max(0, t.TotalMinutes);
        return m < 60 ? $"{m}m" : $"{m / 60}h {m % 60:00}";
    }

    /// <summary>Old days go. Newest last, so a damaged file with nonsense dates is cleaned too.</summary>
    internal static bool Prune(UserData data, DateTime utcNow)
    {
        var before = utcNow.AddDays(-KeepDays);
        var gone = data.Spans.RemoveAll(s => s is null || s.End <= s.Start || s.End < before || s.Start > utcNow.AddDays(1) || string.IsNullOrWhiteSpace(s.Kind));
        var oldest = Key(before);
        foreach (var key in data.Water.Where(w => w.Value is null || w.Value.Count == 0 || string.CompareOrdinal(w.Key, oldest) < 0).Select(w => w.Key).ToList())
        {
            data.Water.Remove(key);
            gone++;
        }
        gone += data.LightDays.RemoveAll(d => string.CompareOrdinal(d, oldest) < 0);
        gone += Trackers.Prune(data.Marks, utcNow.ToLocalTime());
        return gone > 0;
    }
}
