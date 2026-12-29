using System.Globalization;
using System.Text.RegularExpressions;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>
/// Timer phrases typed into the launcher: "timer 5 min", "10 minute timer", "timer 1h 30m", "countdown 90s",
/// "pomodoro", "focus 50", "stopwatch". A bare "5m" is left alone — it could be five metres for the unit converter.
/// </summary>
public static class TimerCommand
{
    /// <param name="Label">What it is for ("Tea"), or null.</param>
    public sealed record Command(TimerMode Mode, TimeSpan Length, string? Label = null);

    private static readonly Regex Part = new(@"([0-9]+(?:[.,][0-9]+)?)\s*(h|hr|hrs|hour|hours|m|min|mins|minute|minutes|s|sec|secs|second|seconds)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Command? Parse(string query)
    {
        var q = Regex.Replace(query.Trim().ToLowerInvariant(), @"\s+", " ");
        if (q.Length == 0 || q.Length > 40) return null;
        if (q is "stopwatch" or "start stopwatch" or "start the stopwatch") return new(TimerMode.Stopwatch, TimeSpan.Zero);
        if (q is "pomodoro" or "focus" or "start focus") return null;   // the launcher's own "Start a 25-minute focus" covers these

        var focus = Regex.Match(q, @"^(?:(?:focus|pomodoro)(?: for)? ([0-9]{1,3})(?: ?(?:m|min|mins|minutes?))?|start an? ([0-9]{1,3})-minute focus)$");   // the second is the launcher's own row, kept in people's words
        if (focus.Success)
        {
            var m = int.Parse(focus.Groups[1].Value + focus.Groups[2].Value, CultureInfo.InvariantCulture);
            return m is >= 1 and <= 240 ? new(TimerMode.Focus, TimeSpan.FromMinutes(m)) : null;
        }

        // A countdown: the word "timer"/"countdown" plus a length, or a length written with a unit word ("5 min").
        var named = Regex.IsMatch(q, @"\b(timer|countdown)\b");
        q = Regex.Replace(q, @"([0-9]+)( hours?| minutes?)? and a half\b", "$1.5$2");      // "2 and a half hours", "1 hour and a half"
        q = Regex.Replace(q, @"\bhalf(?: an?)? hour\b", "30 min");
        q = Regex.Replace(q, @"([0-9] ?[a-z]+) and (?=[0-9])", "$1 ");                       // "1 hour and 30 minutes"
        var rest = Regex.Replace(q, @"\b(set|start|a|an|the|for|timer|countdown)\b", " ");
        rest = Regex.Replace(rest, @"([0-9])\s*-\s*(?=[a-z])", "$1 ");          // "10-minute"
        var total = TimeSpan.Zero;
        var spelledUnit = false;
        var consumed = Part.Replace(rest, m =>
        {
            var n = Math.Min(1e6, double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture));   // a longer one is no length, and mustn't overflow
            var unit = m.Groups[2].Value.ToLowerInvariant();
            if (unit.Length > 1) spelledUnit = true;
            total += unit[0] switch { 'h' => TimeSpan.FromHours(n), 'm' => TimeSpan.FromMinutes(n), _ => TimeSpan.FromSeconds(n) };
            return " ";
        });
        if (named && total == TimeSpan.Zero && Regex.Match(rest.Trim(), @"^([0-9]{1,3})$") is { Success: true } bare)
            total = TimeSpan.FromMinutes(int.Parse(bare.Groups[1].Value, CultureInfo.InvariantCulture));   // "timer 5" = 5 minutes
        else if (named && total == TimeSpan.Zero && Regex.Match(rest.Trim(), "^([0-9]{1,3}) +([^0-9].*)$") is { Success: true } plain)
        {
            total = TimeSpan.FromMinutes(int.Parse(plain.Groups[1].Value, CultureInfo.InvariantCulture));       // "timer 5 tea"
            consumed = plain.Groups[2].Value;
        }
        string? label = null;
        if (total > TimeSpan.Zero && !Regex.IsMatch(rest.Trim(), "^[0-9]{1,3}$") && consumed.Trim().Length > 0)
        {
            label = named ? Label(consumed, query) : null;
            if (label is null) return null;                                  // other words: not a timer phrase
        }
        if (total <= TimeSpan.Zero || total > TimeSpan.FromHours(24)) return null;
        // "5m" alone stays with the unit converter; "5 min", "5 minutes" or "timer 5m" are timers.
        if (!named && !spelledUnit) return null;
        return new(TimerMode.Countdown, TimeSpan.FromSeconds(Math.Round(total.TotalSeconds)), label);
    }

