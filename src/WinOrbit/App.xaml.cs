using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Rainmeter;
using WinOrbit.Services;
using WinOrbit.Shell;
using WinOrbit.Wallpaper;
using WinOrbit.Widgets;

namespace WinOrbit;

public partial class App : Application
{
    public static new App Current => (App)Application.Current;

    internal const string MutexName = "WinOrbit.SingleInstance.v1";
    private const string ShowEventName = "WinOrbit.ShowMain.v1";
    private Mutex? _mutex;
    private TimeSpan _restartWait;
    private EventWaitHandle? _showEvent;
    private bool _safe;
    private MainWindow? _main;
    private ContextMenu? _trayMenu;
    public static TimeSpan StartupTime { get; private set; }
    public static List<string> HotkeyFailures { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // One language everywhere, on every thread: the one WinOrbit's words are in (the week still starts on the region's first day).
        var spoken = Fmt.Spoken(CultureInfo.CurrentCulture, Lang.Code);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = spoken;

        // ---- helper that links to classic Windows Media Player (started by the running WinOrbit) ----
        var link = Array.FindIndex(e.Args, a => a.Equals("--wmp-link", StringComparison.OrdinalIgnoreCase));
        if (link >= 0)
        {
            if (link + 1 < e.Args.Length && int.TryParse(e.Args[link + 1], out var playerPid)) ClassicMediaPlayer.RunHelper(playerPid, () => Shutdown());
            else Shutdown();
            return;
        }

        // ---- headless commands used by the installer/uninstaller ----
        if (e.Args.Contains("--revert-tweaks", StringComparer.OrdinalIgnoreCase))
        {
            int result;
            try
            {
                Paths.Ensure();
                var restored = WindowsIntegration.Tweaks.RevertAll();
                Log.Info($"Windows settings restored: {restored.Restored}, pending: {restored.Pending}, no longer possible: {restored.Lost}");
                result = restored.ExitCode;
            }
            catch (Exception ex) { Log.Error("Revert", ex); result = 1; }
            Shutdown(result);
            return;
        }

        // ---- one instance only: a second launch just opens the existing window ----
        // "Restart now": the new copy waits for the old one to close before taking the single-instance mutex.
        if (ArgAfter(e.Args, "--after") is { } before && int.TryParse(before, out var oldPid))
        {
            var waited = Stopwatch.StartNew();
            try { using var old = Process.GetProcessById(oldPid); old.WaitForExit(40000); } catch { }   // the old copy may already have exited; one that finishes a recording needs up to 25 s
            _restartWait = waited.Elapsed;   // not part of start-up time
        }
        _mutex = new Mutex(true, MutexName, out var first);
        var requestedPage = e.Args.Contains("--quit", StringComparer.OrdinalIgnoreCase) ? "quit"
            : ArgAfter(e.Args, "--demo") is { } demo ? "demo:" + demo   // "--demo call" plays an island preview (for testing)
            : ArgAfter(e.Args, "--profile") is { } profile ? "profile:" + profile   // "--profile night" switches profile (Stream Deck, Task Scheduler)
            : e.Args.Contains("--pick-colour", StringComparer.OrdinalIgnoreCase) ? "pick-colour"
            : e.Args.Contains("--lens", StringComparer.OrdinalIgnoreCase) ? "lens"   // Magnifying lens
            : e.Args.Contains("--copy-text", StringComparer.OrdinalIgnoreCase) ? "copy-text"   // Copy text from screen (mouse buttons, Stream Deck)
            : e.Args.Contains("--capture", StringComparer.OrdinalIgnoreCase) ? "capture:" + (ArgAfter(e.Args, "--capture") ?? "")   // the capture bar, optionally "photo" or "video"
            : e.Args.Contains("--screenshot", StringComparer.OrdinalIgnoreCase) ? "screenshot:" + (ArgAfter(e.Args, "--screenshot") ?? "")   // optional folder
            : FileShelf.CommandLine(e.Args) is { } shelve ? "shelf:" + string.Join("\n", shelve)   // Explorer's Send to › WinOrbit shelf
            : e.Args.Contains("--memory-report", StringComparer.OrdinalIgnoreCase) ? "memory"   // writes a memory breakdown to the local log
            : PageArg(e.Args);
        if (first && requestedPage == "quit") { Shutdown(); return; }
        if (!first)
        {
            // "WinOrbit.exe --page widgets" opens that page in the running instance.
            try { File.WriteAllText(ActivationFile, requestedPage ?? ""); } catch (Exception ex) { Log.WarnOnce("Passing the page to the running copy", ex); }
            // This launch came from the user (Start menu, shortcut), so it may hand foreground rights to the running copy.
            Interop.Native.AllowSetForegroundWindow(-1);
            try { using var show = EventWaitHandle.OpenExisting(ShowEventName); show.Set(); }
            catch { ForgetRequest(); }   // the running copy is closing
            Shutdown();
            return;
        }
        ForgetRequest();   // left by a start that nobody answered: it can hold the names of files
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var listener = new Thread(() =>
        {
            while (_showEvent.WaitOne())
            {
                string? page = null;
                try { if (File.Exists(ActivationFile)) { page = File.ReadAllText(ActivationFile).Trim(); File.Delete(ActivationFile); } } catch (Exception ex) { Log.WarnOnce("Reading the page request", ex); }
                Dispatcher.BeginInvoke(() =>
                {
                    if (page == "pick-colour") Capture.ColourPick.Start();
                    else if (page == "lens") Capture.ReadingLens.Toggle();
                    else if (page == "copy-text") Capture.TextGrab.Start();
                    else if (page?.StartsWith("capture:") == true) Capture.ScreenCapture.Start(CaptureMode(page[8..]));
                    else if (!Do(page)) ShowMain(string.IsNullOrEmpty(page) ? null : page);
                });
            }
        }) { IsBackground = true, Name = "WinOrbit activation" };
        listener.Start();

        DispatcherUnhandledException += (_, ex) =>
        {
            if (ex.Exception is StorageException failure)
            {
                ex.Handled = true;
                Log.Error("Saving changes", failure);
                Dialogs.Message("File operation failed", failure.Message);
                return;
            }
            Log.Error("Unhandled UI exception", ex.Exception);
            ex.Handled = true;   // keep the desktop running; the error is in the local log
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Fatal exception", ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Background task", ex.Exception); ex.SetObserved(); };

