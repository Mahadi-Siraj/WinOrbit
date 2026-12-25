using System.Globalization;
using System.IO;

namespace WinOrbit.Core;

/// <summary>
/// Safe mode. A small file counts the starts that never got through their first half minute. After three in a row the
/// next one leaves out what leans on the graphics card, other programs or the screen, and says so. The settings remember
/// what was on, so one click puts it back.
/// </summary>
internal static class SafeStart
{
    internal const int Tries = 3;
    /// <summary>Still running after this: the start went well. Being closed later, even by force, says nothing about it.</summary>
    internal static readonly TimeSpan Settles = TimeSpan.FromSeconds(30);

    private static string Count => Path.Combine(Paths.Root, "starting.txt");

    /// <param name="Words">For the message: "Live glass".</param>
    /// <param name="Off">Turns it off and returns what it was, or null when it was off already.</param>
    internal sealed record Extra(string Key, string Words, Func<AppSettings, string?> Off, Action<AppSettings, string> Back);

    private static Extra Switch(string key, string words, Func<AppSettings, bool> get, Action<AppSettings, bool> set) =>
        new(key, words, s => { if (!get(s)) return null; set(s, false); return "on"; }, (s, _) => set(s, true));

    internal static readonly Extra[] Extras =
    [
        new("graphics", Lang.T("Drawing on the graphics card"), s => { if (s.General.LowMemoryMode) return null; s.General.LowMemoryMode = true; return "on"; }, (s, _) => s.General.LowMemoryMode = false),
        Switch("live-glass", Lang.T("Live glass"), s => s.General.LiveGlass, (s, on) => s.General.LiveGlass = on),
        Switch("wallpaper", Lang.T("Following a moving wallpaper"), s => s.LiveWallpaperCapture, (s, on) => s.LiveWallpaperCapture = on),
        new("weather", Lang.T("Weather in the glass"), s => { var was = s.Island.WeatherInGlass; if (was == "Off") return null; s.Island.WeatherInGlass = "Off"; return was; }, (s, was) => s.Island.WeatherInGlass = was),
        Switch("glow", Lang.T("Screen glow"), s => s.Feedback.Glow, (s, on) => s.Feedback.Glow = on),
        Switch("widgets", Lang.T("Widgets on the desktop"), s => s.Layout.WidgetsVisible, (s, on) => s.Layout.WidgetsVisible = on),
        Switch("game-bar", Lang.T("Game bar by itself"), s => s.GameBar.AutoInGames, (s, on) => s.GameBar.AutoInGames = on),
        Switch("bars", Lang.T("Bars that follow the music"), s => s.Island.AudioReactive, (s, on) => s.Island.AudioReactive = on),
        Switch("notifications", Lang.T("Windows notifications"), s => s.Island.Notifications, (s, on) => s.Island.Notifications = on),
        Switch("activities", Lang.T("Activities from other apps"), s => s.Island.AppActivities, (s, on) => s.Island.AppActivities = on)
    ];

    internal static int Begin() => Begin(Count);
    internal static void Settled() => Settled(Count);

    /// <summary>Counts this start, and returns how many before it in a row went wrong.</summary>
    internal static int Begin(string file)
    {
        var failed = 0;
        try
        {
            if (File.Exists(file)) failed = Math.Clamp(int.TryParse(File.ReadAllText(file).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 1, 0, 99);
            File.WriteAllText(file, (failed + 1).ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) { Log.Warn("Counting starts: " + ex.Message); }
        return failed;
    }

    /// <summary>It runs, or was closed on purpose: the count begins again.</summary>
    internal static void Settled(string file)
    {
        try { File.Delete(file); } catch (Exception ex) { Log.WarnOnce("Clearing the count of starts", ex); }
    }

    internal static void Enter(AppSettings s)
    {
        foreach (var extra in Extras)
            if (extra.Off(s) is { } was) s.General.SafeModeOff[extra.Key] = was;
    }

    internal static void Leave(AppSettings s)
    {
        foreach (var extra in Extras)
            if (s.General.SafeModeOff.TryGetValue(extra.Key, out var was)) extra.Back(s, was);
        s.General.SafeModeOff.Clear();
    }

    internal static List<string> Words(AppSettings s) => [.. Extras.Where(e => s.General.SafeModeOff.ContainsKey(e.Key)).Select(e => e.Words)];
}
