using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.WindowsIntegration;
using Microsoft.Win32;

namespace WinOrbit.Shell.Pages;

public sealed partial class SettingsPage : PageBase
{
    private CancellationTokenSource? _placeSearch;
    protected override void OnLeave() => _placeSearch?.Cancel();

    public override string Title => "Settings";
    public override string Subtitle => Lang.T("Start-up, shortcuts, privacy and your data.");
    private static GeneralSettings G => Hub.Settings.General;
    private static readonly string[] WeekStarts = ["auto", "sunday", "monday", "saturday"];

    /// <summary>How much WinOrbit may ask of the PC, with what it found and what that means. Used by the first start too.</summary>
    internal static FrameworkElement EffortRow()
    {
        var says = Ui.Text("", "Text.Caption", 12).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(44, 0, 0, 8); });
        void Say() => says.Text = (G.Effort == "Auto" ? Lang.F($"Auto picked {Lang.T(PcFit.Labels[Array.IndexOf(PcFit.Names, PcFit.Level.ToString())])} for this PC. ") : "") + PcFit.Explain(PcFit.Level);
        Say();
        var row = new StackPanel();
        row.Children.Add(Kit.Row("Fit to this PC", Lang.F($"Found: {PcFit.Facts.Words}."), Kit.Segmented(PcFit.Labels, Math.Max(0, Array.IndexOf(PcFit.Names, G.Effort)), i =>
        {
            G.Effort = PcFit.Names[i]; Hub.Store.Save(); Say();
        }, "Fit to this PC"), true, Glyph.Chip));
        row.Children.Add(says);
        return row;
    }
    /// <summary>Every language by its own name, so it can be found by somebody who can't read the one in use. A choice starts WinOrbit again on <paramref name="page"/>.</summary>
    internal static ComboBox LanguageBox(string page)
    {
        var choices = Lang.Choices(Lang.OwnCodes());
        var box = new ComboBox { Width = 200, ItemsSource = choices.Select(c => c.Own).ToList(), SelectedIndex = Math.Max(0, choices.ToList().FindIndex(c => c.Code.Equals(G.Language, StringComparison.OrdinalIgnoreCase))) };
        System.Windows.Automation.AutomationProperties.SetName(box, Lang.T("Language"));
        // Only a choice that was meant counts: looking through the closed box with the arrows or the wheel would start WinOrbit again at every step.
        box.PreviewKeyDown += (_, e) =>
        {
            if (box.IsDropDownOpen || e.Key is Key.Tab or Key.Escape or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.System) return;
            box.IsDropDownOpen = true;
            e.Handled = true;
        };
        box.PreviewMouseWheel += (_, e) =>
        {
            if (box.IsDropDownOpen) return;
            e.Handled = true;
            (VisualTreeHelper.GetParent(box) as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        };
        box.SelectionChanged += (_, _) => { if (!box.IsDropDownOpen) Take(); };
        box.DropDownClosed += (_, _) => Take();
        void Take()
        {
            if (box.SelectedIndex < 0 || choices[box.SelectedIndex].Code == G.Language) return;
            G.Language = choices[box.SelectedIndex].Code;
            Hub.Store.Save();
            if (Lang.Pick(G.Language, Lang.Windows, Lang.OwnCodes()) != Lang.Code) App.Current.Restart(page);
        }
        return box;
    }

    private static PrivacySettings P => Hub.Settings.Privacy;

    protected override void Build()
    {
        Children.Add(Kit.Section("Settings mode", "Simple shows the settings most people use. Advanced adds the glass editor, wallpaper gradients, Windows tweaks and the fine-tuning rows on every page. Search always finds everything.",
            Kit.Row("Show", null, Kit.Segmented(new[] { "Simple", "Advanced" }, G.Advanced ? 1 : 0, i => Kit.SetAdvanced(i == 1, Owner), "Settings mode"), false)));

        if (SafeStart.Words(Hub.Settings) is { Count: > 0 } off)
            Children.Add(Kit.Section("Safe mode", "WinOrbit had trouble starting and left some things out.",
                Kit.Row("Off for now", string.Join(", ", off) + ".", Kit.Btn("Turn back on and restart", () => ((App)Application.Current).EndSafeMode(), Glyph.Refresh), false, Glyph.Warning)));

        Children.Add(Kit.Open(Kit.Fold(Glyph.Settings, "General", "Starting with Windows, clock and memory.", null, Kit.FoldState.None,
            Kit.Row("Language", "WinOrbit starts again to change it.", LanguageBox("settings"), false, Glyph.Globe),
            Kit.ToggleRow("Start with Windows", AppPackage.Packaged ? "Adds WinOrbit to Windows' Startup apps (Settings › Apps › Startup). Starts quietly in the tray." : "Adds WinOrbit to your sign-in apps (per-user, no admin). Starts quietly in the tray.",
                Startup.Enabled, SetStartup, false),
            Kit.ToggleRow("Keep running when the window is closed", "The island and widgets stay on your desktop; reopen from the tray icon.", G.CloseToTray, v => { G.CloseToTray = v; Hub.Store.Save(); }),
            Kit.ToggleRow("24-hour clock", null, G.Use24Hour, v => { G.Use24Hour = v; Hub.Store.Save(); Hub.Island.Apply(); Hub.Widgets.Apply(); foreach (var w in Hub.Widgets.Windows) w.Rebuild(); }),
            Kit.Row("Week starts on", "For the calendar, your day, weekly goals and the Week clock.", Kit.Combo(new[] { "Same as Windows", "Sunday", "Monday", "Saturday" }, Math.Max(0, Array.IndexOf(WeekStarts, G.WeekStart)), i =>
            {
                G.WeekStart = WeekStarts[i]; Hub.Store.Save(); Hub.Island.Apply(); Hub.Widgets.Apply(); foreach (var w in Hub.Widgets.Windows) w.Rebuild();
            }, 170)),
            Kit.Adv(Kit.ToggleRow("Pause during fullscreen apps", "Stops widget updates and system sampling while a game or fullscreen video is in front.", G.PauseInFullscreen, v => { G.PauseInFullscreen = v; Hub.Store.Save(); })),
            Kit.Row("Show me around", "A one-minute tour of the island, the launcher, widgets and search.", Kit.Btn("Start", () => Owner?.ShowAround(), Glyph.Play)),
            EffortRow(),
            Kit.ToggleRow("Low memory mode", "Draws WinOrbit on the CPU instead of the graphics card: about 80 MB less memory on the test PC. The glass keeps its blur and colour but loses its curved edges and liquid lens, and animations use a little more CPU. Needs a restart.",
                G.LowMemoryMode, v =>
                {
                    G.LowMemoryMode = v; Hub.Store.Save();
                    if (Dialogs.Confirm("Restart WinOrbit?", v ? "Low memory mode starts with WinOrbit. Restart now to use it?" : "WinOrbit goes back to drawing on the graphics card after a restart. Restart now?", "Restart now", "Later"))
                        ((App)Application.Current).Restart("settings");
                }),
            Kit.Adv(Kit.ToggleRow("Software rendering for this window", "Only if this window ever appears blank. WinOrbit normally notices that itself and opens the window another way. Takes effect when the window is reopened.",
                G.ForceSoftwareRendering, v => { G.ForceSoftwareRendering = v; Hub.Store.Save(); })),
            Kit.Adv(Kit.Row("Rainmeter page", "Automatic shows it only when Rainmeter is installed or running (with advanced settings on). Always show lists it in simple settings too.",
                Kit.Combo(new[] { "Automatic", Lang.T("Always show"), "Hide" }, Array.IndexOf(new[] { "auto", "always", "never" }, Hub.Settings.Rainmeter.PageVisibility) is var i and >= 0 ? i : 0, i =>
                {
                    Hub.Settings.Rainmeter.PageVisibility = new[] { "auto", "always", "never" }[i];
                    Hub.Store.Save();
                    SettingsSearch.Forget();
                    Owner?.UpdateOptionalPages();
                }, 170))))));

        var failures = App.HotkeyFailures;
        Children.Add(Kit.Fold(Glyph.Keyboard, "Keyboard shortcuts", failures.Count > 0 ? Lang.F($"Already used by another app: {string.Join(", ", failures)}. Choose a different one.") : "Open the island, search, copy text and capture.", "Use Ctrl, Alt, Shift or Win plus a key, for example Ctrl+Alt+Space. They work in every app.", Kit.FoldState.None,
            HotkeyRow("Open the Dynamic Island", G.HotkeyIsland, v => G.HotkeyIsland = v, false),
            HotkeyRow("Search apps, settings and actions", G.HotkeyLauncher, v => G.HotkeyLauncher = v),
            HotkeyRow("Copy text from screen", G.HotkeyText, v => G.HotkeyText = v),
            HotkeyRow("Pick a colour from the screen", G.HotkeyColour, v => G.HotkeyColour = v),
            HotkeyRow("Open or close the dashboard", G.HotkeyDashboard, v => G.HotkeyDashboard = v),
            HotkeyRow("Open or close the Control Centre", G.HotkeyControls, v => G.HotkeyControls = v),
            HotkeyRow("Magnifying lens", G.HotkeyLens, v => G.HotkeyLens = v),
            HotkeyRow("Screenshot or record the screen", G.HotkeyCapture, v => G.HotkeyCapture = v),
            HotkeyRow("Show or hide the game bar", G.HotkeyGameBar, v => G.HotkeyGameBar = v),
            HotkeyRow("Mute or unmute the microphone", G.HotkeyMic, v => G.HotkeyMic = v),
            Kit.ToggleRow("Files in the launcher", "Finds files and folders by name with Windows' own search index. Nothing leaves this PC.", G.LauncherFiles, v => { G.LauncherFiles = v; Hub.Store.Save(); }),
            Kit.Adv(Kit.Row("Web search in the launcher", "When nothing matches, the launcher offers a web search that opens in your own browser. WinOrbit itself sends nothing.",
                Kit.Combo(new[] { "DuckDuckGo", "Google", "Bing" }, Math.Max(0, Array.IndexOf(new[] { "duckduckgo", "google", "bing" }, G.SearchEngine)), i => { G.SearchEngine = new[] { "duckduckgo", "google", "bing" }[i]; Hub.Store.Save(); }, 150))),
            Kit.Adv(HotkeyRow("Show or hide widgets", G.HotkeyWidgets, v => G.HotkeyWidgets = v)),
            Kit.Adv(HotkeyRow("Open WinOrbit", G.HotkeyMain, v => G.HotkeyMain = v))));

        Children.Add(OwnWordsFold());
        Children.Add(DesksFold());

        var C = Hub.Settings.Capture;
        Children.Add(Kit.Fold(Glyph.Photo, "Screenshots & screen recording", "What the capture bar saves and shows.",
            Lang.F($"{(string.IsNullOrWhiteSpace(G.HotkeyCapture) ? Lang.T("Search \"screenshot\" or \"record\" in the launcher") : Lang.F($"Press {G.HotkeyCapture} (or search \"screenshot\" or \"record\" in the launcher)"))} for the capture bar: Photo or Video, then an area, a window or the whole screen. Everything stays on this PC."), Kit.FoldState.None,
            Kit.ToggleRow("Keep screenshots", "Saves each screenshot in Pictures › Screenshots as well as copying it. Off: it's only copied.", C.SavePhotos, v => { C.SavePhotos = v; Hub.Store.Save(); }, false, Glyph.Photo),
            Kit.ToggleRow("Record sound", "Records what your speakers play along with the video (never the microphone).", C.SystemSound, v => { C.SystemSound = v; Hub.Store.Save(); }, true, Glyph.Volume),
            Kit.ToggleRow("Show the pointer in recordings", null, C.ShowPointer, v => { C.ShowPointer = v; Hub.Store.Save(); }),
            Kit.ToggleRow("Count down before recording", "3, 2, 1 in the middle of the area, so you're ready when it starts.", C.Countdown, v => { C.Countdown = v; Hub.Store.Save(); }),
            Kit.Adv(Kit.Row("Frame rate", "60 is smoothest; 30 makes files about half the size.",
                Kit.Segmented(new[] { Lang.T("60 fps"), Lang.T("30 fps") }, C.Fps == 30 ? 1 : 0, i => { C.Fps = i == 1 ? 30 : 60; Hub.Store.Save(); }, "Frame rate"))),
            Kit.Row("Recordings", "Saved as MP4 in Videos › Screen Recordings.", Kit.Btn("Open folder", () =>
            {
                try { System.Diagnostics.Process.Start("explorer.exe", $"\"{Capture.ScreenCapture.VideosFolder()}\""); }
                catch (Exception ex) { Log.Warn("Open recordings folder: " + ex.Message); }
            }, Glyph.Folder))));

        Children.Add(Kit.Fold(Capture.ReadingLens.Icon, "Magnifying lens", "A round glass that enlarges the screen under the pointer.",
            "Clicks go through it, so everything below works as always. Ctrl + wheel changes the zoom, Ctrl + Shift + wheel the size, Esc sends it home. The picture of the screen is never saved.", Kit.FoldState.None,
            Kit.SliderRow("Zoom", null, Capture.LensMath.LeastZoom, Capture.LensMath.MostZoom, Capture.LensMath.Zoom(C.LensZoom), v => { C.LensZoom = Math.Round(v, 1); Hub.Store.Save(); }, Capture.LensMath.Says, true, 0.1),
            Kit.SliderRow("Size", null, Capture.LensMath.LeastSize, Capture.LensMath.MostSize, Capture.LensMath.Size(C.LensSize), v => { C.LensSize = v; Hub.Store.Save(); }, null, true, Capture.LensMath.SizeStep),
            Kit.Row("Try it", "Opens at the pointer.", Kit.Btn("Open the lens", () => Capture.ReadingLens.Toggle(), Capture.ReadingLens.Icon))));

        Children.Add(PlaceFold());
        foreach (var fold in AddOnFolds()) Children.Add(fold);

        // ---- privacy ----
        var weatherBody = new StackPanel { IsEnabled = P.NetworkAllowed };
        var place = Ui.Text(P.WeatherPlace.Length > 0 ? P.WeatherPlace : Lang.T("No place chosen"), "Text.Caption", 12.5);
        weatherBody.Children.Add(Kit.ToggleRow("Weather widget", "Weather data by Open-Meteo.com, free to use under CC BY 4.0 (no account, no key). Sends only the coordinates of the place you choose, at most twice an hour while the widget is visible.", P.WeatherEnabled, v => { P.WeatherEnabled = v; Hub.Store.Save(); Hub.Weather.Invalidate(); Hub.Widgets.Apply(); }, false, Glyph.Cloud));
        weatherBody.Children.Add(Kit.Row("Place", null, Kit.Buttons(place, Kit.Btn("Choose…", async () =>
        {
            var q = Dialogs.Prompt("Weather place", "Type a city or town. This search is sent to Open-Meteo's geocoding service.", P.WeatherPlace, "Search");
            if (string.IsNullOrWhiteSpace(q)) return;
            _placeSearch?.Cancel();
            using var search = _placeSearch = new CancellationTokenSource();
            Hub.Weather.Invalidated += search.Cancel;
            try
            {
                var results = await Hub.Weather.SearchAsync(q, search.Token);
                if (search.IsCancellationRequested || !P.NetworkAllowed) return;
                if (results.Count == 0) { Dialogs.Message("No match", "No places matched that search."); return; }
                var i = Dialogs.Choose("Choose a place", "Select the right match.", results.Select(r => r.ToString()).ToList());
                if (i < 0 || search.IsCancellationRequested || !P.NetworkAllowed) return;
                P.WeatherPlace = results[i].Name; P.WeatherLat = results[i].Lat; P.WeatherLon = results[i].Lon; P.WeatherEnabled = true;
                Hub.Store.Save(); Hub.Weather.Invalidate(); Hub.Widgets.Apply(); Rebuild();
            }
            catch (OperationCanceledException) when (search.IsCancellationRequested || !P.NetworkAllowed) { }
            catch (Exception ex) { Dialogs.Message("Search failed", ex.Message); }
            finally
            {
                Hub.Weather.Invalidated -= search.Cancel;
                if (_placeSearch == search) _placeSearch = null;
            }
        }))));
        weatherBody.Children.Add(Kit.Row("Temperature unit", null, Kit.Segmented(new[] { "°C", "°F" }, P.WeatherFahrenheit ? 1 : 0, i => { P.WeatherFahrenheit = i == 1; Hub.Store.Save(); Hub.Weather.Invalidate(); Hub.Widgets.Apply(); })));
        weatherBody.Children.Add(Kit.ToggleRow("Synced lyrics", "Shows the line being sung in the island, in Music Mode and in the Words widget. Uses LRCLIB (free, open, no account). Sends only the song's title, artist, album and length when a new song starts; results stay in memory.",
            P.LyricsEnabled, v => { P.LyricsEnabled = v; Hub.Store.Save(); Hub.Lyrics.RefreshAccess(); }, true, Glyph.Music));
        weatherBody.Children.Add(Kit.ToggleRow("Line lyrics up by ear", "Many videos start later than the song on the album, so the words run early or late. WinOrbit hears where the singing starts in what this PC plays, and moves them. It never uses the microphone, and the sound isn't saved or sent.",
            Hub.Settings.MusicMode.Listen, v => { Hub.Settings.MusicMode.Listen = v; Hub.Store.Save(); Hub.Lyrics.RefreshAccess(); }, true));
        var privacy = new List<UIElement>
        {
            Kit.ToggleRow("Allow optional internet features", "Off by default. While off, only an enabled AI model on this PC can connect locally. Turning it back on resumes the features you left on.", P.NetworkAllowed, v =>
            {
                P.NetworkAllowed = v;
                if (!v) Hub.Net.Revoke();
                Hub.Lyrics.RefreshAccess();
                if (!v && (!Uri.TryCreate(AiChat.BaseUrl, UriKind.Absolute, out var address) || !NetworkGate.IsLoopback(address)))
                    Hub.AiChat.CancelRequests();
                Hub.Store.Save(); Hub.Weather.Invalidate(); Hub.Widgets.Apply(); Updates.Apply();
                weatherBody.IsEnabled = v;
            }, false, Glyph.Globe),
            weatherBody,
        };
        privacy.Add(Kit.ToggleRow("Tell me about updates", Updates.AutomaticText + (P.NetworkAllowed ? "" : Lang.T(" This turns on internet access for updates only; other internet features stay off until you turn them on."))
                + (P.UpdateLastCheck is { } last ? Lang.F($" Last checked {last:d MMM, HH:mm}.") : ""),
            P.UpdateCheck, v => { Updates.SetAutomatic(v); Rebuild(); }, true, Glyph.Download));
        privacy.Add(Kit.Row("Check for updates now", Updates.FromStore ? "Asks the Microsoft Store once, right now (needs the switch above)." : "Asks once, right now (needs the switch above).",
            Kit.Btn("Check now", CheckForUpdate, Glyph.Refresh)));
        Children.Add(Kit.Section("Privacy & network", "WinOrbit has no telemetry, analytics, crash uploads or accounts, and checks for updates only if you turn that on. This switch is the only way it can ever reach the internet.",
            privacy.ToArray()));

        // ---- data ----
        Children.Add(Kit.Fold(Glyph.Folder, "Your data", "Back up, restore or reset.", Lang.F($"Everything is stored in {Paths.Root}{(Paths.Portable ? Lang.T(" (portable mode).") : AppPackage.Packaged ? Lang.T(". Windows deletes this folder when you uninstall the Microsoft Store version, so export a backup first if you might come back.") : ".")}"), Kit.FoldState.None,
            Kit.Row("Back up everything", "One .zip with your settings, themes, profiles, desktop sets, notes and tasks.", Kit.Btn("Export backup…", ExportBackup, Glyph.Export), false),
            Kit.Adv(Kit.Row("Open data folder", "Settings, themes, profiles, desktop sets, notes, logs and backups as plain JSON files.", Kit.Btn("Open", () => Process.Start("explorer.exe", $"\"{Paths.Root}\""), Glyph.Folder))),
            Kit.Row("Restore a backup", "Brings back your setup and content. What WinOrbit may use, and whether automation and AI chat are on, stays as it is on this PC. A recovery copy is saved first.", Kit.Btn("Restore…", RestoreBackup, Glyph.Import)),
            Kit.Row("Reset WinOrbit", "Back to first-run defaults. Notes, tasks and Windows settings are kept.", Kit.Btn("Reset…", Reset, Glyph.Refresh))));
    }

    /// <summary>The Store build asks Windows through its startup task, which can say no (switched off in Startup apps, or a policy).</summary>
    private async void SetStartup(bool on)
    {
        try
        {
            var problem = await Startup.SetAsync(on);
            Hub.Store.Save();
            if (problem is not null) { Dialogs.Message("Start with Windows", problem); Rebuild(); }
        }
        catch (Exception ex) { Dialogs.Message("Couldn't change start-up", ex.Message); Rebuild(); }
    }

    private static async void CheckForUpdate()
    {
        if (!Hub.Net.Allowed)
        {
            Dialogs.Message("Check for updates", "Turn on \"Allow optional internet features\" first. WinOrbit can't reach the internet while it's off.");
            return;
        }
        Version? latest;
        try { latest = await Updates.LatestAsync(); }
        catch (Exception ex) { Dialogs.Message("Check for updates", Updates.FromStore ? "Couldn't reach the Microsoft Store." : "Couldn't reach GitHub.", Updates.Describe(ex)); return; }
        var message = Updates.Message(latest, Updates.Current);
        if (latest is not null && Updates.IsNewer(latest, Updates.Current))
        {
            if (Updates.FromStore)
            {
                if (Dialogs.Confirm("Update available", message, "Update", "Not now", "The Microsoft Store downloads and installs it; WinOrbit may close for a moment. Your settings are kept."))
                    Updates.UpdateFromStore();
            }
            else if (Dialogs.Confirm("Update available", message, "Download", "Not now", Paths.Portable
                    ? "Your browser downloads the new portable zip. Close WinOrbit, then unzip it over this copy; your settings are kept."
                    : "Your browser downloads the new installer. Run it; your settings are kept."))
                Island.IslandWindow.OpenUri(Updates.DownloadUrl(latest, Paths.Portable));
        }
        else Dialogs.Message("Check for updates", message);
    }

    internal static void WarnIfTaken(string gesture)
    {
        if (gesture.Length > 0 && App.HotkeyFailures.Contains(gesture)) Dialogs.Message("Shortcut in use", Lang.F($"{gesture} is already used by another app or another WinOrbit shortcut. Try another combination."));
    }

    internal const string HotkeyBox = "hotkey";

    /// <summary>
    /// Not a shortcut that every other program needs: a shortcut works everywhere, so Shift+A would end capital As, Ctrl+C
    /// copying, and Alt+F4 closing windows.
    /// </summary>
    internal static bool Allowed(ModifierKeys mods, Key key) => mods switch
    {
        ModifierKeys.None => false,
        ModifierKeys.Shift => key is >= Key.F1 and <= Key.F24,
        ModifierKeys.Control => key is not (Key.A or Key.C or Key.V or Key.X or Key.Y or Key.Z or Key.S or Key.F or Key.P or Key.N or Key.O or Key.W or Key.T),
        ModifierKeys.Alt => key is not Key.F4,
        _ => true
    };

    internal static Grid HotkeyRow(string label, string value, Action<string> set, bool divider = true, string? about = null)
    {
        var box = new TextBox { Text = value, Width = 180, IsReadOnly = true, Tag = HotkeyBox, ToolTip = Lang.T("Click, then press the new combination. Backspace clears it."), Cursor = Cursors.Hand };
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Tab && (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0) return;   // on to the next control
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.Back or Key.Delete) { box.Text = ""; set(""); Hub.Store.Save(); App.Current.RegisterHotkeys(); return; }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.Tab) return;
            var mods = new List<string>();
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods.Add("Ctrl");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods.Add("Alt");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods.Add("Shift");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mods.Add("Win");
            if (mods.Count == 0) return;
            var name = key.ToString();
            if (name.Length == 2 && name[0] == 'D' && char.IsDigit(name[1])) name = name[1..];
            var gesture = string.Join("+", mods.Append(name));
            if (!Allowed(Keyboard.Modifiers, key))
            {
                Dialogs.Message("Choose another shortcut", Lang.F($"Other programs need {gesture} themselves, and a WinOrbit shortcut works everywhere. Hold two of Ctrl, Alt, Shift and Win with your key."));
                return;
            }
            box.Text = gesture; set(gesture); Hub.Store.Save();
            App.Current.RegisterHotkeys();
            WarnIfTaken(gesture);
        };
        return Kit.Row(label, about, box, divider);
    }


    private static void ExportBackup()
    {
        var dlg = new SaveFileDialog { FileName = $"WinOrbit backup {DateTime.Now:yyyy-MM-dd}.zip", Filter = Lang.T("Zip archive") + "|*.zip" };
        if (dlg.ShowDialog() != true) return;
        if (!Hub.Store.TryFlush()) { Dialogs.Message("Couldn’t save changes", "Check free space and write access, then try again."); return; }
        try
        {
            DataBackup.Export(Paths.Root, dlg.FileName);
            Dialogs.Message("Backup saved", Lang.F($"Your WinOrbit data was saved to {dlg.FileName}"));
        }
        catch (Exception ex) { Dialogs.Message("Backup failed", ex.Message); }
    }

    private void RestoreBackup()
    {
        var dlg = new OpenFileDialog { Filter = Lang.T("WinOrbit backup") + "|*.zip" };
        if (dlg.ShowDialog() != true) return;
        if (!Dialogs.Confirm("Restore this backup?", "Matching settings, data, themes, profiles, desktop sets and lyrics files on this PC are replaced. A copy of them is saved in the backups folder first.", "Restore",
                detail: "Comes back: your setup and content, including automation rules, weather place, AI service and model, and capture choices.\n\n"
                    + "Stays as it is on this PC: whether automation and AI chat are on, and what WinOrbit may use (internet, weather, lyrics, update checks, clipboard, notifications, recording sound and similar). If automation is on here, the restored rules apply.\n\n"
                    + "If the backup uses a different AI service or address, AI chat turns off until you check it and turn it on again.")) return;
        try
        {
            if (!Hub.Store.TryFlush()) { Dialogs.Message("Couldn’t save changes", "Check free space and write access, then try again."); return; }
            var result = DataBackup.Restore(Paths.Root, dlg.FileName, Hub.Settings);
            Hub.AiChat.Clear();
            Hub.Store.Load();
            Hub.Day.Load();   // a tracker that ran when the backup was made ended then
            Hub.Net.Revoke();
            Hub.Lyrics.Own?.Forget();
            Hub.Lyrics.RefreshAccess(reset: true);
            Hub.Weather.Invalidate();
            Updates.Apply();
            Hub.Clipboard.Reload();
            Hub.Theme.Load();
            Hub.Profiles.Load();
            DesktopSets.Load();
            Hub.ApplyAll();
            Restart();
            Hub.Day.TellEnded();
            Owner?.Reload();
            Dialogs.Message("Backup restored", result.Message);
            OfferLanguage();
        }
        catch (Exception ex) { Dialogs.Message("Restore failed", ex.Message); }
    }

    /// <summary>What counts with a length from the settings starts from the new one.</summary>
    private static void Restart()
    {
        if (!Hub.Timers.IsActive) Hub.Timers.Reset();
        Hub.StepAway.Renew();
    }

    /// <summary>Words are read once, at the start: another language needs a restart.</summary>
    private static void OfferLanguage()
    {
        if (Lang.Pick(G.Language, Lang.Windows, Lang.OwnCodes()) == Lang.Code) return;
        if (Dialogs.Confirm("Restart WinOrbit?", "The language is different now. WinOrbit shows it after a restart.", "Restart now", "Later")) App.Current.Restart("settings");
    }

    /// <summary>
    /// The widgets something is written in, also those on the desktops kept to go back to: what is written is kept under
    /// a widget's number, so without the widget nobody could reach it.
    /// </summary>
    internal static IEnumerable<WidgetInstance> Written(AppSettings s, UserData data) =>
        new[] { s.Widgets, s.BeforeRule?.Widgets, s.Previous?.Widgets }.SelectMany(l => l ?? []).Where(w => data.HasWords(w)).DistinctBy(w => w.Id);

    private void Reset()
    {
        if (!Dialogs.Confirm("Reset WinOrbit?", "Settings, widgets and the island go back to how a new install starts. Your themes, profiles, saved looks, desks, trackers, launcher words, notes and tasks are kept. Windows settings are not touched.", "Reset")) return;
        var fresh = new AppSettings
        {
            Rainmeter = Hub.Settings.Rainmeter,
            Day = Hub.Settings.Day,   // what was logged belongs to these trackers
            BrightnessBeforeProfile = Hub.Settings.BrightnessBeforeProfile
        };
        App.FreshSettings(fresh);
        fresh.Island.Looks = [.. Hub.Settings.Island.Looks];
        fresh.General.Desks = G.Desks;
        StarAsk.Keep(G, fresh.General);
        fresh.General.LauncherWords = G.LauncherWords;
        fresh.Widgets.AddRange(Written(Hub.Settings, Hub.Store.Data));
        if (!Hub.Store.TryFlush() || !Json.Write(Paths.Settings, fresh, keepPrevious: true))
        {
            Dialogs.Message("Couldn’t reset WinOrbit", "Check free space and write access. Your current session is still open.");
            return;
        }
        Hub.AiChat.Clear();
        Hub.Store.Load();
        Hub.Net.Revoke();
        Hub.Lyrics.RefreshAccess(reset: true);
        Hub.Weather.Invalidate();
        Updates.Apply();
        Hub.Clipboard.Reload();
        Hub.ApplyAll();
        Restart();
        Hub.LiveGlass?.Apply();
        ShelfSendTo.Apply(Hub.Settings.Island.ShelfSendTo);
        Owner?.Reload();
        OfferLanguage();
    }
}
