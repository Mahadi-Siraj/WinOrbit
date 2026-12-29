using System.IO;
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
    /// <summary>Lyrics files added in Music Mode; made when the first one is.</summary>
    public static string Lyrics => Path.Combine(Root, "lyrics");
    public static string Backups => Path.Combine(Root, "backups");
    public static string Logs => Path.Combine(Root, "logs");

    public static void Ensure()
    {
        foreach (var d in new[] { Root, Themes, Profiles, Sets, Backups, Logs }) Directory.CreateDirectory(d);
    }
}

/// <summary>Minimal local log file. Never uploaded anywhere; rotates at 512 KB.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string File_ => Path.Combine(Paths.Logs, "winorbit.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    /// <summary>What kind of error it was, for places where its own words can name somebody's file or address.</summary>
    internal static string Kind(Exception ex) => ex.GetType().Name + (ex is System.ComponentModel.Win32Exception w ? $" {w.NativeErrorCode}" : ex is IOException ? $" 0x{ex.HResult:X8}" : "");

    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}{Where(ex)}");

    /// <summary>The methods of WinOrbit it came through, innermost first: names only, never a path or what they worked on.</summary>
    internal static string Where(Exception ex)
    {
        try
        {
            var own = new System.Diagnostics.StackTrace(ex, false).GetFrames().Select(f => f.GetMethod())
                .Where(m => m?.DeclaringType?.Assembly == typeof(Log).Assembly).Select(m => $"{m!.DeclaringType!.Name}.{m.Name}").Take(3).ToArray();
            return own.Length == 0 ? "" : " (in " + string.Join(" < ", own) + ")";
        }
        catch { return ""; }
    }

    private static string? _last;
    private static int _again;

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
                // Something that goes wrong on every frame would push everything else out of the log.
                if (_last == level + message) { _again++; return; }
                var again = _again > 0 ? $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} INFO The line above came {_again} more times{Environment.NewLine}" : "";
                (_last, _again) = (level == "INFO" ? null : level + message, 0);
                Directory.CreateDirectory(Paths.Logs);
                var f = new FileInfo(File_);
                if (f.Exists && f.Length > 512 * 1024) File.Move(File_, File_ + ".old", true);
                File.AppendAllText(File_, $"{again}{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch { /* logging must never crash the app */ }
    }

    /// <summary>The last lines of the log, for the diagnostics page.</summary>
    public static string Tail()
    {
        const int lines = 40;
        try { return File.Exists(File_) ? string.Join(Environment.NewLine, File.ReadLines(File_).TakeLast(lines)) : Lang.T("(log is empty)"); }
        catch { return Lang.T("(log unavailable)"); }
    }
}

/// <summary>Loads and saves settings and user content. Saves are debounced so slider drags cost one write.</summary>
public sealed class Store
{
    public AppSettings Settings { get; private set; } = new();
    public UserData Data { get; private set; } = new();
    public bool IsFirstRun { get; private set; }
    /// <summary>Another program held the settings or data file at start, so this run began from an older copy (or defaults).</summary>
    public bool OpenedOlderCopy { get; private set; }

    /// <summary>The notes shown are an older copy, and saving would set the newer file aside. Not worth it for a time stamp.</summary>
    internal bool DataUnread => _unreadData;

    private DispatcherTimer? _timer;
    private bool _dirtySettings, _dirtyData;
    private bool _recoveredSettings, _recoveredData;
    private bool _unreadSettings, _unreadData;
    private readonly Dictionary<string, Theme> _pendingThemes = new();

    public void Load()
    {
        Paths.Ensure();
        var s = Json.Read<AppSettings>(Paths.Settings, out _recoveredSettings, out _unreadSettings, patient: true);
        IsFirstRun = s is null && !_unreadSettings;
        Settings = s ?? new AppSettings();
        // Simple settings for a new install; people upgrading keep every page they already use.
        Settings.General.ShowAdvanced ??= !IsFirstRun;
        Data = Json.Read<UserData>(Paths.Data, out _recoveredData, out _unreadData, patient: true) ?? new UserData();
        OpenedOlderCopy = _unreadSettings || _unreadData;
        // Repair recovered files on the next flush, retaining the good .bak through that first write.
        // A file that only couldn't be opened isn't repaired: it is probably fine, and newer than its .bak.
        _dirtySettings = _recoveredSettings;
        _dirtyData = _recoveredData;
    }

    public void Save() { _dirtySettings = true; Arm(); }
    public void SaveData() { _dirtyData = true; Arm(); DataChanged?.Invoke(); }
    /// <summary>Something of yours changed (a task, an event, a glass of water…), wherever that was. Raised where it happened; views gather several into one refresh.</summary>
    internal event Action? DataChanged;

    private void Arm()
    {
        if (_timer is null)
        {
            if (Dispatcher.FromThread(Thread.CurrentThread) is null) { Flush(); return; }
            _timer = new DispatcherTimer();
            _timer.Tick += (_, _) =>
            {
                if (TryFlush()) return;
                // Another program may hold the file, or the disk is full: try again by itself, ever less often.
                _timer.Interval = Later(_timer.Interval);
                _timer.Start();
            };
        }
        _timer.Stop();
        _timer.Interval = Soon;
        _timer.Start();
    }

    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(600);
    /// <summary>How long to wait after a save that failed: 5 seconds, then twice as long each time, up to two minutes.</summary>
    internal static TimeSpan Later(TimeSpan last) => TimeSpan.FromSeconds(Math.Clamp(last.TotalSeconds * 2, 5, 120));

    public void Flush() => TryFlush();

    internal bool TryFlush()
    {
        _timer?.Stop();
        if (_pendingThemes.Count > 0)
            foreach (var (id, theme) in _pendingThemes.ToArray())
                if (Json.Write(ThemePath(id), theme)) _pendingThemes.Remove(id);

        // Keep a file that couldn't be opened at start before the first save replaces it.
        if (_dirtySettings && _unreadSettings) _unreadSettings = !Json.KeepUnread(Paths.Settings);
        if (_dirtyData && _unreadData) _unreadData = !Json.KeepUnread(Paths.Data);

        // Never persist a pointer to a newly forked theme before its file exists.
        if (_dirtySettings && !_unreadSettings && !_pendingThemes.ContainsKey(Settings.ActiveThemeId)
            && Json.Write(Paths.Settings, Settings, keepPrevious: !_recoveredSettings))
            _dirtySettings = _recoveredSettings = false;
        if (_dirtyData && !_unreadData && Json.Write(Paths.Data, Data, keepPrevious: !_recoveredData))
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
