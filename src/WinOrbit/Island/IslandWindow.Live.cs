using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// Live activities: volume HUD, microphone/camera privacy dot, audio-reactive bars tinted from album art,
/// synced lyrics, clipboard history and the file shelf. Everything is event driven; the only thing that
/// runs continuously is the bar meter, and only while music plays in a visible capsule.
/// </summary>
public partial class IslandWindow
{
    private const string GlyphMic = "", GlyphCam = "", GlyphShelf = "";
    private DispatcherTimer? _hudTimer, _lyricTimer;
    private readonly Random _rng = new();
    private List<LyricLine>? _lyrics;
    private LyricsService.Recording? _lyricSong;
    private Task<List<LyricLine>?>? _lyricWords;
    private int _lyricsVersion;
    private string _artKey = "";
    private int _lyricIndex = -1;
    private readonly HashSet<string> _privTold = [];

    private void InitLive()
    {
        _hudTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
        _hudTimer.Tick += (_, _) => { _hudTimer.Stop(); EndHud(); };
        _lyricTimer = new DispatcherTimer();
        _lyricTimer.Tick += (_, _) => { _lyricTimer.Stop(); UpdateLyric(); };

        Hub.Audio.VolumeChanged += OnVolumeEvent;
        Hub.Privacy.Changed += UpdatePrivacyDot;
        Hub.Clipboard.Changed += OnClipboardChanged;
        Hub.Media.Changed += OnMediaForLive;
        Hub.Lyrics.AccessChanged += ReloadLyrics;
        Hub.Lyrics.WordsRenewed += OnWordsRenewed;
        Hub.Shelf.Changed += OnShelfChanged;
        Hub.Shelf.JobChanged += OnShelfJob;
        Hub.Power.PowerSourceChanged += OnPowerSource;
        Hub.Power.BatteryChanged += OnBattery;
        Hub.Power.BrightnessChanged += OnBrightness;
        Hub.Power.EnergySaverChanged += OnEnergySaver;
        Hub.Power.TimeChanged += OnTimeChanged;
        Hub.Media.Hint += OnMediaHint;
        Hub.Devices.LockChanged += OnLockKey;
        Hub.Devices.NetworkChanged += OnNetwork;
        Hub.Devices.ReachChanged += OnReach;
        Hub.Devices.BluetoothChanged += OnBluetooth;
        Hub.Devices.BluetoothBattery += OnBluetoothBattery;
        Hub.Devices.UsbChanged += OnUsb;
        Hub.Devices.RadioChanged += OnRadio;
        Hub.Devices.ModeChanged += OnMode;

        InitFiles();
        InitCall();
        InitRecord();
        InitFinish();
        InitActivities();
        InitSplit();
        Hub.Island.Rain.RainSoon += OnRainSoon;
        Hub.Island.Upkeep.Due += OnUpkeep;
        Hub.Island.Rain.Checked += UpdateSky;
        Hub.Privacy.CallEnded += OnCallEnded;
        Hub.Weather.Invalidated += RefreshWeather;
        Hub.Island.Language.Changed += OnLanguage;
        Pill.AllowDrop = true;
        Pill.DragEnter += OnDragEnter;
        Pill.DragOver += OnDragOver;
        Pill.DragLeave += OnDragLeave;
        Pill.Drop += OnDrop;
        if (S.PrivacyDot) NewUse(_privTold, Hub.Privacy.Camera, Hub.Privacy.Microphone, Hub.Privacy.Location, true);   // what was in use before WinOrbit started is no news
        UpdatePrivacyDot();
        OnMediaForLive();
        IsVisibleChanged += (_, _) => { UpdateGlanceLife(); UpdateMonitorSubscription(); UpdateLyric(); ArmAutoHide(); };
        Hub.Power.ScreenChanged += OnScreenForLive;
    }

    /// <summary>Windows' clock or time zone changed: show the new time now and re-align the minute timer.</summary>
    private void OnTimeChanged() { UpdateClock(); AlignClock(); }

    /// <summary>With the screen off or the PC locked nobody sees the bars, so they rest.</summary>
    private void OnScreenForLive() => Dispatcher.BeginInvoke(() => { UpdateEqualizerDrive(); UpdateCallDrive(); UpdateGlanceLife(); UpdateLyric(); UpdateClocks(); ArmAutoHide(); CheckReminders(DateTime.Now); TellDayEnded(); });

    private void CleanupLive()
    {
        Hub.Power.ScreenChanged -= OnScreenForLive;
        WindowsIntegration.QuickControls.RadiosChanged -= OnRadios;
        Hub.Timers.Changed -= OnFocusTile;
        foreach (var t in new[] { _hudTimer, _lyricTimer, _callTimer, _callEar, _eyesTimer }) t?.Stop();
        CEq.Set(false);
        foreach (var l in new[] { _callLoop, _eyesLoop }) l?.Run(false);
        Hub.Audio.VolumeChanged -= OnVolumeEvent;
        Hub.Privacy.Changed -= UpdatePrivacyDot;
        Hub.Clipboard.Changed -= OnClipboardChanged;
        Hub.Media.Changed -= OnMediaForLive;
        Hub.Lyrics.AccessChanged -= ReloadLyrics;
        Hub.Lyrics.WordsRenewed -= OnWordsRenewed;
        ++_lyricsVersion;
        Hub.Shelf.Changed -= OnShelfChanged;
        Hub.Shelf.JobChanged -= OnShelfJob;
        Hub.Power.PowerSourceChanged -= OnPowerSource;
        Hub.Power.BatteryChanged -= OnBattery;
        Hub.Power.BrightnessChanged -= OnBrightness;
        Hub.Power.EnergySaverChanged -= OnEnergySaver;
        Hub.Power.TimeChanged -= OnTimeChanged;
        Hub.Media.Hint -= OnMediaHint;
        Hub.Devices.LockChanged -= OnLockKey;
        Hub.Devices.NetworkChanged -= OnNetwork;
        Hub.Devices.ReachChanged -= OnReach;
        Hub.Devices.BluetoothChanged -= OnBluetooth;
        Hub.Devices.BluetoothBattery -= OnBluetoothBattery;
        Hub.Devices.UsbChanged -= OnUsb;
        Hub.Devices.RadioChanged -= OnRadio;
        Hub.Devices.ModeChanged -= OnMode;
        CleanupFiles();
        Hub.Island.Rain.RainSoon -= OnRainSoon;
        Hub.Island.Upkeep.Due -= OnUpkeep;
        Hub.Island.Rain.Checked -= UpdateSky;
        Hub.Privacy.CallEnded -= OnCallEnded;
        Hub.Weather.Invalidated -= RefreshWeather;
        Hub.Island.Language.Changed -= OnLanguage;
    }

