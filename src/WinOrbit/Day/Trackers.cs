using System.Globalization;
using WinOrbit.Core;
using WinOrbit.Services;

namespace WinOrbit.Day;

/// <summary>Where a tracker stands on a day, ready to be shown.</summary>
/// <param name="Big">The number itself.</param>
/// <param name="Under">What it is measured against; may be empty.</param>
/// <param name="Level">0 to 1 is the way to the goal; it may be more. Without a goal: 1 as soon as there is anything.</param>
/// <param name="Least">Where the weekly minimum lies on that way; 0: there is none.</param>
internal sealed record TrackerState(DayKind Kind, string Name, string Big, string Under, double Level, bool Done = false, bool Running = false, double Least = 0)
{
    /// <summary>The seven days of the week, for a tick.</summary>
    internal bool[] Week { get; init; } = [];
    internal int DayOfWeek { get; init; } = -1;
    /// <summary>The newest values, oldest first.</summary>
    internal double[] Values { get; init; } = [];
    internal double In { get; init; }
    internal double Out { get; init; }

    /// <summary>All of it in words.</summary>
    internal string Say => $"{Name}: {Big}{(Under.Length > 0 ? $", {Under}" : "")}{(Done && Kind.Measure is not (Trackers.Tick or Trackers.Steps) ? Lang.T(", goal reached") : "")}";
}

/// <summary>
/// What can be kept track of, and the sums behind it. Everybody has their own list: it begins with study, work, business and
/// water, and each of them can be changed, moved or put away.
/// </summary>
internal static class Trackers
{
    internal const string Time = "time", Count = "count", Tick = "tick", Steps = "steps", Number = "number", Money = "money", Water = "water";
    internal static readonly string[] Measures = [Time, Count, Tick, Steps, Number, Money];

    /// <summary>More than this no screen can show at once.</summary>
    internal const int Most = 12;
    /// <summary>How many the island and the widgets have room for.</summary>
    internal const int Front = 3;
    internal const int KeepMarks = 5000;
    private const int ShownValues = 12;

    // ----- ready to use -----

    private static DayKind K(string id, string name, string measure, double goal, string colour, bool weekly = false, string unit = "", double least = 0) => new()
    {
        Id = id, Name = name, Measure = measure, Goal = measure == Time ? 0 : goal, GoalMinutes = measure == Time ? (int)goal : 0, Colour = colour, Weekly = weekly, Unit = unit, Least = least
    };

    /// <summary>Trackers that only need a press to be there. Their ids stay the same, so one that comes back has all it had.</summary>
    internal static readonly DayKind[] Ready =
    [
        K("study", Lang.Key("Study"), Time, 120, ""),
        K("work", Lang.Key("Work"), Time, 240, ""),
        K("business", Lang.Key("Business"), Time, 60, ""),
        K("gym", Lang.Key("Gym"), Tick, 3, "timer", weekly: true),
        K("read", Lang.Key("Reading"), Count, 20, "files", unit: Lang.Key("pages")),
        K("course", Lang.Key("Course"), Steps, 40, "brightness", unit: Lang.Key("lessons")),
        K("scores", Lang.Key("Test scores"), Number, 0, "ai", unit: "%"),
        K("practice", Lang.Key("Practice"), Time, 30, "music"),
        K("walk", Lang.Key("Walk"), Time, 30, "sound"),
        K("sleep", Lang.Key("Sleep"), Number, 8, "ai", unit: "h"),
        K("weight", Lang.Key("Weight"), Number, 0, "files", unit: "kg"),
        K("vitamins", Lang.Key("Vitamins"), Tick, 0, "brightness"),
        K("calm", Lang.Key("A quiet ten minutes"), Tick, 0, "study"),
        K("early", Lang.Key("Early to bed"), Tick, 0, "download"),
        K("money", Lang.Key("Money"), Money, 0, "sound"),
        K("stock", Lang.Key("Share price"), Number, 0, "download"),
    ];

    /// <summary>A whole list to begin with.</summary>
    internal static readonly (string Name, string[] Ids)[] Sets =
    [
        (Lang.Key("Everyday"), ["study", "work", "business", Water]),
        (Lang.Key("Student"), ["study", "read", "course", "scores", "early", Water]),
        (Lang.Key("Job"), ["work", "calm", "walk", Water]),
        (Lang.Key("Fitness"), ["gym", "walk", "sleep", "weight", Water]),
        (Lang.Key("Money"), ["work", "business", "money", "stock"]),
        (Lang.Key("Habits"), ["read", "calm", "vitamins", "early", Water]),
    ];

