using System.IO;
using System.Windows;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Rainmeter;
using WinOrbit.Services;
using WinOrbit.Shell;
using WinOrbit.Shell.Pages;
using WinOrbit.Wallpaper;
using WinOrbit.Widgets;

namespace WinOrbit.Tests;

/// <summary>
/// Every real settings page over a settings folder of its own. The services exist but are never started, and the island
/// and widgets are off, so flipping a switch runs its real code without a window, a watcher or a request.
/// </summary>
internal sealed class SettingsDesk : IDisposable
{
    private readonly string _original = Paths.Root;
    private readonly string _root = Directory.CreateTempSubdirectory("winorbit-test-").FullName;

    private readonly double _motion = Motion.Intensity;

    private SettingsDesk()
    {
        Paths.OverrideRoot(_root);
        Kit.Opened.Clear();
        var ui = Dispatcher.CurrentDispatcher;
        var store = new Store();
        Hub.Store = store;
        store.Settings.Island.Enabled = false;
        store.Settings.Layout.WidgetsVisible = false;
        store.Settings.General.ShowAdvanced = true;
        Hub.Shell = new ShellHost();
        Hub.Wallpaper = new WallpaperEngine(ui);
        Hub.Theme = new ThemeEngine(store, Hub.Wallpaper, new ResourceDictionary());
        Hub.Monitor = new SystemMonitor(ui);
        Hub.Media = new MediaService(ui);
        Hub.Timers = new TimerService(store);
        Hub.Day = new DayBook(store, Hub.Timers);
        Hub.Foreground = new ForegroundWatcher();
        Hub.Net = new NetworkGate(() => Hub.Settings.Privacy, () => Hub.Settings.Ai.Enabled);
        Hub.Weather = new WeatherService(Hub.Net, () => Hub.Settings.Privacy);
        Hub.Rainmeter = new RainmeterService(() => Hub.Settings.Rainmeter);
        Hub.Audio = new AudioWatcher(ui);
        Hub.Lyrics = new LyricsService(Hub.Net, () => Hub.Settings.Privacy);
        Hub.Privacy = new PrivacyIndicator(ui);
        Hub.Clipboard = new ClipboardHistory(store, () => Hub.Settings.Island);
        Hub.Shelf = new FileShelf(store);
        Hub.Power = new PowerEvents();
        Hub.Devices = new DeviceEvents(ui, () => Hub.Settings.Island);
        Hub.Theme.Load();
        Hub.Theme.Apply();
        Motion.Intensity = 1;   // not whatever this PC's Windows says: build machines have animations off
        Hub.Island = new IslandController(ui);
        Hub.Widgets = new WidgetManager(ui);
        Hub.Profiles = new ProfileService();
        Hub.Profiles.Load();
    }

    internal static void Run(Action check) => WpfTest.Run(() =>
    {
        using var _ = new SettingsDesk();
        check();
    });

    public void Dispose()
    {
        Hub.Foreground.Dispose();
        Motion.Intensity = _motion;
        SettingsSearch.Forget();
        Hub.Store = null!;
        Dispatcher.CurrentDispatcher.InvokeShutdown();
        Paths.OverrideRoot(_original);
        try { Directory.Delete(_root, true); } catch (IOException) { }   // a save that is still being written
    }
}
