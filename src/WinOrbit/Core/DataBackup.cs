using System.IO;
using System.IO.Compression;
using System.Text.Json;
using WinOrbit.Services;

namespace WinOrbit.Core;

/// <summary>Only portable application data belongs in a ZIP. Windows recovery files stay on this PC.</summary>
internal static class DataBackup
{
    private static readonly JsonSerializerOptions ImportOptions = new(Json.Options) { RespectNullableAnnotations = true };
    private static readonly string[] Folders = ["themes", "profiles", "sets"];

    internal static bool Includes(string name)
    {
        var parts = name.Replace('\\', '/').Split('/');
        if (parts.Length == 1) return name.ToLowerInvariant() is "settings.json" or "data.json";
        return parts.Length == 2 && Folders.Contains(parts[0], StringComparer.OrdinalIgnoreCase)
            && parts[1].Length > 5 && parts[1].EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            && !parts[1].Contains(':') && parts[1].IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    internal static void Export(string root, string destination)
    {
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
                foreach (var folder in Folders.Prepend(""))
                {
                    var dir = Path.Combine(root, folder);
                    if (!Directory.Exists(dir)) continue;
                    foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
                    {
                        var name = Path.GetRelativePath(root, file);
                        if (Includes(name)) zip.CreateEntryFromFile(file, name.Replace('\\', '/'));
                    }
                }
            File.Move(temp, destination, true); // Replace the old export only after the ZIP has closed.
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static void Restore(string root, string source, AppSettings current)
    {
        var backups = Directory.CreateDirectory(Path.Combine(root, "backups"));
        var stage = backups.CreateSubdirectory("restore-" + Guid.NewGuid().ToString("N"));
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using (var zip = ZipFile.OpenRead(source))
                foreach (var entry in zip.Entries.Where(e => Includes(e.FullName)))
                {
                    var name = entry.FullName.Replace('\\', '/');
                    if (!names.Add(name)) throw new InvalidDataException("Duplicate backup entry.");
                    var file = Path.Combine(stage.FullName, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    using var input = entry.Open();
                    Stage(input, name, file, current);
                }

            if (names.Count == 0) throw new InvalidDataException("No WinOrbit files found in this backup.");
            Export(root, Path.Combine(backups.FullName, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}.zip"));
            Commit(root, stage.FullName, names);
        }
        finally { stage.Delete(true); }
    }

    private static void Commit(string root, string stage, IEnumerable<string> names)
    {
        var undo = new Stack<(string Target, string? Original)>();
        try
        {
            foreach (var name in names)
            {
                var target = Path.Combine(root, name);
                var dir = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("Restore requires an ordinary data folder.");
                var file = Path.Combine(stage, name);
                if (File.Exists(target))
                {
                    var previous = file + ".old";
                    File.Replace(file, target, previous);
                    undo.Push((target, previous));
                }
                else
                {
                    File.Move(file, target);
                    undo.Push((target, null));
                }
            }
        }
        catch
        {
            var incomplete = false;
            foreach (var (target, original) in undo)
            {
                try
                {
                    if (original is null) File.Delete(target);
                    else File.Move(original, target, true);
                }
                catch (Exception ex) { incomplete = true; Log.Error("Backup rollback", ex); }
            }
            if (incomplete) throw new IOException("Restore was interrupted. Recover your previous data from the before-restore ZIP in backups.");
            throw;
        }
    }

    private static void Stage(Stream input, string name, string file, AppSettings current)
    {
        // Validate the entire archive before replacing any file. Keep this PC's access choices.
        if (name.Equals("settings.json", StringComparison.OrdinalIgnoreCase))
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(input, ImportOptions);
            if (settings?.Island is null || settings.General is null) throw new InvalidDataException("Invalid settings.");
            settings.Island = ProfileService.ForDesktop(settings.Island, current.Island);
            settings.General.LiveGlass = current.General.LiveGlass;
            settings.LiveWallpaperCapture = current.LiveWallpaperCapture;
            settings.Privacy = current.Privacy;
            settings.Ai = current.Ai;
            settings.Automation = current.Automation;
            settings.Capture = current.Capture;
            if (!Json.Write(file, settings)) throw new IOException("Cannot prepare restored settings.");
            return;
        }

        using (var output = File.Create(file)) input.CopyTo(output);
        using var staged = File.OpenRead(file);
        var type = name.Split('/')[0].ToLowerInvariant() switch
        {
            "themes" => typeof(Theme),
            "profiles" => typeof(Profile),
            "sets" => typeof(DesktopSet),
            _ => typeof(UserData)
        };
        if (JsonSerializer.Deserialize(staged, type, ImportOptions) is null) throw new InvalidDataException("Empty backup entry.");
    }
}