    /// <summary>Preview with this PC's current keyboard.</summary>
    private void OnLanguageDemo()
    {
        var (code, language, layout) = KeyboardLanguage.Describe(Interop.Native.GetKeyboardLayout(0).ToInt64());
        LanguageCard(code, language, layout, 2.4);
    }

    /// <summary>The keyboard language switched: a key cap with its code, like the lock keys.</summary>
    private void OnLanguage(string code, string language, string layout)
    {
        if (!S.LanguageAlerts) return;
        if (PillBusy || SatelliteShowing) { ShowSatellite(null, KeyCap(code), true, language, null, 1.8); return; }
        LanguageCard(code, language, layout, 1.8);
    }

    /// <summary>A language code as short as fits on a key cap.</summary>
    private static string KeyCap(string code) => code.Length <= 3 ? code : code[..3];

    private void LanguageCard(string code, string language, string layout, double seconds) =>
        ShowCard("", language, layout.Length > 0 ? Lang.F($"{layout} keyboard") : Lang.T("Keyboard"), AccentColor(), seconds, cap: KeyCap(code));

    // ------------------------------------------------------------------ keys and connections
    private static readonly Color Connected = Color.FromRgb(0x30, 0xD1, 0x58), Dropped = Color.FromRgb(0xFF, 0x9F, 0x0A), BtBlue = Color.FromRgb(0x0A, 0x84, 0xFF);
    private const string GlyphWifi = "", GlyphWifiOff = "", GlyphEthernet = "", GlyphBluetooth = "",
        GlyphHeadphones = "", GlyphKeyboard = "", GlyphPhone = "", GlyphUsb = "";

    private static readonly Color Neutral = Color.FromRgb(0xA1, 0xA1, 0xAA), KeyLit = Color.FromRgb(0xF4, 0xF4, 0xF5);

    internal Color AccentColor() => Ui.Accent;

    private void OnLockKey(DeviceEvents.LockKey key, bool on)
    {
        if (!S.LockKeyAlerts) return;
        var (cap, name) = key switch
        {
            DeviceEvents.LockKey.Caps => (on ? "A" : "a", Lang.T("Caps Lock")),
            DeviceEvents.LockKey.Num => ("1", Lang.T("Num Lock")),
            _ => ("S", Lang.T("Scroll Lock"))
        };
        // While music, a call or a timer is showing, the key splits off in a side bubble instead of covering it.
        if (PillBusy || SatelliteShowing) { ShowSatellite(null, cap, on, $"{name} {(on ? Lang.T("on") : Lang.T("off"))}", null, 1.8); return; }
        ShowCard("", name, on ? Lang.T("On") : Lang.T("Off"), on ? KeyLit : Neutral, 1.8, toggle: on, cap: cap, switchColor: Connected);
    }

    private void OnNetwork(DeviceEvents.NetKind kind, string name, bool connected)
    {
        if (!S.NetworkAlerts || Held("connection")) return;
        var wifi = kind == DeviceEvents.NetKind.WiFi;
        var label = wifi ? Lang.T("Wi-Fi") : kind == DeviceEvents.NetKind.Ethernet ? Lang.T("Ethernet") : Lang.T("Network");
        var hasName = !string.IsNullOrWhiteSpace(name);
        if (connected)
            ShowCard(wifi ? GlyphWifi : GlyphEthernet, hasName ? name : label, Lang.F($"{label} connected"), Connected, 3);
        else
            ShowCard(wifi ? GlyphWifiOff : GlyphEthernet, Lang.F($"{label} disconnected"), hasName ? name : "", Dropped, 3);
    }

    private void OnReach(DeviceEvents.NetKind kind, string name, NetReach reach) => OnReach(kind, name, reach, false);

    /// <param name="force">A preview: shown whatever the switch and quiet say, and not counted as missed.</param>
    private void OnReach(DeviceEvents.NetKind kind, string name, NetReach reach, bool force)
    {
        if (!force && (!S.NetworkAlerts || Held("connection"))) return;
        var wifi = kind == DeviceEvents.NetKind.WiFi;
        var on = string.IsNullOrWhiteSpace(name) ? Lang.T("The network") : name;
        var glyph = wifi ? GlyphWifi : GlyphEthernet;
        if (reach == NetReach.Online) ShowCard(glyph, Lang.T("Back online"), on, Connected, 3);
        else if (reach == NetReach.SignIn) ShowCard(glyph, Lang.T("Sign in to go online"), Lang.F($"{on} wants that first"), Dropped, 5);
        else ShowCard(glyph, Lang.T("No internet"), Lang.F($"{on} is still connected"), Dropped, 5);
    }

    /// <summary>A drive that is almost full, or (null) a restart Windows waits for.</summary>
    private void OnUpkeep(Launcher.WhatsWrong.Drive? drive) => OnUpkeep(drive, false);