    internal static DayKind Glass(DaySettings s) => new() { Id = Water, Name = DaySettings.NameOf(Water), Measure = Count, Goal = Math.Clamp(s.WaterGoal, 1, 30), Colour = Water, Unit = Lang.T("glasses"), Away = !s.Water };

    internal static List<DayKind> Shown(DaySettings s)
    {
        var list = s.Kinds.Where(k => k is { Away: false, Id.Length: > 0 }).DistinctBy(k => k.Id).ToList();
        if (s.Water) list.Add(Glass(s));
        return list;
    }

    /// <summary>Puts a ready one (or one that was put away) at the end of the list.</summary>
    internal static void Show(DaySettings s, string id)
    {
        if (id == Water) { s.Water = true; return; }
        var kind = s.Kinds.FirstOrDefault(k => k?.Id == id);
        if (kind is null)
        {
            if (Ready.FirstOrDefault(k => k.Id == id) is not { } ready) return;
            kind = ready.Copy();
            if (kind.Unit.Length > 1) kind.Unit = Lang.T(kind.Unit);
        }
        else if (!kind.Away) return;
        s.Kinds.Remove(kind);
        kind.Away = false;
        s.Kinds.Add(kind);
    }

    internal static void PutAway(DaySettings s, string id)
    {
        if (id == Water) s.Water = false;
        else if (s.Kinds.FirstOrDefault(k => k?.Id == id) is { } kind) kind.Away = true;
    }

    /// <summary>Shows exactly these, in this order. What else there was is put away.</summary>
    internal static void Use(DaySettings s, IEnumerable<string> ids)
    {
        s.Kinds.RemoveAll(k => k is null);
        foreach (var k in s.Kinds) k.Away = true;
        s.Water = false;
        foreach (var id in ids) Show(s, id);
    }

    /// <summary>One place to the left (-1) or right among those shown.</summary>
    internal static bool Move(DaySettings s, string id, int by)
    {
        var shown = s.Kinds.Where(k => k is { Away: false }).ToList();
        var at = shown.FindIndex(k => k.Id == id);
        if (at < 0 || at + by < 0 || at + by >= shown.Count) return false;
        int a = s.Kinds.IndexOf(shown[at]), b = s.Kinds.IndexOf(shown[at + by]);
        (s.Kinds[a], s.Kinds[b]) = (s.Kinds[b], s.Kinds[a]);
        return true;
    }

    /// <summary>What a kind counts, for the eye: the units that come with WinOrbit are in the app's language.</summary>
    internal static string UnitOf(DayKind k) => k.Unit.Length > 1 && Ready.Any(r => r.Unit == k.Unit) ? Lang.T(k.Unit) : k.Unit.Trim();

    /// <summary>Changes when a list has to be drawn anew.</summary>
    internal static string Sign(IEnumerable<DayKind> kinds) => string.Join('\n', kinds.Select(k => $"{k.Id}|{k.Name}|{k.Measure}|{k.Goal}|{k.GoalMinutes}|{k.Least}|{k.Weekly}|{k.Unit}|{k.Colour}"));

    // ----- colours and lines -----

    /// <summary>The colours to choose from: the island's own, which are right for light and dark.</summary>
    internal static readonly string[] Colours = ["study", "work", "business", "water", "timer", "brightness", "sound", "files", "ai", "calendar"];

    internal static string ColourOf(IEnumerable<DayKind>? kinds, string id)
    {
        var chosen = kinds?.FirstOrDefault(k => k?.Id == id)?.Colour;
        if (string.IsNullOrEmpty(chosen)) chosen = id;
        return Design.SubjectColours.All.Any(c => c.Id == chosen) ? chosen : "timer";
    }

    /// <summary>How high a kind's hill stands on the day's line, 1 to 3: the first of your list highest. <paramref name="n"/> is its place, -1 for none.</summary>
    internal static double Lane(int n, int of) => n < 0 ? of > 2 ? 1 : 2 : 3 - 2.0 * n / Math.Max(2, of - 1);

    // ----- sums -----

    internal static DateTime WeekOf(DateTime day, DayOfWeek first) => day.Date.AddDays(-(((int)day.DayOfWeek - (int)first + 7) % 7));
    private static DayOfWeek First => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

