using WinOrbit.Core;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// When to set off for an event that takes travelling: the countdown on the closed island, the one card, and the line
/// about a timer that runs too long. Counted in UTC, so twenty minutes stay twenty minutes on the days the clocks change.
/// </summary>
internal static class LeaveBy
{
    /// <summary>The countdown shows for the last half hour; travel is twelve hours at most.</summary>
    internal const int Ahead = 30, Longest = 12 * 60;
    /// <summary>What a click on an event's time goes through in the calendar.</summary>
    private static readonly int[] Steps = [5, 10, 15, 20, 30, 45, 60, 90];

    /// <summary>A reminder set with "remind me" already names the moment itself.</summary>
    internal static bool Travels(CalendarEvent e) => e.TravelMinutes > 0 && e.Time is not null && !e.AtTimeOnly;

    /// <summary>
    /// A time on the wall in UTC. When the clocks go back it exists twice: the first one, so nobody is late. When they
    /// skip it, it counts on from the time before.
    /// </summary>
    internal static DateTime Utc(DateTime wall, TimeZoneInfo zone)
    {
        var t = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        var offset = zone.IsAmbiguousTime(t) ? zone.GetAmbiguousTimeOffsets(t).Max() : zone.GetUtcOffset(t);
        return DateTime.SpecifyKind(t - offset, DateTimeKind.Utc);
    }

    /// <summary>The leaving time in UTC, or null without travel minutes.</summary>
    internal static DateTime? At(CalendarEvent e, TimeZoneInfo zone) =>
        Travels(e) ? Utc(e.Start!.Value, zone).AddMinutes(-Math.Min(e.TravelMinutes, Longest)) : null;

    /// <summary>The next event to leave for within the half hour, and the minutes left (30 to 1).</summary>
    internal static (CalendarEvent Event, int Minutes)? Next(IEnumerable<CalendarEvent> all, DateTime utcNow, TimeZoneInfo zone)
    {
        (CalendarEvent, int)? next = null;
        var soonest = TimeSpan.MaxValue;
        foreach (var e in all)
        {
            if (At(e, zone) is not { } at || at - utcNow is var lead && (lead <= TimeSpan.FromSeconds(1) || lead >= soonest)) continue;
            var minutes = Math.Max(1, (int)Math.Ceiling((at - utcNow).TotalMinutes - 0.05));
            if (minutes <= Ahead) (next, soonest) = ((e, minutes), at - utcNow);
        }
        return next;
    }

    /// <summary>The clock wakes on the minute; half a minute covers a timer that is a little early.</summary>
    private static readonly TimeSpan Early = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Time to leave, or later because the PC slept or the island was open or hidden: this card is the only one, so it
    /// comes late rather than never. Not once the event has begun.
    /// </summary>
    internal static bool Due(CalendarEvent e, DateTime utcNow, TimeZoneInfo zone) =>
        At(e, zone) is { } at && at - utcNow <= Early && utcNow < Utc(e.Start!.Value, zone);

    /// <summary>
    /// One card for an event: once told, it speaks again only if the leaving time moves later, not when a longer travel
    /// time puts it further back. Islands on several screens tell it together; one that opens afterwards (a laptop taken
    /// off its dock on the way out) keeps quiet.
    /// </summary>
    internal static bool Fresh(Dictionary<(string Event, string Screen), (DateTime Leave, DateTime Shown)> told, CalendarEvent e, string screen, DateTime utcNow, TimeZoneInfo zone)
    {
        if (At(e, zone) is not { } at) return false;
        if (told.Any(t => t.Key.Event == e.Id && t.Value.Leave >= at && (t.Key.Screen == screen || utcNow - t.Value.Shown > TimeSpan.FromSeconds(5)))) return false;
        told[(e.Id, screen)] = (at, utcNow);
        return true;
    }

    /// <summary>
    /// The first thing in the calendar that a running timer would overrun by a minute or more, with the time to be ready
    /// by: the leaving time, or the start without travel.
    /// </summary>
    internal static (CalendarEvent Event, DateTime By)? Overrun(IEnumerable<CalendarEvent> all, DateTime endsUtc, DateTime utcNow, TimeZoneInfo zone)
    {
        (CalendarEvent Event, DateTime By)? first = null;
        foreach (var e in all)
        {
            if (e.AtTimeOnly || e.Start is not { } start || Math.Abs((start.Date - utcNow.Date).TotalDays) > 2) continue;
            var by = At(e, zone) ?? Utc(start, zone);
            if (by > utcNow && endsUtc >= by.AddMinutes(1) && !(first?.By <= by)) first = (e, by);
        }
        return first;
    }

    /// <summary>"Focus ends 15:50, you leave 15:40".</summary>
    internal static string OverrunLine(TimerMode mode, DateTime ends, DateTime by, bool travels, bool h24) =>
        (mode == TimerMode.Focus ? (travels ? Lang.F($"Focus ends {Fmt.Time(ends, h24)}, you leave {Fmt.Time(by, h24)}") : Lang.F($"Focus ends {Fmt.Time(ends, h24)}, event starts {Fmt.Time(by, h24)}")) : (travels ? Lang.F($"Timer ends {Fmt.Time(ends, h24)}, you leave {Fmt.Time(by, h24)}") : Lang.F($"Timer ends {Fmt.Time(ends, h24)}, event starts {Fmt.Time(by, h24)}")));

    /// <summary>One step longer; after the longest, none again.</summary>
    internal static int Step(int minutes) => Steps.FirstOrDefault(s => s > minutes);

    /// <summary>"20 min", "1 h", "1 h 30 min".</summary>
    internal static string Length(int minutes) =>
        minutes < 60 ? Lang.F($"{minutes} min") : $"{minutes / 60} h{(minutes % 60 > 0 ? Lang.F($" {minutes % 60} min") : "")}";
}