    private void OnUpkeep(Launcher.WhatsWrong.Drive? drive, bool force)
    {
        if (!force && (!S.UpkeepAlerts || Held("upkeep"))) return;
        if (drive is { } d) ShowCard(Glyph.Diagnostic, Lang.F($"{d.Name} is almost full"), Lang.F($"{Fmt.Size(d.Free)} left · click to see what takes the space"), Amber, 7, onClick: () => OpenUri("ms-settings:storagesense"));
        else ShowCard(Glyph.Refresh, Lang.T("Windows is waiting for a restart"), Lang.T("To finish an update, whenever it suits you"), Amber, 7, onClick: () => OpenUri("ms-settings:windowsupdate"));
    }

    private void OnRadio(Windows.Devices.Radios.RadioKind kind, bool on)
    {
        var wifi = kind == Windows.Devices.Radios.RadioKind.WiFi;
        if (wifi ? !S.NetworkAlerts : !S.BluetoothAlerts) return;
        var glyph = wifi ? (on ? GlyphWifi : GlyphWifiOff) : GlyphBluetooth;
        ShowCard(glyph, wifi ? Lang.T("Wi-Fi") : Lang.T("Bluetooth"), on ? Lang.T("On") : Lang.T("Off"), on ? BtBlue : Neutral, 2.2, toggle: on, switchColor: BtBlue);
    }

    private static readonly Color Indigo = Color.FromRgb(0x8E, 0x8C, 0xFF), Sunny = Color.FromRgb(0xFF, 0xC9, 0x4A),
        Amber = Color.FromRgb(0xFF, 0x9F, 0x43), Flight = Color.FromRgb(0xFF, 0x9F, 0x0A);
    private const string GlyphAirplane = "";

    private void OnMode(string mode, bool on)
    {
        if (!S.SystemAlerts) return;
        switch (mode)
        {
            case "dark":
                if (on) ShowCard(Glyph.Moon, Lang.T("Dark mode"), Lang.T("Apps and Windows"), Indigo, 2.4, toggle: true);
                else ShowCard(Glyph.Brightness, Lang.T("Light mode"), Lang.T("Apps and Windows"), Sunny, 2.4, toggle: true);
                break;
            case "night":
                ShowCard(Glyph.Moon, Lang.T("Night light"), on ? Lang.T("On · warmer colours") : Lang.T("Off"), on ? Amber : Neutral, 2.4, toggle: on, switchColor: Amber);
                break;
            case "airplane":
                ShowCard(GlyphAirplane, Lang.T("Airplane mode"), on ? Lang.T("On · radios off") : Lang.T("Off"), on ? Flight : Neutral, 2.6, toggle: on, switchColor: Flight);
                break;
        }
    }

    private (string Name, string Kind)? _btCard;

    private void OnBluetooth(string name, string kind, bool connected) => OnBluetooth(name, kind, connected, false);

    private void OnBluetooth(string name, string kind, bool connected, bool force)
    {
        if (!force && (!S.BluetoothAlerts || Held("connection"))) return;
        ShowCard(BtGlyph(kind), name, connected ? Lang.T("Connected") : Lang.T("Disconnected"), connected ? BtBlue : Dropped, 3);
        _btCard = connected && _card ? (name, kind) : null;
    }

    private static string BtGlyph(string kind) => kind switch { "audio" => GlyphHeadphones, "input" => GlyphKeyboard, "phone" => GlyphPhone, _ => GlyphBluetooth };

    /// <summary>The battery arrives a moment after "Connected": add it to that card while it is still showing.</summary>
    private void OnBluetoothBattery(string name, int percent)
    {
        if (_btCard is not { } c || c.Name != name || !_card || CardTitle.Text != name) return;
        ShowCard(BtGlyph(c.Kind), name, BatteryLine(percent), percent <= 20 ? Low : BtBlue, 3.2);
    }

    internal static string BatteryLine(int percent) => percent <= 20 ? Lang.F($"Connected · battery low, {percent}%") : Lang.F($"Connected · {percent}% battery");

    private void OnUsb(string name, bool pluggedIn)
    {
        if (!S.UsbAlerts || Held("connection")) return;
        ShowCard(GlyphUsb, name, pluggedIn ? Lang.T("Connected") : Lang.T("Removed"), pluggedIn ? AccentColor() : Dropped, 2.6);
    }

    private void OnMediaHint(string message)
    {
        // One short line; the full how-to sits in the tooltip.
        var parts = message.Split(':', 2);
        var shortText = parts[0].Trim();
        if (_expanded && _tab == "media")
        {
            MLyric.Text = shortText;
            MLyric.ToolTip = message;
            MLyric.TextWrapping = TextWrapping.NoWrap;
            MLyric.Visibility = Visibility.Visible;
            return;
        }
        Peek(Glyph.Info, shortText, 5);
    }

    // ------------------------------------------------------------------ power: charging, battery, brightness
    private int? _lastBattery;

    private static readonly Color Charging = Color.FromRgb(0x30, 0xD1, 0x58), Low = Color.FromRgb(0xFF, 0x45, 0x3A), Saver = Color.FromRgb(0xFF, 0xC4, 0x0A);
    private const string GlyphCharging = "", GlyphLeaf = "";

    /// <summary>Plugged in: a green meter fills up to the charge level, like a phone. Unplugged: a quick note.</summary>
    public void OnPowerSource(bool onAc)
    {
        if (!S.BatteryAlerts || _expanded || !IsVisible) return;
        var pct = Hub.Power.Battery ?? 100;
        if (onAc) ShowCharging(pct);
        else ShowHud(Glyph.Battery, pct / 100.0, Lang.F($"On battery · {pct}%"), null, 2.2);
    }

    private void ShowCharging(int percent) => ShowHud(GlyphCharging, percent / 100.0, Lang.F($"Charging · {percent}%"), Charging,
        FeedbackRules.ChargeAlert(Hub.Settings.Feedback.ChargeOnScreen && GlowEffect.Available ? EdgeLight.Length(true).TotalSeconds : null), fillFromEmpty: true);

