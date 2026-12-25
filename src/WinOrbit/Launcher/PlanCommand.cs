using System.Globalization;
using System.Text.RegularExpressions;
using WinOrbit.Core;
using WinOrbit.Island;

namespace WinOrbit.Launcher;

/// <summary>
/// Plans in plain words, in the launcher and the calendar tab: "dentist fri 3pm", "call mum tomorrow 18:30",
/// "dentist tue 4pm leave 20 min before". The launcher has to be sure it is a plan and not a search, so a day alone
/// or a time alone needs a word people put in calendars. English only; everything stays on this PC.
/// </summary>
public static class PlanCommand
{
    /// <param name="Guess">What the words left open and WinOrbit filled in ("afternoon", "tomorrow"); empty when nothing.</param>
    public sealed record Plan(DateTime Date, TimeSpan? Time, int Travel, string Title, string Guess)
    {
        internal CalendarEvent Event() => new() { Date = Date, Time = Time, TravelMinutes = Travel, Title = Title };
    }

    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Week = @"(?<wd>mon(?:day)?|tue(?:s(?:day)?)?|wed(?:s|nesday)?|thu(?:rs?(?:day)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?)";
    private const string Month = @"(?<m>jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";
    private const string Number = @"(?<d>\d{1,2})(?:st|nd|rd|th)?";
    private const string Length = @"(?:half an hour|an hour|(?:\d{1,4}(?:[.,]\d{1,2})?\s*(?:hours?|hrs?|h|minutes?|mins?|m)\b\s*)+)";
    /// <summary>Where a day, a time or the leaving words stood, so what is left can be checked against its neighbours.</summary>
    private const char DayMark = '\u0001', Mark = '\u0002';

    private static readonly Regex Leave = new($@"(?<!\w)leave (?<dur>{Length})\s*(?:before|early|earlier|ahead)(?!\w)", Opt);
    private static readonly Regex Day = new(
        $@"(?<!['\w-])(?:on )?(?:(?:{Week},? )?(?:(?:the )?{Number}(?: of)? {Month}|{Month} {Number})(?:,? (?<y>20\d\d))?"
        + $@"|(?<rel>(?:the )?day after tomorrow|tom+or+ow|tmr|tmrw|today|tonight|this (?=morning|afternoon|evening))|(?<next>next )?(?:this )?{Week})(?: ?(?<part>morning|afternoon|evening|night))?(?!['\w-]|[:.]\d)", Opt);
    private static readonly Regex Clock = new(
        @"(?<![\w:.\-/])(?:(?<at>at |@ ?)?(?:(?<h>\d{1,2})(?:[:.](?<min>\d\d))? ?(?<ap>[ap])\.?m\b\.?|(?<h>\d{1,2}):(?<min>\d\d)|(?<noon>noon|midday))"
        + @"|(?<bare>(?<at>at |@ ?)(?<h>\d{1,2})(?=\W*$|\s*[\u0001\u0002])|(?<=^\W*)(?<at>at |@ ?)(?<h>\d{1,2})(?= )))(?![\w:\-/]|\.\d)", Opt);

