using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using WinOrbit.Core;

namespace WinOrbit.Launcher;

/// <summary>
/// Files and folders by name, from the index Windows Search already keeps (the same one Explorer's search box
/// asks). WinOrbit builds no index of its own, reads no file's contents and keeps nothing: only the answer to the
/// last thing typed, until the launcher closes. With Windows Search switched off there are simply no files here.
/// </summary>
internal static class FileSearch
{
    internal sealed record Found(string Path, bool Folder, DateTime Changed)
    {
        internal string Name { get; } = System.IO.Path.GetFileName(Path);
    }

    private sealed record Answer(string Asked, IReadOnlyList<Found> Files);

    private const int Most = 200;                      // read from the index, before the best few are chosen
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);
    private static volatile Answer? _last;

    internal static bool Enabled => Hub.Settings.General.LauncherFiles;

    /// <summary>"file budget" looks for files only; null for anything else.</summary>
    internal static string? Term(string query)
    {
        var q = query.Trim();
        foreach (var word in new[] { "file ", "files " })
            if (q.StartsWith(word, StringComparison.OrdinalIgnoreCase) && q[word.Length..].Trim() is { Length: > 0 } rest) return rest;
        return null;
    }

    /// <summary>What the index is asked for: letters and digits only, so nothing typed can become part of the question's grammar.</summary>
    internal static string[] Words(string text)
    {
        var plain = new string([.. text.Select(c => char.IsLetterOrDigit(c) ? c : ' ')]);
        return [.. plain.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6)];
    }

    /// <summary>One or two letters would match half the disk. A Chinese, Japanese or Korean sign says as much as two.</summary>
    internal static bool Worth(string text) => Words(text).Sum(w => w.Sum(c => c >= '\u2E80' ? 2 : 1)) >= 3;

    /// <summary>
    /// The real path in the index's own address: "file:C:/a/b", "file://server/share". Its display path has folder names
    /// in Windows' language ("Public Documents"), which are not on the disk.
    /// </summary>
    internal static string FromUrl(string url) => url.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? url[(url.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) ? 8 : 5)..].Replace('/', '\\') : "";

    /// <param name="inside">Also inside a word ("orbit" in "WinOrbit"): slower, so only asked when word starts find nothing.</param>
    internal static string Question(IReadOnlyList<string> words, bool inside) =>
        $"SELECT TOP {Most} System.ItemUrl, System.ItemType, System.DateModified FROM SystemIndex WHERE SCOPE='file:' AND " +
        string.Join(" AND ", words.Select(w => inside ? $"System.FileName LIKE '%{w}%'" : $"CONTAINS(System.FileName, '\"{w}*\"')")) +
        " ORDER BY System.DateModified DESC";

    private static volatile string? _wanted;

    /// <summary>Asks Windows in the background. True when there is something new to show for this text.</summary>
    internal static async Task<bool> Look(string text, CancellationToken stop)
    {
        if (_last?.Asked == text) return false;
        _wanted = text;
        await OneAtATime.WaitAsync(stop);
        try
        {
            if (_wanted != text) return false;   // more was typed while an earlier question was still being answered
            var words = Words(text);
            var files = await Task.Run(() =>
            {
                var found = Ask(Question(words, false));
                return found.Count > 0 || stop.IsCancellationRequested || _wanted != text ? found : Ask(Question(words, true));
            }, stop);
            if (stop.IsCancellationRequested) return false;
            _last = new(text, files);
            return true;
        }
        finally { OneAtATime.Release(); }
    }

    internal static void Clear() => _last = null;

    private static List<Found> Ask(string question)
    {
        var found = new List<Found>();
        object? link = null, rows = null;
        try
        {
            if (Type.GetTypeFromProgID("ADODB.Connection") is not { } type) return found;
            link = Activator.CreateInstance(type)!;
            ((dynamic)link).CommandTimeout = 3;
            ((dynamic)link).Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows'");
            rows = ((dynamic)link).Execute(question);
            if (((dynamic)rows!).EOF) return found;
            var table = (object[,])((dynamic)rows).GetRows();   // [column, row], in one trip
            for (var i = 0; i < table.GetLength(1); i++)
                if (table[0, i] is string url && FromUrl(url) is { Length: > 0 } path && ResultActions.Plain(path))
                    found.Add(new(path, table[1, i] as string is "Directory", table[2, i] is DateTime at ? at : DateTime.MinValue));
        }
        catch (Exception ex)
        {
            // Windows Search is off or still starting. The message can hold what was typed, so only its kind is logged.
            Log.WarnOnce("Asking Windows Search for files", new InvalidOperationException(ex.GetType().Name));
        }
        finally
        {
            LauncherCatalog.Release(rows);
            if (link is not null) try { ((dynamic)link).Close(); } catch (COMException) { }   // never opened
            LauncherCatalog.Release(link);
        }
        return found;
    }

    /// <summary>The best few of the last answer. While the next letters are being looked up, those of the last answer that still fit stay.</summary>
    internal static IEnumerable<LauncherItem> Items(string text, int most, IEnumerable<string> shown)
    {
        if (most <= 0 || _last is not { } last || !text.StartsWith(last.Asked, StringComparison.OrdinalIgnoreCase)) return [];
        return Best(text, last.Files, most, shown, DateTime.UtcNow).Select(Item);
    }

    internal const string NoneKey = "file-none";

    /// <summary>Nothing yet, or nothing at all.</summary>
    internal static LauncherItem None(string text) => new()
    {
        Kind = ItemKind.File, Key = NoneKey, Glyph = Design.Glyph.Page,
        Title = !Worth(text) ? Lang.T("Type a little more of the name") : _last?.Asked == text ? Lang.T("No file of that name") : Lang.T("Looking…"),
        Subtitle = _last?.Asked == text ? Lang.T("Only folders that Windows Search indexes are looked through") : Lang.T("Files and folders by name")
    };

    /// <summary>Best name first, then the one changed last. Files already in the list, and shortcuts, are left out.</summary>
    internal static List<Found> Best(string text, IEnumerable<Found> files, int most, IEnumerable<string> shown, DateTime now)
    {
        var words = Words(text);
        var have = new HashSet<string>(shown, StringComparer.OrdinalIgnoreCase);
        return [.. files
            .Where(f => !have.Contains(f.Path) && !f.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && !f.Name.StartsWith("~$", StringComparison.Ordinal))
            .Where(f => words.All(w => Letters.IndexOf(f.Name, w, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0))
            .Select(f => (File: f, Score: LauncherIndex.Match(text, text.Contains('.') ? f.Name : Path.GetFileNameWithoutExtension(f.Name), f.Name) + Fresh(now - f.Changed) + (Buried(f.Path) ? -300 : 0)))
            .OrderByDescending(f => f.Score).ThenByDescending(f => f.File.Changed).Take(most).Select(f => f.File)];
    }

    /// <summary>"resume" finds "Résumé", as Windows Search does.</summary>
    private static readonly CompareInfo Letters = CultureInfo.InvariantCulture.CompareInfo;

    private static double Fresh(TimeSpan age) => age.TotalDays switch { <= 2 => 120, <= 14 => 80, <= 90 => 40, _ => 0 };

    /// <summary>Inside a folder that programs fill, not people.</summary>
    internal static bool Buried(string path) => path.Split('\\').SkipLast(1)
        .Any(p => p.StartsWith('.') || p.ToLowerInvariant() is "node_modules" or "obj" or "bin" or "appdata" or "__pycache__" or "programdata");

    /// <summary>"Documents › School": where it is, without the drive and the user's folder in front.</summary>
    internal static string Where(string path, string home)
    {
        var folder = Path.GetDirectoryName(path) ?? path;
        if (folder.Equals(home, StringComparison.OrdinalIgnoreCase)) return Lang.T("Your user folder");
        if (folder.StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase)) folder = folder[(home.Length + 1)..];
        var parts = folder.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" › ", parts.Length <= 4 ? parts : [parts[0], "…", .. parts[^2..]]);
    }

    /// <summary>Things that would start doing something: Enter shows these in their folder instead of running them.</summary>
    internal static bool Runs(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".exe" or ".msi" or ".bat" or ".cmd" or ".com" or ".scr" or ".ps1" or ".vbs" or ".vbe" or ".js" or ".jse" or ".wsf" or ".wsh" or ".hta" or ".reg"
        or ".jar" or ".pif" or ".msc" or ".cpl" or ".url" or ".appref-ms" or ".msix" or ".appx" or ".py" or ".pyw" or ".psm1" or ".msp" or ".rmskin";

    private static LauncherItem Item(Found f)
    {
        var shows = !f.Folder && Runs(f.Path);
        return new LauncherItem
        {
            Kind = ItemKind.File, Key = "file", Title = f.Name, Glyph = f.Folder ? Design.Glyph.Folder : Design.Glyph.Page,
            Subtitle = (shows ? Lang.T("Show in its folder · ") : "") + Where(f.Path, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
            File = () => new(f.Path),
            Run = () =>
            {
                if (shows || !File.Exists(f.Path) && !Directory.Exists(f.Path)) ResultActions.ShowInFolder(f.Path);   // says so when it's gone
                else Process.Start(new ProcessStartInfo(f.Path) { UseShellExecute = true })?.Dispose();
            }
        };
    }
}
