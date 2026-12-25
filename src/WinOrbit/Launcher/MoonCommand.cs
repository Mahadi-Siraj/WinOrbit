using System.Globalization;
using System.Text.RegularExpressions;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>"moon", "full moon", "when is the next new moon" → tonight's phase and the next full and new moon, worked out on this PC.</summary>
internal static partial class MoonCommand
{
    [GeneratedRegex(@"^(?:when(?: is|'s) (?:the )?)?(?:next )?(?:(?<p>full|new) moon|moon(?: phase)?(?: (?:today|tonight|now))?)\??$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    /// <summary>0 for the new moon, 180 for the full moon, null for tonight's.</summary>
    internal static (bool Is, double? Ahead) Read(string query)
    {
        var m = Words().Match(query.Trim());
        return m.Success ? (true, m.Groups["p"].Value.ToLowerInvariant() switch { "full" => 180, "new" => 0, _ => null }) : (false, null);
    }

    internal static (string Title, string Under) Say(double? asked, DateTime utc, bool h24)
    {
        var ahead = MoonMath.Ahead(utc);
        DateTime full = MoonMath.Next(utc, 180).ToLocalTime(), dark = MoonMath.Next(utc, 0).ToLocalTime(), today = utc.ToLocalTime();
        var tonight = $"{MoonMath.Name(MoonMath.Phase(ahead))}, {Math.Round(MoonMath.Lit(ahead) * 100)} % lit";
        string On(string name, DateTime t) => $"{name} {t.ToString("ddd d MMM", CultureInfo.CurrentCulture)}, {Fmt.Said(t, h24)}";
        if (asked is null) return (tonight, full < dark ? $"{On("Full moon", full)} · {On("new moon", dark)}" : $"{On("New moon", dark)} · {On("full moon", full)}");
        var at = asked == 0 ? dark : full;
        return ($"{On(asked == 0 ? "New moon" : "Full moon", at)}", $"{char.ToUpper(MoonMath.When(at, today)[0])}{MoonMath.When(at, today)[1..]} · now {char.ToLower(tonight[0])}{tonight[1..]}");
    }

    /// <summary>"moon" alone may be the start of an app's or a file's name: just under those, over looser matches.</summary>
    internal const double WordScore = 690;
    internal static double Score(string query) => query.Trim().Contains(' ') ? 10_000 : WordScore;

    internal static LauncherItem? Item(string query)
    {
        var (asks, asked) = Read(query);
        if (!asks) return null;
        var (title, under) = Say(asked, DateTime.UtcNow, Hub.Settings.General.Use24Hour);
        return new LauncherItem
        {
            Kind = ItemKind.Calc, Key = "moon", Title = title, Subtitle = under, Glyph = Design.Glyph.Moon,
            Score = Score(query),
            Run = () => System.Windows.Clipboard.SetText($"{title} · {under}")
        };
    }
}