    public void OnBattery(int percent)
    {
        var previous = _lastBattery ??= percent + 1;
        var warns = S.BatteryAlerts && Hub.Power.OnAc != true;
        if (warns && !CanSay) return;   // a level passed meanwhile is told at the next change
        _lastBattery = percent;
        if (!warns) return;
        if (PowerEvents.LowBatteryWarning(previous, percent) is { } level)
            ShowHud(Glyph.Warning, percent / 100.0, level <= 5 ? Lang.F($"Almost empty · {percent}%") : level <= 10 ? Lang.F($"Very low · {percent}%") : Lang.F($"Battery low · {percent}%"), Low, 6);
    }

    private void OnEnergySaver(int state)
    {
        if (_expanded && _tab == "controls") RefreshQuick();
        if (!S.BatteryAlerts || _expanded || !IsVisible) return;
        var on = state > 0;
        ShowCard(GlyphLeaf, Lang.T("Energy saver"), on ? (state == 2 ? Lang.T("On · extra savings") : Lang.T("On")) : Lang.T("Off"), on ? Saver : Neutral, 2.4, toggle: on, switchColor: Saver);
    }

    /// <summary>Show a live activity on demand (Island settings › Preview), so you can see what each looks like.</summary>
    public void Demo(string what)
    {
        if (_expanded) Collapse(true);
        switch (what)
        {
            case "charging": ShowCharging(Hub.Power.Battery ?? FeedbackRules.PreviewLevel); break;
            case "low": ShowHud(Glyph.Warning, 0.18, Lang.T("Battery low · 18%"), Low, 4); break;
            case "volume": ShowHud(VolumeGlyph(0.42, false, Hub.Audio.Output), 0.42, "42", subject: Glyph.Volume); break;
            case "mic": Peek(GlyphMic, Lang.T("Teams is using your microphone"), 3); break;
            case "call": DemoCall(); break;
            case "record": DemoRecord(); break;
            case "music": MusicMode.Preview(); break;
            case "skylight": Skylight.Skylight.Open(); break;
            case "dashboard": Day.Dashboard.Open(); break;
            case "music-sample": MusicMode.Open(sample: true); break;
            case "split": DemoSplit(); break;
            case "saver": ShowCard(GlyphLeaf, Lang.T("Energy saver"), Lang.T("On"), Saver, 2.6, toggle: true); break;
            case "dark": ShowCard(Glyph.Moon, Lang.T("Dark mode"), Lang.T("Apps and Windows"), Indigo, 2.6, toggle: true); break;
            case "welcome-song": ShowSampleSong(); break;
            case "song":
                if (Hub.Media.HasTrack) ShowMediaCard();
                else ShowSampleSong();
                break;
            case "event":
                var at = DateTime.Today.AddHours(DateTime.Now.Hour + 1);
                ShowEventCard(new CalendarEvent { Date = at.Date, Time = at.TimeOfDay, Title = Lang.T("Stand-up") }, at.AddMinutes(-10));
                break;
            case "leave": DemoLeave(); break;
            case "night": ShowCard(Glyph.Moon, Lang.T("Night light"), Lang.T("On · warmer colours"), Amber, 2.6, toggle: true); break;
            case "airplane": ShowCard(GlyphAirplane, Lang.T("Airplane mode"), Lang.T("On · radios off"), Flight, 2.6, toggle: true); break;
            case "caps": ShowCard("", Lang.T("Caps Lock"), Lang.T("On"), KeyLit, 2.4, toggle: true, cap: "A", switchColor: Connected); break;
            case "drive-full": OnUpkeep(new("C:", 4L << 30, 500L << 30), force: true); break;
            case "restart-due": OnUpkeep(null, force: true); break;
            case "no-internet": OnReach(DeviceEvents.NetKind.WiFi, Lang.T("Home Wi-Fi"), NetReach.Local, force: true); break;
            case "back-online": OnReach(DeviceEvents.NetKind.WiFi, Lang.T("Home Wi-Fi"), NetReach.Online, force: true); break;
            case "wifi": ShowCard(GlyphWifi, Lang.T("Home Wi-Fi"), Lang.T("Wi-Fi connected"), Connected, 3); break;
            case "bluetooth":
                OnBluetooth("Headphones", "audio", true, force: true);
                _ = Dispatcher.InvokeAsync(async () => { await Task.Delay(1500); OnBluetoothBattery("Headphones", 80); });
                break;
            case "usb": ShowCard(GlyphUsb, Lang.T("USB drive"), Lang.T("Connected"), AccentColor(), 2.6); break;
            case "wifi-radio": ShowCard(GlyphWifiOff, Lang.T("Wi-Fi"), Lang.T("Off"), Neutral, 2.6, toggle: false, switchColor: BtBlue); break;
            case "bt-radio": ShowCard(GlyphBluetooth, Lang.T("Bluetooth"), Lang.T("On"), BtBlue, 2.6, toggle: true); break;
            case "screenshot": DemoScreenshot(); break;
            case "language": OnLanguageDemo(); break;
            case "rain": ShowCard(Glyph.Cloud, RainAlerts.Title(40, Lang.T("Showers")), Lang.T("70% chance"), RainBlue, 4); break;
            case "prayer": ShowPrayer(Prayer.Asr, DateTime.Now, DateTime.Now.AddMinutes(155)); break;
            case "snow": DemoSky(Sky.Snow); break;
            case "drops": DemoSky(Sky.Rain); break;
            case "agent": DemoAgents(); break;
            case "usage": DemoUsage(); break;
            case "wallpaper": DemoWallpaper(); break;
            case "water": ShowThirsty(false); break;
            case "day-ended": ShowDayEnded("work", DateTime.Today.AddHours(17.5), false, false); break;
            case "two": DemoTwo(); break;
            case "waiting": DemoWaiting(); break;
            case "notification": DemoNotification(); break;
            case "open": Expand(false); break;   // opens the panel (closes again on its own); for testing the morph
            case "tabs": Expand(false); EditTabs(); break;   // the island's tab chooser
            case "controls": EditControls(); break;
            case { } page when page.StartsWith("open:", StringComparison.Ordinal)
                && page[5..] is "media" or "system" or "controls" or "focus" or "calendar" or "weather" or "notes" or "clipboard" or "shelf" or "agents" or "usage" or "notifications" or "ai" or "wallpaper" or "day":
                Expand(false); ShowTab(page[5..]); break;   // "open:controls": the panel on that page
            case "timer-done": ShowCard(Glyph.Stopwatch, Lang.T("Timer done"), Lang.T("10 minutes finished"), Done, 4, finishFrom: OwnColour("timer")); break;
            case "focus-done":
                var (title, sub) = TimerDoneText(TimerMode.Focus, TimeSpan.Zero, 5, 50);
                ShowCard(Glyph.Stopwatch, title, sub, Done, 6, finishFrom: OwnColour("timer"), actions: AfterFocus(false));
                break;
            case "shelf-drop": DemoSwallow(); break;
            case "shelf-out": DemoTakeOut(); break;
            case "shelf-tiles" or "shelf-tiles:zip" or "shelf-tiles:smaller" or "shelf-tiles:text" or "shelf-tiles:mixed" or "shelf-tiles:keep": DemoTiles(what[11..].TrimStart(':')); break;
            case "download": ShowCard(Glyph.Download, "report.pdf", Lang.T("Downloaded · click to open"), Connected, 4, finishFrom: OwnColour("download"),
                actions: new (string, string, Action)[] { (Glyph.Folder, Lang.T("Show in folder"), () => { }) }); break;
        }
    }