    /// <summary>What is left says something about the time that was not understood; better no plan than a wrong one.</summary>
    private static readonly Regex Unclear = new(
        @"\b(?:every|each|till|until|midnight|half (?:past|\d)|quarter (?:to|past)|o'?clock|(?:next|this) (?:week|month|year)|in (?:\d+|an?|half an) (?:min(?:ute)?|hour|hr|day|week|month)s?|(?:on|the) \d+(?:st|nd|rd|th)|gmt|utc|bst|cet|est|edt|pst|pdt|pm)\b"
        + @"|\d:\d\d|\d ?[ap]\.?m\b|(?<!\w)\d{1,2}[/-]\d{1,2}|\u0001\s*(?:\d{1,2}(?=\s|$)|week\b)|\b(?:last|week|from|not) \u0001|\b(?:since|before|after|around|about) [\u0001\u0002]"
        + @"|\bleav(?:e|ing) (?:(?:at|by)\b|\d|an hour|half)|\bleave \u0002"
        + @"|\b(?:(?:mon|tues|wednes|thurs|fri|satur|sun|week)days|weekends)\b|\b(?:daily|weekly|fortnightly|monthly|yearly)\s*(?:[\u0001\u0002]|$)", Opt);
    /// <summary>"At half 3", "at 3ish": a time was meant, so it is no all-day event.</summary>
    private static readonly Regex LooseTime = new(@"\bat (?:\d|half\b)", Opt);
    private static readonly Regex Search = new(
        @"^(?:what|what's|whats|when|where|who|why|how|which|is|are|does|did|time|timers?|remind|alarm|clip)\b|\b(?:weather|forecast|news|sunrise|sunset|scores?|fixtures|highlights|traffic|trailer|lyrics|times)\b|^sat exam\b", Opt);

    private const string Nouns = @"dentist|doctor|gp|vet|physio|optician|hospital|clinic|haircut|barber|hairdresser|appointment|appt|check-?up|meeting|interview|stand-?up|lunch|dinner|breakfast|brunch|supper|drinks|party|birthday|anniversary|wedding|funeral|exam|lesson|lecture|rehearsal|gym|yoga|deadline|due|rent|bins";
    private static readonly Regex PlanWords = new($@"\b(?:{Nouns})$|^(?:{Nouns}) (?:with|at|for|to|in)\b|^(?:call|phone|visit|meet) (?!of\b|me\b)", Opt);
    private static readonly Regex Evening = new(@"\b(?:dinner|supper|drinks|party|film|movie|cinema|concert)\b", Opt);

    /// <summary>The plan in a launcher query, or null when it could be anything else.</summary>
    internal static Plan? Parse(string query, DateTime now)
    {
        if (Search.IsMatch(query.Trim()) || Read(query, now, null) is not { } p) return null;
        return p.Time is { } t && p.Date + t <= now ? null : p;
    }

    /// <summary>
    /// The words as a plan. With <paramref name="onDay"/> (the calendar tab, where typing already means adding) a time
    /// without a day belongs to that day, and any time counts. Null when there is no day or time, or it is unclear.
    /// </summary>
    internal static Plan? Read(string text, DateTime now, DateTime? onDay)
    {
        var rest = Regex.Replace(text, @"\s+", " ").Trim();
        if (rest.Length is 0 or > 160 || rest.Any(c => char.IsDigit(c) && !char.IsAscii(c))) return null;   // \d takes every script's digits, int.Parse only these

        var travel = 0;
        if (Leave.Match(rest) is { Success: true } leave)
        {
            var words = leave.Groups["dur"].Value.ToLowerInvariant();
            travel = words == "an hour" ? 60 : words == "half an hour" ? 30 : (int)Math.Round(Math.Min(TimerCommand.Duration(words)?.TotalMinutes ?? 0, 9999));
            if (travel is < 1 or > LeaveBy.Longest) return null;
            rest = Leave.Replace(rest, Mark.ToString(), 1);
        }
        var days = Day.Matches(rest);
        if (days.Count > 1) return null;
        rest = Day.Replace(rest, DayMark.ToString());
        var clocks = Clock.Matches(rest);
        if (clocks.Count > 1) return null;
        var (day, clock) = (days.FirstOrDefault(), clocks.FirstOrDefault());
        if (day is null && clock is null || clock is null && travel > 0) return null;
        rest = Clock.Replace(rest, Mark.ToString());
        if (Unclear.IsMatch(rest) || clock is null && LooseTime.IsMatch(rest)) return null;

        var title = Tidy(rest);
        if (title.Count(char.IsLetter) < 2) return null;
        var planned = PlanWords.IsMatch(title);
        var part = day?.Groups["part"].Value.ToLowerInvariant() ?? "";
        if (day?.Groups["rel"].Value.ToLowerInvariant() is "tonight") part = "night";
        // "Black friday" and "weather tomorrow" have a day too, and "3am eternal" or "shutdown at 11pm" a time.
        if (clock is null && (!planned || part.Length > 0)) return null;
        if (day is null && onDay is null && !planned) return null;

        var guesses = new List<string>();
        TimeSpan? time = null;
        if (clock is not null)
        {
            if (TimeOf(clock, part, title) is not { } read || !Fits(part, read.Time.Hours)) return null;
            time = read.Time;
            // "Gym at 7", typed at two in the afternoon: seven this evening.
            var today = day is null ? onDay is null && clock.Groups["bare"].Success : day.Groups["rel"].Value.Equals("today", StringComparison.OrdinalIgnoreCase);
            if (read.Guessed && today && now.Date + time <= now && time < TimeSpan.FromHours(12)) time += TimeSpan.FromHours(12);
            if (read.Guessed) guesses.Add(time.Value.Hours switch { < 12 => Lang.T("morning"), 12 => Lang.T("midday"), < 18 => Lang.T("afternoon"), _ => Lang.T("evening") });
        }
        DateTime date;
        if (day is not null)
        {
            if (DateOf(day, time, now) is not { } found) return null;
            date = found.Date;
            if (found.Guess.Length > 0) guesses.Insert(0, found.Guess);
        }
        else if (onDay is { } picked) date = picked.Date;
        else if (now.Date + time > now) date = now.Date;
        else { date = now.Date.AddDays(1); guesses.Insert(0, Lang.T("tomorrow")); }
        return new(date, time, travel, title, string.Join(", ", guesses));
    }