    /// <summary>
    /// Days done, back from today. Today only adds to it: until it is over it cannot break it. One missed day does not break it
    /// either, only the second in a row does.
    /// </summary>
    internal static int Streak(Func<DateTime, bool> done, DateTime today, int step = 1)
    {
        int days = done(today) ? 1 : 0, missed = 0;
        for (var n = 1; n <= DayMath.KeepDays / step && missed < 2 && days < DayMath.KeepDays; n++)
        {
            if (done(today.AddDays(-n * step))) { days++; missed = 0; } else missed++;
        }
        return days;
    }

    /// <summary>What a day asks for: on a light day half of a daily goal, never less than one.</summary>
    internal static double Goal(DayKind kind, bool light)
    {
        var goal = kind.Measure == Time ? kind.GoalMinutes : kind.Goal;
        if (goal <= 0 || !double.IsFinite(goal)) return 0;
        return light && !kind.Weekly && kind.Measure is Time or Count ? Math.Max(1, Math.Ceiling(goal / 2)) : goal;
    }

    internal static double On(IEnumerable<DayMark> marks, DateTime day) => marks.Where(m => m.On.Date == day.Date).Sum(m => m.Amount);
    private static double Between(IEnumerable<DayMark> marks, DateTime from, DateTime to) => marks.Where(m => m.On >= from && m.On < to).Sum(m => m.Amount);

    private static double Way(double value, double goal) => goal > 0 ? Math.Max(0, value / goal) : value > 0 ? 1 : 0;

    /// <summary>One press is one of it. A whole that is far too long to press through asks for a number instead.</summary>
    internal static bool Single(DayKind kind) => kind.Goal <= 200;

    /// <summary>The marks after an amount was added. How many, ticks and steps keep one a day and never go below nothing.</summary>
    internal static List<DayMark> Noted(string measure, IEnumerable<DayMark> marks, double amount, DateTime on, string? note)
    {
        var next = marks.Where(m => m is not null).ToList();
        if (measure is Number or Money)
        {
            next.Add(new DayMark { On = on, Amount = amount, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim() });
            return next;
        }
        var day = On(next, on);
        // Steps may be taken back on another day than they were made on, as long as the whole is not less than nothing.
        var least = measure == Steps ? day - next.Sum(m => m.Amount) : 0;
        var now = Math.Max(least, measure == Tick ? Math.Clamp(day + amount, 0, 1) : day + amount);
        next.RemoveAll(m => m.On.Date == on.Date);
        if (now != 0) next.Add(new DayMark { On = on, Amount = now });
        return next;
    }

    /// <summary>Damaged entries go. Old ones stay: they are few, a course of two years needs its first step, and a trend its first value.</summary>
    internal static int Prune(Dictionary<string, List<DayMark>> all, DateTime now)
    {
        var gone = 0;
        foreach (var id in all.Keys.ToList())
        {
            var marks = all[id];
            if (marks is null) { all.Remove(id); gone++; continue; }
            gone += marks.RemoveAll(m => m is null || !double.IsFinite(m.Amount) || m.On > now.AddDays(1));
            if (marks.Count > KeepMarks) { marks.RemoveRange(0, marks.Count - KeepMarks); gone++; }
            if (marks.Count == 0) { all.Remove(id); gone++; }
        }
        return gone;
    }

    // ----- where things stand -----

    internal static TrackerState Timed(DayKind kind, string name, Func<DateTime, TimeSpan> time, DateTime day, bool light, bool running)
    {
        var goal = Goal(kind, light);
        TimeSpan had;
        if (kind.Weekly)
        {
            var from = WeekOf(day, First);
            had = Enumerable.Range(0, (day.Date - from).Days + 1).Aggregate(TimeSpan.Zero, (sum, d) => sum + time(from.AddDays(d)));
        }
        else had = time(day);
        var length = DayMath.Long(TimeSpan.FromMinutes(goal));
        var under = goal <= 0 ? kind.Weekly ? Lang.T("this week") : "" : kind.Weekly ? Lang.F($"of {length} this week") : Lang.F($"of {length}");
        // No goal: an hour is a whole hill, so there is still something to see.
        var level = goal > 0 ? had.TotalMinutes / goal : Math.Min(1, had.TotalHours);
        return new(kind, name, DayMath.Short(had), under, level, goal > 0 && had.TotalMinutes >= goal, running, Share(kind, goal));
    }

    private static double Share(DayKind kind, double goal) => kind.Weekly && goal > 0 && kind.Least > 0 && kind.Least < goal ? kind.Least / goal : 0;