    private void OnBrightness(int percent)
    {
        if (_expanded && _tab == "controls" && _brightPill?.IsMouseCaptured != true && !QBrightness.IsMouseCaptureWithin)
        {
            _loadingUi = true;
            QBrightness.Value = percent;
            QBrightnessText.Text = $"{percent}%";
            if (_brightPill is not null) _brightPill.Value = percent;
            _loadingUi = false;
        }
        if (!S.VolumeHud || _expanded || !IsVisible) return;
        ShowHud(Glyph.Brightness, percent / 100.0, percent.ToString());
    }

    // ------------------------------------------------------------------ volume HUD
    private void OnVolumeEvent(double level, bool muted)
    {
        // The keyboard's keys or another app: the open controls follow, unless a hand is on them.
        if (_expanded && _tab is "media" or "controls" && _volPill?.IsMouseCaptured != true && !QVolume.IsMouseCaptureWithin && !MVolume.IsMouseCaptureWithin) LoadVolume();
        if (!S.VolumeHud || _expanded || !IsVisible) return;
        ShowHud(VolumeGlyph(level, muted, Hub.Audio.Output), muted ? 0 : level, muted ? Lang.T("Muted") : $"{level * 100:0}", subject: Glyph.Volume);
    }

    /// <summary>With several outputs the picture says which one is playing: headphones, a screen or speakers.</summary>
    internal static string VolumeGlyph(double level, bool muted, string output) =>
        muted || level < 0.005 ? Glyph.Mute : output.Length > 0 ? DeviceGlyph(output) : Glyph.Volume;

    private void ShowHud(string glyph, double fraction, string text, Color? color = null, double? seconds = null, bool fillFromEmpty = false, string? subject = null)
    {
        EndCard();
        var first = CHud.Visibility != Visibility.Visible;
        var appearing = first;
        CHudGlyph.Text = glyph;
        CHudText.Text = text;
        if (color is { } c)
        {
            CHudFill.Background = new SolidColorBrush(c);
            CHudGlyph.Foreground = new SolidColorBrush(c);
        }
        else
        {
            var key = SubjectColours.KeyFor(subject ?? glyph);
            CHudFill.SetResourceReference(Border.BackgroundProperty, key);
            CHudGlyph.SetResourceReference(TextBlock.ForegroundProperty, key);
        }
        if (fillFromEmpty) { CHudFill.BeginAnimation(WidthProperty, null); CHudFill.Width = 0; first = false; }
        _hudTimer!.Interval = TimeSpan.FromSeconds(seconds ?? IslandTuning.Get(S, "soundTime"));
        CHud.Visibility = Visibility.Visible;
        CNormal.Visibility = Visibility.Collapsed;
        CPeek.Visibility = Visibility.Collapsed;
        _peekTimer.Stop();
        SetAutoHidden(false);
        // The meter rides a spring too: rapid volume steps chase each other smoothly instead of restarting.
        var fill = 132 * Math.Clamp(fraction, 0, 1);
        if (first) Springs.To(CHudFill, WidthProperty, fill, 0);
        else if (fillFromEmpty) Motion.To(CHudFill, WidthProperty, fill, 900, Motion.Settle);
        else Springs.To(CHudFill, WidthProperty, fill, 0.22, 0.86);
        FitCompact();
        if (appearing) { Pop(CHud); Droplet(1); }
        _hudTimer!.Stop();
        _hudTimer.Start();
    }

    private void EndHud()
    {
        _hudTimer!.Interval = TimeSpan.FromSeconds(IslandTuning.Get(S, "soundTime"));
        if (CHud.Visibility != Visibility.Visible) return;
        CHud.Visibility = Visibility.Collapsed;
        CNormal.Visibility = Visibility.Visible;
        Pop(CNormal, 0.9);
        RefreshCompact();
        PayOwedSoon();
    }