        try { OpenServices(e.Args, requestedPage); }
        catch (Exception ex)
        {
            // Without them nothing works and nothing shows. Closing keeps the count of failed starts, so safe mode comes.
            Log.Error("Starting", ex);
            MessageBox.Show(Lang.T("WinOrbit couldn’t start. Try again: after three failed starts it opens in safe mode, with the extras off."), "WinOrbit", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
        }
    }

    /// <summary>The services, in dependency order.</summary>
    private void OpenServices(string[] args, string? requestedPage)
    {
        var store = new Store();
        store.Load();
        Hub.Store = store;
        if (store.IsFirstRun) store.Settings.General.LowMemoryMode = PcFit.ShortOfMemory(PcFit.MemoryGb());
        var failed = SafeStart.Begin();
        _safe = failed >= SafeStart.Tries || args.Contains("--safe", StringComparer.OrdinalIgnoreCase);
        if (_safe)
        {
            SafeStart.Enter(store.Settings);
            store.Save();
            store.Flush();   // now, not in a moment: this start may fail as well
            Log.Warn($"Safe mode ({failed} starts in a row failed); off: {string.Join(", ", SafeStart.Words(store.Settings))}");
        }
        // Before any window exists: once WPF has set up the graphics card, drawing on the CPU saves nothing.
        if (store.Settings.General.LowMemoryMode) { System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; Log.Info("Low memory mode: drawing on the CPU"); }
        Log.Info($"WinOrbit {typeof(App).Assembly.GetName().Version} starting ({AppPackage.Kind})");
        if (!Paths.Portable && !AppPackage.Packaged) WindowsIntegration.Startup.MigrateLegacy();

        Hub.Shell = new ShellHost();
        Hub.Wallpaper = new WallpaperEngine(Dispatcher);
        Hub.Theme = new ThemeEngine(store, Hub.Wallpaper, Resources);
        Hub.Monitor = new SystemMonitor(Dispatcher);
        Hub.Media = new MediaService(Dispatcher);
        Hub.Timers = new TimerService(store);
        Hub.Sleep = new SleepTimer(Hub.Media, Hub.Media.PauseAllAsync, () => Hub.Media.AnyPlaying, Audio.Output,
            v => { store.Data.VolumeBeforeSleep = v; store.SaveData(); }, store.Data.VolumeBeforeSleep);
        Hub.Sleep.OutputsChanged();   // the last fade was cut short: the volume from before it
        Hub.Sleep.Fading += () => Hub.Island.Peek(Design.Glyph.Moon, Lang.T("Good night"));
        Hub.Sleep.Slept += quiet => { if (!quiet) Hub.Island.Peek(Design.Glyph.Warning, Lang.T("Couldn't pause it, so the sound is off")); };
        Hub.Day = new DayBook(store, Hub.Timers);
        Hub.Day.Load();
        Hub.Foreground = new ForegroundWatcher();
        Hub.Net = new NetworkGate(() => Hub.Settings.Privacy, () => Hub.Settings.Ai.Enabled);
        Hub.Weather = new WeatherService(Hub.Net, () => Hub.Settings.Privacy);
        Hub.Rainmeter = new RainmeterService(() => Hub.Settings.Rainmeter);
        Hub.Audio = new AudioWatcher(Dispatcher);
        Hub.Audio.OutputsChanged += Hub.Sleep.OutputsChanged;
        Hub.Lyrics = new LyricsService(Hub.Net, () => Hub.Settings.Privacy)
        {
            Own = new OwnLyrics(Paths.Lyrics), Settings = () => Hub.Settings.MusicMode, TimingChanged = store.Save,
            Listen = (words, reach, least, length, found, gaveUp) => PcFit.Saving ? null : SongEar.On(Hub.Media, Dispatcher, words, reach, least, length, found, gaveUp)
        };
        Hub.Privacy = new PrivacyIndicator(Dispatcher);
        Hub.Clipboard = new ClipboardHistory(store, () => Hub.Settings.Island);
        Hub.Shelf = new FileShelf(store);
        Hub.Power = new PowerEvents();
        Hub.Devices = new DeviceEvents(Dispatcher, () => Hub.Settings.Island);
        Hub.LiveGlass = new LiveGlass(Dispatcher);
        Hub.Ready = true;
        Log.Info($"This PC: {PcFit.Facts.Words}; level {PcFit.Level}");   // asked here once: live glass reads it from other threads

        Hub.Theme.Load();
        Hub.Theme.Apply();                                    // resources exist before any window is created
        Hub.Wallpaper.LiveCaptureAllowed = () => Hub.Settings.LiveWallpaperCapture;
        Hub.Wallpaper.PauseLiveRefresh = () => Hub.Foreground.IsFullscreen || Services.Pace.Dark;   // nor while nobody can see the glass
        Hub.Wallpaper.Watch(Hub.Shell);
        SystemParameters.StaticPropertyChanged += OnSystemMotion;
        Design.Glide.Install();
        Hub.Wallpaper.PaletteChanged += () => Hub.Theme.Apply();
        Hub.Shell.SettingChanged += area =>
        {
            // Qualified: inside an Application, a bare "ThemeMode" is WPF's Application.ThemeMode property (.NET 9+).
            if (area == "ImmersiveColorSet" && Hub.Theme.Current.Mode == Core.ThemeMode.Auto) Dispatcher.BeginInvoke(Hub.Theme.Apply);
        };

        Hub.Island = new IslandController(Dispatcher);
        Hub.Widgets = new WidgetManager(Dispatcher);
        Hub.Profiles = new ProfileService();
        Hub.Profiles.Load();
        DesktopSets.Load();
        Hub.SongReliefs = new SongReliefs();
        Hub.Media.Start();
        Hub.Audio.Start();
        Hub.Privacy.Start();
        Hub.Clipboard.Apply();
        Hub.Power.Start();
        Hub.Power.TimeChanged += Hub.Widgets.RefreshTime;   // a new time zone shows at once, not after a restart
        Hub.Power.TimeChanged += Hub.Day.PlanWater;
        // Time rules and the scheduled theme wait a fixed while for their hour: aim them again by the new clock.
        Hub.Power.TimeChanged += () => Hub.Profiles.ClockChanged(DateTime.Now);
        Hub.Power.TimeChanged += () => { if (Hub.Theme.Current.Mode == Core.ThemeMode.Scheduled) Hub.Theme.Apply(); };
        Hub.Power.ScreenChanged += () => Dispatcher.BeginInvoke(() => Hub.Clipboard.Locked(Hub.Power.Locked));
        Hub.Power.ScreenChanged += () => Dispatcher.BeginInvoke(() => Hub.Day?.Away(Hub.Power.Locked || Hub.Power.Display == 0));
        Hub.StepAway = new StepAway();
        Hub.StepAway.Arm();
        Hub.FocusSound = new FocusSound();
        Hub.Devices.Apply();
        Hub.GameBar.Start();

        // First launch: seed a tasteful starter layout so the product is visibly alive.
        if (store.IsFirstRun) SeedFirstRun();
        if (StarAsk.Begin(store.Settings.General, DateTime.Now)) store.Save();

        _ = StartAsync(AppPackage.StartsQuietly(args, AppPackage.StartedAtSignIn()), requestedPage);
    }

