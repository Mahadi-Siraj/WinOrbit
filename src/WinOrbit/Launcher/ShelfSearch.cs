using System.Diagnostics;
using System.IO;
using WinOrbit.Design;

namespace WinOrbit.Launcher;

internal static class ShelfSearch
{
    internal static bool Enabled => Hub.Settings.Island.Enabled && Hub.Settings.Island.Modules.Contains("shelf");

    internal static string? Term(string query)
    {
        const string prefix = "shelf";
        var q = query.TrimStart();
        if (!q.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = q[prefix.Length..];
        return rest.Length == 0 || char.IsWhiteSpace(rest[0]) ? rest.Trim() : null;
    }

    // Avoid touching disks or disconnected shares while typing.
    internal static List<LauncherItem> Items(IReadOnlyList<string> paths, string term, bool enabled, int max)
    {
        if (max <= 0) return [];
        var results = new List<LauncherItem>();
        if (enabled)
        {
            var words = term.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                var trimmed = Path.TrimEndingDirectorySeparator(path);
                var name = Path.GetFileName(trimmed);
                if (name.Length == 0) name = trimmed;
                if (!words.All(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
                results.Add(new LauncherItem
                {
                    Kind = ItemKind.Shelf, Key = "shelf", Title = name, Glyph = Glyph.Folder,
                    Subtitle = Lang.F($"Show in Explorer · {Path.GetDirectoryName(trimmed)}"),
                    File = () => new(path),
                    Run = () => Reveal(path)
                });
                if (results.Count >= max) break;
            }
        }
        if (results.Count == 0)
            results.Add(new LauncherItem
            {
                Kind = ItemKind.Shelf, Key = "shelf-none", Glyph = Glyph.Folder,
                Title = !enabled ? Lang.T("File shelf is off") : paths.Count == 0 ? Lang.T("No files on the shelf") : Lang.T("No matching names on the shelf"),
                Subtitle = enabled ? Lang.T("Drop files on the island to keep them here") : Lang.T("Enable Dynamic Island and its File shelf tab")
            });
        return results;
    }

    private static void Reveal(string path)
    {
        if (!Enabled || !Hub.Shelf.FilePaths.Contains(path, StringComparer.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(path) ||
            path.Contains('"') || (!File.Exists(path) && !Directory.Exists(path)))
        {
            Hub.Island.Peek(Glyph.Folder, Lang.T("Shelf item unavailable"));
            return;
        }
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        Process.Start(explorer, $"/select,\"{Path.TrimEndingDirectorySeparator(path)}\"")?.Dispose();
    }
}
