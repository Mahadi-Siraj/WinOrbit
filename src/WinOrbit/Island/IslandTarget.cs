namespace WinOrbit.Island;

internal enum ActivityKind { Idle, Microphone, Timer, Download, Media, Card, Meter, Alert }

/// <summary>A press belongs to the activity that was visible when it began. Progress ticks keep that identity.</summary>
internal readonly record struct IslandTarget(ActivityKind Kind, int Revision = 0, string? Name = null)
{
    internal static ActivityKind Select(bool microphone, bool timer, bool download, bool media) =>
        microphone ? ActivityKind.Microphone : timer ? ActivityKind.Timer :
        download ? ActivityKind.Download : media ? ActivityKind.Media : ActivityKind.Idle;

    internal string Destination(IReadOnlyList<string> tabs, string previous, bool waiting)
    {
        var preferred = Kind switch
        {
            ActivityKind.Microphone or ActivityKind.Meter => "controls",
            ActivityKind.Timer => "focus",
            ActivityKind.Media => "media",
            ActivityKind.Card => Name,
            ActivityKind.Idle when waiting => "agents",
            _ => null
        };
        if (preferred is not null && tabs.Contains(preferred)) return preferred;
        return tabs.Contains(previous) ? previous : tabs[0]; // ActiveTabs always includes at least one tab.
    }
}