    internal static TrackerState Counted(DayKind kind, string name, double had, bool light, string more = "")
    {
        var goal = Goal(kind, light);
        var unit = kind.Unit.Trim();
        var under = goal <= 0 ? unit : unit.Length > 0 ? Lang.F($"of {Num(goal)} {unit}") : Lang.F($"of {Num(goal)}");
        if (kind.Weekly) under = under.Length > 0 ? Lang.F($"{under} this week") : Lang.T("this week");
        return new(kind, name, Num(had), Join(under, more), Way(had, goal), goal > 0 && had >= goal, false, Share(kind, goal));
    }

    internal static TrackerState Marked(DayKind kind, string name, IReadOnlyList<DayMark> marks, DateTime day, Func<DateTime, bool> light)
    {
        day = day.Date;
        var until = marks.Where(m => m.On.Date <= day).OrderBy(m => m.On).ToList();
        var week = WeekOf(day, First);
        switch (kind.Measure)
        {
            case Tick:
            {
                var done = On(until, day) > 0;
                var days = Enumerable.Range(0, 7).Select(d => On(marks, week.AddDays(d)) > 0).ToArray();
                int place = (day - week).Days, had = days.Take(place + 1).Count(d => d);
                if (kind.Weekly && kind.Goal > 0)
                {
                    var goal = Math.Clamp(kind.Goal, 1, 7);
                    var weeks = Streak(d => Enumerable.Range(0, 7).Count(n => On(until, d.AddDays(n)) > 0) >= goal, week, 7);
                    return new(kind, name, $"{had}/{Num(goal)}", weeks > 1 ? Lang.F($"{weeks} good weeks") : Lang.T("this week"), had / goal, had >= goal) { Week = days, DayOfWeek = place };
                }
                var streak = Streak(d => On(until, d) > 0, day);
                return new(kind, name, done ? Lang.T("Done") : Lang.T("Not yet"), streak > 1 ? Lang.F($"streak of {streak} days") : "", done ? 1 : 0, done) { Week = days, DayOfWeek = place };
            }
            case Steps:
            {
                var had = until.Sum(m => m.Amount);
                var whole = Math.Max(1, kind.Goal);
                return new(kind, name, $"{Num(had)}/{Num(whole)}", had >= whole ? Lang.T("finished") : Join(kind.Unit.Trim(), On(until, day) is var now and > 0 ? Lang.F($"{Num(now)} today") : ""), had / whole, had >= whole);
            }
            case Number:
            {
                var values = until.TakeLast(ShownValues).Select(m => m.Amount).ToArray();
                if (values.Length == 0) return new(kind, name, "–", kind.Goal != 0 ? Lang.F($"aim: {With(kind.Goal, kind.Unit)}") : Lang.T("press to write one down"), 0);
                var last = values[^1];
                var change = values.Length > 1 ? last - values[^2] : 0;
                var under = values.Length < 2 ? "" : change == 0 ? Lang.T("same as before") : Lang.F($"{Signed(change)} since the last");
                if (kind.Goal != 0) under = Join(under, Lang.F($"aim: {With(kind.Goal, kind.Unit)}"));
                return new(kind, name, With(last, kind.Unit), under, 1) { Values = values };
            }
            case Money:
            {
                var month = new DateTime(day.Year, day.Month, 1);
                var here = until.Where(m => m.On >= month).ToList();
                double came = here.Where(m => m.Amount > 0).Sum(m => m.Amount), went = -here.Where(m => m.Amount < 0).Sum(m => m.Amount), left = came - went;
                var under = here.Count == 0 ? Lang.T("nothing written down this month") : Lang.F($"{Num(came)} in, {Num(went)} out this month");
                return new(kind, name, Cash(left, kind.Unit), under, Way(left, kind.Goal), kind.Goal > 0 && left >= kind.Goal) { In = came, Out = went };
            }
            default:
            {
                double Had(DateTime d) => On(until, d);
                if (kind.Weekly) return Counted(kind, name, Between(until, week, day.AddDays(1)), false);
                var streak = kind.Goal > 0 ? Streak(d => Had(d) >= Goal(kind, light(d)), day) : 0;
                return Counted(kind, name, Had(day), light(day), streak > 1 ? Lang.F($"streak of {streak} days") : "");
            }
        }
    }

    // ----- words -----

    private static string Join(string a, string b) => a.Length > 0 && b.Length > 0 ? $"{a} · {b}" : a + b;

