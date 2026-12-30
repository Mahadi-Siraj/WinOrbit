using System.Diagnostics;
using System.IO;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// Desks: which apps have a window where, kept under a name and put back later. Opening one starts the apps that are
/// missing and moves the windows that are there. What a window shows or is called is never kept, only its app and its place.
/// </summary>
internal sealed class WindowPlaces
{
    internal const int MostDesks = 20, MostWindows = 24, LongestName = 32;
    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(250), Patience = TimeSpan.FromSeconds(20);

    /// <summary>What didn't work, by the apps' names.</summary>
    internal sealed record Result(IReadOnlyList<string> Closed, IReadOnlyList<string> Stuck);

    internal sealed record Open(IntPtr Window, string App);

    /// <summary>One desk being put back: what the island's little map follows.</summary>
    internal sealed class Run(SavedDesk desk)
    {
        internal SavedDesk Desk { get; } = desk;
        internal bool[] Landed { get; } = new bool[desk.Windows.Count];
        internal bool Over { get; set; }
        internal event Action? Changed;
        internal void Tell() => Changed?.Invoke();
    }

    private CancellationTokenSource? _going;
    private List<(IntPtr Window, Native.WINDOWPLACEMENT Place, double Scale)>? _before;
    internal bool CanUndo => _before is not null;

    // ------------------------------------------------------------------ keeping one

    /// <summary>The windows on screen now, front first. Minimised ones are left out: what you see is what is kept.</summary>
    internal static SavedDesk Now(string name)
    {
        var desk = new SavedDesk { Name = name };
        var screens = Monitors.All();
        foreach (var (window, app) in OnScreen().Where(w => !Native.IsIconic(w.Window)).Take(MostWindows))
        {
            var place = Native.WINDOWPLACEMENT.New();
            if (!Native.GetWindowRect(window, out var rect) || !Native.GetWindowPlacement(window, ref place)) continue;
            var full = place.showCmd == Native.SW_SHOWMAXIMIZED;
            var at = Native.MonitorFromWindow(window, 2);
            var screen = screens.FirstOrDefault(m => m.Handle == at) ?? Monitors.Primary;
            if (full) rect = Shift(place.rcNormalPosition, screen, 1);      // where it goes when it is made smaller again
            var part = Part(rect, screen.Work);
            desk.Windows.Add(new DeskWindow { App = app, Name = NameOf(app), Screen = screen.Device, X = part.X, Y = part.Y, Width = part.Width, Height = part.Height, Full = full });
        }
        return desk;
    }

    /// <summary>A rectangle as parts of a screen's usable area, so it fits another screen size too.</summary>
    internal static System.Windows.Rect Part(Native.RECT rect, Native.RECT work)
    {
        double w = Math.Max(1, work.Width), h = Math.Max(1, work.Height);
        return new((rect.Left - work.Left) / w, (rect.Top - work.Top) / h, Math.Max(0, rect.Width) / w, Math.Max(0, rect.Height) / h);
    }

    /// <summary>Back to pixels. A place that would leave nothing to grab (an old file, a smaller screen) is pulled into view.</summary>
    internal static Native.RECT Pixels(DeskWindow w, Native.RECT work)
    {
        static double Sane(double v, double low, double high, double fallback) => double.IsFinite(v) ? Math.Clamp(v, low, high) : fallback;
        var width = Math.Max(120, Sane(w.Width, 0, 1.1, 0.5) * work.Width);
        var height = Math.Max(80, Sane(w.Height, 0, 1.1, 0.5) * work.Height);
        var left = work.Left + Sane(w.X, -1, 1, 0.1) * work.Width;
        var top = work.Top + Sane(w.Y, -1, 1, 0.1) * work.Height;
        left = Math.Clamp(left, work.Left - width + 120, work.Right - 120);
        top = Math.Clamp(top, work.Top - 12, work.Bottom - 60);
        return new() { Left = (int)Math.Round(left), Top = (int)Math.Round(top), Right = (int)Math.Round(left + width), Bottom = (int)Math.Round(top + height) };
    }

