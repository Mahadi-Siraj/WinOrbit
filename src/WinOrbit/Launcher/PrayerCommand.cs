using System.Text.RegularExpressions;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>"prayer", "next prayer", "asr", "iftar" → when it is today, from the times worked out on this PC.</summary>
internal static partial class PrayerCommand
{
    [GeneratedRegex(@"^(?:(?:next )?prayers?(?: times?)?|(?:when is )?(?<p>fajr|suhoor|dh?uhr|zuhr|jumm?uah|asr|maghrib|iftar|isha)(?: (?:time|prayer))?)\??$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    /// <summary>The prayer asked for; null in Asked means the next one.</summary>
    internal static (bool Is, Prayer? Asked) Read(string query)
    {
        var m = Words().Match(query.Trim());
        if (!m.Success) return (false, null);
        return (true, m.Groups["p"].Value.ToLowerInvariant() switch
        {
            "" => null,
            "fajr" or "suhoor" => Prayer.Fajr,
            "asr" => Prayer.Asr,
            "maghrib" or "iftar" => Prayer.Maghrib,
            "isha" => Prayer.Isha,
            _ => Prayer.Dhuhr
        });
    }

    /// <summary>The row for an answer that needs a place when none is chosen.</summary>
    internal static LauncherItem ChoosePlace(string key, string title, string glyph, double score) => new()
    {
        Kind = ItemKind.Calc, Key = key, Title = title, Subtitle = Lang.T("Choose a place first · Enter opens the setting"), Glyph = glyph, Score = score,
        Run = () => App.Current.ShowSetting("settings", "Your place")
    };

    /// <summary>The next Friday's Dhuhr that is still ahead, today included, or null when there are no times.</summary>
    internal static DateTime? NextJumuah(DateTime now, Func<DateTime, DateTime[]?> day)
    {
        for (var d = 0; d <= 7; d++)
        {
            var date = now.Date.AddDays(d);
            if (date.DayOfWeek == DayOfWeek.Friday && day(date) is { } t && t[(int)Prayer.Dhuhr] > now) return t[(int)Prayer.Dhuhr];
        }
        return null;
    }

    internal static LauncherItem? Item(string query)
    {
        var (asks, asked) = Read(query);
        if (!asks) return null;
        if (!AddOns.IsOn(AddOns.Prayer))   // asked for by name, so it may say where it is
            return new LauncherItem
            {
                Kind = ItemKind.Calc, Key = "prayer", Title = Lang.T("Prayer times"), Subtitle = Lang.T("An add-on that is off · Enter shows where to turn it on"), Glyph = Design.Glyph.Clock, Score = 10_000,
                Run = () => App.Current.ShowSetting("settings", "Add-ons")
            };
        var now = DateTime.Now;
        if (Here.Place is null)
            return ChoosePlace("prayer", Lang.T("Prayer times"), Design.Glyph.Clock, 10_000);
        if (Prayers.On(now) is not { } times || Prayers.Around(now).Next is not { } next) return null;
        var jumuah = query.Contains("jum", StringComparison.OrdinalIgnoreCase);
        if (jumuah)
        {
            if (NextJumuah(now, Prayers.On) is not { } friday) return null;
            next = (Prayer.Dhuhr, friday);
        }
        else if (asked is { } p)
        {
            var at = times[(int)p];
            if (at <= now && Prayers.On(now.AddDays(1)) is { } tomorrow) at = tomorrow[(int)p];
            next = (p, at);
        }
        var name = PrayerTimes.Name(next.Prayer, next.At.DayOfWeek);
        var all = string.Join(" · ", times.Select((t, i) => $"{PrayerTimes.Name((Prayer)i, t.DayOfWeek)} {Prayers.Time(t)}"));
        // A Friday days away is named, not counted in hours.
        var title = jumuah && next.At.Date != now.Date ? $"{name} {Fmt.On(next.At, "dddd")} {Prayers.Time(next.At)}" : $"{name} {Prayers.Time(next.At)}, {PrayerTimes.In(next.At - now)}";
        return new LauncherItem
        {
            Kind = ItemKind.Calc, Key = "prayer", Title = title, Subtitle = all, Glyph = Design.Glyph.Clock, Score = 10_000, Copies = true,
            Run = () => System.Windows.Clipboard.SetText(all)
        };
    }
}
