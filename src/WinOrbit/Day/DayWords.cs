using System.Text.RegularExpressions;
using WinOrbit.Core;
using WinOrbit.Launcher;

namespace WinOrbit.Day;

internal enum DayAct { Water, Start, Stop }

/// <summary>What a typed line asks of the day.</summary>
internal sealed record DayAsk(DayAct Act, string Kind = "", int Minutes = 0);

/// <summary>Reads "water", "study 45m", "start work" and "stop". Used by the box on the Day tab and by the launcher.</summary>
internal static partial class DayWords
{
    [GeneratedRegex(@"^(?:\+ ?)?(?:drink |drank |had |log )?(?:a |some |1 )?(?:glass of )?(?:water|drink)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Water();
    [GeneratedRegex(@"^(?:start|begin|track|stop|end|finish)(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Verb();

    /// <summary>
    /// Null unless the whole line is an order: "study maths" and "buy water" are things to do, not orders.
    /// <paramref name="running"/>: "stop" alone means something only then.
    /// </summary>
    internal static DayAsk? Read(string text, IEnumerable<DayKind> kinds, bool running)
    {
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0) return null;
        if (Water().IsMatch(text)) return new(DayAct.Water);

        // A name you gave goes before a kind's old name, which may be another one's now.
        var all = kinds.Where(k => k is not null).ToList();
        var names = all.Select(k => (Name: k.Name.Trim(), k.Id)).Where(k => k.Name.Length > 0).OrderByDescending(k => k.Name.Length).ToList();
        names.AddRange(all.Where(k => k.Id.Length > 0 && !names.Any(n => n.Name.Equals(k.Id, StringComparison.OrdinalIgnoreCase))).Select(k => (k.Id, k.Id)));
        if (!Lang.IsEnglish) names.AddRange(all.Select(k => (DaySettings.Shown(k.Id, k.Name), k.Id)));
        if (Find(text, names, false) is { } whole) return whole;   // "Start up" may be a name

        var verb = Verb().Match(text).Value.ToLowerInvariant();
        var rest = text[verb.Length..].Trim();
        var stop = verb is "stop" or "end" or "finish";
        if (stop && rest.Length == 0) return running ? new(DayAct.Stop) : null;
        if (stop && rest.Equals("tracking", StringComparison.OrdinalIgnoreCase)) return new(DayAct.Stop);

        return Find(rest, names, stop);
    }

    private static DayAsk? Find(string rest, List<(string Name, string Id)> names, bool stop)
    {
        foreach (var (name, id) in names)
        {
            if (rest.Equals(name, StringComparison.OrdinalIgnoreCase)) return stop ? new(DayAct.Stop, id) : new(DayAct.Start, id);
            if (stop) continue;
            string? length = rest.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase) ? rest[(name.Length + 1)..]
                : rest.EndsWith(" " + name, StringComparison.OrdinalIgnoreCase) ? rest[..^(name.Length + 1)] : null;
            if (length is null) continue;
            if (length.StartsWith("for ", StringComparison.OrdinalIgnoreCase)) length = length[4..];
            // "study 45" is 45 minutes; "work 2026" is not a length.
            if (int.TryParse(length, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var bare) && bare is >= 1 and <= 240) return new(DayAct.Start, id, bare);
            if (TimerCommand.Duration(length) is { TotalMinutes: >= 1 and <= 240 } t) return new(DayAct.Start, id, (int)Math.Round(t.TotalMinutes));
        }
        return null;
    }

    internal static void Do(DayAsk ask)
    {
        switch (ask.Act)
        {
            case DayAct.Water: Hub.Day.Sip(); break;
            case DayAct.Stop when ask.Kind.Length == 0 || Hub.Day.Run?.Kind == ask.Kind: Hub.Day.Stop(); break;
            case DayAct.Stop: break;
            case DayAct.Start when ask.Minutes > 0: Hub.Day.StartFor(ask.Kind, ask.Minutes); break;
            default: Hub.Day.Start(ask.Kind); break;
        }
    }
}
