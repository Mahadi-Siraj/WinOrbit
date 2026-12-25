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
    public static SleepTimer Sleep { get; set; } = null!;
    internal static WindowPlaces Desks { get; } = new();
    internal static StepAway StepAway { get; set; } = null!;
    internal static FocusSound FocusSound { get; set; } = null!;
    internal static SongReliefs? SongReliefs { get; set; }
    internal static DayBook Day { get; set; } = null!;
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
    public static ClipboardHistory Clipboard { get; set; } = null!;
    public static FileShelf Shelf { get; set; } = null!;
    /// <summary>Claude Code usage, read from its own files; made the first time the Usage tab opens.</summary>
    public static AiUsage? AiUsage { get; set; }
    /// <summary>The island's AI chat conversation (made on first use; memory only).</summary>
    public static AiChat AiChat => _aiChat ??= new();
    private static AiChat? _aiChat;
    /// <summary>CPU, GPU and RAM in a corner of the screen; its window is made the first time it shows.</summary>
    public static Game.GameBar GameBar => _gameBar ??= new();
    public static Game.GameBar? GameBarIfMade => _gameBar;
    private static Game.GameBar? _gameBar;
    public static PowerEvents Power { get; set; } = null!;
    public static DeviceEvents Devices { get; set; } = null!;
    /// <summary>Opt-in: glass shows the windows behind it instead of the wallpaper.</summary>
    public static LiveGlass? LiveGlass { get; set; }

    /// <summary>
    /// Saves an internet feature accepted from a shortcut (<see cref="AppSettings.AcceptUpdates"/>,
    /// <see cref="AppSettings.AcceptLyrics"/>) and lets go of an online AI chat that was switched off with it.
    /// </summary>
    internal static void AcceptOnline(Action<AppSettings> accept)
    {
        var ai = Settings.Ai.Enabled;
        accept(Settings);
        Store.Save();
        Lyrics.RefreshAccess();
        if (!ai || Settings.Ai.Enabled) return;
        AiChat.Clear();
        Island.Apply();
    }

    /// <summary>Re-apply everything from settings (after a profile switch or import).</summary>
    public static void ApplyAll()
    {
        var id = Settings.ActiveThemeId;
        if (Theme.Find(id) is null) Settings.ActiveThemeId = id = Presets.All[0].Id;
        Theme.Use(id);
        Island.Apply();
        WinOrbit.Shell.Pages.LookDesk.Forget();
        Widgets.Apply();
        App.Current.RegisterHotkeys();
    }
}
