using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace WinOrbit.Core;

/// <summary>Where WinOrbit keeps its files. Portable mode (a "portable.flag" beside the exe) keeps everything in .\Data.</summary>
public static class Paths
{
    /// <summary>A portable copy (portable.flag beside the exe). Never the Store build, whose folder Windows keeps read-only.</summary>
    public static bool Portable { get; } = !AppPackage.Packaged && File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag"));

    /// <summary>Where the installer keeps settings and data: %APPDATA%\WinOrbit.</summary>
    public static string InstallerRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinOrbit");

    public static string Root { get; private set; } = AppPackage.Packaged || Portable
        ? RootFor(AppPackage.FamilyName, Portable, AppContext.BaseDirectory, "", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
        : MigrateLegacy(InstallerRoot);

    /// <summary>
    /// The Store build keeps everything in its package's own folder. Windows would otherwise put the files it creates under
    /// %APPDATA% in a hidden per-package copy, which Explorer doesn't show (Open data folder) and which mixes badly with an
    /// installer version's files. A portable copy uses Data beside the exe; the installer %APPDATA%\WinOrbit.
    /// </summary>
    internal static string RootFor(string? packageFamily, bool portable, string exeDir, string appData, string localAppData) =>
        packageFamily is not null ? AppPackage.LocalState(localAppData, packageFamily)
        : portable ? Path.Combine(exeDir, "Data")
        : Path.Combine(appData, "WinOrbit");

    /// <summary>The app was called Glasswave before 1.1; carry its settings, notes and backups over once.</summary>
    private static string MigrateLegacy(string root)
    {
        try
        {
            var legacy = Path.Combine(Path.GetDirectoryName(root)!, "Glass" + "wave");
            if (!Directory.Exists(root) && Directory.Exists(legacy)) Directory.Move(legacy, root);
        }
        catch { }   // runs while Paths is being set up, before the log folder is known; the old folder simply stays
        return root;
    }

    /// <summary>Tests redirect storage to a scratch folder.</summary>
    internal static void OverrideRoot(string path) => Root = path;

    public static string Settings => Path.Combine(Root, "settings.json");
    public static string Data => Path.Combine(Root, "data.json");
    public static string Themes => Path.Combine(Root, "themes");
    public static string Profiles => Path.Combine(Root, "profiles");
    public static string Sets => Path.Combine(Root, "sets");
    public static string Backups => Path.Combine(Root, "backups");
    public static string Logs => Path.Combine(Root, "logs");

    public static void Ensure()
    {
        foreach (var d in new[] { Root, Themes, Profiles, Sets, Backups, Logs }) Directory.CreateDirectory(d);
    }
}

internal sealed class StorageException(string message, Exception? inner = null) : IOException(message, inner);

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static T? Read<T>(string path) where T : class => Read<T>(path, out _);

    internal static T? Read<T>(string path, out bool recovered) where T : class
    {
        recovered = false;
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOptions)
                ?? throw new JsonException("Expected a saved object.");
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not read {Path.GetFileName(path)}: {ex.Message}");
            // Keep the unreadable file so nothing is lost silently.
            try { File.Copy(path, path + ".corrupt", true); } catch { }   // best effort: the warning above is already logged
            var previous = FromBackup<T>(path);
            recovered = previous is not null;
            return previous;
        }
    }

    /// <summary>The previous save (<c>.bak</c>, kept by <see cref="Write"/> with keepPrevious), when the file itself is unreadable.</summary>
    private static T? FromBackup<T>(string path) where T : class
    {
        var bak = path + BackupSuffix;
        try
        {
            if (File.Exists(bak) && JsonSerializer.Deserialize<T>(File.ReadAllText(bak), ReadOptions) is { } value)
            {
                Log.Warn($"Used the previous save of {Path.GetFileName(path)} instead");
                return value;
            }
        }
        catch (Exception ex) { Log.Warn($"The previous save of {Path.GetFileName(path)} is unreadable too: {ex.Message}"); }
        return null;
    }

    internal static readonly JsonSerializerOptions ReadOptions = new(Options) { RespectNullableAnnotations = true };

    internal static void WriteRequired<T>(string path, T value)
    {
        if (!Write(path, value))
            throw new StorageException($"Couldn’t save {Path.GetFileName(path)}. Check free space and write access, then try again.");
    }

    internal static void DeleteRequired(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StorageException($"Couldn’t remove {Path.GetFileName(path)}. Check file permissions, then try again.", ex);
        }
    }

    /// <summary>The previous save of an important file sits next to it with this ending.</summary>
    public const string BackupSuffix = ".bak";

    /// <summary>
    /// Atomic write: a crash mid-save can never leave a half-written file. The new content is written to a temporary
    /// file and forced onto the disk (not just into Windows' cache) before it replaces the old one, so a power cut can't
    /// leave an empty file either. With <paramref name="keepPrevious"/> the old file is kept as <c>.bak</c>, which
    /// <see cref="Read"/> falls back to if the file is ever unreadable.
    /// </summary>
    public static bool Write<T>(string path, T value, bool keepPrevious = false)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            using (var file = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, value, Options);
                file.Flush(flushToDisk: true);
            }
            if (keepPrevious && File.Exists(path))
            {
                try { File.Replace(tmp, path, path + BackupSuffix, ignoreMetadataErrors: true); return true; }
                catch (IOException ex) { Log.WarnOnce("Keeping the previous save", ex); }   // falls back to a plain swap below
            }
            File.Move(tmp, path, true);
            return true;
        }
        catch (Exception ex) { Log.Error($"Could not write {Path.GetFileName(path)}", ex); return false; }
    }

    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Options), Options)!;
}

