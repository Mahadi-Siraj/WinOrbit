namespace WinOrbit.Island;

/// <summary>Which eight switches the Control Centre shows under the sliders, and in which order.</summary>
internal static class ControlTiles
{
    internal const int Most = 8;

    /// <summary>Everything there is to pick from. The first eight are the usual ones.</summary>
    internal static readonly (string Id, string Name)[] All =
    [
        ("night", Lang.T("Night light")), ("dark", Lang.T("Dark mode")), ("saver", Lang.T("Energy saver")), ("power", Lang.T("Power mode")),
        ("mic", Lang.T("Microphone")), ("awake", Lang.T("Keep awake")), ("focus", Lang.T("Focus")), ("widgets", Lang.T("Widgets")),
        ("timer", Lang.T("Timer")), ("photo", Lang.T("Screenshot")), ("lock", Lang.T("Lock")), ("screenoff", Lang.T("Screen off")),
        ("music", Lang.T("Music Mode")), ("skylight", Lang.T("Skylight")), ("dashboard", Lang.T("Dashboard")), ("profile", Lang.T("Profile")),
    ];

    /// <summary>The saved choice without what this version doesn't know. Nothing saved, or nothing left of it, means the usual eight.</summary>
    internal static List<string> Shown(IEnumerable<string?>? saved)
    {
        var known = (saved ?? []).Where(id => All.Any(t => t.Id == id)).Select(id => id!).Distinct().Take(Most).ToList();
        return known.Count > 0 ? known : [.. All.Take(Most).Select(t => t.Id)];
    }

    /// <summary>The choice after one is switched on or off: a new one goes to the end. Null when it can't be: eight already, or the last one.</summary>
    internal static List<string>? With(IEnumerable<string?>? saved, string id, bool on)
    {
        var shown = Shown(saved);
        if (shown.Contains(id) == on) return shown;
        if (on ? shown.Count >= Most : shown.Count <= 1) return null;
        if (on) shown.Add(id); else shown.Remove(id);
        return shown;
    }
}
