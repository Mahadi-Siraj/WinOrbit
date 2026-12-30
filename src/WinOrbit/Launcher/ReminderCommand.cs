using System.Globalization;
using System.Text.RegularExpressions;
using WinOrbit.Core;

namespace WinOrbit.Launcher;

/// <summary>
/// Reminders typed into the launcher: "remind me in 20 min to stretch", "remind me at 15:30 to call the bank",
/// "remind me tomorrow at 9 stand-up", "remind me to water the plants at 6pm". They are saved as calendar events
/// that show one card in the island at that minute (<see cref="CalendarEvent.AtTimeOnly"/>). Stays on this PC.
/// </summary>
public static class ReminderCommand
{
    private const string Dur = @"(?:[0-9]+(?:[.,][0-9]+)?\s*(?:hours?|hrs?|h|minutes?|mins?|m|seconds?|secs?|s)\b\s*)+";
    private const string Time = @"[0-9]{1,2}(?:[:.][0-9]{2})?\s*(?:a\.?m\.?|p\.?m\.?)?";
    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex InFirst = new($@"^remind(?: me)? in (?<dur>{Dur})(?:to )?(?<text>.+)$", Opt);
    private static readonly Regex AtFirst = new($@"^remind(?: me)? (?:(?<day>today|tomorrow) )?(?:at )?(?<time>{Time})(?: (?<day2>today|tomorrow))? (?:to )?(?<text>.+)$", Opt);
    private static readonly Regex InLast = new($@"^remind(?: me)? (?:to )?(?<text>.+?) in (?<dur>{Dur})$", Opt);
    private static readonly Regex AtLast = new($@"^remind(?: me)? (?:(?<day>today|tomorrow) )?(?:to )?(?<text>.+?) (?:(?<day>today|tomorrow) )?at (?<time>{Time})(?: (?<day2>today|tomorrow))?$", Opt);
    private static readonly Regex TimeParts = new(@"^([0-9]{1,2})(?:[:.]([0-9]{2}))?\s*(a\.?m\.?|p\.?m\.?)?$", Opt);

    internal const string Weekday = "mon(?:day)?|tue(?:s(?:day)?)?|wed(?:s|nesday)?|thu(?:rs?(?:day)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?";
    internal const string Month = "jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?";
    private const string Nth = "[0-9]{1,2}(?:st|nd|rd|th)?";
    private const string OtherDay = $@"(?:{Weekday}|today|tomorrow|tonight|weekend|(?:the )?{Nth}(?: of)? (?:{Month})|(?:{Month}) {Nth}|{Nth}[/.-][0-9]{{1,2}}(?:[/.-][0-9]{{2,4}})?|(?:the )?[0-9]{{1,2}}(?:st|nd|rd|th))";
    /// <summary>
    /// A day that wasn't understood, in what is left: "pay rent on friday", "friday to pay rent", "pills every day". No reminder
    /// is better than one on the wrong day. "Pack for tomorrow" and "sit in the sun" are only what it is about.
    /// </summary>
    private static readonly Regex Elsewhen = new(
        $@"\b(?:on|next|this|every|each) {OtherDay}\b|\b(?:every|each) (?:other |[0-9]+ |two |three )?(?:mins?|minutes?|hours?|days?|weeks?|months?|years?|weekdays?|morning|afternoon|evening|night)\b"
        + $@"|^(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|tonight|{OtherDay} to)\b|(?<!\b(?:for|about|before|the|until|till|my|of|from|since|last|a|per|with) )\b(?:{OtherDay}|next (?:week|month|year)|(?:mon|tues|wednes|thurs|fri|satur|sun|week)days|daily|weekly|monthly)$", Opt);

    public sealed record Reminder(DateTime When, string Text);

    internal static Reminder? Parse(string query, DateTime now)
    {
        var q = Regex.Replace(query.Trim(), @"\s+", " ");
        if (q.Length > 160 || !q.StartsWith("remind", StringComparison.OrdinalIgnoreCase)) return null;

        foreach (var re in new[] { InFirst, InLast })
        {
            var m = re.Match(q);
            if (!m.Success || TimerCommand.Duration(m.Groups["dur"].Value) is not { } d) continue;
            if (d > TimeSpan.FromDays(7)) return null;
            var when = RoundToMinute(After(now, d));
            if (when <= now) when = when.AddMinutes(1);
            return Make(when, m.Groups["text"].Value);
        }
        foreach (var re in new[] { AtFirst, AtLast })
        {
            var m = re.Match(q);
            if (!m.Success) continue;
            var timeText = m.Groups["time"].Value.Trim();
            var explicitAt = re == AtLast || Regex.IsMatch(q, @"\bat " + Regex.Escape(timeText), Opt);
            var day = (m.Groups["day"].Success ? m.Groups["day"].Value : m.Groups["day2"].Value).ToLowerInvariant();
            if (Resolve(timeText, day, explicitAt, now) is not { } when) continue;
            if (Elsewhen.IsMatch(m.Groups["text"].Value.Trim())) return null;
            return Make(when, m.Groups["text"].Value);
        }
        return null;
    }