    // ------------------------------------------------------------------ privacy dot
    /// <summary>The use to announce, the camera before the rest, or null. What begins together is told in one note; what can't be said now is said later if it still goes on.</summary>
    internal static (char Kind, string App)? NewUse(HashSet<string> told, IEnumerable<string> camera, IEnumerable<string> microphone, IEnumerable<string> location, bool canSay)
    {
        var now = camera.Select(a => 'c' + a).Concat(microphone.Select(a => 'm' + a)).Concat(location.Select(a => 'l' + a)).ToList();
        told.IntersectWith(now);
        if (!canSay || now.Find(k => !told.Contains(k)) is not { } first) return null;
        told.UnionWith(now);
        return (first[0], first[1..]);
    }

    private void UpdatePrivacyDot()
    {
        var p = Hub.Privacy;
        // The microphone pill already says the mic is in use, so its orange dot steps aside while the pill shows.
        var micDot = p.Microphone.Count > 0 && !S.CallPill;
        var show = S.PrivacyDot && (micDot || p.Camera.Count > 0 || p.Location.Count > 0);
        CPrivMic.Visibility = micDot ? Visibility.Visible : Visibility.Collapsed;
        CPrivCam.Visibility = p.Camera.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CPrivLoc.Visibility = p.Location.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CPriv.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        var parts = new List<string>();
        if (p.Microphone.Count > 0) parts.Add(Lang.F($"Microphone: {string.Join(", ", p.Microphone)}"));
        if (p.Camera.Count > 0) parts.Add(Lang.F($"Camera: {string.Join(", ", p.Camera)}"));
        if (p.Location.Count > 0) parts.Add(Lang.F($"Location: {string.Join(", ", p.Location)}"));
        CPriv.ToolTip = parts.Count > 0 ? string.Join("\n", parts) : null;
        // Announce each new use once, when the capsule can say it. Not the microphone when the pill shows it anyway.
        if (NewUse(_privTold, S.PrivacyDot ? p.Camera : [], S.PrivacyDot && micDot ? p.Microphone : [], S.PrivacyDot ? p.Location : [], CanSay && !_card) is { } use)
        {
            var (says, glyph) = use.Kind == 'c' ? (Lang.F($"{use.App} is using your camera"), GlyphCam)
                : use.Kind == 'm' ? (Lang.F($"{use.App} is using your microphone"), GlyphMic)
                : (Lang.F($"{use.App} is using your location"), "");
            Peek(glyph, says, 3);
        }
        RefreshCompact();
    }

    // ------------------------------------------------------------------ audio-reactive bars + album-art colour
    private void UpdateEqualizerDrive()
    {
        var run = CMedia.Visibility == Visibility.Visible && Hub.Media.IsPlaying && IsVisible && !_expanded && !_card && !_autoHidden && CNormal.Visibility == Visibility.Visible && Hub.Power.IsScreenShowing;
        CEq.Look = S.SoundLook;
        CEq.Live = S.AudioReactive;
        CEq.Set(run);
    }

    private void TintFromArt()
    {
        var m = Hub.Media;
        var key = m.Title + "|" + m.Artist + "|" + (m.Art?.GetHashCode() ?? 0) + Hub.Theme.IsDark;
        if (key == _artKey) return;
        _artKey = key;
        Color? tint = null, second = null;
        _artPalette = null;
        if (m.Art is BitmapSource art)
        {
            try
            {
                var conv = new FormatConvertedBitmap(art, PixelFormats.Bgra32, null, 0);
                var px = new byte[conv.PixelWidth * conv.PixelHeight * 4];
                conv.CopyPixels(px, conv.PixelWidth * 4, 0);
                var p = Palette.FromPixels(px, conv.PixelWidth, conv.PixelHeight);
                if (!p.IsNeutral)
                {
                    tint = ColorMath.ForMode(p.Accent, Hub.Theme.IsDark);
                    second = ColorMath.ForMode(MusicEdge.TailEnd(p.Accent, p.Secondary), Hub.Theme.IsDark);
                    _artPalette = p;
                }
            }
            catch { /* a cover that can't be read has no colour to give */ }
        }
        CEq.Tint(tint, second);
        _soundTints = (tint, second);
        _washKey = "\0";   // new artwork: cross-fade even if the wash was already showing
        if (S.Rim == "Album") ApplyRim();
        if (_card && _cardIsMedia) RefreshMediaCardArt();
    }

    // ------------------------------------------------------------------ album colours in the glass
    private Palette? _artPalette;
    private (Color? First, Color? Second) _soundTints;
    internal Color? AlbumAccent => _artPalette?.Accent;
    private string _washKey = "";
    private bool _washOnA;

    /// <summary>The artwork's colours as a soft diagonal light through the glass: strongest where the artwork sits.</summary>
    private static Brush WashBrush(Palette p) => WashBrush(p.Accent, p.Secondary, p.Dominant);

