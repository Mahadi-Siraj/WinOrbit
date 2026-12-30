using System.Text.RegularExpressions;
using WinOrbit.Design;
using WinOrbit.Island;

namespace WinOrbit.Launcher;

/// <summary>"quiet 2h", "quiet until 6pm", "hide the island for 30 min", "hide island until tomorrow".</summary>
internal static class RestCommand
{
    internal sealed record Command(bool Hide, DateTime Until);

    private static readonly Regex Asked = new(@"^(?:(?:be |stay |keep |go )?(?<quiet>quiet)(?: mode)?|(?<hide>hide) (?:the )?(?:dynamic )?island) (?:for )?(?<rest>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Command? Parse(string query, DateTime now)
    {
        var q = Regex.Replace(query.Trim().ToLowerInvariant(), @"\s+", " ");
        if (q.Length is 0 or > 60 || Asked.Match(q) is not { Success: true } m) return null;
        return Until(m.Groups["rest"].Value, now) is { } until && until >= now.AddMinutes(1) && until <= ReminderCommand.After(now, IslandRest.Longest) ? new(m.Groups["hide"].Success, until) : null;
    }

    private static DateTime? Until(string text, DateTime now)
    {
        var at = Regex.Match(text, @"^(?:until|till|til) (.+)$");
        if (at.Success)
        {
            var when = at.Groups[1].Value;
            if (when is "tomorrow" or "morning" or "tomorrow morning" or "the morning") return IslandRest.Morning(now);
            var tomorrow = Regex.Match(when, @"^tomorrow(?: at)? (.+)$");
            return ReminderCommand.Resolve(tomorrow.Success ? tomorrow.Groups[1].Value : when, tomorrow.Success ? "tomorrow" : "", true, now);
        }
        if (Regex.IsMatch(text, "^[0-9]{1,3}$")) return ReminderCommand.After(now, TimeSpan.FromMinutes(int.Parse(text)));
        var length = TimerCommand.Duration(text.Replace("half an hour", "30 min").Replace("an hour", "1 hour").Replace("one hour", "1 hour"));
        return length is { } l && l <= IslandRest.Longest ? ReminderCommand.After(now, l) : null;
    }

    internal static LauncherItem? Item(string query)
    {
        var now = DateTime.Now;
        if (!Hub.Settings.Island.Enabled || Parse(query, now) is not { } c) return null;
        return Row(c.Hide, c.Until, now, 10_000);
    }

    private static LauncherItem Row(bool hide, DateTime until, DateTime now, double score) => new()
    {
        Kind = ItemKind.Action, Key = hide ? "act:away" : "act:quiet", Glyph = hide ? Glyph.View : Glyph.Moon, Score = score,
        Title = (hide ? Lang.T("Hide the island until ") : Lang.T("Quiet until ")) + IslandRest.Said(until, now, Hub.Settings.General.Use24Hour),
        Subtitle = hide ? Lang.T("Its shortcut brings it back sooner. Timers still ring") : Lang.T("Pop-ups stay away. Timers, reminders and calls still show"),
        Run = () => Start(hide, until),
    };

    /// <summary>The two rows that are always in the list: begin for an hour, or end the one that runs.</summary>
    internal static IEnumerable<LauncherItem> Always()
    {
        if (!Hub.Settings.Island.Enabled) yield break;
        var rest = Hub.Island.Rest;
        var (now, h24) = (DateTime.Now, Hub.Settings.General.Use24Hour);
        yield return rest.QuietUntil is { } quiet
            ? new() { Kind = ItemKind.Action, Key = "act:quiet", Glyph = Glyph.Moon, Title = Lang.T("End quiet"), English = "End quiet", Subtitle = Lang.F($"It would end at {IslandRest.Said(quiet, now, h24)}"), Keywords = "quiet off stop loud pop-ups island", Run = rest.EndQuiet }
            : new() { Kind = ItemKind.Action, Key = "act:quiet", Glyph = Glyph.Moon, Title = Lang.T("Quiet for an hour"), English = "Quiet for an hour", Subtitle = Lang.T("Or type “quiet 2h” or “quiet until 6pm”"), Keywords = "quiet silence hush mute pop-ups notifications cards island snooze", Run = () => StartFor(false, 1) };
        yield return rest.AwayUntil is { } away
            ? new() { Kind = ItemKind.Action, Key = "act:away", Glyph = Glyph.View, Title = Lang.T("Bring the island back"), English = "Bring the island back", Subtitle = Lang.F($"It would come back at {IslandRest.Said(away, now, h24)}"), Keywords = "show island hidden dynamic", Run = rest.ComeBack }
            : new() { Kind = ItemKind.Action, Key = "act:away", Glyph = Glyph.View, Title = Lang.T("Hide the island for an hour"), English = "Hide the island for an hour", Subtitle = Lang.T("Or type “hide island 30 min”"), Keywords = "hide island dynamic away gone snooze", Run = () => StartFor(true, 1) };
    }

    /// <summary>For this many real hours, also when the clocks change in between.</summary>
    internal static void StartFor(bool hide, int hours) => Start(hide, ReminderCommand.After(DateTime.Now, TimeSpan.FromHours(hours)));

    internal static void Start(bool hide, DateTime until)
    {
        if (hide) { Hub.Island.Rest.StepAway(until); return; }
        Hub.Island.Rest.KeepQuiet(until);
        Hub.Island.Peek(Glyph.Moon, Lang.F($"Quiet until {IslandRest.Said(until, DateTime.Now, Hub.Settings.General.Use24Hour)}"));
    }
}
