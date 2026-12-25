using System.Globalization;
using System.Text.RegularExpressions;
using WinOrbit.Core;
using WinOrbit.Widgets;

namespace WinOrbit.Launcher;

/// <summary>"Days until 12 june", "how long until friday", "days until exam" (a word from your calendar) → the count; Enter puts it on the desktop.</summary>
internal static partial class DaysCommand
{
    [GeneratedRegex(@"^(?:(?:how many )?days (?:left )?(?:until|till|til|to)|how long (?:until|till|til)|how (?:many )?(?:days|long) (?:is it )?(?:until|till|til|to)|countdown to) (?:the |my )?(?<what>.+?)\??$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    internal static (DateTime Date, string Title)? Read(string query, IEnumerable<CalendarEvent> events, DateTime now)
    {
        var m = Words().Match(query.Trim());
        if (!m.Success) return null;
        var what = m.Groups["what"].Value;
        var day = PlanCommand.NamedDay(what, now);
        if (day is { Title: "" } || what.Length < 2) return day;
        // "SAT exam" is first of all the one in the calendar, not something called "exam" on Saturday.
        return events.Where(e => (e.Time is { } at ? e.Date.Date + at > now : e.Date.Date >= now.Date) && e.Title.Contains(what, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(e => e.Date.Date + e.Time.GetValueOrDefault()).Select(e => ((DateTime, string)?)(e.Date.Date, e.Title)).FirstOrDefault() ?? day;
    }

    internal static LauncherItem? Item(string query)
    {
        var now = DateTime.Now;
        if (Read(query, Hub.Store.Data.Events, now) is not { } found) return null;
        var (figure, word) = CountdownWidget.Say((found.Date - now.Date).Days);
        var date = found.Date.ToString("dddd d MMMM yyyy", CultureInfo.CurrentCulture);
        return new LauncherItem
        {
            Kind = ItemKind.Calc, Key = "days", Title = $"{figure} {word}".Trim(), Score = 10_000, Glyph = Design.Glyph.Calendar,
            Subtitle = $"{(found.Title.Length > 0 ? found.Title + " · " : "")}{date} · Enter puts it on the desktop",
            Run = () =>
            {
                var options = new Dictionary<string, string>();
                CountdownWidget.Keep(options, found.Title, found.Date, DateTime.Today);
                Hub.Widgets.Add("countdown", "", options);
            }
        };
    }
}
