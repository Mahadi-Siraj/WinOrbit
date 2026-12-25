using System.Text.RegularExpressions;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>"sunset", "sunrise tomorrow", "golden hour", "how long is the day" → worked out on this PC for the place in Settings.</summary>
internal static partial class SunCommand
{
    internal enum Ask { Next, Rise, Set, Gold, Light }

    [GeneratedRegex(@"^(?:(?:when(?: is|'s) (?:the )?)?(?:next )?(?<w>sunrise|sunset|sun|golden hour)(?: times?)?|(?<w>daylight|day length|how long is the day))(?: (?<d>today|tonight|tomorrow))?\??$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    internal static (Ask Ask, bool Tomorrow)? Read(string query)
    {
        var m = Words().Match(query.Trim());
        if (!m.Success) return null;
        return (m.Groups["w"].Value.ToLowerInvariant() switch { "sunrise" => Ask.Rise, "sunset" => Ask.Set, "golden hour" => Ask.Gold, "sun" => Ask.Next, _ => Ask.Light },
            m.Groups["d"].Value.Equals("tomorrow", StringComparison.OrdinalIgnoreCase));
    }

    internal static (string Title, string Under) Say(Ask ask, bool tomorrow, DateTime now, Func<DateTime, SunDay> day, Func<DateTime, string> time)
    {
        var on = day(now.Date.AddDays(tomorrow ? 1 : 0));
        var word = tomorrow ? " tomorrow" : "";
        if (on.Rise is not { } rise || on.Set is not { } set) return (tomorrow ? on.Still.Replace("today", "tomorrow") : on.Still, "Too near the pole at this time of year");
        string In(DateTime at) => PrayerTimes.In(at - now);
        var length = $"{SunDay.Length(on.Light)} of light, {SunDay.Change(on.Light, day(on.Date.AddDays(-1)).Light)}";
        if (tomorrow) length = length.Replace("yesterday", "today");
        switch (ask)
        {
            case Ask.Light:
                return ($"{SunDay.Length(on.Light)} of light {(tomorrow ? "tomorrow" : "today")}", $"Sunrise {time(rise)} · sunset {time(set)} · {length[(length.IndexOf(", ", StringComparison.Ordinal) + 2)..]}");
            case Ask.Gold:
                var hours = on.Golden.Select(g => (g, word)).Concat(day(on.Date.AddDays(1)).Golden.Select(g => (g, " tomorrow")));
                if (hours.FirstOrDefault(h => h.g.To > now) is not { g.To.Ticks: > 0 } next) break;
                var ((from, to), when) = next;
                return (from <= now ? $"Golden hour now, until {time(to)}" : $"Golden hour{when} {time(from)} – {time(to)}, {In(from)}", "When the sun is low and its light is warm");
        }
        if (ask == Ask.Next && !tomorrow) ask = SunDay.Next(now, day) is { Rise: true } ? Ask.Rise : Ask.Set;
        var at = ask == Ask.Rise || ask == Ask.Next ? rise : set;
        if (at <= now && day(now.Date.AddDays(1)) is { Rise: { } r, Set: { } s }) (at, word) = (ask == Ask.Rise ? r : s, " tomorrow");
        return ($"{(ask == Ask.Set ? "Sunset" : "Sunrise")}{word} {time(at)}, {In(at)}", $"{(ask == Ask.Set ? $"Sunrise {time(rise)}" : $"Sunset {time(set)}")} · {length}");
    }

    internal static LauncherItem? Item(string query)
    {
        if (Read(query) is not { } asked) return null;
        if (Prayers.Place is not { } place)
            return new LauncherItem
            {
                Kind = ItemKind.Calc, Key = "sun", Title = "Sunrise and sunset", Subtitle = "Choose a place first · Enter opens the setting", Glyph = Design.Glyph.Brightness, Score = MoonCommand.Score(query),
                Run = () => App.Current.ShowSetting("settings", "Prayer times")
            };
        var (title, under) = Say(asked.Ask, asked.Tomorrow, DateTime.Now, d => SunDay.Of(d, place.Lat, place.Lon, TimeZoneInfo.Local), t => Fmt.Said(t, Hub.Settings.General.Use24Hour));
        return new LauncherItem
        {
            Kind = ItemKind.Calc, Key = "sun", Title = title, Subtitle = under, Glyph = Design.Glyph.Brightness, Score = MoonCommand.Score(query),
            Run = () => System.Windows.Clipboard.SetText($"{title} · {under}")
        };
    }
}
