using System.IO;
using System.IO.Compression;
using System.Text.Json;
using WinOrbit.Services;

namespace WinOrbit.Core;

/// <summary>
/// Only portable application data belongs in a ZIP. The <c>backups</c> folder stays on this PC: it holds this PC's original
/// Windows values for Revert all, and another copy over it would make Revert all put back the wrong ones.
/// </summary>
internal static class DataBackup
{
    private static readonly string[] Folders = ["themes", "profiles", "sets", "lyrics"];

    internal static bool Includes(string name)
    {
        var parts = name.Replace('\\', '/').Split('/');
        if (parts.Length == 1) return name.ToLowerInvariant() is "settings.json" or "data.json";
        if (parts.Length == 2 && parts[0].Equals("lyrics", StringComparison.OrdinalIgnoreCase)) return OwnLyrics.IsName(parts[1]);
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
                    foreach (var file in Directory.EnumerateFiles(dir))
                    {
                        var name = Path.GetRelativePath(root, file);
                        if (Includes(name)) zip.CreateEntryFromFile(file, name.Replace('\\', '/'));
                    }
                }
            File.Move(temp, destination, true); // Replace the old export only after the ZIP has closed.
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    /// <param name="Skipped">Themes, profiles, sets and lyrics in the backup that couldn't be read.</param>
    /// <param name="AiPaused">AI chat was on here, but the backup sends it somewhere else, so it was turned off.</param>
    internal sealed record Result(IReadOnlyList<string> Skipped, bool AiPaused)
    {
        internal string Message
        {
            get
            {
                var text = "WinOrbit is now using the restored settings.";
                if (Skipped.Count > 0)
                    text += $"\n\n{Skipped.Count} {(Skipped.Count == 1 ? "file" : "files")} in the backup couldn’t be read and {(Skipped.Count == 1 ? "was" : "were")} skipped: "
                        + string.Join(", ", Skipped.Take(8)) + (Skipped.Count > 8 ? $" and {Skipped.Count - 8} more." : ".");
                if (AiPaused)
                    text += "\n\nAI chat is off because the backup uses a different AI service or address. Check it in Settings › Dynamic Island › AI chat, then turn it on again.";
                return text;
            }
        }
    }

