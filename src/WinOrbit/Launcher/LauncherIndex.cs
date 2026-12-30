using System.Diagnostics;
using System.IO;
using System.Windows;
using WinOrbit.Core;
using WinOrbit.Services;
using WinOrbit.WindowsIntegration;

namespace WinOrbit.Launcher;

public enum ItemKind { App, Setting, WinOrbit, Action, Recent, Calc, Web, Clip, Checklist, Shelf, Option, File, Now }

public sealed class LauncherItem
{
    public ItemKind Kind { get; init; }
    public string Key { get; init; } = "";          // stable id for usage ranking
    public string Title { get; init; } = "";
    /// <summary>What it is called in English: what people's own words keep, so those still work after the language is changed.</summary>
    internal string English { get => field ?? Title; init; }
    public string Subtitle { get; init; } = "";
    public string Keywords { get; init; } = "";
    public string Glyph { get; init; } = Design.Glyph.Launch;
    public string? AppId { get; init; }             // shell:AppsFolder parsing name, for the icon
    public Action Run { get; init; } = () => { };
    /// <summary>The file it stands for, when that is known without asking Windows.</summary>
    internal Func<ResultActions.Behind?>? File { get; init; }
    /// <summary>Puts its answer on the clipboard, so the island says so.</summary>
    internal bool Copies { get; init; }
    /// <summary>Asks for a second Enter before running (sleep, lock …).</summary>
    public bool Confirm { get; init; }
    /// <summary>A setting that can be flipped right in the list.</summary>
    internal Shell.PlainSwitch? Switch { get; init; }
    public double Score { get; set; }

    /// <summary>The same result with another line under it, saying why it is here.</summary>
    internal LauncherItem Because(string reason) => new()
    {
        Kind = Kind, Key = Key, Title = Title, English = English, Subtitle = reason, Keywords = Keywords, Glyph = Glyph, AppId = AppId, Run = Run,
        File = File, Confirm = Confirm, Switch = Switch, Score = Score
    };
}

/// <summary>
/// Everything the launcher can find. Apps come from Windows' own "All apps" list (shell:AppsFolder — desktop
/// and Store apps, exactly what Start shows), read locally. Usage counts for ranking stay in data.json.
/// Nothing is sent anywhere; web searches open in the user's own browser.
/// </summary>
public static class LauncherIndex
{
    private static readonly LauncherCatalog Apps = new("app index", TimeSpan.FromMinutes(5), LoadApps);
    private static readonly LauncherCatalog Recent = new("recent files", TimeSpan.FromSeconds(15), RecentFiles);

    internal static Task RefreshApps() => Apps.Refresh();
    internal static Task RefreshRecent() => Recent.Refresh();
    internal static LauncherItem? AppNamed(string name) => Apps.Items.FirstOrDefault(i => i.Title.Equals(name, StringComparison.OrdinalIgnoreCase));
    internal static LauncherItem? AppWithId(string id) => Apps.Items.FirstOrDefault(i => id.Equals(i.AppId, StringComparison.OrdinalIgnoreCase));
    internal static IReadOnlyList<string> AppNames() => [.. Apps.Items.Select(i => i.Title).Order(StringComparer.CurrentCultureIgnoreCase)];
    /// <summary>The actions that ask for a second Enter, also as a step of a word of your own.</summary>
    internal static readonly string[] AsksFirst = [Lang.Key("Lock the PC"), "Sleep", Lang.Key("Restart the PC"), Lang.Key("Shut down the PC"), Lang.Key("Sign out")];