    /// <summary>Window placements count from the usable area of the screen, not from its corner.</summary>
    private static Native.RECT Shift(Native.RECT r, MonitorInfo screen, int way)
    {
        int x = (screen.Work.Left - screen.Bounds.Left) * way, y = (screen.Work.Top - screen.Bounds.Top) * way;
        return new() { Left = r.Left + x, Top = r.Top + y, Right = r.Right + x, Bottom = r.Bottom + y };
    }

    /// <summary>What is wrong with a desk's name, or null.</summary>
    internal static string? Wrong(string name) =>
        name.Length == 0 ? Lang.T("Give it a name.") : name.Length > LongestName ? Lang.F($"At most {LongestName} characters.") : name.Any(char.IsControl) ? Lang.T("Only letters, numbers and signs.")
        : name.Trim().Equals("undo", StringComparison.OrdinalIgnoreCase) ? Lang.T("The launcher uses that word itself.") : null;

    /// <summary>Keeps it under its name, in the place of one with the same name. False when there is no room for another.</summary>
    internal static bool Keep(List<SavedDesk> desks, SavedDesk desk)
    {
        var at = desks.FindIndex(d => d.Name.Equals(desk.Name, StringComparison.OrdinalIgnoreCase));
        if (at < 0 && desks.Count >= MostDesks) return false;
        if (at < 0) desks.Add(desk); else desks[at] = desk;
        return true;
    }

    /// <summary>Takes programs on other computers out of a backup's desks, except those in use here already. Returns how many.</summary>
    internal static int DropRemote(List<SavedDesk>? desks, IEnumerable<SavedDesk> current)
    {
        var known = current.SelectMany(d => d.Windows).Select(w => w.App).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return desks?.Sum(d => d.Windows.RemoveAll(w => !IsStoreApp(w.App) && !DataBackup.OnThisPc(w.App) && !known.Contains(w.App))) ?? 0;
    }

    // ------------------------------------------------------------------ which window is which

    /// <summary>A packaged app's id ("Family_abc!App"); anything else is the path of a program.</summary>
    internal static bool IsStoreApp(string app) => app.Length < 200 && app.Contains('!') && !app.Contains('\\') && !app.Contains('/') && !app.Contains('"');