    /// <summary>What a command line can ask for besides a page, the same for a running copy and one that starts for it.</summary>
    private bool Do(string? asked)
    {
        if (asked == "quit") Quit();
        else if (asked == "memory") Log.Info(MemoryReport());
        else if (asked?.StartsWith("shelf:") == true) Shelve(asked[6..]);
        else if (asked?.StartsWith("screenshot:") == true) TakeSnapshot(asked[11..]);
        else if (asked?.StartsWith("profile:") == true)
        {
            if (ProfileService.Find(Hub.Profiles.All, asked[8..]) is { } p) Hub.Profiles.Apply(p); else Log.Warn($"No profile called '{asked[8..]}'");
        }
        else if (asked?.StartsWith("demo:") == true)
        {
            if (asked == "demo:gamebar") Hub.GameBar.Toggle(); else if (asked == "demo:words") Hub.Widgets.DemoWords(); else Hub.Island.Demo(asked[5..]);
        }
        else return false;
        return true;
    }

    /// <summary>It got through its start. Until then, closing says nothing good about it and the count of failed starts stays.</summary>
    private bool _started, _tray;

    private async Task StartAsync(bool fromStartup, string? page)
    {
        try { await OpenAsync(fromStartup, page); }
        catch (Exception ex)
        {
            Log.Error("Starting", ex);
            AddTray();   // a way in and out, whatever is missing
        }
    }