    /// <summary>What the timer is for, as it was typed: a few plain words. "Stop", "in" and the like mean something else.</summary>
    private static string? Label(string words, string typed)
    {
        var w = Regex.Replace(words, @"\s+", " ").Trim();
        if (w.Length is < 2 or > 20 || !Regex.IsMatch(w, @"^[\p{L}\p{M}][\p{L}\p{M} '’-]*$")) return null;
        if (Regex.IsMatch(w, @"\b(?:stop|cancel|pause|resume|reset|off|in|at|to|after|before|until|ago|add|more|less|sleep|music|every|and|or|half|quarter|am|pm|o'clock|noon|midnight|today|tonight|tomorrow|hours?|minutes?|seconds?|days?|weeks?|months?|years?)\b")) return null;
        var at = typed.IndexOf(w, StringComparison.OrdinalIgnoreCase);
        if (at >= 0) w = typed.Substring(at, w.Length);
        return char.ToUpper(w[0], CultureInfo.CurrentCulture) + w[1..];
    }

    /// <summary>A length written only with numbers and units ("20 min", "1h 30m", "2 hours"), or null.</summary>
    internal static TimeSpan? Duration(string text)
    {
        var total = TimeSpan.Zero;
        var rest = Part.Replace(text, m =>
        {
            var n = Math.Min(1e6, double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture));
            total += char.ToLowerInvariant(m.Groups[2].Value[0]) switch { 'h' => TimeSpan.FromHours(n), 'm' => TimeSpan.FromMinutes(n), _ => TimeSpan.FromSeconds(n) };
            return " ";
        });
        return rest.Trim().Length == 0 && total > TimeSpan.Zero ? total : null;
    }

    /// <summary>"5-minute timer", "1 h 30 min timer", "90-second timer".</summary>
    internal static string Describe(TimeSpan t)
    {
        if (t.TotalSeconds < 60) return Lang.F($"{(int)t.TotalSeconds}-second timer");
        if (t.TotalMinutes < 60 && t.Seconds == 0) return Lang.F($"{(int)t.TotalMinutes}-minute timer");
        var parts = new List<string>();
        if ((int)t.TotalHours > 0) parts.Add($"{(int)t.TotalHours} h");
        if (t.Minutes > 0) parts.Add($"{t.Minutes} min");
        if (t.Seconds > 0) parts.Add($"{t.Seconds} s");
        if (parts.Count == 1 && t.Minutes == 0 && t.Seconds == 0) return Lang.F($"{(int)t.TotalHours}-hour timer");
        return Lang.F($"{string.Join(" ", parts)} timer");
    }

    /// <summary>The launcher result for a timer phrase, or null.</summary>
    internal static LauncherItem? Item(string query, TimerService timers)
    {
        if (Parse(query) is not { } c) return null;
        var replaces = timers.IsActive ? Lang.F($" · replaces the running {timers.Spoken}") : "";
        return c.Mode switch
        {
            TimerMode.Stopwatch => new LauncherItem { Kind = ItemKind.Action, Key = "act:stopwatch", Title = Lang.T("Start the stopwatch"), Subtitle = Lang.F($"Shows in the island{replaces}"), Glyph = Design.Glyph.Stopwatch, Score = 10_000,
                Run = () => { timers.SetMode(TimerMode.Stopwatch); timers.Start(); } },
            TimerMode.Focus => new LauncherItem { Kind = ItemKind.Action, Key = "act:focus-n", Title = Lang.F($"Start a {(int)c.Length.TotalMinutes}-minute focus"), Subtitle = Lang.F($"Focus timer, then a break{replaces}"), Glyph = Design.Glyph.Stopwatch, Score = 10_000,
                Run = () => { timers.SetMode(TimerMode.Focus, (int)c.Length.TotalMinutes); timers.Start(); } },
            _ => new LauncherItem { Kind = ItemKind.Action, Key = "act:countdown", Title = c.Label is { } label ? $"{label}: {Describe(c.Length)}" : Lang.F($"Start a {Describe(c.Length)}"), Subtitle = Lang.F($"Counts down in the island; a sound and a card when it's done{replaces}"), Glyph = Design.Glyph.Stopwatch, Score = 10_000,
                Run = () => { timers.SetCountdown(c.Length, c.Label); timers.Start(); } },
        };
    }
}