/// <summary>Minimal local log file. Never uploaded anywhere; rotates at 512 KB.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string File_ => Path.Combine(Paths.Logs, "winorbit.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static readonly HashSet<string> Reported = new();

    /// <summary>
    /// Logs a failure the app can carry on from, once per <paramref name="where"/> per run, so a fault in something
    /// that runs often (a mouse hook, a volume callback) leaves one line instead of filling the log.
    /// </summary>
    public static void WarnOnce(string where, Exception ex)
    {
        if (FirstTime(where)) Write("WARN", $"{where}: {ex.GetType().Name}: {ex.Message} (further errors here are not logged this run)");
    }

    internal static bool FirstTime(string where) { lock (Reported) return Reported.Add(where); }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Paths.Logs);
                var f = new FileInfo(File_);
                if (f.Exists && f.Length > 512 * 1024) File.Move(File_, File_ + ".old", true);
                File.AppendAllText(File_, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch { /* logging must never crash the app */ }
    }

    public static string Tail(int lines = 60)
    {
        try { return File.Exists(File_) ? string.Join(Environment.NewLine, File.ReadLines(File_).TakeLast(lines)) : "(log is empty)"; }
        catch { return "(log unavailable)"; }
    }
}

/// <summary>Loads and saves settings and user content. Saves are debounced so slider drags cost one write.</summary>
public sealed class Store
{
    public AppSettings Settings { get; private set; } = new();
    public UserData Data { get; private set; } = new();
    public bool IsFirstRun { get; private set; }

    private DispatcherTimer? _timer;
    private bool _dirtySettings, _dirtyData;
    private bool _recoveredSettings, _recoveredData;
    private readonly Dictionary<string, Theme> _pendingThemes = new();

    public void Load()
    {
        Paths.Ensure();
        var s = Json.Read<AppSettings>(Paths.Settings, out _recoveredSettings);
        IsFirstRun = s is null;
        Settings = s ?? new AppSettings();
        // Simple settings for a new install; people upgrading keep every page they already use.
        Settings.General.ShowAdvanced ??= !IsFirstRun;
        Data = Json.Read<UserData>(Paths.Data, out _recoveredData) ?? new UserData();
        // Repair recovered files on the next flush, retaining the good .bak through that first write.
        _dirtySettings = _recoveredSettings;
        _dirtyData = _recoveredData;
    }

    public void Save() { _dirtySettings = true; Arm(); }
    public void SaveData() { _dirtyData = true; Arm(); }

    private void Arm()
    {
        if (_timer is null)
        {
            if (Dispatcher.FromThread(Thread.CurrentThread) is null) { Flush(); return; }
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _timer.Tick += (_, _) => Flush();
        }
        _timer.Stop();
        _timer.Start();
    }

    public void Flush() => TryFlush();

    internal bool TryFlush()
    {
        _timer?.Stop();
        if (_pendingThemes.Count > 0)
            foreach (var (id, theme) in _pendingThemes.ToArray())
                if (Json.Write(ThemePath(id), theme)) _pendingThemes.Remove(id);

        // Never persist a pointer to a newly forked theme before its file exists.
        if (_dirtySettings && !_pendingThemes.ContainsKey(Settings.ActiveThemeId)
            && Json.Write(Paths.Settings, Settings, keepPrevious: !_recoveredSettings))
            _dirtySettings = _recoveredSettings = false;
        if (_dirtyData && Json.Write(Paths.Data, Data, keepPrevious: !_recoveredData))
            _dirtyData = _recoveredData = false;
        return _pendingThemes.Count == 0 && !_dirtySettings && !_dirtyData;
    }

    // ----- themes & profiles on disk (one file each, so they are easy to share) -----
    public List<Theme> LoadUserThemes() => LoadAll<Theme>(Paths.Themes);
    public List<Profile> LoadUserProfiles() => LoadAll<Profile>(Paths.Profiles);

    private static List<T> LoadAll<T>(string dir) where T : class
    {
        var list = new List<T>();
        if (!Directory.Exists(dir)) return list;
        foreach (var f in Directory.EnumerateFiles(dir, "*.json"))
            if (Json.Read<T>(f) is { } item) list.Add(item);
        return list;
    }

    private static string ThemePath(string id) => Path.Combine(Paths.Themes, Safe(id) + ".json");

    // The caller keeps editing its live object. Only the latest snapshot per theme needs a disk write.
    internal void QueueTheme(Theme theme)
    {
        _pendingThemes[theme.Id] = theme.Clone();
        Arm();
    }

    public void SaveTheme(Theme t)
    {
        Json.WriteRequired(ThemePath(t.Id), t);
        _pendingThemes.Remove(t.Id);
    }

    public void DeleteTheme(Theme t)
    {
        Json.DeleteRequired(ThemePath(t.Id));
        _pendingThemes.Remove(t.Id);
    }

    public void SaveProfile(Profile p) => Json.WriteRequired(Path.Combine(Paths.Profiles, Safe(p.Id) + ".json"), p);
    public void DeleteProfile(Profile p) => Json.DeleteRequired(Path.Combine(Paths.Profiles, Safe(p.Id) + ".json"));

    private static string Safe(string id) => string.Concat(id.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
}