    private void AddTray()
    {
        if (_tray) return;
        _tray = true;
        Hub.Shell.AddTray("WinOrbit");
        Hub.Shell.TrayLeftClick += () => ShowMain(null);
        Hub.Shell.TrayRightClick += ShowTrayMenu;
    }

    private async Task OpenAsync(bool fromStartup, string? page)
    {
        await Hub.Wallpaper.RefreshAsync(true);   // palette + backdrops before the glass appears
        Hub.Theme.Apply();
        Hub.Island.Apply();
        Hub.Widgets.Apply();
        Hub.LiveGlass?.Apply();
        RegisterHotkeys();
        if (page is null) Hub.Island.Feedback.Startup();
        Hub.Day.TellEnded();
        AddTray();
        Hub.Profiles.EvaluateEventRules();
        if (page == "pick-colour") Capture.ColourPick.StartSoon(600);
        else if (page == "copy-text") Capture.TextGrab.StartSoon(600);
        else if (page == "lens") Capture.ReadingLens.ToggleSoon(600);
        else if (page?.StartsWith("capture:") == true) Capture.ScreenCapture.StartSoon(CaptureMode(page[8..]), 600);
        else if (Do(page)) { }
        else if (!fromStartup) ShowMain(page ?? (Hub.Store.IsFirstRun ? "home" : null));
        if (Hub.Settings.Island.ShelfSendTo) ShelfSendTo.Apply(true);   // keeps the Send to shortcut pointing at this exe
        // Measured from process creation, so it includes .NET runtime start-up, not just our own code.
        using (var self = Process.GetCurrentProcess()) StartupTime = DateTime.Now - self.StartTime - _restartWait;
        Log.Info($"Started in {StartupTime.TotalMilliseconds:0} ms");
        // A window, not an island note: the island may be off, hidden or busy, and this must not be missed.
        if (Hub.Store.OpenedOlderCopy)
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Dialogs.Message("WinOrbit opened an older save",
                "Another program was using your settings or notes file, so your last changes may be missing for now. The newer file is safe: WinOrbit keeps a copy in its data folder before saving over it. If you haven't changed anything yet, restarting WinOrbit usually brings it back."));
        if (_safe) _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, TellSafe);
        _started = true;
        _ = Task.Delay(SafeStart.Settles).ContinueWith(_ => SafeStart.Settled(), TaskScheduler.Default);
        Updates.Apply();   // the opt-in update check: nothing at all unless it's on (the Store build asks the Store)
        _ = WindowsIntegration.Startup.RefreshAsync();   // the Store build reads its startup task's state from Windows
        // Trim the start-up working set once everything has settled.
        _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () => { await Task.Delay(4000); TrimMemory(); });
        // A new wallpaper or look leaves screen-sized pictures behind: give that memory back once things settle.
        var trimLater = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(5) };
        // Not while Settings is open: everything it shows would be read straight back in, from the disk on a busy PC. Closing it trims.
        trimLater.Tick += (_, _) => { trimLater.Stop(); if (_main is not { IsVisible: true }) TrimMemory(); };
        Hub.Wallpaper.Rebuilt += () => { trimLater.Stop(); trimLater.Start(); };
    }

    private void TellSafe()
    {
        var off = SafeStart.Words(Hub.Settings);
        if (off.Count > 0 && Dialogs.Confirm("WinOrbit started in safe mode",
            "It closed by itself several times while starting, or you asked for safe mode. These are off for now, and everything else is as you left it. You can turn them back on whenever you like, in Settings; WinOrbit restarts for it.",
            "Turn back on", "Keep them off", string.Join("\n", off), defaultCancel: true)) EndSafeMode();
    }

    /// <summary>Everything safe mode turned off is on again after a restart.</summary>
    internal void EndSafeMode()
    {
        SafeStart.Leave(Hub.Settings);
        Hub.Store.Save();
        Restart();
    }

    /// <summary>Files sent from Explorer's Send to menu (or "WinOrbit.exe --shelf …") go on the shelf, and the island says so.</summary>
    private static void Shelve(string list)
    {
        var paths = list.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Hub.Island.Shelved(Hub.Shelf.AddPaths(paths));
    }

    private static void ForgetRequest()
    {
        try { File.Delete(ActivationFile); } catch (Exception ex) { Log.WarnOnce("Clearing the page request", ex); }
    }

    private static string ActivationFile => Path.Combine(Path.GetTempPath(), "WinOrbit.activate");

    private static string? PageArg(string[] args) => ArgAfter(args, "--page");

    private static string? ArgAfter(string[] args, string name)
    {
        var i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : null;
    }

    /// <summary>"--capture photo" / "video" / "text" opens the bar in that mode; anything else keeps the last one used.</summary>
    internal static string? CaptureMode(string arg) => arg is "photo" or "video" or "text" ? arg : null;

    /// <summary>One log line for "WinOrbit.exe --memory-report": the .NET heap against the whole process, to see where memory goes.</summary>
    private static string MemoryReport()
    {
        var gc = GC.GetGCMemoryInfo(GCKind.Any);
        using var self = Process.GetCurrentProcess();
        static string Mb(long bytes) => $"{bytes / 1048576.0:0.0} MB";
        var gens = string.Join(", ", gc.GenerationInfo.ToArray().Select((g, i) => $"{(i < 3 ? $"gen{i}" : i == 3 ? "LOH" : "POH")} {Mb(g.SizeAfterBytes)}"));
        return $"Memory: private {Mb(self.PrivateMemorySize64)}, working set {Mb(self.WorkingSet64)}; .NET heap {Mb(gc.HeapSizeBytes)} (committed {Mb(gc.TotalCommittedBytes)}, fragmented {Mb(gc.FragmentedBytes)}; {gens}); allocated so far {Mb(GC.GetTotalAllocatedBytes())}; windows {Current.Windows.Count}, threads {self.Threads.Count}, handles {self.HandleCount}";
    }

    /// <summary>
    /// Give memory back after a burst of work (start-up, a new wallpaper): one full collection that also compacts the
    /// large-object heap, where the screen-sized pictures live, then trims the working set. A few milliseconds, rarely.
    /// </summary>
    public static void TrimMemory()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        try { Interop.Native.SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, -1, -1); } catch { }   // trimming memory is optional
    }

    /// <summary>Give memory back a moment after something big (frozen screens, the settings window) is gone, unless <paramref name="busy"/> says one is open again.</summary>
    internal static void TrimMemorySoon(Func<bool>? busy = null, int ms = 1500) => Design.Ui.After(ms, () => { if (busy?.Invoke() != true) TrimMemory(); });

    /// <summary>
    /// A new install's island: five tabs that fit without squeezing, and no cards for things most people plug in all day.
    /// The rest is one switch away. Only for new installs; nobody's own choices change.
    /// </summary>
    internal static void FreshIsland(IslandSettings s)
    {
        s.Modules = ["media", "controls", "focus", "calendar", "shelf"];
        s.ModulesVersion = IslandSettings.LatestTabs;
        s.UsbAlerts = false;
        s.LanguageAlerts = false;
    }

    private void SeedFirstRun()
    {
        FreshSettings(Hub.Settings);
        if (_safe) SafeStart.Enter(Hub.Settings);   // the fresh settings may have switched something back on
        Hub.Theme.Use(ThemeEngine.FirstLook);
        Hub.Store.Save();
    }

    /// <summary>How a new install starts; Reset goes back to the same.</summary>
    internal static void FreshSettings(AppSettings s)
    {
        s.General.ShowAdvanced = false;
        FreshIsland(s.Island);
        s.ActiveThemeId = ThemeEngine.FirstLook;
        var mon = Monitors.Primary;
        double scale = mon.Scale, margin = s.Layout.Margin * scale;
        var right = mon.Work.Right - mon.Bounds.Left - margin;
        var top = mon.Work.Top - mon.Bounds.Top + margin + 46 * scale;
        s.Widgets.Add(new WidgetInstance { Kind = "clock", Monitor = mon.Device, Width = 288, Height = 136, Variant = "stacked", X = Math.Round(right - 288 * scale), Y = Math.Round(top) });
        s.Widgets.Add(new WidgetInstance { Kind = "media", Monitor = mon.Device, Width = 336, Height = 128, X = Math.Round(right - 336 * scale), Y = Math.Round(top + (136 + 16) * scale) });
        s.Widgets.Add(new WidgetInstance { Kind = "system", Monitor = mon.Device, Width = 288, Height = 250, X = Math.Round(right - 288 * scale), Y = Math.Round(top + (136 + 128 + 32) * scale) });
        PcFit.Fresh(s, PcFit.Facts);
    }

    public void RegisterHotkeys()
    {
        var g = Hub.Settings.General;
        Hub.Shell.ClearHotkeys();
        HotkeyFailures.Clear();
        void Reg(string gesture, Action a) { if (!string.IsNullOrWhiteSpace(gesture) && !Hub.Shell.RegisterHotkey(gesture, a)) HotkeyFailures.Add(gesture); }
        // If the island's default shortcut is taken by another app, fall back to a free one instead of leaving it dead.
        // A shortcut the user chose is only reported: claiming another one instead would take a key nobody asked for.
        if (!string.IsNullOrWhiteSpace(g.HotkeyIsland) && !Hub.Shell.RegisterHotkey(g.HotkeyIsland, () => Hub.Island.Toggle(true)))
        {
            var fallback = Fallback(g.HotkeyIsland, "Ctrl+Alt+Space", ["Ctrl+Alt+I", "Ctrl+Shift+Space", "Win+Alt+I"], f => Hub.Shell.RegisterHotkey(f, () => Hub.Island.Toggle(true)));
            if (fallback is not null)
            {
                Log.Info($"Ctrl+Alt+Space is used by another app; island shortcut moved to {fallback}");
                g.HotkeyIsland = fallback;
                Hub.Store.Save();
            }
            else HotkeyFailures.Add(g.HotkeyIsland);
        }
        // Launcher: Alt+Space by default (the PowerToys Run / Flow Launcher convention). If something else owns it
        // (e.g. Copilot on some PCs), take the first free alternative and remember it.
        if (!string.IsNullOrWhiteSpace(g.HotkeyLauncher) && !Hub.Shell.RegisterHotkey(g.HotkeyLauncher, ToggleLauncher))
        {
            var fallback = Fallback(g.HotkeyLauncher, "Alt+Space", ["Win+Alt+Space", "Ctrl+Alt+K", "Ctrl+Shift+K"], f => Hub.Shell.RegisterHotkey(f, ToggleLauncher));
            if (fallback is not null)
            {
                Log.Info($"Alt+Space is used by another app; launcher shortcut moved to {fallback}");
                g.HotkeyLauncher = fallback;
                Hub.Store.Save();
            }
            else HotkeyFailures.Add(g.HotkeyLauncher);
        }
        Reg(g.HotkeyWidgets, () => Hub.Widgets.ToggleAll());
        Reg(g.HotkeyText, Capture.TextGrab.Start);
        Reg(g.HotkeyColour, Capture.ColourPick.Start);
        Reg(g.HotkeyLens, Capture.ReadingLens.Toggle);
        Reg(g.HotkeyDashboard, Day.Dashboard.Toggle);
        Reg(g.HotkeyControls, () => Hub.Island.Toggle(true, "controls"));
        Reg(g.HotkeyCapture, () => Capture.ScreenCapture.Start());
        Reg(g.HotkeyGameBar, () => Hub.GameBar.Toggle());
        Reg(g.HotkeyMic, () => Hub.Island.ToggleMic());
        Reg(g.HotkeyMain, () => { if (_main is { IsVisible: true, IsActive: true }) _main.Hide(); else ShowMain(null); });
        if (Hub.Settings.MusicMode.Enabled) Reg(g.HotkeyMusic, Island.MusicMode.Toggle);
        if (HotkeyFailures.Count > 0) Log.Warn("Hotkeys already in use by another app: " + string.Join(", ", HotkeyFailures));
    }

    /// <summary>
    /// The shortcut to take when <paramref name="wanted"/> is in use: the first free one of <paramref name="others"/>,
    /// and only while it is still the usual one. <paramref name="claim"/> really registers, so it is not asked otherwise.
    /// </summary>
    internal static string? Fallback(string wanted, string usual, string[] others, Func<string, bool> claim) =>
        wanted == usual ? others.FirstOrDefault(claim) : null;

    private Launcher.LauncherWindow? _launcher;

    /// <summary>Screenshot with WinOrbit in it, a moment after the tray menu has gone.</summary>
    private void TakeSnapshot() => TakeSnapshot(null);
    private void TakeSnapshot(string? folder)
    {
        Design.Ui.After(450, async () =>
        {
            if (await Snapshot.Take(string.IsNullOrWhiteSpace(folder) ? null : folder) is null && string.IsNullOrWhiteSpace(folder)) Dialogs.Message("The screenshot couldn't be saved", "Check that the Screenshots folder can be reached and its drive has room.");
        });
    }

    /// <summary>Open the launcher, or close it if it's already open.</summary>
    public void ToggleLauncher()
    {
        _launcher ??= new Launcher.LauncherWindow();
        if (_launcher.IsVisible) _launcher.Dismiss(); else _launcher.Open();
    }

    public void ShowMain(string? page)
    {
        if (_main is null)
        {
            _main = NewMain(Hub.Settings.General.LayeredWindowOn == DrawnOn);
        }
        if (page is not null) _main.Navigate(page);
        if (!_main.IsVisible) _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
        Interop.Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(_main).Handle);
    }

    /// <summary>Open Settings at one row, and light it up.</summary>
    internal void ShowSetting(string page, string label)
    {
        ShowMain(null);
        _main?.OpenSetting(page, label, focus: true);
    }

    internal bool Flip(PlainSwitch plain, bool on) => _main?.Flip(plain, on) ?? PlainSwitches.Set(plain, on, null);

    /// <summary>What a driver that doesn't show a window drawn straight to the screen is remembered for.</summary>
    internal static string DrawnOn => $"{typeof(App).Assembly.GetName().Version} on {Environment.OSVersion.Version}";

    private MainWindow NewMain(bool layered, Action? shown = null)
    {
        var window = new MainWindow(layered);
        Design.FirstPicture.Await(window, shown);
        window.Closed += (_, _) =>
        {
            var last = _main == window;   // not one that another took over from
            if (last) _main = null;
            TrimMemorySoon(() => _main is not null, 10_000);   // opened again at once, it needs the same memory
            if (last && !Exiting && !Hub.Settings.General.CloseToTray) Quit();
        };
        window.NotShown += () =>
        {
            Hub.Settings.General.LayeredWindowOn = DrawnOn;
            Hub.Store.Save();
            _main = NewMain(true, window.Close);
            _main.Closed += (_, _) => window.Close();   // closed before it was there
            _main.TakeOver(window);
        };
        return window;
    }

    private void ShowTrayMenu()
    {
        _trayMenu ??= new ContextMenu();
        var m = _trayMenu;
        m.Items.Clear();
        MenuItem Item(string header, Action a, bool check = false) { var i = new MenuItem { Header = header, IsChecked = check }; i.Click += (_, _) => a(); return i; }
        m.Items.Add(Item(Lang.T("Open WinOrbit"), () => ShowMain(null)));
        m.Items.Add(Item(Lang.F($"Search…   {Hub.Settings.General.HotkeyLauncher}"), ToggleLauncher));
        m.Items.Add(Item(Lang.T("Dashboard"), Day.Dashboard.Open));
        m.Items.Add(new Separator());
        m.Items.Add(Item(Lang.T("Dynamic Island"), () => { Hub.Settings.Island.Enabled = !Hub.Settings.Island.Enabled; Hub.Store.Save(); Hub.Island.Apply(); }, Hub.Settings.Island.Enabled));
        if (Hub.Settings.Island.Enabled) foreach (var item in Hub.Island.RestMenus(() => { Hub.Settings.Island.Enabled = false; Hub.Store.Save(); Hub.Island.Apply(); })) m.Items.Add(item);
        m.Items.Add(Item(Lang.T("Desktop widgets"), () => Hub.Widgets.ToggleAll(), Hub.Settings.Layout.WidgetsVisible));
        var liquid = Hub.Theme.LiquidShowing;
        m.Items.Add(Item(Lang.T("Liquid glass"), () => Hub.Theme.SetLiquidGlass(!liquid), liquid));
        if (LiveGlass.Supported)
        {
            var live = Hub.Settings.General.LiveGlass;
            m.Items.Add(Item(Lang.T("Live glass"), () => { Hub.Settings.General.LiveGlass = !live; Hub.Store.Save(); Hub.LiveGlass?.Apply(); }, live));
        }
        var sets = new MenuItem { Header = Lang.T("Desktop set") };
        foreach (var d in DesktopSets.All) sets.Items.Add(Item(d.Name, () => Shell.Pages.WidgetsPage.ConfirmAndApply(d), d.Id == Hub.Settings.ActiveSetId));
        m.Items.Add(sets);
        var profiles = new MenuItem { Header = Lang.T("Profile") };
        foreach (var p in Hub.Profiles.All) profiles.Items.Add(Item(p.Name, () => Hub.Profiles.Apply(p), p.Id == Hub.Settings.ActiveProfileId));
        m.Items.Add(profiles);
        var themes = new MenuItem { Header = Lang.T("Theme") };
        foreach (var t in Hub.Theme.Offered) themes.Items.Add(Item(t.Shown, () => Hub.Theme.Use(t.Id), t.Id == Hub.Settings.ActiveThemeId));
        m.Items.Add(themes);
        m.Items.Add(new Separator());
        m.Items.Add(Item(string.IsNullOrWhiteSpace(Hub.Settings.General.HotkeyText) ? Lang.T("Copy text from screen") : Lang.F($"Copy text from screen   {Hub.Settings.General.HotkeyText}"), () => Capture.TextGrab.StartSoon(350)));
        m.Items.Add(Item(string.IsNullOrWhiteSpace(Hub.Settings.General.HotkeyColour) ? Lang.T("Pick a colour") : Lang.F($"Pick a colour   {Hub.Settings.General.HotkeyColour}"), () => Capture.ColourPick.StartSoon(350)));
        m.Items.Add(Item(string.IsNullOrWhiteSpace(Hub.Settings.General.HotkeyLens) ? Lang.T("Magnifying lens") : Lang.F($"Magnifying lens   {Hub.Settings.General.HotkeyLens}"), () => Capture.ReadingLens.ToggleSoon(350), Capture.ReadingLens.Active));
        if (Capture.ScreenCapture.Recording) m.Items.Add(Item(Lang.F($"Stop recording ({Fmt.Clock(Capture.ScreenCapture.Elapsed)})"), Capture.ScreenCapture.StopRecording));
        else m.Items.Add(Item(string.IsNullOrWhiteSpace(Hub.Settings.General.HotkeyCapture) ? Lang.T("Screenshot or record…") : Lang.F($"Screenshot or record…   {Hub.Settings.General.HotkeyCapture}"), () => Capture.ScreenCapture.StartSoon(null, 350)));
        m.Items.Add(Item(Lang.T("Screenshot with WinOrbit"), TakeSnapshot));
        m.Items.Add(Item(Lang.T("Report a bug or idea…"), () => ShowMain("about")));
        m.Items.Add(Item(Lang.T("Quit WinOrbit"), Quit));
        m.Placement = PlacementMode.MousePoint;
        m.IsOpen = true;
        // A tray menu must own the foreground or it will not close when clicking elsewhere.
        if (PresentationSource.FromVisual(m) is System.Windows.Interop.HwndSource src) Interop.Native.SetForegroundWindow(src.Handle);
    }

    /// <summary>Starts a fresh copy (which waits for this one to close), opened on <paramref name="page"/>, then quits.</summary>
    public void Restart(string? page = null)
    {
        if (_quitting) return;
        if (!Hub.Store.TryFlush())
        {
            Dialogs.Message("Restart paused", "Some changes couldn’t be saved. Check free space and write access, then restart again.");
            return;
        }
        try
        {
            var args = $"--after {Environment.ProcessId}" + (page is null ? " --startup" : $" --page {page}");
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = false });
        }
        catch (Exception ex) { Log.Error("Restart", ex); Dialogs.Message("Couldn’t restart WinOrbit", "Quit it from its icon by the clock, then start it again."); return; }
        Log.Info("Restarting");
        Quit();
    }

    /// <summary>An unavailable device or a failed save must not skip the remaining shutdown steps.</summary>
    private static void Stop(Action stop)
    {
        try { stop(); } catch (Exception ex) { Log.Error("Shutdown", ex); }
    }

    private bool _quitting;
    /// <summary>The app or Windows is on its way out: no window may stop it with a question.</summary>
    internal static bool Exiting { get; private set; }

    public async void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        if (!Hub.Store.TryFlush() && !Dialogs.Confirm("Some changes haven’t been saved",
            "Stay open to check free space and write access. Quitting now could lose recent edits.",
            "Quit without saving", "Stay open", defaultCancel: true))
        {
            _quitting = false;
            return;
        }
        // A recording is finished first, so quitting never leaves a broken video behind.
        try { await Capture.ScreenCapture.FinishAsync().WaitAsync(TimeSpan.FromSeconds(25)); }
        catch (Exception ex) { Log.WarnOnce("Finishing capture on exit", ex); }
        Exiting = true;
        if (_started) SafeStart.Settled();
        Stop(() => Hub.Day?.Close());
        Stop(() => Hub.Island?.Reminders.Close());
        Stop(() => Hub.Store.Flush());
        Stop(() => Hub.Island?.CloseAll());
        Stop(() => Hub.Widgets?.CloseAll());
        Stop(() => Hub.GameBarIfMade?.Stop());
        Stop(() => Hub.Clipboard?.Stop());
        Stop(() => Hub.Devices?.Dispose());
        Stop(() => Hub.FocusSound?.Dispose());
        Stop(() => Hub.Audio?.Dispose());
        Stop(() => Hub.Privacy?.Dispose());
        Stop(() => Hub.AiUsage?.Dispose());
        Stop(() => Hub.Monitor?.Dispose());
        Stop(() => Hub.Power?.Dispose());
        Stop(() => Hub.Foreground?.Dispose());
        Stop(() => Hub.Island?.Downloads.Dispose());
        Stop(() => Hub.Island?.Screenshots.Dispose());
        Stop(() => Hub.Island?.Language.Dispose());
        Stop(() => Hub.Island?.Notes.Dispose());
        Stop(() => Hub.Island?.Rain.SetEnabled(false));
        Stop(() => Hub.Shell?.Dispose());
        Log.Info("WinOrbit stopped");
        Shutdown();
    }

    private void OnSystemMotion(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SystemParameters.ClientAreaAnimation) or nameof(SystemParameters.HighContrast))
            Dispatcher.BeginInvoke(Hub.Theme.Apply);
    }

    /// <summary>
    /// Signing out or shutting down: Windows waits about five seconds, so a running recording gets four to write the end of
    /// its file. Without it the video can't be played.
    /// </summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (e.Cancel) return;
        Exiting = true;
        if (_started) SafeStart.Settled();
        try { WaitOnScreen(Capture.ScreenCapture.FinishAsync(), TimeSpan.FromSeconds(4)); }
        catch (Exception ex) { Log.WarnOnce("Finishing capture at sign-out", ex); }
    }

    /// <summary>Waits for work that needs this thread itself, so blocking on it would never end.</summary>
    internal static bool WaitOnScreen(Task work, TimeSpan longest)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        Task.WhenAny(work, Task.Delay(longest)).ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        return work.IsCompleted;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemParameters.StaticPropertyChanged -= OnSystemMotion;
        Stop(() => Hub.Sleep?.Cancel());
        Stop(() => Hub.Day?.Close());
        Stop(() => Hub.Island?.Reminders.Close());
        Stop(() => Hub.Store?.Flush());
        try { Hub.Shell?.RemoveTray(); } catch (Exception ex) { Log.WarnOnce("Removing tray icon", ex); }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
