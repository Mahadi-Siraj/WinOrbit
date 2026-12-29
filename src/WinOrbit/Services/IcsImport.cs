using System.Globalization;
using System.Text;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>
/// Reads an iCalendar (.ics) file — what Outlook, Google Calendar and Apple Calendar export — into island calendar
/// events. A one-off copy: nothing is synced and nothing goes online. Repeating events are expanded from 30 days ago
/// to a year ahead (which rules: see <see cref="Occurrences"/>); cancelled events and excluded dates are skipped.
/// Each event keeps its UID, so importing the same file again replaces rather than duplicates.
/// </summary>
public static class IcsImport
{
    // The last three only stop a hostile file: how many days all repeat rules together may look at, how many dates are
    // sorted to find the nearest, and how many different time zone names are looked up.
    private const int MaxEvents = 2000, MaxDaysPerEvent = 14, MaxDaysTried = 2_000_000, MaxDates = 200_000, MaxZones = 1000;

    public sealed record Result(List<CalendarEvent> Events, int Skipped)
    {
        /// <summary>What the file speaks for, so <see cref="Merge"/> can drop old copies that have no dates any more: a whole event, or one cancelled Day of it.</summary>
        public HashSet<(string Uid, DateTime? Day)> Replaces { get; init; } = [];
        /// <summary>Repeating events whose rule can't be followed: added on their first date only.</summary>
        public int FirstDateOnly { get; init; }
        /// <summary>The same, but with that first date outside the window, so nothing was added.</summary>
        public int OutOfReach { get; init; }
        /// <summary>There were more than <see cref="MaxEvents"/> dates; the nearest were kept.</summary>
        public bool Truncated { get; init; }
    }

    /// <summary>A date or time as the file has it. Zone is null for a whole day, and for a "floating" time (the same clock time wherever you are).</summary>
    internal readonly record struct Moment(DateTime At, bool AllDay, TimeZoneInfo? Zone)
    {
        public DateTime In(TimeZoneInfo zone)
        {
            if (Zone is null || At.Year > 9998) return At;   // "until 31 December 9999" must not run off the calendar
            // As the standard has it: a time that comes twice when clocks go back is the first one, and a time skipped
            // when they go forward counts from the offset before the change.
            var offset = Zone.IsAmbiguousTime(At) ? Zone.GetAmbiguousTimeOffsets(At).Max() : Zone.GetUtcOffset(At);
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(At - offset, DateTimeKind.Utc), zone);
        }