    internal static string Num(double n) => Math.Abs(n) >= 1000 ? n.ToString("#,0.##", CultureInfo.CurrentCulture) : n.ToString("0.##", CultureInfo.CurrentCulture);
    private static string Signed(double n) => (n > 0 ? "+" : "−") + Num(Math.Abs(n));
    /// <summary>"71.5 kg", "82%".</summary>
    internal static string With(double n, string unit) => unit.Trim() is { Length: > 0 } u ? u is "%" or "°" ? Num(n) + u : $"{Num(n)} {u}" : Num(n);
    /// <summary>"€400", "−€12.50", "400 kr": cents are two figures or none.</summary>
    internal static string Cash(double n, string unit)
    {
        var u = unit.Trim() is { Length: > 0 } own ? own : CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol;
        var much = Math.Abs(Math.Round(n, 2));
        var number = much.ToString(much == Math.Floor(much) ? "#,0" : "#,0.00", CultureInfo.CurrentCulture);
        return (Math.Round(n, 2) < 0 ? "−" : "") + (u.Length == 1 && !char.IsLetter(u[0]) ? u + number : $"{number} {u}");
    }

    /// <summary>
    /// "12", "+1,200 pay", "-8.50 lunch", "71,5 kg", "1'200": the amount at the start and the words after it. A comma or point is
    /// a decimal, unless three digits follow it and this PC parts thousands with it. A space parts them only where this PC writes
    /// it so. The digits may be of any script.
    /// </summary>
    internal static (double Amount, string Note)? Read(string text)
    {
        text = text.Trim();
        var sign = 1;
        if (text.Length > 0 && text[0] is '+' or '-' or '−') { sign = text[0] == '+' ? 1 : -1; text = text[1..].TrimStart(); }
        while (text.Length > 0 && char.GetUnicodeCategory(text[0]) == UnicodeCategory.CurrencySymbol) text = text[1..].TrimStart();
        var thousands = CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator;
        var spaced = thousands.Length == 1 && char.IsWhiteSpace(thousands[0]);
        bool Digit(int at) => at >= 0 && at < text.Length && char.IsDigit(text[at]);
        // One to three digits before it, and exactly three after it.
        bool Parts(int at) => Digit(at - 1) && !(Digit(at - 2) && Digit(at - 3) && Digit(at - 4)) && Digit(at + 1) && Digit(at + 2) && Digit(at + 3) && !Digit(at + 4);
        var end = 0;
        var digits = "";
        for (; end < text.Length; end++)
        {
            var c = text[end];
            if (Digit(end)) digits += (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c));
            else if (c is '.' or ',' or '\u066B' && Digit(end + 1)) digits += c == ',' ? ',' : '.';
            else if (!Parts(end) || digits.IndexOfAny(['.', ',']) >= 0) break;
            else if (c is '\'' or '’' or '\u066C') continue;
            else if (!spaced || c is not (' ' or '\u00A0' or '\u202F') || end + 4 < text.Length && char.IsLetter(text[end + 4])) break;
        }
        if (digits.Length == 0) return null;
        var point = digits.LastIndexOfAny(['.', ',']);
        if (point >= 0 && digits.Length - point - 1 == 3 && (digits.Count(c => c == digits[point]) > 1 || digits[..point].TrimStart('0').Length > 0 && digits[point].ToString() == thousands)) point = -1;
        var plain = point < 0 ? digits.Replace(".", "").Replace(",", "") : digits[..point].Replace(".", "").Replace(",", "") + "." + digits[(point + 1)..];
        if (!double.TryParse(plain, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) || n > 1e12) return null;
        var rest = text[end..].TrimStart();
        while (rest.Length > 0 && char.GetUnicodeCategory(rest[0]) == UnicodeCategory.CurrencySymbol) rest = rest[1..].TrimStart();
        return (sign * n, rest.Trim());
    }

    /// <summary>A typed amount for a tracker, as it is meant: money without a sign was spent, and the unit is not a note.</summary>
    internal static (double Amount, string Note)? Read(DayKind kind, string text)
    {
        if (Read(text) is not { } read) return null;
        var (amount, note) = read;
        var unit = kind.Unit.Trim();
        if (unit.Length > 0 && note.StartsWith(unit, StringComparison.CurrentCultureIgnoreCase) && (note.Length == unit.Length || !char.IsLetter(note[unit.Length]))) note = note[unit.Length..].Trim();
        if (kind.Measure == Money && text.TrimStart()[0] is not ('+' or '-' or '−')) amount = -amount;
        return (amount, note);
    }
}