    /// <summary>"Tomorrow morning 5pm" contradicts itself, and one o'clock "fri night" is Saturday already: no plan rather than a wrong one.</summary>
    private static bool Fits(string part, int hour) => part switch
    {
        "morning" => hour < 12, "afternoon" => hour is >= 12 and < 19, "evening" => hour >= 16, "night" => hour >= 17, _ => true
    };

    private static string Tidy(string rest)
    {
        var t = Regex.Replace(rest, @"[\u0001\u0002\s]+", " ").Trim(' ', ',', '.', ';', '-', '!');
        t = Regex.Replace(t, @"^(?:(?:at|on|for|by)\b[\s,]*)+|(?:[\s,]+(?:at|on|for|by|from|and))+$", "", Opt).Trim(' ', ',');
        t = t.Replace(" ,", ",");
        return t.Length == 0 ? t : char.ToUpper(t[0], CultureInfo.CurrentCulture) + t[1..];
    }

    /// <summary>
    /// "3pm", "15:30" and "08:30" say it all. "3:30" and "at 5" don't: the part of the day decides, else 1–6 is taken
    /// as the afternoon and 7–11 as the morning (as reminders do), or the evening for a dinner.
    /// </summary>
    private static (TimeSpan Time, bool Guessed)? TimeOf(Match m, string part, string title)
    {
        if (m.Groups["noon"].Success) return (TimeSpan.FromHours(12), false);
        var hour = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture);
        var minute = m.Groups["min"].Success ? int.Parse(m.Groups["min"].Value, CultureInfo.InvariantCulture) : 0;
        if (minute > 59 || hour > 23) return null;
        if (m.Groups["ap"].Success)
            return hour is < 1 or > 12 ? null : (new TimeSpan(hour % 12 + (m.Groups["ap"].Value is "p" or "P" ? 12 : 0), minute, 0), false);
        if (hour is 0 or > 12 || m.Groups["h"].Value[0] == '0') return (new TimeSpan(hour, minute, 0), false);
        if (hour == 12) return part == "night" ? null : (new TimeSpan(12, minute, 0), part.Length == 0);
        var late = part.Length > 0 ? part != "morning" : hour <= 6 || Evening.IsMatch(title);
        return (new TimeSpan(late ? hour + 12 : hour, minute, 0), part.Length == 0);
    }

    /// <summary>The next day the words fit, and what had to be guessed about it.</summary>
    private static (DateTime Date, string Guess)? DateOf(Match m, TimeSpan? time, DateTime now)
    {
        var today = now.Date;
        var over = time is { } t && today + t <= now;
        var rel = m.Groups["rel"].Value.ToLowerInvariant();
        if (rel.Length > 0) return (today.AddDays(rel.Contains("after ") ? 2 : rel is "today" or "tonight" || rel.StartsWith("this") ? 0 : 1), "");
        int Third(string names, string group) => names.IndexOf(m.Groups[group].Value[..3].ToLowerInvariant(), StringComparison.Ordinal) / 3;
        DayOfWeek? named = m.Groups["wd"].Success ? (DayOfWeek)Third("sunmontuewedthufrisat", "wd") : null;

        if (!m.Groups["m"].Success)
        {
            var ahead = ((int)named!.Value - (int)today.DayOfWeek + 7) % 7;
            if (m.Groups["next"].Success)   // people mean two different days by it; the one in next week, Monday to Sunday
                return (today.AddDays(7 - ((int)today.DayOfWeek + 6) % 7 + ((int)named.Value + 6) % 7), Lang.T("next week"));
            return ahead > 0 ? (today.AddDays(ahead), "") : over ? (today.AddDays(7), "") : (today, Lang.T("today"));
        }
        var month = Third("janfebmaraprmayjunjulaugsepoctnovdec", "m") + 1;
        var number = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
        var (from, to) = m.Groups["y"].Success && int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture) is var y ? (y, y) : (today.Year, today.Year + 8);   // eight: 29 February
        for (var year = from; year <= to; year++)
        {
            if (number < 1 || number > DateTime.DaysInMonth(year, month)) continue;
            var date = new DateTime(year, month, number);
            if (date < today || date == today && over) continue;
            return named is null || date.DayOfWeek == named ? (date, m.Groups["y"].Success || (date - today).TotalDays <= 300 ? "" : $"{year}") : null;   // "sat 3 jan" when the 3rd is a Sunday
        }
        return null;
    }

    private static readonly Regex Written = new(@"(?<!\d)(?:(?<iso>20\d\d-\d{1,2}-\d{1,2})|(?<own>\d{1,4}[/.]\d{1,2}[/.]\d{2,4}))(?![\d/.-])", Opt);

    /// <summary>
    /// A day with or without a name, for counting to it: "Physics exam 12 June", "friday", "Trip 2027-03-01", "christmas",
    /// "eid". The title is empty when only a day was written. Null when there is no day, or more than one, or it is over.
    /// </summary>
    internal static (DateTime Date, string Title)? NamedDay(string text, DateTime now)
    {
        var rest = Regex.Replace(text, @"\s+", " ").Trim();
        if (rest.Length is 0 or > 160 || rest.Any(c => char.IsDigit(c) && !char.IsAscii(c))) return null;
        if (Written.Match(rest) is { Success: true } w)
        {
            // Slashes and dots are read the way this PC writes dates: 3/4 is a different day in London and New York.
            var read = w.Groups["iso"].Success ? DateTime.TryParseExact(w.Value, "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)
                : DateTime.TryParse(w.Value, Services.Fmt.Typed, DateTimeStyles.None, out on);
            return read && on.Date >= now.Date ? (on.Date, Tidy(Written.Replace(rest, DayMark.ToString(), 1))) : null;
        }
        var days = Day.Matches(rest);
        if (days.Count > 0)
        {
            // "SAT exam 14 March", "Sunday league final 2 May": the day is the one with a month, the other is part of the name.
            var dated = days.Where(d => d.Groups["m"].Success).ToList();
            var day = days.Count == 1 ? days[0] : dated.Count == 1 ? dated[0] : null;
            return day is not null && DateOf(day, null, now) is { } found ? (found.Date, Tidy(rest[..day.Index] + DayMark + rest[(day.Index + day.Length)..])) : null;
        }
        return Feast(rest, now.Date);
    }

    /// <summary>
    /// Days people call by name, whatever they celebrate. The Islamic ones go by the Umm al-Qura calendar; where the moon
    /// is sighted they can be a day off. Hebrew days are given by their (first) daytime: they begin the evening before.
    /// </summary>
    internal static (DateTime Date, string Title)? Feast(string name, DateTime today)
    {
        name = name.ToLowerInvariant().Replace('-', ' ').Replace("’", "'");
        (int Month, int Day, string Title)? fixedDay = name switch
        {
            "christmas" or "christmas day" or "xmas" => (12, 25, "Christmas"),
            "christmas eve" => (12, 24, "Christmas Eve"),
            "new year" or "new year's" or "new years" or "new year's day" or "new years day" => (1, 1, "New Year"),
            "new year's eve" or "new years eve" => (12, 31, "New Year's Eve"),
            "halloween" => (10, 31, "Halloween"),
            "valentine's day" or "valentines day" or "valentine's" or "valentines" => (2, 14, "Valentine's Day"),
            _ => null
        };
        if (fixedDay is { } f)
        {
            var day = new DateTime(today.Year, f.Month, f.Day);
            return (day < today ? day.AddYears(1) : day, f.Title);
        }
        if (Moving(name) is { } moves)
        {
            var days = new[] { today.Year, today.Year + 1 }.Select(moves.Day).OfType<DateTime>().Where(d => d >= today).ToList();
            return days.Count > 0 ? (days[0], moves.Title) : null;
        }
        (int Month, int Day, string Title)[] moon = name switch
        {
            "ramadan" or "ramadhan" => [(9, 1, "Ramadan")],
            "eid" => [(10, 1, "Eid al-Fitr"), (12, 10, "Eid al-Adha")],
            "eid al fitr" or "eid ul fitr" => [(10, 1, "Eid al-Fitr")],
            "eid al adha" or "eid ul adha" => [(12, 10, "Eid al-Adha")],
            _ => []
        };
        var calendar = new UmAlQuraCalendar();
        if (moon.Length == 0 || today < calendar.MinSupportedDateTime || today > calendar.MaxSupportedDateTime.AddYears(-2)) return null;
        var year = calendar.GetYear(today);
        return moon.SelectMany(m => new[] { year, year + 1 }.Select(y => (Date: calendar.ToDateTime(y, m.Month, m.Day, 0, 0, 0, 0), m.Title)))
            .Where(d => d.Date >= today).MinBy(d => d.Date);
    }

    /// <summary>Days with another date every year, by the year they fall in. Null where the calendar has no answer.</summary>
    private static (string Title, Func<int, DateTime?> Day)? Moving(string name) => name switch
    {
        "easter" or "easter sunday" => ("Easter", y => Easter(y)),
        "good friday" => ("Good Friday", y => Easter(y).AddDays(-2)),
        "pancake day" or "shrove tuesday" => ("Pancake Day", y => Easter(y).AddDays(-47)),
        "thanksgiving" => ("Thanksgiving", y => new DateTime(y, 11, 1) is var first ? first.AddDays((DayOfWeek.Thursday - first.DayOfWeek + 7) % 7 + 21) : null),
        "lunar new year" or "chinese new year" or "spring festival" => ("Lunar New Year", LunarNewYear),
        "diwali" or "deepavali" => ("Diwali", y => y >= 2026 && y - 2026 < Diwali.Length ? new DateTime(y, Diwali[y - 2026] / 100, Diwali[y - 2026] % 100) : null),
        "hanukkah" or "chanukah" => ("Hanukkah", y => Hebrew(y + 3761, 3, 25)),
        "passover" or "pesach" => ("Passover", y => Hebrew(y + 3760, 7, 15)),
        "rosh hashanah" => ("Rosh Hashanah", y => Hebrew(y + 3761, 1, 1)),
        "yom kippur" => ("Yom Kippur", y => Hebrew(y + 3761, 1, 10)),
        _ => null
    };

    /// <summary>Month and day of Diwali from 2026 on: it goes by the new moon over India, with rules no calendar in .NET knows.</summary>
    private static readonly int[] Diwali = [1108, 1029, 1017, 1105, 1026, 1114, 1102];

    /// <summary>Western Easter: the Sunday after the first full moon of spring, by the church's sums (Meeus, Jones and Butcher).</summary>
    internal static DateTime Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100;
        var h = (19 * a + b - b / 4 - (b - (b + 8) / 25 + 1) / 3 + 15) % 30;
        var l = (32 + 2 * (b % 4) + 2 * (c / 4) - h - c % 4) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var n = h + l - 7 * m + 114;
        return new DateTime(year, n / 31, n % 31 + 1);
    }

    private static DateTime? LunarNewYear(int year)
    {
        var calendar = new ChineseLunisolarCalendar();
        return year >= calendar.MinSupportedDateTime.Year + 1 && year <= calendar.MaxSupportedDateTime.Year - 1 ? calendar.ToDateTime(year, 1, 1, 0, 0, 0, 0) : null;
    }

    /// <summary>A Hebrew date; its months are counted from Tishrei, and <paramref name="month"/> as in a year without a second Adar.</summary>
    private static DateTime? Hebrew(int year, int month, int day)
    {
        var calendar = new HebrewCalendar();
        if (year < 5600 || year > 5990) return null;
        return calendar.ToDateTime(year, month > 6 && calendar.IsLeapYear(year) ? month + 1 : month, day, 0, 0, 0, 0);
    }

    /// <summary>"Fri 1 Jan, 15:00, leave 14:40": the whole of what was understood.</summary>
    internal static string Said(Plan p, DateTime now, bool h24, TimeZoneInfo zone)
    {
        // The island's clock leaves am and pm out; here they are the point.
        string At(DateTime t) => Services.Fmt.Said(t, h24);
        string On(DateTime d) => Services.Fmt.On(d, (d - now).TotalDays > 300 ? "ddd d MMM yyyy" : "ddd d MMM");
        if (p.Time is not { } time) return Lang.F($"{On(p.Date)}, all day");
        var said = $"{On(p.Date)}, {At(p.Date + time)}";
        if (LeaveBy.At(p.Event(), zone) is not { } utc) return said;
        var leave = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        return Lang.F($"{said}, leave {At(leave)}{(leave.Date == p.Date ? "" : Lang.F($" on {On(leave.Date)}"))}");
    }

    internal static LauncherItem? Item(string query)
    {
        var now = DateTime.Now;
        if (Parse(query, now) is not { } p) return null;
        var said = Said(p, now, Hub.Settings.General.Use24Hour, TimeZoneInfo.Local);
        var sub = Lang.F($"{(p.Guess.Length > 0 ? Lang.F($"Guessed: {p.Guess} · ") : "")}Goes in the island's calendar");
        if (p.Time is not null && !Hub.Settings.Island.EventReminders) sub += Lang.T(" · event reminders are off, so no card will show");
        else if (LeaveBy.At(p.Event(), TimeZoneInfo.Local) <= DateTime.UtcNow) sub += Lang.T(" · that leaving time has passed");
        return new LauncherItem
        {
            // The lowest score there is: every app, setting and file that fits comes first.
            Kind = ItemKind.Action, Key = "act:plan", Title = Lang.F($"Add {said}: {p.Title}"), Subtitle = sub, Glyph = Design.Glyph.Calendar, Score = 1,
            Run = () =>
            {
                Hub.Store.Data.Events.Add(p.Event());
                Hub.Store.SaveData();
                Hub.Island.RefreshCalendar();
                Hub.Island.Peek(Design.Glyph.Calendar, Lang.F($"Added {said}"));
            }
        };
    }
}
