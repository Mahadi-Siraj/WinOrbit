using WinOrbit.Design;
using WinOrbit.Island;

namespace WinOrbit.Launcher;

internal static class GlowCommand
{
    internal static readonly (GlowCue Cue, string Label, string Alias)[] Choices =
    [
        (GlowCue.Charging, Lang.Key("Charging"), "charge"),
        (GlowCue.Full, "100%", "full"),
        (GlowCue.Connected, Lang.Key("Connected"), "connect"),
        (GlowCue.Disconnected, Lang.Key("Disconnected"), "disconnect"),
        (GlowCue.Low, Lang.Key("Low battery"), "low"),
        (GlowCue.Music, Lang.Key("Music"), "track"),
        (GlowCue.Success, Lang.Key("Done"), "success"),
        (GlowCue.Attention, Lang.Key("Reminder"), "attention"),
        (GlowCue.Failure, Lang.Key("Failed"), "failure")
    ];

    internal static (GlowCue Cue, GlowEdge? Edge)? Parse(string query)
    {
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || !words[0].Equals("glow", StringComparison.OrdinalIgnoreCase)) return null;
        int end = words.Length;
        GlowEdge? edge = words[^1].ToLowerInvariant() switch
        {
            "left" => GlowEdge.Left, "right" => GlowEdge.Right,
            "top" => GlowEdge.Top, "bottom" => GlowEdge.Bottom, _ => null
        };
        if (edge.HasValue) end--;
        if (end == 1) return (GlowCue.Charging, edge);
        var term = string.Join(' ', words, 1, end - 1);
        foreach (var (cue, label, alias) in Choices)
            if (label.Equals(term, StringComparison.OrdinalIgnoreCase) || Lang.T(label).Equals(term, StringComparison.OrdinalIgnoreCase) || alias.Equals(term, StringComparison.OrdinalIgnoreCase))
                return (cue, edge);
        return null;
    }

    internal static LauncherItem? Item(string query)
    {
        if (!query.StartsWith("glow", StringComparison.OrdinalIgnoreCase) || Parse(query) is not { } preview) return null;
        var label = Lang.T(Choices.First(choice => choice.Cue == preview.Cue).Label);
        return new LauncherItem
        {
            Kind = ItemKind.Action, Key = "act:glow-preview", Score = 10_000, Glyph = Glyph.Brightness,
            Title = Lang.F($"Preview screen glow · {label}{(preview.Edge is { } side ? $" · {Lang.T(side.ToString())}" : "")}"),
            Subtitle = Lang.T("One preview with the island visible. Try “glow music left” or “glow full top”."),
            Run = () => Hub.Island.Feedback.Pulse(preview.Cue, preview: true, origin: preview.Edge)
        };
    }
}
