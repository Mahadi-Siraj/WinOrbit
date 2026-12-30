using System.Text.RegularExpressions;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>"save desk study" keeps where every window is; "desk study" opens the apps that are missing and puts them all back.</summary>
internal static partial class DeskCommand
{
    internal enum Ask { Save, Open, Undo }
    internal sealed record Command(Ask Ask, string Name);

    [GeneratedRegex(@"^(?:save|keep|remember)(?: my| this| the)? (?:desk|windows|window layout|layout)(?: as| called)?(?: (?<name>.+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Saves();

    [GeneratedRegex(@"^(?:open |my )?desk:? (?<name>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Opens();

    internal static Command? Parse(string query)
    {
        var q = Regex.Replace(query.Trim(), @"\s+", " ");
        if (q.Length is 0 or > 80) return null;
        if (q.Equals("desk undo", StringComparison.OrdinalIgnoreCase) || q.Equals("undo desk", StringComparison.OrdinalIgnoreCase)) return new(Ask.Undo, "");
        if (Saves().Match(q) is { Success: true } s) return new(Ask.Save, s.Groups["name"].Value.Trim('"', '“', '”', ' '));
        return Opens().Match(q) is { Success: true } o ? new(Ask.Open, o.Groups["name"].Value.Trim()) : null;
    }

    private static List<SavedDesk> Desks => Hub.Settings.General.Desks;

    /// <summary>The first "Desk 1", "Desk 2"… that is free, for saving without a name.</summary>
    internal static string FreeName(IEnumerable<SavedDesk> desks)
    {
        var used = desks.Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Enumerable.Range(1, WindowPlaces.MostDesks + 1).Select(n => Lang.F($"Desk {n}")).First(n => !used.Contains(n));
    }

    internal static SavedDesk? Find(string name, IEnumerable<SavedDesk> desks) =>
        desks.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || d.Name.Equals(Lang.F($"Desk {name}"), StringComparison.OrdinalIgnoreCase) || d.Name.Equals("Desk " + name, StringComparison.OrdinalIgnoreCase));

    /// <summary>"Notepad, Spotify and 2 more".</summary>
    internal static string Says(SavedDesk desk)
    {
        var apps = desk.Windows.Select(w => w.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return apps.Count switch { 0 => Lang.T("Nothing in it"), 1 => apps[0], 2 => Lang.F($"{apps[0]} and {apps[1]}"), 3 => Lang.F($"{apps[0]}, {apps[1]} and {apps[2]}"), _ => Lang.F($"{apps[0]}, {apps[1]} and {apps.Count - 2} more") };
    }

    internal static LauncherItem? Item(string query, bool step = false)
    {
        if (Parse(query) is not { } c) return null;
        switch (c.Ask)
        {
            case Ask.Undo when Hub.Desks.CanUndo: return Undo();
            case Ask.Open: return Find(c.Name, Desks) is { } desk ? Row(desk, 20_000) : null;
            case Ask.Save when !step:
                var name = c.Name.Length == 0 ? FreeName(Desks) : c.Name;
                if (WindowPlaces.Wrong(name) is not null) return null;
                var over = Desks.Any(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                return new()
                {
                    Kind = ItemKind.Action, Key = "act:desk-save", Glyph = Glyph.Tiles, Score = 10_000, Confirm = over,
                    Title = Lang.F($"Save this desk as “{name}”"), Subtitle = over ? Lang.T("In the place of the one with that name") : Lang.F($"“desk {name}” puts these windows back later"),
                    Run = () => Save(name)
                };
            default: return null;
        }
    }

    /// <summary>Always in the list: the desks there are, a way to keep this one, and the way back.</summary>
    internal static IEnumerable<LauncherItem> Always()
    {
        foreach (var desk in Desks) yield return Row(desk, 0);
        if (Hub.Desks.CanUndo) yield return Undo();
        yield return new()
        {
            Kind = ItemKind.Action, Key = "act:desk-save", Glyph = Glyph.Tiles, Title = Lang.T("Save where my windows are"), Subtitle = Lang.T("Or type “save desk study”, and later “desk study”"),
            Keywords = "save desk windows layout workspace arrange positions remember snap", Run = () => Save(FreeName(Desks))
        };
    }

    private static LauncherItem Row(SavedDesk desk, double score) => new()
    {
        Kind = ItemKind.Action, Key = "desk:" + desk.Name.ToLowerInvariant(), Glyph = Glyph.Tiles, Score = score,
        Title = desk.Name.StartsWith("Desk ", StringComparison.OrdinalIgnoreCase) || desk.Name.StartsWith(Lang.F($"Desk {""}"), StringComparison.OrdinalIgnoreCase) ? desk.Name : Lang.F($"Desk {desk.Name}"), Subtitle = Lang.F($"{Says(desk)} · opens them and puts them in place"), Keywords = "desk windows layout workspace arrange",
        Run = () => Open(desk)
    };

    private static LauncherItem Undo() => new()
    {
        Kind = ItemKind.Action, Key = "act:desk-undo", Glyph = Glyph.Undo, Score = 10_000, Title = Lang.T("Put the windows back as they were"), Subtitle = Lang.T("Before the last desk. Apps that were opened stay open"),
        Keywords = "undo desk windows layout",
        // The card says it here too: a desk still being put back stops without a word of its own.
        Run = () => { Hub.Desks.Undo(); Hub.Island.Peek(Glyph.Undo, Lang.T("Windows are back as they were")); }
    };

    internal static bool Save(string name)
    {
        var desk = WindowPlaces.Now(name);
        if (desk.Windows.Count == 0) { Hub.Island.Peek(Glyph.Warning, Lang.T("No windows to save")); return false; }
        if (!WindowPlaces.Keep(Desks, desk)) { Hub.Island.Peek(Glyph.Warning, Lang.F($"Room for {WindowPlaces.MostDesks} desks: remove one in Settings")); return false; }
        Hub.Store.Save();
        var run = new WindowPlaces.Run(desk);
        Array.Fill(run.Landed, true);
        Hub.Island.DeskCard(run, Lang.F($"Desk saved: {name}"), Says(desk), 4);
        return true;
    }

    internal static async void Open(SavedDesk desk)
    {
        if (desk.Windows.Count == 0) { Hub.Island.Peek(Glyph.Warning, Lang.T("Nothing in that desk")); return; }
        var run = new WindowPlaces.Run(desk);
        Hub.Island.DeskCard(run, desk.Name, Lang.T("Putting your windows back"), 30);
        try
        {
            if (await Hub.Desks.PutBack(run) is not { } done) return;
            Hub.Island.DeskCard(run, desk.Name, Told(desk.Windows.Count, done), done is { Closed.Count: 0, Stuck.Count: 0 } ? 5 : 8, (Lang.T("Undo"), Hub.Desks.Undo));
        }
        catch (Exception ex)
        {
            Log.Warn("Putting a desk back: " + ex.GetType().Name);
            Hub.Island.Peek(Glyph.Warning, Lang.T("Couldn't put the windows back"));
        }
    }

    internal static string Told(int windows, WindowPlaces.Result done)
    {
        static string Who(IReadOnlyList<string> names) => names.Count == 1 ? names[0] : Lang.F($"{names[0]} and {names.Count - 1} more");
        if (done.Closed.Count > 0) return Lang.F($"{Who(done.Closed)} didn't open");
        if (done.Stuck.Count > 0) return Lang.F($"{Who(done.Stuck)} wouldn't move");      // it runs as administrator, or chooses its own place
        return windows == 1 ? Lang.T("Your window is in its place") : Lang.F($"All {windows} windows are in their places");
    }
}
