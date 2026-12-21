using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Rainmeter;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using WinOrbit.Widgets;

namespace WinOrbit;

/// <summary>The application's long-lived services. Created once in <see cref="App"/>, in dependency order.</summary>
public static class Hub
{
    public static bool Ready { get; set; }
    public static Store Store { get; set; } = null!;
    public static AppSettings Settings => Store.Settings;
    public static ShellHost Shell { get; set; } = null!;
    public static WallpaperEngine Wallpaper { get; set; } = null!;
    public static ThemeEngine Theme { get; set; } = null!;
    public static SystemMonitor Monitor { get; set; } = null!;
    public static MediaService Media { get; set; } = null!;
    public static TimerService Timers { get; set; } = null!;
    public static ForegroundWatcher Foreground { get; set; } = null!;
    public static NetworkGate Net { get; set; } = null!;
    public static WeatherService Weather { get; set; } = null!;
    public static IslandController Island { get; set; } = null!;
    public static WidgetManager Widgets { get; set; } = null!;
    public static ProfileService Profiles { get; set; } = null!;
    public static RainmeterService Rainmeter { get; set; } = null!;
    public static AudioWatcher Audio { get; set; } = null!;
    public static LyricsService Lyrics { get; set; } = null!;
    public static PrivacyIndicator Privacy { get; set; } = null!;
    internal static FileShelf Shelf { get; } = new();
    public static ClipboardHistory Clipboard { get; set; } = null!;
    public static PowerEvents Power { get; set; } = null!;
    public static DeviceEvents Devices { get; set; } = null!;
    /// <summary>Opt-in: glass shows the windows behind it instead of the wallpaper.</summary>
    public static LiveGlass? LiveGlass { get; set; }

    public static void SetClipboardHistory(bool enabled)
    {
        Settings.Island.ClipboardHistory = enabled;
        Clipboard.Apply();
        Store.Save();
        if (!Store.Flush())
            Dialogs.Message("Couldn’t save your preference", "The change applies to this session. Check free space and folder permissions before restarting.");
    }

    /// <summary>Re-apply everything from settings (after a profile switch or import).</summary>
    public static void ApplyAll()
    {
        var id = Settings.ActiveThemeId;
        if (Theme.Find(id) is null) Settings.ActiveThemeId = id = Presets.All[0].Id;
        Theme.Use(id);
        Island.Apply();
        Widgets.Apply();
        App.Current.RegisterHotkeys();
    }
}