    private static List<LauncherItem> LoadApps()
    {
        var list = new List<LauncherItem>();
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType is null) throw new InvalidOperationException("Windows Shell unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic folder = shell.NameSpace("shell:AppsFolder");
        foreach (dynamic item in folder.Items())
        {
            string name = item.Name, id = item.Path;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id)) continue;
            var lower = name.ToLowerInvariant();
            if (lower.StartsWith("uninstall") || lower.Contains("readme") || lower.EndsWith(" help") || lower.EndsWith(" documentation")) continue;
            list.Add(new LauncherItem
            {
                Kind = ItemKind.App, Key = "app:" + id, Title = name, Subtitle = Lang.T("App"), AppId = id, Glyph = Design.Glyph.Launch,
                Run = () => Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + id) { UseShellExecute = true })
            });
        }
        // Every PC has apps: an empty list means Windows wasn't ready, so keep the last good one and try again.
        if (list.Count == 0) throw new InvalidOperationException("No apps listed.");
        return list.GroupBy(i => i.Title, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }

    // ------------------------------------------------------------------ fixed entries
    private static readonly (string Title, string Uri, string Keywords)[] WindowsSettings =
    {
        (Lang.Key("Display"), "display", "screen resolution scale monitor hdr"), (Lang.Key("Night light"), "nightlight", "blue light warm"), (Lang.Key("Sound"), "sound", "audio speakers microphone output"),
        (Lang.Key("Notifications"), "notifications", "alerts"), (Lang.Key("Focus"), "quiethours", "do not disturb dnd"), (Lang.Key("Power & battery"), "powersleep", "sleep power mode battery"),
        (Lang.Key("Storage"), "storagesense", "disk space cleanup"), (Lang.Key("Multitasking"), "multitasking", "snap windows alt tab"), (Lang.Key("Clipboard"), "clipboard", "win+v history"),
        (Lang.Key("About this PC"), "about", "system specs rename pc"), (Lang.Key("Bluetooth & devices"), "bluetooth", "devices pair headphones"), (Lang.Key("Printers & scanners"), "printers", "print"),
        (Lang.Key("Mouse"), "mousetouchpad", "pointer cursor speed touchpad"), (Lang.Key("Typing"), "typing", "keyboard autocorrect"), (Lang.Key("Wi-Fi"), "network-wifi", "wireless internet network"),
        (Lang.Key("Ethernet"), "network-ethernet", "wired network"), (Lang.Key("VPN"), "network-vpn", "proxy"), (Lang.Key("Airplane mode"), "network-airplanemode", "flight"),
        (Lang.Key("Background"), "personalization-background", "wallpaper"), (Lang.Key("Colours"), "colors", "accent dark light theme transparency"), (Lang.Key("Lock screen"), "lockscreen", ""),
        (Lang.Key("Themes"), "themes", "cursor icons"), (Lang.Key("Fonts"), "fonts", ""), (Lang.Key("Start menu"), "personalization-start", ""), (Lang.Key("Taskbar"), "taskbar", "tray icons alignment"),
        (Lang.Key("Installed apps"), "appsfeatures", "uninstall programs"), (Lang.Key("Default apps"), "defaultapps", "browser open with"), (Lang.Key("Startup apps"), "startupapps", "sign in boot"),
        (Lang.Key("Sign-in options"), "signinoptions", "password pin hello"), (Lang.Key("Date & time"), "dateandtime", "clock timezone"), (Lang.Key("Language & region"), "regionlanguage", "locale"),
        (Lang.Key("Game Mode"), "gaming-gamemode", "games performance"), (Lang.Key("Accessibility: Text size"), "easeofaccess-display", "bigger text"), (Lang.Key("Privacy & security"), "privacy", "permissions"),
        (Lang.Key("Microphone permissions"), "privacy-microphone", "mic"), (Lang.Key("Camera permissions"), "privacy-webcam", "webcam"), (Lang.Key("Location"), "privacy-location", "gps"),
        (Lang.Key("Windows Update"), "windowsupdate", "updates upgrade"), (Lang.Key("Windows Security"), "windowsdefender", "antivirus defender firewall"), (Lang.Key("Recovery"), "recovery", "reset restore"),
        (Lang.Key("Troubleshoot"), "troubleshoot", "fix problems"), (Lang.Key("For developers"), "developers", "dev mode")
    };

    private static readonly (string Id, string Title, string Keywords)[] WinOrbitPages =
    {
        ("home", Lang.Key("Home"), "overview"), ("appearance", Lang.Key("Appearance"), "theme dark light mode accent"), ("studio", Lang.Key("Liquid Glass Editor"), "glass blur tint studio"),
        ("wallpaper", Lang.Key("Wallpaper & Gradients"), "wallpaper engine colours gradient"), ("island", Lang.Key("Dynamic Island"), "notch capsule pill"), ("master", Lang.Key("Master mode"), "customise fine tune corners bounce colours look code"), ("widgets", Lang.Key("Widgets"), "clock calendar weather desktop"),
        ("rainmeter", Lang.Key("Rainmeter"), "skins rmskin"), ("tweaks", Lang.Key("Windows Tweaks"), "taskbar animations transparency"), ("profiles", Lang.Key("Profiles"), "gaming study automation"),
        ("settings", Lang.Key("Settings"), "shortcuts privacy network startup"), ("about", Lang.Key("About & Diagnostics"), "memory cpu log ledger")
    };

    /// <summary>The program an entry of Windows' app list starts, or null for Store and web apps.</summary>
    internal static ResultActions.Behind? ProgramOf(string appId)
    {
        object? shell = null, folder = null, item = null;
        try
        {
            if (Type.GetTypeFromProgID("Shell.Application") is not { } type) return null;
            shell = Activator.CreateInstance(type)!;
            folder = ((dynamic)shell).NameSpace("shell:AppsFolder");
            item = ((dynamic?)folder)?.ParseName(appId);
            if (item is null) return null;
            string? path = ((dynamic)item).ExtendedProperty("System.Link.TargetParsingPath") as string;
            return path is null ? null : new(path, ((dynamic)item).ExtendedProperty("System.Link.Arguments") as string ?? "");
        }
        catch (Exception ex) { Log.WarnOnce("Asking Windows for an app's file", ex); return null; }
        finally { LauncherCatalog.Release(item); LauncherCatalog.Release(folder); LauncherCatalog.Release(shell); }
    }

    private static IEnumerable<LauncherItem> Fixed()
    {
        foreach (var (title, uri, kw) in WindowsSettings)
            yield return new LauncherItem { Kind = ItemKind.Setting, Key = "ms:" + uri, Title = Lang.T(title), English = title, Subtitle = Lang.T("Windows Settings"), Keywords = kw + " settings " + title, Glyph = Design.Glyph.Settings, Run = () => Island.IslandWindow.OpenUri("ms-settings:" + uri) };
        foreach (var (id, title, kw) in WinOrbitPages)
        {
            if (id == "rainmeter" && !Hub.Rainmeter.PageWanted()) continue;
            yield return new LauncherItem { Kind = ItemKind.WinOrbit, Key = "gw:" + id, Title = Lang.T(title), English = title, Subtitle = "WinOrbit", Keywords = kw + " winorbit " + title, Glyph = Design.Glyph.Home, Run = () => App.Current.ShowMain(id) };
        }
        LauncherItem Act(string key, string title, string sub, string kw, string glyph, Action run, bool confirm = false, string? english = null)
            => new() { Kind = ItemKind.Action, Key = "act:" + key, Title = Lang.T(title), English = english ?? title, Subtitle = Lang.T(sub), Keywords = Lang.IsEnglish ? kw : kw + " " + title, Glyph = glyph, Run = run, Confirm = confirm };
        var dark = QuickControls.WindowsDark;
        yield return Act("dark", dark ? "Switch to light mode" : "Switch to dark mode", "Windows and WinOrbit", "dark mode light mode theme", Design.Glyph.Color, () => { if (!QuickControls.SetWindowsDark(!dark)) Island.IslandWindow.OpenUri("ms-settings:colors"); });
        var night = QuickControls.NightLightOn;
        if (night is not null) yield return Act("night", night.Value ? "Turn night light off" : "Turn night light on", "Display", "night light blue warm", Design.Glyph.Moon, () => { if (!QuickControls.SetNightLight(!night.Value)) Island.IslandWindow.OpenUri("ms-settings:nightlight"); });
        yield return Act("awake", QuickControls.KeepAwake ? "Stop keeping the PC awake" : "Keep the PC awake", "Until switched off or WinOrbit quits", "awake caffeine sleep screen on", Design.Glyph.Clock, () =>
        {
            if (!QuickControls.SetKeepAwake(!QuickControls.KeepAwake)) Hub.Island.Peek(Design.Glyph.Warning, Lang.T("Windows could not change Keep awake"));
        });
        var t = Hub.Timers;
        if (t.Running) yield return Act("timer-stop", Lang.F($"Stop the {t.Spoken} ({t.Display} left)"), "Timer", "stop timer focus pause", Design.Glyph.Stopwatch, () => t.Stop());
        else yield return Act("focus", Lang.F($"Start a {t.FocusMinutes}-minute focus"), "Focus timer", "focus pomodoro timer start work", Design.Glyph.Stopwatch, () => { t.SetMode(Services.TimerMode.Focus); t.Start(); }, english: $"Start a {t.FocusMinutes}-minute focus");
        yield return Act("text", "Copy text from screen", string.IsNullOrWhiteSpace(Hub.Settings.General.HotkeyText) ? "Drag over any text on screen" : Lang.F($"Drag over any text on screen · {Hub.Settings.General.HotkeyText}"),
            "copy text screen ocr extract read recognise recognize grab", "", () => Capture.TextGrab.StartSoon());
        yield return Act("colour", "Pick a colour from the screen", Lang.F($"Point at anything; a click copies it as {Hub.Settings.Capture.ColourFormat.ToUpperInvariant()}"), "colour color picker eyedropper dropper hex rgb hsl pick", Capture.ColourPick.Icon, () => Capture.ColourPick.StartSoon());
        yield return Act("lens", Capture.ReadingLens.Active ? "Close the magnifying lens" : "Magnifying lens", "A round glass at the pointer enlarges the screen · Ctrl + wheel zooms", "magnifying lens magnifier glass zoom enlarge bigger loupe read small text accessibility", Capture.ReadingLens.Icon, () => Capture.ReadingLens.ToggleSoon());
        var capture = string.IsNullOrWhiteSpace(Hub.Settings.General.HotkeyCapture) ? "" : " · " + Hub.Settings.General.HotkeyCapture;
        if (Capture.ScreenCapture.Recording)
            yield return Act("record-stop", Lang.F($"Stop recording ({Services.Fmt.Clock(Capture.ScreenCapture.Elapsed)})"), "Screen recording", "stop recording record screen video capture",
                Design.Glyph.Cancel, () => Capture.ScreenCapture.StopRecording());
        else
        {
            yield return Act("screenshot", "Take a screenshot", Lang.F($"An area, a window or the whole screen{capture}"), "screenshot screen shot snip snipping capture picture print screen prtscn",
                Design.Glyph.Photo, () => Capture.ScreenCapture.StartSoon("photo"));
            yield return Act("record", "Record the screen", Lang.F($"An area or the whole screen, as an MP4 video{capture}"), "record screen recording video capture film clip mp4",
                Island.IslandWindow.RecordGlyph, () => Capture.ScreenCapture.StartSoon("video"));
        }
        if (Hub.Settings.MusicMode.Enabled) yield return Act("now-playing", "Now playing", Hub.Media.HasTrack ? Lang.F($"{Hub.Media.DisplayTitle} · open Music Mode") : "Music Mode: the words, full screen", "now playing music mode song lyrics player full view spotify karaoke",
            Design.Glyph.Music, () => Island.MusicMode.Preview());
        yield return Act("dashboard", "Dashboard", "Your whole day, full screen: time, water, tasks, calendar and music", "dashboard day tracker overview habits study work business water tasks calendar full screen",
            Island.IslandWindow.GlyphDay, Day.Dashboard.Open);
        yield return Act("skylight", "Skylight", "The sky over your town right now, full screen, with a big clock", "skylight sky stars night ambient clock screensaver screen saver planets constellation calm full screen",
            Design.Glyph.Moon, () => Skylight.Skylight.Open());
        yield return Act("widgets", Hub.Settings.Layout.WidgetsVisible ? "Hide widgets" : "Show widgets", "WinOrbit", "widgets desktop toggle", Design.Glyph.Tiles, () => Hub.Widgets.ToggleAll());
        foreach (var rest in RestCommand.Always()) yield return rest;
        foreach (var desk in DeskCommand.Always()) yield return desk;
        yield return Act("centre", "Centre the island", "Dynamic Island", "center centre island notch middle", Design.Glyph.More, () => Hub.Island.Centre());
        yield return Act("preview-charging", "Preview: charging animation", "Dynamic Island", "preview demo charging battery", Design.Glyph.Battery, () => Hub.Island.Feedback.PreviewCharging());
        yield return Act("preview-low", "Preview: low battery", "Dynamic Island", "preview demo battery low", Design.Glyph.Warning, () => Hub.Island.Demo("low"));
        yield return Hub.Sleep.Active ? SleepCommand.Stop(Hub.Sleep)
            : Act("sleep-timer", "Sleep timer: stop the music in 30 min", "Or type “sleep timer 45” or “stop the music after this song”", "sleep timer music stop pause fade bed night", Design.Glyph.Moon, () => SleepCommand.Start(Hub.Sleep, TimeSpan.FromMinutes(30)));
        var micMuted = Services.Audio.GetMicMute();
        if (micMuted is not null) yield return Act("mic", micMuted.Value ? "Unmute microphone" : "Mute microphone", "Default microphone", "microphone mic mute unmute", "", () => Hub.Island.ToggleMic());
        yield return Act("dnd", "Do not disturb", "Opens the notification centre", "dnd do not disturb notifications focus quiet", "", () => Island.IslandWindow.OpenUri("ms-actioncenter:"));
        foreach (var p in Hub.Profiles.All)
            yield return Act("profile:" + p.Id, Lang.F($"Profile: {p.Name}"), p.Description, "profile mode " + p.Id + " " + p.Name, p.Glyph, () => Hub.Profiles.Apply(p), english: $"Profile: {p.Name}");
        yield return Act(OwnWords.NewKey["act:".Length..], "Make a word of your own", "One word that opens apps, files, sites and more", "own word alias shortcut custom command macro routine keyword", Design.Glyph.Launch, () => OwnWordEditor.Open());
        yield return Act("lock", AsksFirst[0], "Press Enter again to lock", "lock screen away", Design.Glyph.Lock, () => Interop.Native.LockWorkStation(), true);
        yield return Act("sleep", AsksFirst[1], "Press Enter again to put the PC to sleep", "sleep suspend standby", Design.Glyph.Moon, () => Interop.Native.SetSuspendState(false, false, false), true);
        yield return Act("restart", AsksFirst[2], "Press Enter again to restart. Apps can still ask you to save", "restart reboot", Design.Glyph.Refresh, () => PowerMoves.Do(PowerMoves.Move.Restart), true);
        yield return Act("shutdown", AsksFirst[3], "Press Enter again to shut down. Apps can still ask you to save", "shut down shutdown turn off power off", Design.Glyph.System, () => PowerMoves.Do(PowerMoves.Move.ShutDown), true);
        yield return Act("signout", AsksFirst[4], "Press Enter again to sign out of Windows", "sign out log off logout", Design.Glyph.Right, () => PowerMoves.Do(PowerMoves.Move.SignOut), true);
        yield return Act("screenoff", "Turn the screen off", "Any key or move of the mouse brings it back", "screen off display off monitor off turn off screen", Design.Glyph.Monitor, PowerMoves.ScreenOff);
    }

    private static List<LauncherItem> RecentFiles()
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        var files = new DirectoryInfo(dir).EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(60);
        var items = new List<LauncherItem>();
        if (Type.GetTypeFromProgID("WScript.Shell") is not { } type) return items;
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            foreach (var file in files)
            {
                dynamic? shortcut = null;
                try
                {
                    var path = file.FullName;
                    shortcut = shell.CreateShortcut(path);
                    string target = shortcut.TargetPath;
                    if (!File.Exists(target) && !Directory.Exists(target)) continue;
                    var name = Path.GetFileNameWithoutExtension(file.Name);
                    items.Add(new LauncherItem
                    {
                        Kind = ItemKind.Recent, Key = "recent:" + name, Title = name,
                        Subtitle = Lang.F($"Recent · {Fmt.On(file.LastWriteTime, "d MMM")}"), Glyph = Design.Glyph.Page, File = () => new(target),
                        Run = () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })
                    });
                }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
                {
                    // One stale shortcut must not discard the remaining recent files.
                    continue;
                }
                finally { LauncherCatalog.Release((object?)shortcut); }
            }
        }
        finally { LauncherCatalog.Release((object)shell); }
        return items;
    }

    /// <summary>UI-owned actions for this session. Shell results arrive independently.</summary>
    public static List<LauncherItem> Snapshot() => Fixed().ToList();

    public static List<LauncherItem> Search(string query, IReadOnlyList<LauncherItem> snapshot, int max = 8)
    {
        var q = query.Trim();
        // Local collections are never offered as web searches, even with no matches.
        if (ShelfSearch.Term(q) is { } term)
        {
            bool enabled = ShelfSearch.Enabled;
            return ShelfSearch.Items(enabled ? Hub.Shelf.FilePaths.ToList() : [], term, enabled, max);
        }
        if (TaskCommand.Matches(q)) return TaskCommand.Items(q, Hub.Settings, Hub.Store.Data, max);
        var candidates = Apps.Items.Concat(snapshot).Concat(OwnWords.Items()).Concat(Recent.Items);
        // "file explorer" is still the app; everything under it is files, never a web search.
        if (FileSearch.Enabled && FileSearch.Term(q) is { } name)
        {
            var apps = Matches(q, candidates.Where(i => i.Kind != ItemKind.Recent), Hub.Store.Data.LaunchCounts, Hub.Store.Data.LaunchedAt, DateTime.UtcNow)
                .OrderByDescending(r => r.Score).Take(1).ToList();
            var files = FileSearch.Items(name, max - apps.Count, []).ToList();
            return files.Count + apps.Count > 0 ? [.. apps, .. files] : [FileSearch.None(name)];
        }
        // Clipboard text next to the apps and settings of that name ("clip studio"), but never a web search.
        if (ClipSearch.Term(q) is { } clip)
            return ClipSearch.Combine(clip, ClipSearch.Items(q).ToList(), Matches(q, candidates, Hub.Store.Data.LaunchCounts, Hub.Store.Data.LaunchedAt, DateTime.UtcNow), max);
        var results = new List<LauncherItem>();
        if (q.Length == 0)
        {
            // Empty box: what is going on now, then the things you use most, those of this time of day first.
            results.AddRange(RightNow.Items(DateTime.Now));
            var part = RightNow.Part(DateTime.Now);
            var data = Hub.Store.Data;
            var all = candidates.ToList();
            var now = DateTime.UtcNow;
            results.AddRange(data.LaunchCounts
                .Select(u => (u.Key, Habit: RightNow.Habit(data.LaunchParts.GetValueOrDefault(u.Key), part), Bonus: UsageBonus(u.Value, data.LaunchedAt.TryGetValue(u.Key, out var at) ? at : null, now)))
                .OrderByDescending(u => u.Bonus * (1 + u.Habit))
                .Select(u => (Item: all.FirstOrDefault(i => i.Key == u.Key), u.Habit)).Where(u => u.Item is not null)
                .Select(u => u.Habit >= RightNow.HabitCounts ? u.Item!.Because(Lang.T("You often open this around now")) : u.Item!).Take(max - results.Count));
            return results;
        }

        var own = OwnWords.Item(q);
        if (own is not null) { results.Add(own); candidates = candidates.Where(i => i.Key != own.Key); }
        if (Calculator.TryEvaluate(q, out var value))
        {
            var text = Calculator.Format(value);
            results.Add(new LauncherItem { Kind = ItemKind.Calc, Key = "calc", Title = "= " + text, Subtitle = Lang.T("Enter copies the result"), Glyph = "", Score = 10_000, Copies = true, Run = () => Clipboard.SetText(text) });
        }
        if (Units.TryConvert(q, out var converted))
            results.Add(new LauncherItem { Kind = ItemKind.Calc, Key = "unit", Title = "= " + converted, Subtitle = Lang.T("Enter copies the result"), Glyph = "", Score = 10_000, Copies = true, Run = () => Clipboard.SetText(converted) });
        if (GlowCommand.Item(q) is { } glow) results.Add(glow);
        if (DayCommand.Item(q) is { } day) results.Add(day);
        if (SleepCommand.Item(q, Hub.Sleep, Hub.Media.IsPlaying) is { } sleep) results.Add(sleep);
        if (LevelCommand.Item(q) is { } level) results.Add(level);
        if (TrackMoves.Item(q) is { } move) results.Add(move);
        if (RestCommand.Item(q) is { } rest) results.Add(rest);
        if (DeskCommand.Item(q) is { } desk) { results.Add(desk); candidates = candidates.Where(i => i.Key != desk.Key); }
        if (TimerCommand.Item(q, Hub.Timers) is { } timer) results.Add(timer);
        if (ReminderCommand.Item(q) is { } reminder) results.Add(reminder);
        if (PrayerCommand.Item(q) is { } prayer) results.Add(prayer);
        if (MoonCommand.Item(q) is { } moon) results.Add(moon);
        if (SunCommand.Item(q) is { } sun) results.Add(sun);
        results.AddRange(WhatsWrong.Items(q));
        if (DaysCommand.Item(q) is { } days) results.Add(days);
        if (WorldTime.Item(q) is { } worldTime) results.Add(worldTime);
        var said = results.Exists(r => r.Score is not (DayCommand.WordScore or MoonCommand.WordScore or LevelCommand.WordScore));   // a sum, a timer, a reminder: not something a file is called; a single word may be
        // A plan only when nothing else read the line. It doesn't count as said: it may well be a file's name.
        var plan = results.Count == 0 ? PlanCommand.Item(q) : null;
        if (plan is not null) results.Add(plan);

        results.AddRange(Matches(q, candidates, Hub.Store.Data.LaunchCounts, Hub.Store.Data.LaunchedAt, DateTime.UtcNow));
        results = results.OrderByDescending(r => r.Score).ThenBy(r => r.Title.Length).Take(max).ToList();
        // Under everything else that was found, and never in the web search's place.
        results.AddRange(Options(q, Math.Min(3, max - results.Count - 1)));
        if (!said && FileSearch.Enabled && FileSearch.Items(q, 3, results.Select(r => r.File?.Invoke()?.Path).OfType<string>()).ToList() is { Count: > 0 } found)
        {
            var above = Math.Min(results.Count, Math.Max(max - found.Count - 1, max - 3));   // two of them always fit, and the web search
            results.RemoveRange(above, results.Count - above);
            results.AddRange(found.Take(max - results.Count - 1));
            if (plan is not null && results.Remove(plan)) results.Add(plan);   // every file that fits comes first too
        }
        var engine = Hub.Settings.General.SearchEngine;
        var url = engine switch
        {
            "google" => "https://www.google.com/search?q=",
            "bing" => "https://www.bing.com/search?q=",
            _ => "https://duckduckgo.com/?q="
        } + Uri.EscapeDataString(q);
        var engineName = engine switch { "google" => "Google", "bing" => "Bing", _ => "DuckDuckGo" };
        if (results.Count < max) results.Add(new LauncherItem { Kind = ItemKind.Web, Key = "web", Title = Lang.F($"Search {engineName} for “{q}”"), Subtitle = Lang.T("Opens in your browser"), Glyph = Design.Glyph.Globe, Run = () => Island.IslandWindow.OpenUri(url) });
        return results;
    }

    /// <summary>WinOrbit's own settings, described in two or more plain words ("make the island smaller").</summary>
    private static IEnumerable<LauncherItem> Options(string q, int most) => most <= 0 ? [] :
        Shell.SettingsSearch.Phrase(q, most).Select(hit => new LauncherItem
        {
            Kind = ItemKind.Option, Key = $"opt:{hit.PageId}/{hit.Label}", Title = hit.Label, Glyph = Design.Glyph.Settings,
            Subtitle = hit.PageName + (hit.Description.Length > 0 ? " · " + hit.Description : ""),
            Switch = hit.Switch is { } plain && plain.Offered(Hub.Settings) ? plain : null,
            Run = () => App.Current.ShowSetting(hit.PageId, hit.Label)
        });

    /// <summary>The apps, settings, actions and recent files that fit the query, each with its score.</summary>
    internal static List<LauncherItem> Matches(string q, IEnumerable<LauncherItem> candidates, IReadOnlyDictionary<string, int> counts,
        IReadOnlyDictionary<string, DateTime> lastOpened, DateTime utcNow)
    {
        var results = new List<LauncherItem>();
        foreach (var item in candidates)
        {
            var s = Match(q, item.Title, item.Keywords);
            if (s <= 0) continue;
            if (item.Kind == ItemKind.Recent && s < 400) continue;      // recent files need a real name match
            s += item.Kind switch { ItemKind.App => 60, ItemKind.Action => 30, ItemKind.WinOrbit => 20, ItemKind.Setting => 10, ItemKind.Recent => -40, _ => 0 };
            if (counts.TryGetValue(item.Key, out var n)) s += UsageBonus(n, lastOpened.TryGetValue(item.Key, out var at) ? at : null, utcNow);
            item.Score = s;
            results.Add(item);
        }
        return results;
    }

    /// <summary>
    /// Relevance of a query against a title (and hidden keywords): exact → prefix → word start → initials →
    /// substring → in-order letters. Pure and unit-tested.
    /// </summary>
    internal static double Match(string query, string title, string keywords = "")
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (title.Equals(query, comparison)) return 1000;
        if (title.StartsWith(query, comparison)) return 800 - Math.Min(title.Length - query.Length, 100);

        // Score in a single pass over spans. Never allocate a lowercase title, word array or initials per app.
        var text = title.AsSpan();
        var initials = query.Length >= 2 ? 0 : -1;
        foreach (var range in text.SplitAny(" -_.&:("))
        {
            var word = text[range];
            if (word.IsEmpty) continue;
            if (word.StartsWith(query, comparison)) return 650 - Math.Min(text.Length, 100) / 2;
            if (initials >= 0 && initials < query.Length)
                initials = SameLetter(word[0], query[initials]) ? initials + 1 : -1;
        }
        if (initials == query.Length) return 560;
        if (title.Contains(query, comparison)) return 420;
        bool prefix = false;
        var tags = keywords.AsSpan();
        foreach (var range in tags.Split(' '))
        {
            var tag = tags[range];
            if (tag.Equals(query, comparison)) return 380;
            if (query.Length >= 3 && tag.StartsWith(query, comparison)) prefix = true;
        }
        if (prefix) return 320;
        if (query.Contains(' ') && EveryWord(query, text, tags)) return 340;
        return query.Length >= 3 && WordJump(query, title) ? 220 : 0;
    }

    /// <summary>"music mode", "mute mic": every word typed starts a word of the title or the keywords.</summary>
    private static bool EveryWord(ReadOnlySpan<char> query, ReadOnlySpan<char> title, ReadOnlySpan<char> tags)
    {
        foreach (var range in query.Split(' '))
        {
            var word = query[range];
            if (!word.IsEmpty && !Starts(title, word) && !Starts(tags, word)) return false;
        }
        return true;

        static bool Starts(ReadOnlySpan<char> text, ReadOnlySpan<char> word)
        {
            foreach (var range in text.SplitAny(" -_.&:("))
                if (text[range].StartsWith(word, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    private static bool SameLetter(char a, char b) => a == b || char.ToUpperInvariant(a) == char.ToUpperInvariant(b);

    /// <summary>
    /// Fuzzy match that only jumps to the start of a word: each letter continues the current run or starts a
    /// later word. "vscode" fits "visual studio code"; "spot" does not fit "need for speed most wanted".
    /// </summary>
    private static bool WordJump(string q, string t)
    {
        bool IsStart(int i) => i == 0 || !char.IsLetterOrDigit(t[i - 1]);
        var p = -1;
        foreach (var c in q)
        {
            if (p >= 0 && p < t.Length && SameLetter(t[p], c)) { p++; continue; }
            var next = -1;
            for (var i = Math.Max(p, 0); i < t.Length; i++) if (IsStart(i) && SameLetter(t[i], c)) { next = i; break; }
            if (next < 0) return false;
            p = next + 1;
        }
        return true;
    }

    public static void Used(LauncherItem item)
    {
        if (item.Kind is ItemKind.Calc or ItemKind.Web or ItemKind.Clip or ItemKind.Checklist or ItemKind.Shelf or ItemKind.Option or ItemKind.File or ItemKind.Now) return;
        var data = Hub.Store.Data;
        var counts = data.LaunchCounts;
        counts[item.Key] = counts.TryGetValue(item.Key, out var n) ? n + 1 : 1;
        data.LaunchedAt[item.Key] = DateTime.UtcNow;
        data.LaunchParts[item.Key] = RightNow.Opened(data.LaunchParts.GetValueOrDefault(item.Key), RightNow.Part(DateTime.Now));
        if (counts.Count > 300)
        {
            var now = DateTime.UtcNow;
            var weakest = counts.OrderBy(c => UsageBonus(c.Value, data.LaunchedAt.TryGetValue(c.Key, out var at) ? at : null, now)).First().Key;
            counts.Remove(weakest);
            data.LaunchedAt.Remove(weakest);
        }
        foreach (var stale in data.LaunchedAt.Keys.Where(k => !counts.ContainsKey(k)).ToList()) data.LaunchedAt.Remove(stale);
        foreach (var stale in data.LaunchParts.Keys.Where(k => !counts.ContainsKey(k)).ToList()) data.LaunchParts.Remove(stale);
        Hub.Store.SaveData();
    }

    /// <summary>Its count is dropped, so it no longer comes up by itself.</summary>
    public static void Forget(LauncherItem item)
    {
        Hub.Store.Data.LaunchCounts.Remove(item.Key);
        Hub.Store.Data.LaunchedAt.Remove(item.Key);
        Hub.Store.Data.LaunchParts.Remove(item.Key);
        Hub.Store.SaveData();
    }

    /// <summary>
    /// How much opening something before lifts it in the results: 25 per time opened (up to 250), faded by how long ago
    /// it was last opened, so what you use now beats an old favourite. Full strength within 3 days, then 80% (2 weeks),
    /// 50% (2 months) and 25%. An item from before dates were kept counts as "a while ago" (50%) until it is opened again.
    /// </summary>
    internal static double UsageBonus(int count, DateTime? lastOpenedUtc, DateTime nowUtc)
    {
        var bonus = Math.Min(Math.Max(count, 0) * 25.0, 250);
        if (lastOpenedUtc is not { } at) return bonus * 0.5;
        var days = (nowUtc - at).TotalDays;
        return bonus * (days <= 3 ? 1 : days <= 14 ? 0.8 : days <= 60 ? 0.5 : 0.25);
    }
}