    private static Reminder? Make(DateTime when, string text)
    {
        text = text.Trim().TrimEnd('.', '!', ',');
        if (text.StartsWith("to ", StringComparison.OrdinalIgnoreCase)) text = text[3..].Trim();
        if (text.Length == 0 || text.Equals("me", StringComparison.OrdinalIgnoreCase)) return null;   // "remind me in 20 min" — of what?
        return new(when, char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..]);
    }

    /// <summary>
    /// The wall-clock time a length from now. Where the clocks go forward in between, the plain sum names a time too early,
    /// so the later of it and the real one is taken. (Where they go back, the plain sum is the later one and stays.)
    /// </summary>
    internal static DateTime After(DateTime now, TimeSpan length, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        var wall = now + length;
        var from = DateTime.SpecifyKind(now, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(from)) return wall;
        var real = TimeZoneInfo.ConvertTimeFromUtc(TimeZoneInfo.ConvertTimeToUtc(from, zone) + length, zone);
        return real > wall ? DateTime.SpecifyKind(real, now.Kind) : wall;
    }

    private static DateTime RoundToMinute(DateTime t) =>
        new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, t.Kind).AddMinutes(t.Second >= 30 ? 1 : 0);

    /// <summary>
    /// "15:30", "9.15am", "6pm"; a bare hour ("at 5") needs the word "at" and means the next 5 o'clock — 5:00 or
    /// 17:00, whichever comes first (tomorrow: 1–6 are afternoon, 7–12 morning). A time already past today is tomorrow.
    /// </summary>
    internal static DateTime? Resolve(string timeText, string day, bool explicitAt, DateTime now)
    {
        var m = TimeParts.Match(timeText.Trim());
        if (!m.Success) return null;
        var hour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var minute = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        if (minute > 59) return null;
        var today = now.Date;
        var start = day == "tomorrow" ? today.AddDays(1) : today;
        if (!explicitAt && !m.Groups[2].Success && !m.Groups[3].Success) return null;   // "remind me 3 books", "remind me 20 minutes before" are not times

        if (m.Groups[3].Success)
        {
            if (hour is < 1 or > 12) return null;
            hour = hour % 12 + (char.ToLowerInvariant(m.Groups[3].Value[0]) == 'p' ? 12 : 0);
        }
        else if (!m.Groups[2].Success && hour is >= 1 and <= 12)
        {
            if (day == "tomorrow") return start.AddHours(hour <= 6 ? hour + 12 : hour);
            var morning = today.AddHours(hour % 12);
            var evening = morning.AddHours(12);
            if (hour == 12) { morning = today.AddHours(12); evening = today.AddDays(1); }
            if (day != "today" && morning <= now && evening <= now) return morning.AddDays(1);
            return morning > now ? morning : evening > now && (day != "today" || evening.Date == today) ? evening : null;
        }
        else if (hour > 23) return null;

        var when = start.AddHours(hour).AddMinutes(minute);
        if (when <= now)
        {
            if (day.Length > 0) return null;                            // "today at 9" when it's already 10
            when = when.AddDays(1);
        }
        return when;
    }

    /// <summary>"in 20 minutes", "today", "tomorrow", "Fri 21 Nov".</summary>
    internal static string When(DateTime when, DateTime now)
    {
        var minutes = (int)Math.Round((when - now).TotalMinutes);
        if (minutes < 60 && when.Date == now.Date) return minutes <= 1 ? Lang.T("in a minute") : Lang.F($"in {minutes} minutes");
        if (when.Date == now.Date) return Lang.T("today");
        if (when.Date == now.Date.AddDays(1)) return Lang.T("tomorrow");
        return Services.Fmt.On(when, "ddd d MMM");
    }

    internal static LauncherItem? Item(string query)
    {
        var now = DateTime.Now;
        if (Parse(query, now) is not { } r) return null;
        var at = Services.Fmt.Said(r.When, Hub.Settings.General.Use24Hour);
        var sub = Lang.F($"{Lang.Capital(When(r.When, now))} · a card in the island at that time");
        if (!Hub.Settings.Island.EventReminders) sub = Lang.T("Event reminders are off (Dynamic Island settings), so no card will show");
        return new LauncherItem
        {
            Kind = ItemKind.Action, Key = "act:remind", Title = Lang.F($"Remind me at {at}: {r.Text}"), Subtitle = sub, Glyph = Design.Glyph.Clock, Score = 10_000,
            Run = () =>
            {
                Hub.Store.Data.Events.Add(new CalendarEvent { Date = r.When.Date, Time = r.When.TimeOfDay, Title = r.Text, AtTimeOnly = true });
                Hub.Store.SaveData();
                Hub.Island.RefreshCalendar();
                Hub.Island.Peek(Design.Glyph.Clock, Lang.F($"Reminder set for {at}"));
            }
        };
    }
}
