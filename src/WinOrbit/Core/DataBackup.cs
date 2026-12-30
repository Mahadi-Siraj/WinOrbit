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
    /// <param name="LeftOut">How many shortcuts and shelf items were left out because they are on another computer (<see cref="OnThisPc"/>).</param>
    internal sealed record Result(IReadOnlyList<string> Skipped, bool AiPaused, int LeftOut = 0)
    {
        internal string Message
        {
            get
            {
                var text = Lang.T("WinOrbit is now using the restored settings.");
                if (Skipped.Count > 0)
                    text += (Skipped.Count == 1 ? Lang.F($"\n\n{Skipped.Count} file in the backup couldn’t be read and was skipped: {string.Join(", ", Skipped.Take(8))}{(Skipped.Count > 8 ? Lang.F($" and {Skipped.Count - 8} more.") : ".")}") : Lang.F($"\n\n{Skipped.Count} files in the backup couldn’t be read and were skipped: {string.Join(", ", Skipped.Take(8))}{(Skipped.Count > 8 ? Lang.F($" and {Skipped.Count - 8} more.") : ".")}"));
                if (LeftOut > 0)
                    text += (LeftOut == 1 ? Lang.F($"\n\n{LeftOut} item on another computer was left out: Windows would sign in there by itself. Add it again if you still use it.") : Lang.F($"\n\n{LeftOut} items on another computer were left out: Windows would sign in there by itself. Add them again if you still use them."));
                if (AiPaused)
                    text += Lang.T("\n\nAI chat is off because the backup uses a different AI service or address. Check it in Settings › Dynamic Island › AI chat, then turn it on again.");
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
        var leftOut = 0;
        var shelved = Shelved(root);
        try
        {
            using (var zip = ZipFile.OpenRead(source))
                foreach (var entry in zip.Entries.Where(e => Includes(e.FullName)))
                {
                    var name = entry.FullName.Replace('\\', '/');
                    if (!names.Add(name)) throw new InvalidDataException(Lang.T("Duplicate backup entry."));
                    // Includes only lets our own names through. This makes sure of it where the files are written.
                    var file = Path.GetFullPath(Path.Combine(stage.FullName, name));
                    if (!file.StartsWith(stage.FullName + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidDataException(Lang.T("A file in this backup points outside it."));
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    try
                    {
                        using var input = entry.Open();
                        aiPaused |= Stage(input, name, file, current, shelved, ref leftOut);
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
                throw new InvalidDataException(skipped.Count == 0 ? Lang.T("No WinOrbit files found in this backup.") : Lang.T("None of the files in this backup could be read."));
            Export(root, Path.Combine(backups.FullName, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}.zip"));
            Commit(root, stage.FullName, staged);
            return new(skipped, aiPaused, leftOut);
        }
        finally
        {
            // Everything is in place by now: a scanner that still reads a copy here must not turn that into "Restore failed".
            try { stage.Delete(true); } catch (Exception ex) { Log.WarnOnce("Removing restore files", ex); }
        }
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
            if (incomplete) throw new IOException(Lang.T("Restore was interrupted. Recover your previous data from the before-restore ZIP in backups."));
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
        // Safe mode, there or here, is about one PC's trouble and not about what its owner chose: look behind it.
        var safe = current.General.SafeModeOff.Count > 0;
        if (safe) { current = Json.Clone(current); SafeStart.Leave(current); }
        SafeStart.Leave(settings);
        var bars = settings.Island.AudioReactive;
        var (looks, muted, hidden, events, keep) = (settings.Island.Looks, settings.Island.NotificationMuted, settings.Island.HiddenPlayers, settings.Island.EventReminders, settings.Island.KeepReminders);
        settings.Island = ProfileService.ForDesktop(settings.Island, current.Island);
        settings.Island.Looks = [.. looks.Take(Island.IslandLook.MostSaved).Select(l => l.Clean())];
        (settings.Island.NotificationMuted, settings.Island.HiddenPlayers, settings.Island.EventReminders, settings.Island.KeepReminders) = (muted, hidden, events, keep);
        settings.General.LiveGlass = current.General.LiveGlass;
        StarAsk.Keep(current.General, settings.General);
        settings.LiveWallpaperCapture = current.LiveWallpaperCapture;
        settings.BrightnessBeforeProfile = current.BrightnessBeforeProfile;   // this screen's
        settings.Rainmeter.CustomExePath = current.Rainmeter.CustomExePath;   // a program to start on this PC
        settings.Automation.Enabled = current.Automation.Enabled;             // the rules come back; running them is this PC's choice
        settings.Capture.SystemSound &= current.Capture.SystemSound;          // a backup may stop sound recording, never start it
        settings.MusicMode.Listen &= current.MusicMode.Listen;                // the same for lining lyrics up by ear
        settings.Island.AudioReactive = bars && current.Island.AudioReactive; // and for the shape that moves with it

        var saved = settings.Privacy;
        settings.Privacy = Json.Clone(current.Privacy);
        if (saved.WeatherPlace.Length > 0)
        {
            settings.Privacy.WeatherPlace = saved.WeatherPlace;
            settings.Privacy.WeatherLat = saved.WeatherLat;
            settings.Privacy.WeatherLon = saved.WeatherLon;
            settings.Privacy.WeatherFahrenheit = saved.WeatherFahrenheit;
        }
        if (safe) SafeStart.Enter(settings);   // this PC stays in it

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

    /// <summary>
    /// Whether a path from a file someone may have shared can be used: on a drive of this PC. Only looking at an icon on
    /// another computer (\\server\share) makes Windows sign in there, with every network switch in WinOrbit off.
    /// </summary>
    internal static bool OnThisPc(string? path) => path is { Length: >= 3 } && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';

    /// <summary>
    /// Takes the launcher widgets' shortcuts, the Photos widget's folder and the wallpaper folder out of a saved desktop when they aren't on this PC,
    /// except those that are in use here already. Returns how many.
    /// </summary>
    internal static int DropRemote(IslandSettings? island, IEnumerable<WidgetInstance>? widgets, AppSettings current)
    {
        static string[] Items(WidgetInstance w) => w?.Options?.GetValueOrDefault("items")?.Split('|', StringSplitOptions.RemoveEmptyEntries) ?? [];
        static string Folder(WidgetInstance w) => w?.Options?.GetValueOrDefault("folder") ?? "";
        var mine = current.Widgets.Concat(current.Previous?.Widgets ?? []).Concat(current.BeforeRule?.Widgets ?? []).ToList();
        var known = mine.SelectMany(Items).Concat(mine.Select(Folder)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var dropped = 0;
        if (island?.WallpaperFolder is { Length: > 0 } folder && !OnThisPc(folder) && folder != current.Island.WallpaperFolder)
        {
            island.WallpaperFolder = "";
            dropped++;
        }
        foreach (var w in widgets ?? [])
        {
            // The Photos widget opens its folder by itself, and Windows would sign in to that computer to do it.
            if (Folder(w) is { Length: > 0 } pictures && !OnThisPc(pictures) && !known.Contains(pictures))
            {
                w.Options.Remove("folder");
                dropped++;
            }
            var items = Items(w);
            var kept = items.Where(p => OnThisPc(p) || known.Contains(p)).ToArray();
            if (kept.Length == items.Length) continue;
            w.Options["items"] = string.Join('|', kept);
            dropped += items.Length - kept.Length;
        }
        return dropped;
    }

    /// <summary>The same for Music Mode's own picture.</summary>
    private static int DropPicture(MusicModeSettings music, MusicModeSettings current)
    {
        if (string.IsNullOrEmpty(music.Picture) || OnThisPc(music.Picture) || music.Picture == current.Picture) return 0;
        music.Picture = "";
        if (music.Background == "picture") music.Background = new MusicModeSettings().Background;
        return 1;
    }

    /// <summary>What is on this PC's shelf already; that may come back from anywhere.</summary>
    private static HashSet<string> Shelved(string root)
    {
        try
        {
            using var file = File.OpenRead(Path.Combine(root, "data.json"));
            return JsonSerializer.Deserialize<UserData>(file, Json.ReadOptions)?.Shelf.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    private static bool Stage(Stream input, string name, string file, AppSettings current, HashSet<string> shelved, ref int leftOut)
    {
        // Validate the entire archive before replacing any file. Keep this PC's access choices.
        if (name.Equals("settings.json", StringComparison.OrdinalIgnoreCase))
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(input, Json.ReadOptions);
            if (settings?.Island is null || settings.General is null) throw new InvalidDataException("Invalid settings.");
            var aiPaused = KeepAccess(settings, current);
            leftOut += Launcher.OwnWords.DropRemote(settings.General.LauncherWords, current.General.LauncherWords) + Services.WindowPlaces.DropRemote(settings.General.Desks, current.General.Desks) + DropPicture(settings.MusicMode, current.MusicMode) + DropRemote(settings.Island, settings.Widgets, current) + (settings.Previous is { } before ? DropRemote(before.Island, before.Widgets, current) : 0) + (settings.BeforeRule is { } own ? DropRemote(own.Island, own.Widgets, current) : 0);
            if (!Json.Write(file, settings)) throw new IOException("Cannot prepare restored settings.");
            return aiPaused;
        }

        if (name.StartsWith("lyrics/", StringComparison.OrdinalIgnoreCase))
        {
            using var reader = new StreamReader(input);
            var text = new char[OwnLyrics.MostBytes + 1];
            var length = reader.ReadBlock(text);
            if (length > OwnLyrics.MostBytes || LyricFile.Parse(new string(text, 0, length)) is null) throw new InvalidDataException("Invalid lyrics.");
            File.WriteAllText(file, new string(text, 0, length));
            return false;
        }

        using (var output = File.Create(file)) input.CopyTo(output);
        if (Read() is not { } value) throw new InvalidDataException("Empty backup entry.");
        var dropped = value switch
        {
            Profile p => DropRemote(p.Island, p.Widgets, current),
            UserData d => d.Shelf?.RemoveAll(i => i.Kind != Services.ShelfKind.Text && !OnThisPc(i.Path) && !shelved.Contains(i.Path)) ?? 0,
            _ => 0,
        };
        if (dropped > 0 && !(value is Profile q ? Json.Write(file, q) : Json.Write(file, (UserData)value))) throw new IOException("Cannot prepare restored data.");
        leftOut += dropped;
        return false;

        object? Read()
        {
            using var staged = File.OpenRead(file);
            var type = name.Split('/')[0].ToLowerInvariant() switch
            {
                "themes" => typeof(Theme),
                "profiles" => typeof(Profile),
                "sets" => typeof(DesktopSet),
                _ => typeof(UserData)
            };
            return JsonSerializer.Deserialize(staged, type, Json.ReadOptions);
        }
    }
}
