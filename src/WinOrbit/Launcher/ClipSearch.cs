using System.IO;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>
/// "clip" or "clip invoice" in the launcher: the clipboard history (opt-in, memory-only), newest first, filtered by
/// the words after "clip". Enter puts the item back on the clipboard. Results only appear after the "clip" prefix,
/// so copied text never shows up in ordinary searches, and nothing about the item is written to the usage counts.
/// Apps and settings with a matching name ("Clip Studio Paint") are listed too, see <see cref="Combine"/>.
/// </summary>
public static class ClipSearch
{
    /// <summary>The words to look for ("" for everything), or null when the query isn't a clipboard search.</summary>
    internal static string? Term(string query)
    {
        var q = query.TrimStart();
        foreach (var prefix in new[] { "clipboard", "clip" })
        {
            if (!q.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = q[prefix.Length..];
            if (rest.Length > 0 && !char.IsWhiteSpace(rest[0])) return null;   // "clipchamp" is an app
            return rest.Trim();
        }
        return null;
    }

    /// <summary>Items matching every word of <paramref name="term"/>, in the history's order (newest first).</summary>
    internal static List<ClipItem> Find(IEnumerable<ClipItem> items, string term, int max = 6)
    {
        var words = term.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return items.Where(i => words.All(w => Searchable(i).Contains(w, StringComparison.OrdinalIgnoreCase))).Take(max).ToList();
    }

    /// <summary>
    /// Clipboard rows and matching apps and settings in one list. An app whose name fits all the words typed goes first
    /// ("clip studio"). "clip" on its own is the clipboard command, so there only an app of exactly that name, or one
    /// you open often, goes first. Settings and actions follow the clipboard rows; "off" and "nothing found" come last.
    /// </summary>
    internal static List<LauncherItem> Combine(string term, IReadOnlyList<LauncherItem> clips, IReadOnlyList<LauncherItem> matches, int max)
    {
        double top = term.Length == 0 ? 900 : 640;
        var rows = clips.Take(matches.Count == 0 ? max : max - Math.Min(matches.Count, 3)).ToList();
        for (var i = 0; i < rows.Count; i++) if (rows[i].Score > 0) rows[i].Score = top - i;
        foreach (var m in matches) if (m.Kind != ItemKind.App) m.Score = Math.Min(m.Score, top - 10);
        return matches.OrderByDescending(m => m.Score).ThenBy(m => m.Title.Length).Take(max - rows.Count)
            .Concat(rows).OrderByDescending(r => r.Score).ToList();
    }

    private static string Searchable(ClipItem i) => i.Kind switch
    {
        ClipKind.Files => string.Join(" ", i.Files.Select(Path.GetFileName)),
        ClipKind.Image => "image picture screenshot",
        _ => i.Text
    };

    /// <summary>One line for the result: the first non-empty line, shortened.</summary>
    internal static string Line(ClipItem i)
    {
        var text = i.Kind is ClipKind.Text or ClipKind.Link
            ? i.Text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? ""
            : i.Preview;
        return text.Length > 90 ? text[..89] + "…" : text;
    }

    internal static string Ago(DateTime at, DateTime now)
    {
        var d = now - at;
        if (d < TimeSpan.FromMinutes(1)) return Lang.T("just now");
        if (d < TimeSpan.FromHours(1)) return Lang.F($"{(int)d.TotalMinutes} min ago");
        if (d < TimeSpan.FromDays(1)) return Lang.F($"{(int)d.TotalHours} h ago");
        return Fmt.On(at, "d MMM");
    }

    internal static IEnumerable<LauncherItem> Items(string query)
    {
        if (Term(query) is not { } term) yield break;
        if (!Hub.Settings.Island.ClipboardHistory)
        {
            yield return new LauncherItem { Kind = ItemKind.Clip, Key = "clip-off", Title = Lang.T("Clipboard history is off"), Subtitle = Lang.T("Turn it on in Dynamic Island › Clipboard history (kept in memory only)"), Glyph = Design.Glyph.Copy,
                Run = () => App.Current.ShowMain("island") };
            yield break;
        }
        var now = DateTime.Now;
        var found = Find(Hub.Clipboard.Items, term);
        if (found.Count == 0)
        {
            yield return new LauncherItem { Kind = ItemKind.Clip, Key = "clip-none", Title = term.Length == 0 ? Lang.T("Nothing copied yet") : Lang.F($"Nothing copied matches “{term}”"), Subtitle = Lang.T("Clipboard history"), Glyph = Design.Glyph.Copy };
            yield break;
        }
        var rank = 0;
        foreach (var item in found)
        {
            var it = item;
            var kind = it.Kind switch { ClipKind.Link => Lang.T("Link"), ClipKind.Image => Lang.T("Image"), ClipKind.Files => Lang.T("Files"), _ => Lang.T("Text") };
            yield return new LauncherItem
            {
                Kind = ItemKind.Clip, Key = "clip", Title = Line(it), Glyph = Design.Glyph.Copy, Score = 10_000 - rank++,
                Subtitle = Lang.F($"{kind} · {(it.Pinned ? Lang.T("pinned") : Ago(it.At, now))} · Enter copies it again"),
                Run = () => Hub.Island.Peek(Design.Glyph.Copy, Hub.Clipboard.Copy(it) ? Lang.T("Copied") : Lang.T("Couldn’t copy this item"))
            };
        }
    }
}