    internal static Result Restore(string root, string source, AppSettings current)
    {
        var backups = Directory.CreateDirectory(Path.Combine(root, "backups"));
        var stage = backups.CreateSubdirectory("restore-" + Guid.NewGuid().ToString("N"));
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var staged = new List<string>();
        var skipped = new List<string>();
        var aiPaused = false;
        try
        {
            using (var zip = ZipFile.OpenRead(source))
                foreach (var entry in zip.Entries.Where(e => Includes(e.FullName)))
                {
                    var name = entry.FullName.Replace('\\', '/');
                    if (!names.Add(name)) throw new InvalidDataException("Duplicate backup entry.");
                    // Includes only lets our own names through. This makes sure of it where the files are written.
                    var file = Path.GetFullPath(Path.Combine(stage.FullName, name));
                    if (!file.StartsWith(stage.FullName + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidDataException("A file in this backup points outside it.");
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    try
                    {
                        using var input = entry.Open();
                        aiPaused |= Stage(input, name, file, current);
                        staged.Add(name);
                    }
                    // One damaged theme, profile or set shouldn't cost the rest. Settings and data stay all or nothing.
                    catch (Exception ex) when (name.Contains('/') && ex is JsonException or InvalidDataException)
                    {
                        Log.Warn($"Skipped an unreadable file in the backup: {ex.GetType().Name}");
                        skipped.Add(name);
                    }
                }

            if (staged.Count == 0)
                throw new InvalidDataException(skipped.Count == 0 ? "No WinOrbit files found in this backup." : "None of the files in this backup could be read.");
            Export(root, Path.Combine(backups.FullName, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}.zip"));
            Commit(root, stage.FullName, staged);
            return new(skipped, aiPaused);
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
                // The user may have linked the data folder, or one of these folders, to another place. An entry still can't
                // leave them: its name is one of ours plus a plain file name (Includes), and a ZIP can't add links.
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var file = Path.Combine(stage, name);
                var previous = file + ".old";
                if (File.Exists(target))
                {
                    // Not File.Replace: a linked folder can be on another drive, where that doesn't work.
                    File.Copy(target, previous);
                    undo.Push((target, previous));
                    File.Move(file, target, true);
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

    /// <summary>
    /// Brings back what the user set up, but never what WinOrbit may do on this PC: a backup can come from another PC or
    /// another person. Privacy starts from this PC's and takes only the listed content, so a switch added there later stays
    /// local. Returns true when AI chat had to be turned off.
    /// </summary>
    internal static bool KeepAccess(AppSettings settings, AppSettings current)
    {
        var looks = settings.Island.Looks;
        settings.Island = ProfileService.ForDesktop(settings.Island, current.Island);
        settings.Island.Looks = [.. looks.Take(Island.IslandLook.MostSaved).Select(l => l.Clean())];
        settings.General.LiveGlass = current.General.LiveGlass;
        settings.LiveWallpaperCapture = current.LiveWallpaperCapture;
        settings.Rainmeter.CustomExePath = current.Rainmeter.CustomExePath;   // a program to start on this PC
        settings.Automation.Enabled = current.Automation.Enabled;             // the rules come back; running them is this PC's choice
        settings.Capture.SystemSound &= current.Capture.SystemSound;          // a backup may stop sound recording, never start it

        var saved = settings.Privacy;
        settings.Privacy = Json.Clone(current.Privacy);
        if (saved.WeatherPlace.Length > 0)
        {
            settings.Privacy.WeatherPlace = saved.WeatherPlace;
            settings.Privacy.WeatherLat = saved.WeatherLat;
            settings.Privacy.WeatherLon = saved.WeatherLon;
            settings.Privacy.WeatherFahrenheit = saved.WeatherFahrenheit;
        }

        var ai = settings.Ai;
        if (ai is { Provider: "local", BaseUrl: "", Model: "" }) { settings.Ai = current.Ai; return false; }   // never set up there
        var provider = AiChat.Provider(ai.Provider).Id;
        if (provider is not ("local" or "custom")) ai.BaseUrl = current.Ai.BaseUrl;   // unused there; don't leave a stranger's address waiting
        else if (AiEndpoint.Problem(provider, AiChat.AddressOf(ai)) is not null) ai.BaseUrl = "";
        // Turning AI chat on is consent to one destination. A new one needs a new yes, even when a key for it is saved here.
        var same = provider == AiChat.Provider(current.Ai.Provider).Id && AiChat.AddressOf(ai) == AiChat.AddressOf(current.Ai);
        ai.Enabled = current.Ai.Enabled && same;
        return current.Ai.Enabled && !same;
    }

    private static bool Stage(Stream input, string name, string file, AppSettings current)
    {
        // Validate the entire archive before replacing any file. Keep this PC's access choices.
        if (name.Equals("settings.json", StringComparison.OrdinalIgnoreCase))
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(input, Json.ReadOptions);
            if (settings?.Island is null || settings.General is null) throw new InvalidDataException("Invalid settings.");
            var aiPaused = KeepAccess(settings, current);
            if (!Json.Write(file, settings)) throw new IOException("Cannot prepare restored settings.");
            return aiPaused;
        }

        if (name.StartsWith("lyrics/", StringComparison.OrdinalIgnoreCase))
        {
            using var reader = new StreamReader(input);
            var text = new char[OwnLyrics.MostBytes + 1];
            var length = reader.ReadBlock(text);
            if (length > OwnLyrics.MostBytes || LyricsService.Parse(new string(text, 0, length)) is null) throw new InvalidDataException("Invalid lyrics.");
            File.WriteAllText(file, new string(text, 0, length));
            return false;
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
        if (JsonSerializer.Deserialize(staged, type, Json.ReadOptions) is null) throw new InvalidDataException("Empty backup entry.");
        return false;
    }
}