        /// <summary>This moment on the clock and calendar <paramref name="ev"/> is written in: excluded, moved and last dates are often in UTC.</summary>
        public DateTime Beside(Moment ev, TimeZoneInfo local) => ev.AllDay ? At : In(ev.Zone ?? local);
    }

    private sealed record Item(string? Uid, Moment Start, int Days, string Title, string? Rule, HashSet<DateTime> Excluded, bool Change);

    public static Result Parse(string text, DateTime now, string source, TimeZoneInfo? localZone = null)
    {
        var local = localZone ?? TimeZoneInfo.Local;
        var from = now.Date.AddDays(-30);
        var until = now.Date.AddDays(366);
        var items = new List<Item>();
        var skipped = 0;
        var zones = new Dictionary<string, TimeZoneInfo?>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, (string Value, Dictionary<string, string> Params)>? ev = null;
        var exdates = new List<(string Value, Dictionary<string, string> Params)>();
        var replaces = new HashSet<(string Uid, DateTime? Day)>();
        // A changed (moved, renamed or cancelled) occurrence of a repeating event comes as its own VEVENT with the
        // series' UID and a RECURRENCE-ID naming the date it replaces; the series' own copy of that date is dropped.
        var changes = new List<(string Uid, Moment Original, bool Cancelled)>();
        var series = new Dictionary<string, Moment>(StringComparer.Ordinal);
        var nested = 0;

        foreach (var line in Unfold(text))
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase)) { ev = new(StringComparer.OrdinalIgnoreCase); exdates.Clear(); nested = 0; continue; }
            if (ev is null) continue;
            // Skip the insides of alarms and other sub-blocks: their properties are not the event's.
            if (line.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) { nested++; continue; }
            if (line.StartsWith("END:", StringComparison.OrdinalIgnoreCase) && nested > 0) { nested--; continue; }
            if (nested > 0) continue;
            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                var cancelled = ev.TryGetValue("STATUS", out var status) && status.Value.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase);
                var item = Read(ev, exdates, zones, local);
                var uid = Uid(ev);
                if (cancelled || item is null) skipped++;
                else items.Add(item);
                if (uid is not null && ev.TryGetValue("RECURRENCE-ID", out var rid))
                {
                    if (When(rid.Value, rid.Params, zones) is { } original) changes.Add((uid, original, cancelled));
                }
                else if (uid is not null && (cancelled || item is not null))
                {
                    if (item is not null) series.TryAdd(uid, item.Start);
                    // A single event from before the window is history, not a change: an old copy of it stays.
                    if (cancelled || item!.Rule is not null || item.Start.At >= from) replaces.Add((uid, null));
                }
                ev = null;
                continue;
            }
            if (Property(line) is not { } p) continue;
            if (p.Name.Equals("EXDATE", StringComparison.OrdinalIgnoreCase))
                foreach (var v in p.Value.Split(',')) exdates.Add((v, p.Params));
            else if (!ev.ContainsKey(p.Name)) ev[p.Name] = (p.Value, p.Params);
        }

        var changed = new HashSet<(string, DateTime)>();
        foreach (var c in changes)
            if (series.TryGetValue(c.Uid, out var start)) changed.Add((c.Uid, c.Original.Beside(start, local).Date));
            else replaces.Add((c.Uid, c.Original.In(local).Date));   // the file has only this date of the series: the others stay

        // Days are worked out in the event's own zone and only then converted, so look a little past both ends.
        var (first, last) = (from.AddDays(-MaxDaysPerEvent - 2), until.AddDays(2));
        var dates = new List<(DateTime Day, TimeSpan? Time, Item Item)>();
        int budget = MaxDaysTried, firstOnly = 0, outOfReach = 0;
        foreach (var item in items)
        {
            var days = item.Rule is null ? null : Occurrences(item.Start, item.Rule, first, last, local, ref budget);
            var before = dates.Count;
            foreach (var day in days ?? [item.Start.At.Date])
            {
                if (day < first || day > last || item.Excluded.Contains(day)) continue;
                if (!item.Change && item.Uid is not null && changed.Contains((item.Uid, day))) continue;
                var at = (item.Start with { At = day + item.Start.At.TimeOfDay }).In(local);
                for (var i = 0; i < item.Days; i++)
                    if (at.Date.AddDays(i) is var d && d >= from && d <= until) dates.Add((d, item.Start.AllDay ? null : at.TimeOfDay, item));
            }
            var cutShort = item.Rule is not null && days is null;
            if (cutShort && dates.Count > before) firstOnly++;
            else if (cutShort) outOfReach++;
            if (dates.Count > MaxDates) break;
        }

        var truncated = dates.Count > MaxEvents;
        // Too many: what is still to come matters most, nearest first, then the most recent past.
        if (truncated) dates = dates.OrderBy(x => x.Day < now.Date).ThenBy(x => (x.Day - now.Date).Duration()).Take(MaxEvents).ToList();
        var events = dates.OrderBy(x => x.Day).ThenBy(x => x.Time)
            .Select(x => new CalendarEvent { Date = x.Day, Time = x.Time, Title = x.Item.Title, Uid = x.Item.Uid, Source = source }).ToList();
        return new Result(events, skipped) { Replaces = replaces, FirstDateOnly = firstOnly, OutOfReach = outOfReach, Truncated = truncated };
    }

    /// <summary>What to tell the user after an import that added and removed this many events.</summary>
    internal static (string Title, string Text) Report(Result r, int added, int removed, string file)
    {
        var (title, text) = r.Events.Count > 0 ? (Lang.T("Events imported"), added == 1 ? Lang.F($"{added} event from {file} is in the island's calendar now.") : Lang.F($"{added} events from {file} are in the island's calendar now."))
            : removed > 0 ? (Lang.T("Calendar updated"), removed == 1 ? Lang.F($"{file} has no dates left to add, so its old copy was removed from the island's calendar.") : Lang.F($"{removed} old copies were removed from the island's calendar, because {file} has no dates left to add."))
            : (Lang.T("No events found"), Lang.T("That file has no events between 30 days ago and a year from now."));
        if (r.Truncated) text += Lang.F($" The file has more dates than WinOrbit keeps, so only the nearest {MaxEvents.ToString("N0", CultureInfo.InvariantCulture)} were added.");
        if (r.FirstDateOnly > 0) text += r.FirstDateOnly == 1 ? Lang.F($" {r.FirstDateOnly} repeating event has a rule WinOrbit can't follow, so only its first date was added.")
            : Lang.F($" {r.FirstDateOnly} repeating events have rules WinOrbit can't follow, so only their first dates were added.");
        if (r.OutOfReach > 0) text += r.OutOfReach == 1 ? Lang.F($" {r.OutOfReach} repeating event was left out: WinOrbit can't follow the rule, and the first date isn't between 30 days ago and a year from now.")
            : Lang.F($" {r.OutOfReach} repeating events were left out: WinOrbit can't follow the rules, and the first dates aren't between 30 days ago and a year from now.");
        if (r.Skipped > 0) text += r.Skipped == 1 ? Lang.F($" {r.Skipped} cancelled or unreadable event was left out.") : Lang.F($" {r.Skipped} cancelled or unreadable events were left out.");
        return (title, text);
    }

    /// <summary>Long lines are folded onto following lines that start with a space or tab.</summary>
    internal static IEnumerable<string> Unfold(string text)
    {
        var sb = new StringBuilder();
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t')) { sb.Append(raw, 1, raw.Length - 1); continue; }
            if (sb.Length > 0) yield return sb.ToString();
            sb.Clear().Append(raw);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    /// <summary>"DTSTART;TZID=Europe/London:20261118T093000" → name, parameters, value.</summary>
    internal static (string Name, Dictionary<string, string> Params, string Value)? Property(string line)
    {
        // The value starts after the first colon that is not inside a quoted parameter.
        var quoted = false; var colon = -1;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == ':' && !quoted) { colon = i; break; }
        }
        if (colon <= 0) return null;
        var head = line[..colon].Split(';');
        var ps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in head.Skip(1))
        {
            var eq = part.IndexOf('=');
            if (eq > 0) ps[part[..eq]] = part[(eq + 1)..].Trim('"');
        }
        return (head[0].Trim(), ps, line[(colon + 1)..]);
    }

    internal static string Unescape(string s) =>
        s.Replace("\\n", " ").Replace("\\N", " ").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\").Trim();

    /// <summary>An ICS date or date-time, still in its own zone. Years before 1600 count as unreadable, which keeps date sums clear of year 1.</summary>
    private static Moment? When(string value, Dictionary<string, string> ps, Dictionary<string, TimeZoneInfo?> zones)
    {
        value = value.Trim();
        var ci = CultureInfo.InvariantCulture;
        if (value.Length == 8 || (ps.TryGetValue("VALUE", out var kind) && kind.Equals("DATE", StringComparison.OrdinalIgnoreCase)))
            return DateTime.TryParseExact(value[..Math.Min(8, value.Length)], "yyyyMMdd", ci, DateTimeStyles.None, out var d) && d.Year >= 1600 ? new(d, true, null) : null;

        if (!DateTime.TryParseExact(value.TrimEnd('Z'), ["yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm"], ci, DateTimeStyles.None, out var t) || t.Year < 1600) return null;
        return new(t, false, value.EndsWith('Z') ? TimeZoneInfo.Utc : ps.TryGetValue("TZID", out var tzid) ? Zone(tzid, zones) : null);
    }

    /// <summary>A TZID as Windows or IANA ("Europe/London", "W. Europe Standard Time", "/mozilla.org/…/Europe/Berlin"). Each is looked up once per file.</summary>
    private static TimeZoneInfo? Zone(string tzid, Dictionary<string, TimeZoneInfo?> zones)
    {
        if (zones.TryGetValue(tzid, out var zone) || zones.Count >= MaxZones) return zone;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(tzid, out zone) && tzid.Contains('/'))
            TimeZoneInfo.TryFindSystemTimeZoneById(string.Join('/', tzid.Split('/').TakeLast(2)), out zone);
        return zones[tzid] = zone;
    }

    private static string? Uid(Dictionary<string, (string Value, Dictionary<string, string> Params)> ev) =>
        ev.TryGetValue("UID", out var u) && u.Value.Trim() is { Length: > 0 } uid ? uid : null;

    private static Item? Read(Dictionary<string, (string Value, Dictionary<string, string> Params)> ev,
        List<(string Value, Dictionary<string, string> Params)> exdates, Dictionary<string, TimeZoneInfo?> zones, TimeZoneInfo local)
    {
        if (!ev.TryGetValue("DTSTART", out var dt) || When(dt.Value, dt.Params, zones) is not { } start) return null;
        var title = ev.TryGetValue("SUMMARY", out var sum) ? Unescape(sum.Value) : "";
        if (title.Length == 0) title = "Event";
        if (title.Length > 200) title = title[..200];

        // All-day events that span several days get one entry per day (up to two weeks).
        var days = 1;
        if (start.AllDay && ev.TryGetValue("DTEND", out var end) && When(end.Value, end.Params, zones) is { AllDay: true } e)
            days = Math.Clamp((int)(e.At - start.At).TotalDays, 1, MaxDaysPerEvent);

        var excluded = new HashSet<DateTime>();
        foreach (var x in exdates)
            if (When(x.Value, x.Params, zones) is { } m) excluded.Add(m.Beside(start, local).Date);
        var change = ev.ContainsKey("RECURRENCE-ID");
        return new Item(Uid(ev), start, days, title, !change && ev.TryGetValue("RRULE", out var rule) ? rule.Value : null, excluded, change);
    }

    /// <summary>
    /// The days a repeating event starts on, in its own zone, between <paramref name="from"/> and <paramref name="until"/>;
    /// null when the rule can't be followed exactly, and then only the first date is kept.
    /// FREQ DAILY / WEEKLY / MONTHLY / YEARLY with INTERVAL, COUNT, UNTIL and WKST, narrowed by BYDAY ("MO", and "2TU" or
    /// "-1FR" within a month or year), BYMONTHDAY and BYMONTH, and for months and years BYSETPOS ("the last weekday").
    /// <paramref name="budget"/> is how many days may still be tried.
    /// </summary>
    private static List<DateTime>? Occurrences(Moment start, string rrule, DateTime from, DateTime until, TimeZoneInfo local, ref int budget)
    {
        var r = rrule.Split(';').Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .GroupBy(p => p[0].Trim().ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First()[1].Trim().ToUpperInvariant());
        var first = start.At.Date;
        var last = until;
        if (r.TryGetValue("UNTIL", out var u))
        {
            if (When(u, [], []) is not { } end) return null;
            var stop = end.Beside(start, local);
            if (stop.Date < from) return [];   // over before the window: nothing is lost, whatever the rule
            if (!end.AllDay && !start.AllDay && stop.TimeOfDay < start.At.TimeOfDay) stop = stop.AddDays(-1);
            if (stop.Date < last) last = stop.Date;
        }

        var freq = r.GetValueOrDefault("FREQ", "");
        bool byMonth = freq == "MONTHLY", byYear = freq == "YEARLY";
        if (!byMonth && !byYear && freq is not ("DAILY" or "WEEKLY")) return null;
        if (r.Keys.Any(k => k is not ("FREQ" or "INTERVAL" or "COUNT" or "UNTIL" or "WKST" or "BYDAY" or "BYMONTH" or "BYMONTHDAY" or "BYSETPOS"))) return null;
        int interval = 1, count = int.MaxValue;
        if (r.TryGetValue("INTERVAL", out var n) && !(int.TryParse(n, out interval) && interval > 0)) return null;
        if (r.TryGetValue("COUNT", out var c) && !(int.TryParse(c, out count) && count > 0)) return null;
        if (DayOf(r.GetValueOrDefault("WKST", "MO")) is not { } firstDayOfWeek) return null;
        if (Numbers(r, "BYMONTH", 1, 12) is not { } months || Numbers(r, "BYMONTHDAY", -31, 31) is not { } monthDays
            || Numbers(r, "BYSETPOS", -366, 366) is not { } positions || Weekdays(r) is not { } weekdays) return null;
        if (!byMonth && !byYear && (positions.Count > 0 || weekdays.Any(w => w.Nth != 0))) return null;
        if (freq == "WEEKLY" && monthDays.Count > 0) return null;
        // "Yearly on the 20th" without a month: programs disagree on whether that means every month.
        if (byYear && monthDays.Count > 0 && months.Count == 0) return null;

        // What the rule leaves out comes from the first date. A 31st or 29 February skips the months without one, as calendars do.
        if (freq == "WEEKLY" && weekdays.Count == 0) weekdays.Add((0, first.DayOfWeek));
        if ((byMonth || byYear) && weekdays.Count == 0 && monthDays.Count == 0)
        {
            monthDays.Add(first.Day);
            if (byYear && months.Count == 0) months.Add(first.Month);
        }
        var nthInYear = byYear && months.Count == 0;

        bool Fits(DateTime d)
        {
            if (months.Count > 0 && !months.Contains(d.Month)) return false;
            var length = DateTime.DaysInMonth(d.Year, d.Month);
            if (monthDays.Count > 0 && !monthDays.Contains(d.Day) && !monthDays.Contains(d.Day - length - 1)) return false;
            if (weekdays.Count == 0) return true;
            var day = d.Day;
            if (nthInYear) (day, length) = (d.DayOfYear, DateTime.IsLeapYear(d.Year) ? 366 : 365);
            return weekdays.Contains((0, d.DayOfWeek)) || weekdays.Contains(((day - 1) / 7 + 1, d.DayOfWeek)) || weekdays.Contains(((day - length) / 7 - 1, d.DayOfWeek));
        }

        // Days, weeks, months or years are numbered, so an old series can jump straight to the window; only COUNT has to start at the beginning.
        var weekShift = ((int)firstDayOfWeek + 6) % 7;   // 1 January of year 1, day 0, was a Monday
        static int DayNumber(DateTime d) => (int)(d.Ticks / TimeSpan.TicksPerDay);
        long Period(DateTime d) => byYear ? d.Year : byMonth ? d.Year * 12 + d.Month - 1 : freq == "WEEKLY" ? (DayNumber(d) - weekShift) / 7 : DayNumber(d);
        var period = Period(first);
        if (!r.ContainsKey("COUNT") && first < from) period += (Period(from) - period) / interval * interval;

        var result = new List<DateTime>();
        for (; period <= Period(last); period += interval)
        {
            var (opens, length) = byYear ? (new DateTime((int)period, 1, 1), 366)
                : byMonth ? (new DateTime((int)(period / 12), (int)(period % 12) + 1, 1), 31)
                : freq == "WEEKLY" ? (DateTime.MinValue.AddDays(period * 7 + weekShift), 7) : (DateTime.MinValue.AddDays(period), 1);
            if (byYear && !DateTime.IsLeapYear(opens.Year)) length = 365;
            if (byMonth) length = DateTime.DaysInMonth(opens.Year, opens.Month);
            if ((budget -= length) < 0) return null;

            var days = Enumerable.Range(0, length).Select(i => opens.AddDays(i)).Where(Fits).ToList();
            for (var i = 0; i < days.Count; i++)
            {
                if (positions.Count > 0 && !positions.Contains(i + 1) && !positions.Contains(i - days.Count)) continue;
                if (days[i] < first) continue;
                if (days[i] > last || count-- == 0) return result;
                if (days[i] >= from) result.Add(days[i]);
            }
        }
        return result;
    }

    /// <summary>A rule part like "15,-1" as numbers: empty when the rule doesn't have it, null when it can't be read.</summary>
    private static HashSet<int>? Numbers(Dictionary<string, string> rule, string part, int min, int max)
    {
        var set = new HashSet<int>();
        if (rule.TryGetValue(part, out var list))
            foreach (var x in list.Split(','))
                if (int.TryParse(x, CultureInfo.InvariantCulture, out var n) && n != 0 && n >= min && n <= max) set.Add(n);
                else return null;
        return set;
    }

    /// <summary>BYDAY: "MO" is every Monday (Nth 0), "2TU" the second Tuesday, "-1FR" the last Friday. Null when it can't be read.</summary>
    private static HashSet<(int Nth, DayOfWeek Day)>? Weekdays(Dictionary<string, string> rule)
    {
        var set = new HashSet<(int, DayOfWeek)>();
        if (rule.TryGetValue("BYDAY", out var list))
            foreach (var x in list.Split(',').Select(x => x.Trim()))
            {
                var nth = 0;
                if (x.Length < 2 || DayOf(x[^2..]) is not { } day) return null;
                if (x.Length > 2 && !(int.TryParse(x[..^2], CultureInfo.InvariantCulture, out nth) && nth is not 0 and >= -53 and <= 53)) return null;
                set.Add((nth, day));
            }
        return set;
    }

    private static DayOfWeek? DayOf(string code) => code.Trim().ToUpperInvariant() switch
    {
        "MO" => DayOfWeek.Monday, "TU" => DayOfWeek.Tuesday, "WE" => DayOfWeek.Wednesday, "TH" => DayOfWeek.Thursday,
        "FR" => DayOfWeek.Friday, "SA" => DayOfWeek.Saturday, "SU" => DayOfWeek.Sunday, _ => null,
    };

    /// <summary>
    /// Merge imported events into the list: events from the same file with the same UID are replaced, so importing an
    /// updated export doesn't duplicate anything. <paramref name="replaces"/> (<see cref="Result.Replaces"/>) also clears
    /// events the file knows but has no dates for any more. Returns how many were added.
    /// </summary>
    public static int Merge(List<CalendarEvent> all, IReadOnlyList<CalendarEvent> imported, IReadOnlySet<(string Uid, DateTime? Day)>? replaces = null)
    {
        var uids = imported.Where(e => e.Uid is not null).Select(e => e.Uid!).ToHashSet(StringComparer.Ordinal);
        // Travel time was set here, not in the file, so it stays: with its day, or with the event when it has only one and moved.
        var travel = all.Where(e => e.Uid is not null && uids.Contains(e.Uid)).ToLookup(e => e.Uid!);
        foreach (var e in imported)
            if (e.Uid is not null && (travel[e.Uid].FirstOrDefault(x => x.Date == e.Date) ?? (travel[e.Uid].Count() == 1 ? travel[e.Uid].First() : null)) is { } old)
            {
                (e.TravelMinutes, e.Countdown) = (old.TravelMinutes, old.Countdown);
                if (old.Start == e.Start && old.Date == e.Date) e.Id = old.Id;   // the same event: its card isn't shown a second time
            }
        // A file that holds only some dates of a series says nothing about the rest: they stay, apart from a copy of what comes in now.
        var some = (replaces ?? new HashSet<(string Uid, DateTime? Day)>()).Where(r => r.Day is not null && !replaces!.Contains((r.Uid, null))).Select(r => r.Uid).ToHashSet(StringComparer.Ordinal);
        all.RemoveAll(e => e.Uid is not null && (replaces?.Contains((e.Uid, null)) == true || replaces?.Contains((e.Uid, e.Date)) == true
            || uids.Contains(e.Uid) && (!some.Contains(e.Uid) || imported.Any(n => n.Uid == e.Uid && n.Date == e.Date && n.Time == e.Time))));
        // Events without a UID: skip exact repeats of what is already there.
        var added = 0;
        foreach (var e in imported)
        {
            if (e.Uid is null && all.Any(x => x.Date == e.Date && x.Time == e.Time && x.Title == e.Title)) continue;
            all.Add(e);
            added++;
        }
        return added;
    }
}
