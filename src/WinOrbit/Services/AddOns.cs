namespace WinOrbit.Services;

/// <summary>
/// Extras that only some people want. Until one is switched on (Settings › Add-ons) nothing of it shows: no widget in
/// the gallery or on the desktop, no choice on the island, no settings and no answers in the launcher.
/// </summary>
internal static class AddOns
{
    internal const string Prayer = "prayer";

    /// <summary>What an add-on brings: its widgets and what the closed island can show, by their ids.</summary>
    internal sealed record AddOn(string Id, string Name, string About, string Glyph, string[] Widgets, string[] Glances);

    internal static readonly AddOn[] All =
    [
        new(Prayer, "Prayer times", "The five Islamic prayers, worked out on this PC: a widget, the next one on the island and answers in the launcher.", Design.Glyph.Clock, ["prayer"], ["prayer"]),
    ];

    internal static bool IsOn(string id) => IsOn(id, Hub.Settings.AddOns);
    internal static bool IsOn(string id, IEnumerable<string> on) => on.Contains(id);

    internal static void Set(string id, bool on)
    {
        var list = Hub.Settings.AddOns;
        list.RemoveAll(a => a == id);
        if (on) list.Add(id);
        Hub.Store.Save();
        Hub.Widgets.Apply();
        Hub.Island.Apply();
    }

    /// <summary>False for a widget of an add-on that is off.</summary>
    internal static bool ShowsWidget(string kind) => ShowsWidget(kind, Hub.Settings.AddOns);
    internal static bool ShowsWidget(string kind, IEnumerable<string> on) => All.All(a => !a.Widgets.Contains(kind) || IsOn(a.Id, on));

    /// <summary>False for something the closed island shows only with an add-on that is off.</summary>
    internal static bool ShowsGlance(string glance) => ShowsGlance(glance, Hub.Settings.AddOns);
    internal static bool ShowsGlance(string glance, IEnumerable<string> on) => All.All(a => !a.Glances.Contains(glance) || IsOn(a.Id, on));
}