    /// <summary>The same app, also after an update moved it to another folder (…\app-1.2\Chat.exe).</summary>
    internal static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase)
        || !IsStoreApp(a) && !IsStoreApp(b) && a.Length > 0 && Path.GetFileName(a).Equals(Path.GetFileName(b), StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(a)))?.Equals(Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(b))), StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Gives each empty place the front-most window of its app that no other place has.</summary>
    internal static void Match(IReadOnlyList<DeskWindow> places, IntPtr[] taken, IReadOnlyList<Open> open)
    {
        for (var i = 0; i < places.Count; i++)
        {
            if (taken[i] != IntPtr.Zero) continue;
            taken[i] = open.FirstOrDefault(o => Same(o.App, places[i].App) && !taken.Contains(o.Window))?.Window ?? IntPtr.Zero;
        }
    }

    /// <summary>Real app windows, front first: visible, with a title, not another window's pop-up, not on another desktop, not WinOrbit's.</summary>
    internal static List<Open> OnScreen()
    {
        var own = (uint)Environment.ProcessId;
        var list = new List<Open>();
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.GetWindowTextLength(h) == 0 || Native.GetWindow(h, 4) != IntPtr.Zero) return true;
            var cls = Native.ClassNameOf(h);
            if (!WindowsInTheWay.Counts(Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64(), cls)) return true;
            if (Native.IsCloaked(h)) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == 0 || pid == own) return true;
            var app = cls == "ApplicationFrameWindow" ? Native.AppIdOfWindow(h) : Native.AppIdOfProcess(pid) ?? Native.ProcessImagePath(pid);
            if (!string.IsNullOrEmpty(app)) list.Add(new(h, app));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static string NameOf(string app)
    {
        if (IsStoreApp(app)) return Launcher.LauncherIndex.AppWithId(app)?.Title ?? app.Split('_')[0].Split('.')[^1];
        try { if (FileVersionInfo.GetVersionInfo(app).FileDescription is { Length: > 0 and < 60 } said) return said.Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // the file's own name will do
        return Path.GetFileNameWithoutExtension(app);
    }

    // ------------------------------------------------------------------ putting it back

    /// <summary>Opens what is missing and puts every window in its place. Null when another desk took over.</summary>
    internal async Task<Result?> PutBack(Run run)
    {
        var halfway = _going is not null;
        _going?.Cancel();
        var going = _going = new CancellationTokenSource();
        var places = run.Desk.Windows;
        var there = OnScreen();
        if (!halfway) Remember(there);       // one desk straight after another: Undo goes back to before the first
        var windows = new IntPtr[places.Count];
        var started = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var since = Stopwatch.StartNew();
        try
        {
            while (true)
            {
                Match(places, windows, there);
                for (var i = 0; i < places.Count; i++)
                {
                    if (windows[i] == IntPtr.Zero || run.Landed[i]) continue;
                    Place(windows[i], places[i]);
                    run.Landed[i] = true;
                    run.Tell();
                    await Task.Delay(90, going.Token);       // one after the other, so the eye can follow
                }
                var missing = places.Where((_, i) => windows[i] == IntPtr.Zero).ToList();
                if (missing.Count == 0 || since.Elapsed > Patience) break;
                foreach (var app in missing.GroupBy(p => p.App, StringComparer.OrdinalIgnoreCase))
                {
                    // The second window of an app is asked for once its first is there.
                    var have = places.Where((p, i) => windows[i] != IntPtr.Zero && Same(p.App, app.Key)).Count();
                    var asked = started.GetValueOrDefault(app.Key, -1);
                    if (asked >= have) continue;
                    started[app.Key] = have;
                    if (!Start(app.First())) started[app.Key] = int.MaxValue;
                }
                if (missing.All(p => started.GetValueOrDefault(p.App) == int.MaxValue)) break;
                await Task.Delay(Look, going.Token);
                there = OnScreen();
                // A welcome picture that closed again was not the window.
                for (var i = 0; i < windows.Length; i++)
                    if (windows[i] != IntPtr.Zero && !Native.IsWindow(windows[i])) { windows[i] = IntPtr.Zero; run.Landed[i] = false; run.Tell(); }
            }
            // Some apps choose their own place as they start: look again once they have settled.
            await Task.Delay(700, going.Token);
            for (var i = 0; i < windows.Length; i++) if (windows[i] != IntPtr.Zero && !Sits(windows[i], places[i])) Place(windows[i], places[i]);
            await Task.Delay(350, going.Token);
        }
        catch (OperationCanceledException) { return null; }
        finally { if (_going == going) _going = null; }
        for (var i = 0; i < windows.Length; i++) run.Landed[i] = windows[i] != IntPtr.Zero && Sits(windows[i], places[i]);
        Stack(windows);
        run.Over = true;
        run.Tell();
        string[] Names(Func<int, bool> which) => [.. places.Where((_, i) => which(i)).Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase)];
        return new(Names(i => windows[i] == IntPtr.Zero), Names(i => windows[i] != IntPtr.Zero && !run.Landed[i]));
    }

    /// <summary>The windows that moved go back to where they were. Apps that were opened stay open.</summary>
    internal void Undo()
    {
        _going?.Cancel();
        if (_before is null) return;
        foreach (var (window, was, scale) in _before)
        {
            var place = was;
            place.flags = Native.WPF_ASYNCWINDOWPLACEMENT;
            if (place.showCmd == Native.SW_SHOWMINIMIZED) place.showCmd = Native.SW_SHOWMINNOACTIVE;
            if (Native.IsWindow(window)) Put(window, place, scale);
        }
        _before = null;
    }

    private void Remember(IReadOnlyList<Open> there)
    {
        _before = [];
        foreach (var o in there)
        {
            var place = Native.WINDOWPLACEMENT.New();
            if (!Native.GetWindowPlacement(o.Window, ref place)) continue;
            // A window snapped to a side calls itself normal but remembers the place it had before: take where it really is.
            var screen = ScreenOf(o.Window);
            if (place.showCmd == Native.SW_SHOWNORMAL && Native.GetWindowRect(o.Window, out var rect)) place.rcNormalPosition = Shift(rect, screen, -1);
            _before.Add((o.Window, place, screen.Scale));
        }
    }

    private static MonitorInfo ScreenOf(IntPtr window)
    {
        var at = Native.MonitorFromWindow(window, 2);
        return Monitors.All().FirstOrDefault(m => m.Handle == at) ?? Monitors.Primary;
    }

    private static MonitorInfo ScreenOf(DeskWindow w) => Monitors.All().FirstOrDefault(m => m.Device == w.Screen) ?? Monitors.Primary;

    private static void Place(IntPtr window, DeskWindow where)
    {
        if (Sits(window, where)) return;
        var screen = ScreenOf(where);
        var place = Native.WINDOWPLACEMENT.New();
        place.flags = Native.WPF_ASYNCWINDOWPLACEMENT;        // an app that hangs doesn't hold up the others
        place.showCmd = where.Full ? Native.SW_SHOWMAXIMIZED : Native.SW_SHOWNOACTIVATE;
        place.rcNormalPosition = Shift(Pixels(where, screen.Work), screen, -1);
        Put(window, place, screen.Scale);
    }

    /// <summary>
    /// Moves a window. One that comes to a screen with other scaling usually resizes itself as it arrives, from the size it
    /// was just given, so it is told a second time. Both wait in the window's own queue, in this order.
    /// </summary>
    private static void Put(IntPtr window, Native.WINDOWPLACEMENT place, double scale)
    {
        var again = ScreenOf(window).Scale != scale;
        Native.SetWindowPlacement(window, ref place);
        if (again) Native.SetWindowPlacement(window, ref place);
    }

    /// <summary>It is where it belongs. The size may differ a little: many apps have a smallest size.</summary>
    private static bool Sits(IntPtr window, DeskWindow where)
    {
        if (Native.IsIconic(window)) return false;
        var place = Native.WINDOWPLACEMENT.New();
        if (!Native.GetWindowPlacement(window, ref place) || !Native.GetWindowRect(window, out var now)) return false;
        var screen = ScreenOf(where);
        if (where.Full) return place.showCmd == Native.SW_SHOWMAXIMIZED && Native.MonitorFromWindow(window, 2) == screen.Handle;
        return place.showCmd == Native.SW_SHOWNORMAL && Near(now, Pixels(where, screen.Work));
    }

    internal static bool Near(Native.RECT now, Native.RECT wanted) => Math.Abs(now.Left - wanted.Left) <= 4 && Math.Abs(now.Top - wanted.Top) <= 4;

    /// <summary>Back to front, so they lie over each other as they did.</summary>
    private static void Stack(IntPtr[] windows)
    {
        const uint only = 0x1 | 0x2 | 0x10 | 0x4000;      // no size, no move, no activation, don't wait
        for (var i = windows.Length - 1; i >= 0; i--) if (windows[i] != IntPtr.Zero) Native.SetWindowPos(windows[i], IntPtr.Zero, 0, 0, 0, 0, only);
    }

    private static bool Start(DeskWindow w)
    {
        try
        {
            // Asked for an app that is gone, Explorer opens a folder instead.
            if (IsStoreApp(w.App) && Launcher.LauncherIndex.AppNames().Count > 0 && Launcher.LauncherIndex.AppWithId(w.App) is null) return false;
            if (IsStoreApp(w.App)) { Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + w.App) { UseShellExecute = true })?.Dispose(); return true; }
            if (Runs(w.App) && File.Exists(w.App)) { Process.Start(new ProcessStartInfo(w.App) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(w.App) ?? "" })?.Dispose(); return true; }
            if (Launcher.LauncherIndex.AppNamed(w.Name) is not { } app) return false;
            app.Run();
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Opening an app of a desk: " + ex.GetType().Name);     // never which one
            return false;
        }
    }

    /// <summary>Only a program file by its full path, never a script or a document.</summary>
    internal static bool Runs(string app) => Launcher.ResultActions.Plain(app) && app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
}