    private static Brush WashBrush(Color first, Color middle, Color last)
    {
        Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0.2), EndPoint = new Point(1, 0.8) };
        b.GradientStops.Add(new GradientStop(A(first, 0x70), 0));
        b.GradientStops.Add(new GradientStop(A(middle, 0x40), 0.5));
        b.GradientStops.Add(new GradientStop(A(last, 0x26), 1));
        b.Freeze();
        return b;
    }

    /// <summary>
    /// Show the album colours while a song plays where music is on screen (or the sky's colours on the weather
    /// page); fade them out otherwise.
    /// </summary>
    private void UpdateArtWash()
    {
        var m = Hub.Media;
        var sky = _expanded && _tab == "weather" ? _skyWash : null;
        var musicOnScreen = _expanded ? _tab == "media" : _card ? _cardIsMedia : CMedia.Visibility == Visibility.Visible && CNormal.Visibility == Visibility.Visible;
        var want = sky is not null || S.AlbumTint && _artPalette is not null && m.HasTrack && m.IsPlaying && musicOnScreen;
        var key = sky is not null ? _skyKey : want ? _artKey : "";
        if (key == _washKey) return;
        _washKey = key;
        if (!want)
        {
            Motion.To(ArtWashA, OpacityProperty, 0, 600, Motion.EaseInOut);
            Motion.To(ArtWashB, OpacityProperty, 0, 600, Motion.EaseInOut);
            return;
        }
        _washOnA = ArtWashA.Opacity <= ArtWashB.Opacity;   // the fainter one changes its colours, also when songs are skipped quickly
        var (show, hide) = _washOnA ? (ArtWashA, ArtWashB) : (ArtWashB, ArtWashA);
        show.Background = sky ?? WashBrush(_artPalette!);
        Motion.To(show, OpacityProperty, 1, 900, Motion.EaseInOut);
        Motion.To(hide, OpacityProperty, 0, 900, Motion.EaseInOut);
    }

    // ------------------------------------------------------------------ now-playing card
    private bool _cardIsMedia;
    private bool _cardStays;   // "Time to leave" comes only once: a song or a finished timer waits for it

    /// <summary>A new song: the island grows into a card with the artwork as its tile, the title and the artist.</summary>
    private void ShowMediaCard()
    {
        var m = Hub.Media;
        TintFromArt();
        var color = _artPalette is { } p ? ColorMath.ForMode(p.Accent, Hub.Theme.IsDark) : AccentColor();
        ShowCard(Glyph.Music, m.Title, string.IsNullOrWhiteSpace(m.Artist) ? (m.Album ?? "") : m.Artist, color, 3.4, art: m.Art);
        _cardIsMedia = true;
        UpdateArtWash();
    }

    /// <summary>Preview with nothing playing: a generated sunset "cover" and its colours, exactly as a real song shows.</summary>
    internal static (BitmapSource Art, Palette Colours) SampleCover()
    {
        const int size = 64;
        var (art, px) = PaintCover(size, (x, y) =>
        {
            var t = (x + y) / (2.0 * (size - 1));
            return t < 0.5 ? ColorMath.Lerp(Color.FromRgb(0xFF, 0x8A, 0x3D), Color.FromRgb(0xE9, 0x2F, 0x6B), t * 2)
                           : ColorMath.Lerp(Color.FromRgb(0xE9, 0x2F, 0x6B), Color.FromRgb(0x5B, 0x2A, 0xC9), (t - 0.5) * 2);
        });
        return (art, Palette.FromPixels(px, size, size));
    }

    /// <summary>A square picture drawn pixel by pixel (no file), with its BGRA pixels for whoever reads colours from it.</summary>
    internal static (BitmapSource Art, byte[] Pixels) PaintCover(int size, Func<int, int, Color> colour)
    {
        var px = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var c = colour(x, y);
                var i = (y * size + x) * 4;
                px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; px[i + 3] = 255;
            }
        var art = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4);
        art.Freeze();
        return (art, px);
    }

    private void ShowSampleSong()
    {
        var (art, palette) = SampleCover();
        ShowCard(Glyph.Music, Lang.T("Golden Hour"), Lang.T("Sample artist · preview"), ColorMath.ForMode(palette.Accent, Hub.Theme.IsDark), 3.4, art: art);
        _cardIsMedia = true;
        if (!S.AlbumTint) return;
        _washKey = "preview";   // the next real update fades this out again
        ArtWashA.Background = WashBrush(palette);
        Motion.To(ArtWashA, OpacityProperty, 1, 900, Motion.EaseInOut);
        Motion.To(ArtWashB, OpacityProperty, 0, 900, Motion.EaseInOut);
        _washOnA = true;
    }

    private void RefreshMediaCardArt()
    {
        if (Hub.Media.Art is not { } art) return;
        SetCardArt(art);
        UpdateArtWash();
    }

    private void OnMediaForLive()
    {
        TintFromArt();
        UpdateArtWash();
        UpdateEqualizerDrive();
        _ = LoadLyricsAsync();
        UpdateLyric();
    }

    // ------------------------------------------------------------------ synced lyrics
    private void ReloadLyrics()
    {
        _lyricWords = null;
        _ = LoadLyricsAsync();
    }

    private void OnWordsRenewed() => _ = LoadLyricsAsync();

    private async Task LoadLyricsAsync()
    {
        var m = Hub.Media;
        LyricsService.Recording? heard = m.HasTrack ? LyricsService.Recording.From(m.Title, m.Artist, m.Album, m.Duration) : null;
        var words = Hub.Lyrics.Follow(heard, _lyricWords is null);
        var sameSong = _lyricWords is not null && LyricsSong.Same(_lyricSong, heard);
        if (sameSong && words == _lyricWords) return;
        _lyricSong = heard;
        _lyricWords = words;
        var version = ++_lyricsVersion;
        if (!sameSong)   // another recording of the same song keeps its words until the new ones are here
        {
            _lyrics = null; _lyricIndex = -1;
            UpdateLyric();
        }
        var lines = await words;
        if (version != _lyricsVersion) return;
        _lyrics = lines;
        UpdateLyric();
    }

    /// <summary>Show the current line and schedule exactly one wake-up for the next line (no polling).</summary>
    private void UpdateLyric()
    {
        _lyricTimer?.Stop();
        var m = Hub.Media;
        string? line = null;
        if (_lyrics is { Count: > 0 } lines && m.HasTrack)
        {
            var pos = m.Position - TimeSpan.FromSeconds(Hub.Settings.MusicMode.ShiftFor(MusicModeSettings.SongKey(m.Title, m.Artist)));
            var i = LyricFile.IndexAt(lines, pos);
            line = i >= 0 ? lines[i].Text : null;
            if (string.IsNullOrWhiteSpace(line)) line = null;
            if (i != _lyricIndex)
            {
                _lyricIndex = i;
                if (line is not null && S.LyricsInCapsule && m.IsPlaying) { CTitle.Opacity = 0.25; Motion.To(CTitle, OpacityProperty, 1, 220); }
            }
            if (m.IsPlaying && m.Rate > 0 && i + 1 < lines.Count && IsVisible && !_autoHidden && Hub.Power.IsScreenShowing)
            {
                var wait = (lines[i + 1].At - pos) / m.Rate;
                _lyricTimer!.Interval = wait < TimeSpan.FromMilliseconds(40) ? TimeSpan.FromMilliseconds(40) : wait;
                _lyricTimer.Start();
            }
        }
        MLyric.Text = line ?? "";
        MLyric.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
        var capsule = line is not null && S.LyricsInCapsule && m.IsPlaying;
        CTitle.Width = capsule ? 250 : double.NaN;          // a steady width so the pill doesn't jump every line
        CTitle.MaxWidth = capsule ? 250 : 170;
        if (CMedia.Visibility == Visibility.Visible) CTitle.Text = capsule ? line! : m.DisplayTitle;
        if (!_expanded) FitCompact();
    }

    /// <summary>Text for the capsule title: the current lyric line when lyrics are showing.</summary>
    private string CapsuleTitle()
    {
        var m = Hub.Media;
        if (S.LyricsInCapsule && m.IsPlaying && _lyrics is { Count: > 0 } lines && _lyricIndex >= 0 && _lyricIndex < lines.Count && !string.IsNullOrWhiteSpace(lines[_lyricIndex].Text))
            return lines[_lyricIndex].Text;
        return m.DisplayTitle;
    }

    // ------------------------------------------------------------------ clipboard tab
    private void OnClipboardChanged()
    {
        if (_expanded && _tab == "clipboard") RenderClipboard();
        else ClipList.Children.Clear(); // Release removed previews and their click handlers even while hidden.
    }

    private void RenderClipboard()
    {
        ClipList.Children.Clear();
        var clip = Hub.Clipboard;
        ClipClear.Visibility = S.ClipboardHistory ? Visibility.Visible : Visibility.Collapsed;
        if (!S.ClipboardHistory)
        {
            ClipHeader.Text = Lang.T("Clipboard history is off");
            var box = new StackPanel { Margin = new Thickness(4, 10, 4, 0) };
            box.Children.Add(Ui.Text(Lang.T("Keep the last 40 things you copied — text, links, images and files — one click away."), "Text.Sub", 13).With(t => t.TextWrapping = TextWrapping.Wrap));
            box.Children.Add(Ui.Text(Lang.T("History stays in memory only and is gone when WinOrbit quits; only items you pin are saved. Copies that password managers mark as private are never recorded."), "Text.Caption", 11.5).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 6, 0, 12); }));
            box.Children.Add(Kit.Btn("Turn on clipboard history", () => { S.ClipboardHistory = true; Hub.Store.Save(); Hub.Clipboard.Apply(); RenderClipboard(); }, Glyph.Copy, true).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
            ClipList.Children.Add(box);
            return;
        }
        ClipHeader.Text = clip.Items.Count == 0 ? Lang.T("Copy something and it appears here") : (clip.Items.Count == 1 ? Lang.F($"{clip.Items.Count} item · click to copy again") : Lang.F($"{clip.Items.Count} items · click to copy again"));
        foreach (var item in clip.Items) ClipList.Children.Add(ClipRow(item));
    }

    private FrameworkElement ClipRow(ClipItem item)
    {
        var row = new Press { Margin = new Thickness(0, 0, 4, 6), Padding = new Thickness(10, 7, 6, 7), CornerRadius = new CornerRadius(12) };
        row.SetResourceReference(Border.BackgroundProperty, "T.Input");
        var g = Ui.Grid("auto,*,auto,auto", "auto");
        FrameworkElement lead = item.Kind == ClipKind.Image && item.Thumb is not null
            ? new Border { Width = 46, Height = 34, CornerRadius = new CornerRadius(6), Background = new ImageBrush(item.Thumb) { Stretch = Stretch.UniformToFill } }
            : Ui.Icon(item.Kind switch { ClipKind.Link => Glyph.Link, ClipKind.Files => Glyph.Folder, _ => Glyph.Page }, 14, "T.Text2").With(t => t.Width = 22);
        g.Children.Add(lead);
        var text = Ui.Text(item.Preview.Replace('\n', ' ').Replace('\r', ' '), "Text.Body", 12.5).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; t.Margin = new Thickness(10, 0, 6, 0); t.VerticalAlignment = VerticalAlignment.Center; });
        g.Children.Add(text.At(0, 1));
        if (item.Kind is ClipKind.Text or ClipKind.Link)
            g.Children.Add(Ui.IconButton(item.Pinned ? Glyph.StarFill : Glyph.Star, item.Pinned ? "Unpin" : "Pin (kept after restart)", () => Hub.Clipboard.TogglePin(item), 26)
                .With(b => { if (item.Pinned) b.SetResourceReference(Control.ForegroundProperty, "T.Accent"); }).At(0, 2));
        g.Children.Add(Ui.IconButton(Glyph.Cancel, "Remove", () => Hub.Clipboard.Remove(item), 26).At(0, 3));
        row.Child = g;
        row.ToolTip = item.Kind == ClipKind.Files ? string.Join("\n", item.Files) : item.Kind == ClipKind.Image ? Lang.T("Image") : item.Text.Length > 600 ? item.Text[..600] + "…" : item.Text;
        System.Windows.Automation.AutomationProperties.SetName(row, row.ToolTip is string { Length: > 120 } said ? said[..120] + "…" : row.ToolTip as string ?? "");
        row.Pressed += () =>
        {
            var copied = Hub.Clipboard.Copy(item);
            Collapse();
            Peek(Glyph.Copy, copied ? Lang.T("Copied — press Ctrl+V to paste") : Lang.T("Couldn’t copy this item"), 1.6);
        };
        return row;
    }

    private static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        for (var p = d; p is not null; p = VisualTreeHelper.GetParent(p) ?? LogicalTreeHelper.GetParent(p)) if (p is T t) return t;
        return null;
    }

    private void OnClipClear(object sender, RoutedEventArgs e) => Hub.Clipboard.ClearUnpinned();

}
