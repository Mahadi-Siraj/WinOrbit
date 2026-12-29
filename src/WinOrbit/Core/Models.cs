using System.Text.Json.Serialization;

namespace WinOrbit.Core;

// Plain serialisable state. Everything here is stored locally as JSON and nowhere else.

public enum ThemeMode { Dark, Light, Auto, Scheduled }
public enum GradientKind { Linear, Radial }

public sealed class GradientStopDef
{
    public string Color { get; set; } = "#4C8DFF";
    public double Offset { get; set; }
    public GradientStopDef() { }
    public GradientStopDef(string color, double offset) { Color = color; Offset = offset; }
}

public sealed class GradientDef
{
    /// <summary>True: stops are regenerated from the wallpaper palette. False: Stops are user-authored.</summary>
    public bool FromWallpaper { get; set; } = true;
    public GradientKind Kind { get; set; } = GradientKind.Linear;
    public double Angle { get; set; } = 135;
    public double Opacity { get; set; } = 0.55;
    public double Saturation { get; set; } = 1.0;
    public List<GradientStopDef> Stops { get; set; } = new();

    public GradientDef Clone() => new()
    {
        FromWallpaper = FromWallpaper, Kind = Kind, Angle = Angle, Opacity = Opacity, Saturation = Saturation,
        Stops = Stops.Select(s => new GradientStopDef(s.Color, s.Offset)).ToList()
    };
}

/// <summary>Glass material parameters. Dark and light each own a full, independent set.</summary>
public sealed class GlassParams
{
    public string Tint { get; set; } = "#12151C";
    public double TintOpacity { get; set; } = 0.46;
    public double Blur { get; set; } = 40;
    public double BackdropSaturation { get; set; } = 1.3;
    public double BorderIntensity { get; set; } = 0.55;
    public double HighlightIntensity { get; set; } = 0.5;
    public double Glow { get; set; } = 0.2;
    public double ShadowIntensity { get; set; } = 0.45;
    public double Refraction { get; set; } = 0.05;
    /// <summary>
    /// The liquid lens (0..1): 0 keeps the classic curved edge; above it, a thick rounded rim that gathers in and bends
    /// what lies beyond the glass (the Liquid looks). Older settings files have none, so they load as 0.
    /// </summary>
    public double Liquid { get; set; } = 0;

    public GlassParams Clone() => (GlassParams)MemberwiseClone();
}

public sealed class Theme
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Untitled";
    /// <summary>The name as it is shown: a changed copy says so in the chosen language, while the file keeps the English mark.</summary>
    [JsonIgnore] public string Shown => Name.EndsWith(" (custom)", StringComparison.Ordinal) ? Name[..^9] + Lang.T(" (custom)") : Name;
    public string Description { get; set; } = "";
    public bool BuiltIn { get; set; }
    /// <summary>Built-in theme this one was customised from, used by "Reset to default".</summary>
    public string BasedOn { get; set; } = "";
    public ThemeMode Mode { get; set; } = ThemeMode.Auto;
    public string LightAt { get; set; } = "07:00";
    public string DarkAt { get; set; } = "19:00";
    public bool AccentFromWallpaper { get; set; } = true;
    public string AccentDark { get; set; } = "#7FB5FF";
    public string AccentLight { get; set; } = "#2463EB";
    /// <summary>
    /// Text colour in dark and light mode, for looks that follow a well-known palette (Nord's snow, Catppuccin's text).
    /// Empty means WinOrbit's own near-white and near-black. A colour too faint on the look's tint is ignored.
    /// </summary>
    public string TextDark { get; set; } = "";
    public string TextLight { get; set; } = "";
    public GlassParams Dark { get; set; } = new();
    public GlassParams Light { get; set; } = new() { Tint = "#F6F8FC", TintOpacity = 0.58, BorderIntensity = 0.75, HighlightIntensity = 0.7, ShadowIntensity = 0.28, Glow = 0.12, BackdropSaturation = 1.15 };
    public GradientDef Gradient { get; set; } = new();
    public double CornerRadius { get; set; } = 22;
    public string FontFamily { get; set; } = "Segoe UI Variable Display";
    public double FontScale { get; set; } = 1.0;
    public double Animation { get; set; } = 1.0;

    public Theme Clone()
    {
        var t = (Theme)MemberwiseClone();
        t.Dark = Dark.Clone();
        t.Light = Light.Clone();
        t.Gradient = Gradient.Clone();
        return t;
    }
}

public sealed class IslandSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>"primary", "all", or a display device name such as \\.\DISPLAY2.</summary>
    public string Monitor { get; set; } = "primary";
    public double OffsetX { get; set; }
    public double OffsetY { get; set; } = 10;
    /// <summary>While dragging, the island clicks into the horizontal centre when it gets close.</summary>
    public bool SnapToCentre { get; set; } = true;
    /// <summary>Only vertical dragging; the island always stays horizontally centred.</summary>
    public bool KeepCentred { get; set; }
    /// <summary>Show volume and (laptop) brightness changes as an animated meter in the capsule.</summary>
    public bool VolumeHud { get; set; } = true;
    /// <summary>Laptops: announce plugging in/out and warn at 20 % and 10 % battery.</summary>
    public bool BatteryAlerts { get; set; } = true;
    /// <summary>A key cap with its light when Caps Lock, Num Lock or Scroll Lock is switched.</summary>
    public bool LockKeyAlerts { get; set; } = true;
    /// <summary>Wi-Fi or Ethernet connecting and dropping.</summary>
    public bool NetworkAlerts { get; set; } = true;
    /// <summary>A card, once, when a drive is almost full or Windows waits for a restart.</summary>
    public bool UpkeepAlerts { get; set; } = true;
    /// <summary>Paired Bluetooth devices connecting and disconnecting.</summary>
    public bool BluetoothAlerts { get; set; } = true;
    /// <summary>USB devices plugged in and removed.</summary>
    public bool UsbAlerts { get; set; } = true;
    /// <summary>A key cap with the language code when the keyboard language switches (only with two or more keyboards).</summary>
    public bool LanguageAlerts { get; set; } = true;
    /// <summary>A card with a thumbnail when a screenshot is saved: click to open, drag it into any app.</summary>
    public bool ScreenshotCards { get; set; } = true;
    /// <summary>A card when rain is likely within two hours. Needs weather on; checks the forecast every 30 minutes. Off by default.</summary>
    public bool RainAlerts { get; set; }
    /// <summary>What falls in the closed island's glass: "Off", "Weather" (whatever falls outside; needs weather on), "Snow" or "Rain".</summary>
    public string WeatherInGlass { get; set; } = "Off";
    /// <summary>Island edge: "Glass" (the plain illuminated rim) or a coloured gradient preset.</summary>
    public string Rim { get; set; } = "Glass";
    /// <summary>A soft coloured glow around the island in the rim's colours.</summary>
    public bool RimGlow { get; set; }
    /// <summary>"Capsule", "Rounded", "Square", "Notch" (flush with the top edge) or "Drop" (rounder at the bottom).</summary>
    public string Shape { get; set; } = "Capsule";
    /// <summary>How the island moves: "Calm" (no bounce; content blurs out and comes into focus) or "Lively" (springy, the 2.0 feel).</summary>
    public string Feel { get; set; } = "Calm";
    /// <summary>Master mode: the controls someone moved (Island/IslandTuning.cs). Missing: automatic.</summary>
    public Dictionary<string, double> Tune { get; set; } = new();
    /// <summary>Master mode: looks someone saved.</summary>
    public List<WinOrbit.Island.IslandLook> Looks { get; set; } = new();
    /// <summary>Which screen edge the island sits on: "Top", "Bottom" (just above the taskbar), "Left" or "Right".
    /// OffsetX is then the distance along that edge from its centre, OffsetY the distance from the edge.</summary>
    public string Edge { get; set; } = "Top";
    /// <summary>Collapsed height: "Slim", "Regular" or "Tall".</summary>
    public string Thickness { get; set; } = "Regular";
    /// <summary>While a song plays, the glass takes on the colours of its artwork.</summary>
    public bool AlbumTint { get; set; } = true;
    /// <summary>Pop-ups when dark/light mode, night light, airplane mode or Energy Saver are switched.</summary>
    public bool SystemAlerts { get; set; } = true;
    /// <summary>A card 10 minutes before, and when, each calendar event with a time starts.</summary>
    public bool EventReminders { get; set; } = true;
    /// <summary>A reminder nobody answered stays as a small sign on the island until it is (<see cref="Services.WaitingList"/>).</summary>
    public bool KeepReminders { get; set; } = true;
    /// <summary>The moving shape beside the song follows what is actually playing (Services/MusicEar) instead of a loop.</summary>
    public bool AudioReactive { get; set; } = true;
    /// <summary>That shape: one of Equalizer.Looks. Music Mode's edge uses it too.</summary>
    public string SoundLook { get; set; } = "Bars";
    /// <summary>The line under a song shows how loud it was where you have heard it.</summary>
    public bool SongRelief { get; set; } = true;
    /// <summary>Show a dot while an app uses the microphone or camera, like phones do.</summary>
    public bool PrivacyDot { get; set; } = true;
    /// <summary>While an app uses the microphone, the capsule shows it with your voice level and a mute button.</summary>
    public bool CallPill { get; set; } = true;
    /// <summary>While an app uses the microphone the island keeps quiet, and says afterwards what there was.</summary>
    public bool QuietInCalls { get; set; }
    /// <summary>Swipe sideways on the island (two fingers on a touchpad, or tilt the mouse wheel) to skip tracks.</summary>
    public bool SwipeToSkip { get; set; } = true;
    /// <summary>While the capsule shows music, a call or a timer, short alerts split off into a bubble beside it.</summary>
    public bool SplitAlerts { get; set; } = true;
    /// <summary>Two live activities at once: the second (music under a timer, say) waits in a round bubble beside the capsule.</summary>
    public bool TwoActivities { get; set; } = true;
    /// <summary>Scripts and apps you run can show a short card through the local pipe \\.\pipe\WinOrbit.Island. Off by default.</summary>
    public bool AppCards { get; set; }
    /// <summary>Scripts and apps you run can keep a live activity (progress, a value, a countdown) in the capsule through the same pipe. Off by default.</summary>
    public bool AppActivities { get; set; }
    /// <summary>The Agents tab: status of AI coding tools on this PC (Claude Code, Codex…) reported by their hooks. Off by default.</summary>
    public bool CodingAgents { get; set; }
    /// <summary>The Usage tab: how much Claude Code has used, read from its own files on this PC. Off by default.</summary>
    public bool AiUsage { get; set; }
    /// <summary>The folder the Wallpaper tab shows pictures from; "" picks one automatically (the current wallpaper's folder, then Pictures\Wallpapers, then Pictures).</summary>
    public string WallpaperFolder { get; set; } = "";
    /// <summary>Which screen the Wallpaper tab changes: "all", or one screen's Windows monitor path.</summary>
    public string WallpaperScreen { get; set; } = "all";
    /// <summary>Control Centre switches light up in their own colour when on (blue Wi-Fi, green Energy saver), like a phone.</summary>
    public bool ColourfulControls { get; set; } = true;
    /// <summary>A Control Centre switch that is on turns white, its icon in its own colour. Off: it fills with its own colour, or the accent.</summary>
    public bool WhiteControls { get; set; } = true;
    /// <summary>Names and states under the Control Centre switches; off shows round icon buttons only, like a phone.</summary>
    public bool ControlLabels { get; set; } = true;
    /// <summary>The Control Centre switches to show, in order. Empty means the usual eight.</summary>
    public List<string> ControlTiles { get; set; } = new();
    /// <summary>Windows notifications pop up on the island and list in a Notifications tab. Off by default.</summary>
    public bool Notifications { get; set; }
    /// <summary>Show a notification's message on the island; off shows only the app and "New notification".</summary>
    public bool NotificationText { get; set; } = true;
    /// <summary>Apps whose notifications don't pop up on the island (display names or app ids).</summary>
    public List<string> NotificationMuted { get; set; } = new();
    /// <summary>Apps whose music and videos WinOrbit doesn't show, by the name on the music tab.</summary>
    public List<string> HiddenPlayers { get; set; } = new();
    /// <summary>How wide the island opens, in DIPs before Scale (400 to 720; 460 is the standard size).</summary>
    public double PanelWidth { get; set; } = 460;
    /// <summary>How tall the island opens (250 to 520; 290 is standard). Control Centre is 76 taller for its tiles.</summary>
    public double PanelHeight { get; set; } = 290;
    /// <summary>The order of the island's tabs (ids); tabs not listed follow in their usual order.</summary>
    public List<string> TabOrder { get; set; } = new();
    /// <summary>Show the current lyric line in the capsule while music plays (needs Lyrics in Privacy).</summary>
    public bool LyricsInCapsule { get; set; } = true;
    /// <summary>Keep a history of copied text, links and images in memory. Off by default.</summary>
    public bool ClipboardHistory { get; set; }
    /// <summary>Forget copies this many hours after they were made; 0 keeps them until WinOrbit quits. Pinned text stays.</summary>
    public int ClipboardHours { get; set; }
    /// <summary>Forget copies when the PC is locked. Pinned text stays.</summary>
    public bool ClipboardForgetOnLock { get; set; }
    /// <summary>File shelf: an item leaves the shelf once you drag it out somewhere. Off: items stay until you remove them.</summary>
    public bool ShelfUseOnce { get; set; }
    /// <summary>File shelf: "WinOrbit shelf" in File Explorer's Send to menu (a shortcut in your SendTo folder). Off by default.</summary>
    public bool ShelfSendTo { get; set; }
    /// <summary>Delay before hover-expanding, so passing the cursor over the top of the screen doesn't open it.</summary>
    public int HoverDelayMs { get; set; } = 260;
    /// <summary>One-time migrations of the module list for tabs added in later versions.</summary>
    public int ModulesVersion { get; set; }
    /// <summary>The version the tabs were last extended in (IslandWindow.ActiveTabs): a list made on purpose starts here, so nothing is added to it.</summary>
    internal const int LatestTabs = 3;
    /// <summary>Per-display offsets, keyed by device name, used when Monitor is "all".</summary>
    public Dictionary<string, double[]> PerMonitorOffset { get; set; } = new();
    public double Scale { get; set; } = 1.0;
    public double Opacity { get; set; } = 1.0;
    /// <summary>"Glass" (wallpaper-sampled), "Smoked" (dense tint), "Solid" (opaque theme colour) or "Black" (plain true black).</summary>
    public string Material { get; set; } = "Glass";
    public bool AutoHide { get; set; }
    /// <summary>Tucked away only while a window covers the island's place.</summary>
    public bool MakeWay { get; set; }
    public bool HideInFullscreen { get; set; } = true;
    /// <summary>Apps (process names) the island stays visible over even when they are fullscreen.</summary>
    public List<string> ShowOverFullscreenApps { get; set; } = new();
    /// <summary>Apps (process names) the island hides for whenever they are in front, fullscreen or not.</summary>
    public List<string> HideForApps { get; set; } = new();
    public bool ExpandOnHover { get; set; }
    public int AutoCollapseSeconds { get; set; } = 6;
    public bool PeekOnMediaChange { get; set; } = true;
    public bool ShowTime { get; set; } = true;
    public bool ShowDate { get; set; } = true;
    public bool ShowMedia { get; set; } = true;
    public bool ShowTimer { get; set; } = true;
    /// <summary>One small dot goes once round the edge of the screen during a focus session.</summary>
    public bool OneLap { get; set; }
    /// <summary>What a focus block sounds like: "Off", or one of <see cref="Services.Ambience.Kinds"/>.</summary>
    public string FocusSound { get; set; } = "Off";
    /// <summary>Its loudness, 0..1, on top of the PC's volume.</summary>
    public double FocusSoundLevel { get; set; } = 0.5;
    public bool ShowSystem { get; set; }
    /// <summary>
    /// What the collapsed capsule shows when nothing is happening: "clock" (time and date, as set above), "system"
    /// (CPU and memory), "status" (Wi-Fi, Bluetooth, battery), "prayer" (the time and the next prayer), "eyes" (follow the pointer) or "quiet" (nothing).
    /// Settings from before 2.0 have no value and keep the clock.
    /// </summary>
    public string Glance { get; set; } = "clock";
    public bool WatchDownloads { get; set; }
    /// <summary>The end of the song's bar says how much is left instead of how long it is.</summary>
    public bool MediaTimeLeft { get; set; }
    public List<string> Modules { get; set; } = new() { "media", "system", "controls", "focus", "calendar", "notes" };

    public IslandSettings Clone()
    {
        var c = (IslandSettings)MemberwiseClone();
        c.Modules = new List<string>(Modules);
        c.Tune = new(Tune);
        c.TabOrder = [.. TabOrder];
        c.ControlTiles = [.. ControlTiles];
        c.HideForApps = [.. HideForApps];
        c.ShowOverFullscreenApps = [.. ShowOverFullscreenApps];
        c.NotificationMuted = [.. NotificationMuted];
        c.HiddenPlayers = [.. HiddenPlayers];
        c.Looks = [.. Looks];   // a saved look is never changed, only added or deleted
        c.PerMonitorOffset = PerMonitorOffset.ToDictionary(k => k.Key, v => (double[])v.Value.Clone());
        return c;
    }
}

/// <summary>A word of your own in the launcher: what to type, and what it does, one thing a line.</summary>
public sealed class LauncherWord
{
    public string Name { get; set; } = "";
    public List<string> Steps { get; set; } = new();
}

/// <summary>Where the windows of some apps were, under a name. What the windows showed or were called is not kept.</summary>
public sealed class SavedDesk
{
    public string Name { get; set; } = "";
    /// <summary>Front-most first.</summary>
    public List<DeskWindow> Windows { get; set; } = new();
}

public sealed class DeskWindow
{
    /// <summary>The path of the program, or the id of an app from the Store.</summary>
    public string App { get; set; } = "";
    public string Name { get; set; } = "";
    public string Screen { get; set; } = "";
    /// <summary>Parts of the screen's usable area, 0 to 1.</summary>
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 0.5;
    public double Height { get; set; } = 0.5;
    /// <summary>Maximised; the other numbers are its size when it is made smaller again.</summary>
    public bool Full { get; set; }
}

public sealed class WidgetInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Kind { get; set; } = "clock";
    public string Monitor { get; set; } = "";
    /// <summary>Position in physical pixels relative to the monitor's top-left corner.</summary>
    public double X { get; set; } = 80;
    public double Y { get; set; } = 80;
    /// <summary>Size in device-independent units; WPF scales it for the monitor's DPI.</summary>
    public double Width { get; set; } = 280;
    public double Height { get; set; } = 150;
    public double Opacity { get; set; } = 1.0;
    public bool Visible { get; set; } = true;
    public bool Pinned { get; set; }
    public string Variant { get; set; } = "";
    public Dictionary<string, string> Options { get; set; } = new();

    public WidgetInstance Clone()
    {
        var c = (WidgetInstance)MemberwiseClone();
        c.Options = new Dictionary<string, string>(Options);
        return c;
    }

    public string Opt(string key, string fallback = "") => Options.TryGetValue(key, out var v) ? v : fallback;
}

public sealed class LayoutSettings
{
    public bool SnapToGrid { get; set; } = true;
    public int GridSize { get; set; } = 16;
    public bool Locked { get; set; }
    public int Margin { get; set; } = 28;
    public int Spacing { get; set; } = 16;
    public bool WidgetsVisible { get; set; } = true;
    /// <summary>Widgets take their lettering from the clock (mono, condensed or airy), so the desktop reads as one design.</summary>
    public bool MatchClockLettering { get; set; } = true;
    /// <summary>What glass-card widgets are made of: Glass, Gradient, Smoked, Solid or Black (bare widgets have none).</summary>
    public string WidgetMaterial { get; set; } = "Glass";
    public LayoutSettings Clone() => (LayoutSettings)MemberwiseClone();
}

public sealed class Profile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "Profile";
    public string Description { get; set; } = "";
    public string Glyph { get; set; } = "\uE771";
    public bool BuiltIn { get; set; }
    public string ThemeId { get; set; } = "pure-liquid-glass";
    public IslandSettings Island { get; set; } = new();
    public List<WidgetInstance> Widgets { get; set; } = new();
    public LayoutSettings Layout { get; set; } = new();
    public bool ReducedMotion { get; set; }
    /// <summary>Optional monitor brightness (0-100) applied where DDC/CI is supported. Null leaves it alone.</summary>
    public int? Brightness { get; set; }
    /// <summary>Liquid glass as it was, in a desktop kept for "Restore previous" before a set changed it. Profiles leave it alone (null).</summary>
    public bool? LiquidGlass { get; set; }
}

/// <summary>
/// A desktop set: one whole look in one click: the clock skin, its matching pieces, the island's glance, the theme and
/// liquid glass. Lighter than a profile: it leaves the island's other settings, the layout options and motion alone.
/// Widget X and Y are the centre of each widget as a share (0..1) of the display's work area, so a set fits any screen
/// and can be shared as a file.
/// </summary>
public sealed class DesktopSet
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "My set";
    public string Description { get; set; } = "";
    [JsonIgnore] public bool BuiltIn { get; set; }
    /// <summary>The theme to switch to; empty keeps the current one.</summary>
    public string ThemeId { get; set; } = "";
    /// <summary>What the collapsed island shows; empty keeps the current choice.</summary>
    public string Glance { get; set; } = "";
    /// <summary>Liquid glass on or off; null keeps the current choice.</summary>
    public bool? LiquidGlass { get; set; }
    public List<WidgetInstance> Widgets { get; set; } = new();
}

/// <summary>A desktop set saved as a file to share (.winorbitset): the set, plus its theme when that is your own.</summary>
public sealed class DesktopSetFile
{
    public string Format { get; set; } = "winorbit-desktop-set";
    public int Version { get; set; } = 1;
    public DesktopSet? Set { get; set; }
    public Theme? Theme { get; set; }
}

public sealed class TimeRule
{
    public bool Enabled { get; set; } = true;
    public string Time { get; set; } = "22:00";
    public string ProfileId { get; set; } = "";
}

public sealed class AppRule
{
    public bool Enabled { get; set; } = true;
    public string ProcessName { get; set; } = "";
    public string ProfileId { get; set; } = "";
}

public sealed class AutomationSettings
{
    /// <summary>Master switch. Off by default: nothing switches by itself until the user opts in.</summary>
    public bool Enabled { get; set; }
    public List<TimeRule> TimeRules { get; set; } = new();
    public bool FullscreenRule { get; set; }
    public string FullscreenProfileId { get; set; } = "gaming";
    public List<AppRule> AppRules { get; set; } = new();
}

/// <summary>Screenshots and screen recordings (Capture/ScreenCapture.cs). Everything stays on this PC.</summary>
public sealed class CaptureSettings
{
    /// <summary>Open a screenshot for marking up before it is copied.</summary>
    public bool MarkUp { get; set; }
    /// <summary>How a picked colour is written: "hex", "rgb" or "hsl" (the last one used).</summary>
    public string ColourFormat { get; set; } = "hex";
    /// <summary>How much the magnifying lens enlarges, and how wide it is (the last ones used).</summary>
    public double LensZoom { get; set; } = 2.5;
    public double LensSize { get; set; } = 300;
    /// <summary>What the capture shortcut starts in: "photo" or "video" (the last one used).</summary>
    public string Mode { get; set; } = "photo";
    /// <summary>Record what the speakers play along with the picture (never the microphone).</summary>
    public bool SystemSound { get; set; } = true;
    /// <summary>Show the mouse pointer in recordings.</summary>
    public bool ShowPointer { get; set; } = true;
    /// <summary>Count 3, 2, 1 before a recording starts.</summary>
    public bool Countdown { get; set; } = true;
    /// <summary>Frames per second: 30 or 60.</summary>
    public int Fps { get; set; } = 60;
    /// <summary>Keep screenshots in the Screenshots folder as well as copying them.</summary>
    public bool SavePhotos { get; set; } = true;
}

/// <summary>The game bar: CPU, GPU and RAM load in a corner of the screen (Game/GameBar.cs).</summary>
public sealed class GameBarSettings
{
    /// <summary>Show it by itself while a game fills the screen. Off by default; the shortcut works either way.</summary>
    public bool AutoInGames { get; set; }
    /// <summary>"top-left", "top-right", "bottom-left" or "bottom-right".</summary>
    public string Corner { get; set; } = "top-left";
    public bool ShowGpu { get; set; } = true;
    public bool ShowRam { get; set; } = true;
    public bool ShowClock { get; set; } = true;
    /// <summary>Let screenshots, recordings and streams see the bar. Off: Windows leaves it out of every capture.</summary>
    public bool InCaptures { get; set; }
}

public sealed class GeneralSettings
{
    /// <summary>The language of WinOrbit's own words ("es"), or "auto" for the one Windows is in. Read by <see cref="Lang"/> before the rest.</summary>
    public string Language { get; set; } = "auto";
    public bool RunAtStartup { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool ReducedMotion { get; set; }
    public bool PauseInFullscreen { get; set; } = true;
    public bool Use24Hour { get; set; } = true;
    /// <summary>The first day of the week: "sunday", "monday", "saturday", or "auto" for the one Windows' region has.</summary>
    public string WeekStart { get; set; } = "auto";
    /// <summary>Minutes without a touch after which the Skylight opens by itself (Music Mode has its own when music plays). 0: never.</summary>
    public int SkylightAway { get; set => field = Math.Clamp(value, 0, 60); }
    public string HotkeyIsland { get; set; } = "Ctrl+Alt+Space";
    public string HotkeyWidgets { get; set; } = "Ctrl+Alt+W";
    public string HotkeyMain { get; set; } = "Ctrl+Alt+G";
    /// <summary>Opens the launcher. Alt+Space is what PowerToys Run and Flow Launcher use; a free fallback is chosen if taken.</summary>
    public string HotkeyLauncher { get; set; } = "Alt+Space";
    /// <summary>Copy text from screen: freezes the screens and copies the text dragged over (Windows' own OCR, on this PC).</summary>
    public string HotkeyText { get; set; } = "Ctrl+Alt+T";
    /// <summary>Screenshot or record the screen (Capture/ScreenCapture.cs). Pressed while recording, it stops the recording.</summary>
    public string HotkeyCapture { get; set; } = "Ctrl+Alt+S";
    /// <summary>Shows or hides the game bar (CPU, GPU and RAM in a corner), in a game or on the desktop.</summary>
    public string HotkeyGameBar { get; set; } = "Ctrl+Alt+P";
    /// <summary>Open or close Music Mode. None by default.</summary>
    public string HotkeyMusic { get; set; } = "";
    /// <summary>Mutes or unmutes the microphone, for every app. None by default.</summary>
    public string HotkeyMic { get; set; } = "";
    /// <summary>Picks a colour from the screen. None by default.</summary>
    public string HotkeyColour { get; set; } = "";
    /// <summary>Opens the magnifying lens, or sends it home. None by default.</summary>
    public string HotkeyLens { get; set; } = "";
    public string HotkeyDashboard { get; set; } = "";
    /// <summary>Opens the island on the Control Centre, or closes it there. None by default.</summary>
    public string HotkeyControls { get; set; } = "";
    /// <summary>Web search in the launcher opens this engine in the user's own browser: duckduckgo, google or bing.</summary>
    public string SearchEngine { get; set; } = "duckduckgo";
    /// <summary>The launcher also finds files and folders by name, from Windows' own search index.</summary>
    public bool LauncherFiles { get; set; } = true;
    /// <summary>Words of your own in the launcher, each opening one or more things.</summary>
    public List<LauncherWord> LauncherWords { get; set; } = new();
    /// <summary>Saved places of windows, opened with "desk" and a name in the launcher.</summary>
    public List<SavedDesk> Desks { get; set; } = new();
    /// <summary>The welcome card (choose a starting style) was completed or dismissed.</summary>
    public bool WelcomeDone { get; set; }
    /// <summary>The day WinOrbit was first here, and whether it has asked for a star yet (Core/StarAsk.cs).</summary>
    public DateTime? StarSince { get; set; }
    public bool StarAsked { get; set; }
    /// <summary>Main window material: "acrylic" (blurs what is behind), "mica" (wallpaper tint) or "glass" (WinOrbit's own).</summary>
    public string WindowMaterial { get; set; } = "acrylic";
    /// <summary>Render the settings window on the CPU. Only needed when a graphics driver misbehaves; WinOrbit also detects that itself.</summary>
    public bool ForceSoftwareRendering { get; set; }
    /// <summary>
    /// The WinOrbit and Windows versions on which the graphics driver didn't show the settings window when it was drawn
    /// straight to the screen. On those it opens as a layered window, still drawn by the graphics card; a new version tries again.
    /// </summary>
    public string LayeredWindowOn { get; set; } = "";
    /// <summary>
    /// Low memory mode: every WinOrbit window is drawn on the CPU, so WPF never sets up the graphics card for it (about
    /// 80 MB less on the test PC). The glass shaders (curved edges, liquid lens) are left out. Read at start-up. Off by default.
    /// </summary>
    public bool LowMemoryMode { get; set; }
    /// <summary>What safe mode turned off, and what it was before (Core/SafeStart.cs). Empty when there is nothing to put back.</summary>
    public Dictionary<string, string> SafeModeOff { get; set; } = new();
    /// <summary>How much WinOrbit asks of the PC: "Auto" (what suits it), "Light", "Balanced" or "Full" (see Services/PcFit.cs).</summary>
    public string Effort { get; set; } = "Auto";
    /// <summary>Glass bends the wallpaper round its edges (a pixel shader on the GPU; off by itself under software rendering).</summary>
    public bool CurvedGlass { get; set; } = true;
    /// <summary>Glass shows the windows behind it (screen capture, Windows 11). Off by default.</summary>
    public bool LiveGlass { get; set; }
    /// <summary>
    /// Liquid glass on or off, whatever the theme: off keeps every look's classic thin edge instead of the thick liquid
    /// lens. On by default; older settings files have none and load as on, so nothing changes for them.
    /// </summary>
    public bool LiquidGlass { get; set; } = true;
    /// <summary>
    /// Show the advanced pages and settings. Null in settings from before 2.0: those people already use them, so
    /// <see cref="Store"/> turns it on for them and off for a new install.
    /// </summary>
    public bool? ShowAdvanced { get; set; }
    [JsonIgnore] public bool Advanced => ShowAdvanced ?? true;
    /// <summary>A colour chosen for one subject on the island (Design/SubjectColours.cs): "#RRGGBB" or "accent". Missing: automatic.</summary>
    public Dictionary<string, string> SubjectColours { get; set; } = new();
    public bool FirstRunDone { get; set; }
}

/// <summary>Where the PC is, as typed in Settings › Your place; without it the weather's place is used. Never sent anywhere.</summary>
public sealed class PlaceSettings
{
    public double? Lat { get; set; }
    public double? Lon { get; set; }
    /// <summary>The city's name when one was typed.</summary>
    public string Name { get; set; } = "";
}

/// <summary>Prayer times (Services/PrayerTimes.cs), an add-on. Shown only where the user puts them: the widget, the capsule, the launcher.</summary>
public sealed class PrayerSettings
{
    /// <summary>"auto" (the one used in Windows' region) or a method's id.</summary>
    public string Method { get; set; } = "auto";
    /// <summary>Asr when a shadow is twice its object's length, instead of once.</summary>
    public bool Hanafi { get; set; }
    /// <summary>A quiet card on the island when a prayer's time begins.</summary>
    public bool Remind { get; set; }
    /// <summary>Minutes added to Fajr, Dhuhr, Asr, Maghrib and Isha; empty for none.</summary>
    public List<int> Corrections { get; set; } = new();
    /// <summary>Days added to the Hijri date, for a moon sighted locally.</summary>
    public int HijriShift { get; set; }
}

public sealed class PrivacySettings
{
    /// <summary>Master network switch. Off by default; while off WinOrbit opens no sockets at all.</summary>
    public bool NetworkAllowed { get; set; }
    public bool WeatherEnabled { get; set; }
    public string WeatherPlace { get; set; } = "";
    public double WeatherLat { get; set; }
    public double WeatherLon { get; set; }
    public bool WeatherFahrenheit { get; set; }
    /// <summary>Synced lyrics from LRCLIB (sends track title, artist, album and length). Off by default; needs the network switch.</summary>
    public bool LyricsEnabled { get; set; }
    /// <summary>Ask GitHub for the latest version number at start-up when 48 hours have passed, and every 48 hours. Off by default; needs the network switch.</summary>
    public bool UpdateCheck { get; set; }
    /// <summary>The one-time "tell me about updates?" question has been answered (yes or no).</summary>
    public bool UpdateAsked { get; set; }
    /// <summary>When the automatic check last asked (local time), to keep 48 hours between checks across restarts.</summary>
    public DateTime? UpdateLastCheck { get; set; }
    /// <summary>A version the user chose to skip: no card for it, only for a newer one.</summary>
    public string UpdateSkipped { get; set; } = "";
    /// <summary>The newer version the last automatic check found, so Home still shows it after a restart.</summary>
    public string UpdateFound { get; set; } = "";
}

/// <summary>
/// The island's AI chat (off by default). Talks to a model you choose: one running on this PC (Ollama, LM Studio), or a
/// service with your own key (Claude, OpenAI, any OpenAI-compatible one). The key lives in Windows Credential Manager,
/// never here. A model on this PC needs only this switch; anything else also needs the network switch, and HTTPS.
/// </summary>
public sealed class AiChatSettings
{
    public bool Enabled { get; set; }
    /// <summary>"local", "anthropic", "openai" or "custom".</summary>
    public string Provider { get; set; } = "local";
    /// <summary>The server's address for "local" and "custom"; blank uses the provider's usual one.</summary>
    public string BaseUrl { get; set; } = "";
    /// <summary>The model's name; blank uses the provider's default (if it has one).</summary>
    public string Model { get; set; } = "";
}

/// <summary>Music Mode: the full-screen words view (Island/MusicMode).</summary>
public sealed class MusicModeSettings
{
    /// <summary>Off hides its button on the island, its launcher entry and its shortcut.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>The look: one of the names in MusicLook.All.</summary>
    public string Style { get; set; } = "constellation";
    /// <summary>"aura" (the cover's colours, drifting), "cover" (blurred), "spill" (its colours in long bands), "picture" (a file of your own) or "black".</summary>
    public string Background { get; set; } = "aura";
    /// <summary>The file behind the words when <see cref="Background"/> is "picture". It is only read, never copied.</summary>
    public string Picture { get; set; } = "";
    /// <summary>A light in the cover's colours that goes round the edge.</summary>
    public bool EdgeLight { get; set; } = true;
    /// <summary>The visualizer round the edge, in the island's SoundLook. It can be there with the light, or alone.</summary>
    public bool EdgeSound { get; set; }
    /// <summary>Nothing drifts or glows. Without it, that happens by itself on battery and with weak graphics.</summary>
    public bool Lite { get; set; }
    /// <summary>Seconds the words of every song are shown later (negative: sooner), for headphones that play late.</summary>
    public double Offset { get; set; }
    /// <summary>Minutes without a touch, with music on, after which Music Mode opens by itself. 0: never.</summary>
    public int WhenAway { get; set => field = Math.Clamp(value, 0, 60); }
    /// <summary>Open in a window instead of filling the screen.</summary>
    public bool Windowed { get; set; }
    /// <summary>Hear where the singing starts in what this PC plays, and move words that are off (Services/SongEar).</summary>
    public bool Listen { get; set; } = true;
    /// <summary>What <see cref="Listen"/> found, oldest first. Songs are kept as a code, not by name.</summary>
    public List<SongTiming> Timings { get; set; } = new();
    /// <summary>Lyrics moved earlier or later by hand, oldest first. Songs are kept as a code, not by name.</summary>
    public List<SongNudge> Nudges { get; set; } = new();

    /// <summary>Songs whose words were turned down, oldest first. Songs are kept as a code, not by name.</summary>
    public List<SongRefusal> Refused { get; set => field = value ?? []; } = [];

    internal const double MostNudge = 5, MostOffset = 2, MostTiming = 25;
    private const int MostSongs = 500;

    /// <summary>A song as a short code (part of a SHA-256), so settings.json doesn't list what someone listens to.</summary>
    internal static string SongKey(string title, string artist) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes($"{title.Trim().ToLowerInvariant()}\n{artist.Trim().ToLowerInvariant()}")))[..20];

    /// <summary>Seconds this song's lyrics are shown later (negative: sooner).</summary>
    internal double NudgeFor(string song) => Nudges.Find(n => n.Song == song)?.Seconds is { } s && double.IsFinite(s) ? Math.Clamp(s, -MostNudge, MostNudge) : 0;

    /// <summary>What the song's own timing and the one for every song come to.</summary>
    internal double ShiftFor(string song) => NudgeFor(song) + (double.IsFinite(Offset) ? Math.Clamp(Offset, -MostOffset, MostOffset) : 0);

    internal void SetNudge(string song, double seconds)
    {
        Nudges.RemoveAll(n => n.Song == song);
        seconds = Math.Round(Math.Clamp(seconds, -MostNudge, MostNudge), 2);
        if (seconds != 0) Nudges.Add(new SongNudge { Song = song, Seconds = seconds });
        if (Nudges.Count > MostSongs) Nudges.RemoveRange(0, Nudges.Count - MostSongs);
    }

    /// <summary>The shift heard for this song with this lyrics file, or null when it hasn't been heard yet.</summary>
    internal double? TimingFor(string song, uint words) =>
        Timings.Find(t => t.Song == song && t.Words == words)?.Seconds is { } s && double.IsFinite(s) ? Math.Clamp(s, -MostTiming, MostTiming) : null;

    internal void SetTiming(string song, uint words, double seconds)
    {
        Timings.RemoveAll(t => t.Song == song);
        Timings.Add(new SongTiming { Song = song, Words = words, Seconds = seconds });
        if (Timings.Count > MostSongs) Timings.RemoveRange(0, Timings.Count - MostSongs);
    }

    /// <summary>The words are turned off for this song.</summary>
    internal bool Hides(string song) => Refused.Exists(r => r.Song == song && r.Hidden);
    /// <summary>The lyrics files turned down for a song (SongMatch.PrintWithWords, or Print for words without times).</summary>
    internal IReadOnlyList<uint> RefusedFor(string song) => Refused.Find(r => r.Song == song)?.Words ?? [];

    /// <summary>Remembers what was turned down for a song, in place of what was there; nothing at all forgets the song.</summary>
    internal void Refuse(string song, bool hidden, IEnumerable<uint> words)
    {
        var kept = words.ToList();
        Refused.RemoveAll(r => r.Song == song);
        if (hidden || kept.Count > 0) Refused.Add(new SongRefusal { Song = song, Hidden = hidden, Words = kept });
        // The oldest go first, and a song whose words are off stays off for as long as there is another to forget.
        while (Refused.Count > MostSongs) Refused.RemoveAt(Math.Max(0, Refused.FindIndex(r => !r.Hidden)));
    }
}

public sealed class SongRefusal
{
    public string Song { get; set; } = "";
    /// <summary>No words at all for this song.</summary>
    public bool Hidden { get; set; }
    public List<uint> Words { get; set => field = value ?? []; } = [];
}

public sealed class SongTiming
{
    public string Song { get; set; } = "";
    /// <summary>Which lyrics file this is for (SongMatch.Print).</summary>
    public uint Words { get; set; }
    /// <summary>Seconds its words are shown later (negative: sooner).</summary>
    public double Seconds { get; set; }
}

public sealed class SongNudge
{
    public string Song { get; set; } = "";
    public double Seconds { get; set; }
}

public sealed class RainmeterPrefs
{
    public string CustomExePath { get; set; } = "";
    /// <summary>"auto" (show the Rainmeter page only when Rainmeter is installed or running), "always" or "never".</summary>
    public string PageVisibility { get; set; } = "auto";
    public List<string> Favourites { get; set; } = new();
    public List<string> Recent { get; set; } = new();
}

public sealed class AppSettings
{
    public int Schema { get; set; } = 1;
    public string ActiveThemeId { get; set; } = "pure-liquid-glass";
    public string ActiveProfileId { get; set; } = "";
    /// <summary>The desktop set applied last (empty once the desktop is changed some other way).</summary>
    public string ActiveSetId { get; set; } = "";
    /// <summary>What the desktop looked like right after that set was put on it (a fingerprint), to tell whether you changed it since.</summary>
    public string SetAsPlaced { get; set; } = "";
    /// <summary>The screen brightness before a profile (Night) changed it, put back by the next profile that doesn't set one.</summary>
    public int? BrightnessBeforeProfile { get; set; }
    public bool WallpaperAutoExtract { get; set; } = true;
    /// <summary>When Wallpaper Engine or Lively draws the desktop, snapshot that layer (in memory only) so glass matches it.</summary>
    public bool LiveWallpaperCapture { get; set; } = true;
    public IslandSettings Island { get; set; } = new();
    public List<WidgetInstance> Widgets { get; set; } = new();
    public LayoutSettings Layout { get; set; } = new();
    public GeneralSettings General { get; set; } = new();
    // Personal feedback choices stay independent of desktop profiles.
    public FeedbackSettings Feedback { get; set; } = new();
    public CaptureSettings Capture { get; set; } = new();
    public PrivacySettings Privacy { get; set; } = new();
    public AiChatSettings Ai { get; set; } = new();
    public GameBarSettings GameBar { get; set; } = new();
    public MusicModeSettings MusicMode { get; set; } = new();
    public DaySettings Day { get; set; } = new();
    /// <summary>The add-ons that are on, by id (Services/AddOns.cs). None at first.</summary>
    public List<string> AddOns { get; set; } = new();
    public PlaceSettings Place { get; set; } = new();
    public PrayerSettings Prayer { get; set; } = new();
    public AutomationSettings Automation { get; set; } = new();
    public RainmeterPrefs Rainmeter { get; set; } = new();
    /// <summary>Snapshot taken before the last profile was applied, for "Restore previous".</summary>
    public Profile? Previous { get; set; }
    /// <summary>The user's own desktop while an app or fullscreen rule shows another one; it comes back when the rule ends.</summary>
    public Profile? BeforeRule { get; set; }

    // Only the master switch resumes everything that was selected before it was turned off. Accepting one feature from a
    // shortcut (first start, Home, "Tell me about updates") allows that feature alone; the others wait to be turned on.
    private void OpenForShortcut()
    {
        if (Privacy.NetworkAllowed) return;
        Privacy.WeatherEnabled = Privacy.LyricsEnabled = Privacy.UpdateCheck = false;
        if (Services.AiEndpoint.IsOnline(Ai)) Ai.Enabled = false;
        Privacy.NetworkAllowed = true;
    }

    internal void AcceptUpdates(bool on)
    {
        if (on) OpenForShortcut();
        Privacy.UpdateAsked = true;
        Privacy.UpdateCheck = on;
    }

    internal void AcceptLyrics(bool on)
    {
        if (on) OpenForShortcut();
        Privacy.LyricsEnabled = on;
    }
}

public sealed class TaskItem
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
    /// <summary>When it was put first; null for one that waits its turn.</summary>
    public DateTime? First { get; set; }
}

public sealed class FocusSession
{
    public DateTime Start { get; set; }
    public int Minutes { get; set; }
    public string Label { get; set; } = "Focus";
}

/// <summary>Time spent on one kind of thing. Both times are UTC, so a change of the clocks cannot bend it.</summary>
public sealed class DaySpan
{
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    /// <summary>The id of a "time" tracker; its name is in <see cref="DaySettings"/>.</summary>
    public string Kind { get; set; } = "";
}

/// <summary>The kind that is running now.</summary>
public sealed class DayRun
{
    public string Kind { get; set; } = "";
    public DateTime Start { get; set; }
    /// <summary>The last moment WinOrbit knows it was running (UTC). After a crash or a night asleep the time ends here.</summary>
    public DateTime Seen { get; set; }
    /// <summary>It runs and pauses with a focus block.</summary>
    public bool Timed { get; set; }
}

/// <summary>One thing you keep track of: what it is called, what is measured, and how much of it there should be (0 = no goal).</summary>
public sealed class DayKind
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The goal of a "time" tracker.</summary>
    public int GoalMinutes { get; set; }
    /// <summary>"time", "count" (how many), "tick" (done or not), "steps" (so many of a whole), "number" (a value you write down) or "money".</summary>
    public string Measure { get; set; } = "time";
    /// <summary>The goal of the others: how many, how often a week, the whole, the value aimed at, what should be left of a month's money.</summary>
    public double Goal { get; set; }
    /// <summary>With a weekly goal: the least that is still fine (minutes for "time"). 0 = none.</summary>
    public double Least { get; set; }
    /// <summary>The goal is for a week instead of a day.</summary>
    public bool Weekly { get; set; }
    /// <summary>Pages, kg, €…</summary>
    public string Unit { get; set; } = "";
    /// <summary>The id of one of the island's own colours; empty: the usual one.</summary>
    public string Colour { get; set; } = "";
    /// <summary>Put away: not shown, but everything it kept is still there.</summary>
    public bool Away { get; set; }

    internal DayKind Copy() => (DayKind)MemberwiseClone();
}

/// <summary>Something noted for a tracker. How many, ticks and steps have one of these a day, values and money one for each entry.</summary>
public sealed class DayMark
{
    /// <summary>On the wall clock: kept without a time zone, or the mark would move to another day on a journey.</summary>
    public DateTime On { get; set => field = DateTime.SpecifyKind(value, DateTimeKind.Unspecified); }
    public double Amount { get; set; }
    public string? Note { get; set; }
}

/// <summary>Your day: water and time.</summary>
public sealed class DaySettings
{
    public List<DayKind> Kinds { get; set; } = new()
    {
        new() { Id = "study", Name = "Study", GoalMinutes = 120 },
        new() { Id = "work", Name = "Work", GoalMinutes = 240 },
        new() { Id = "business", Name = "Business", GoalMinutes = 60 }
    };
    /// <summary>The glass of water is one of the trackers.</summary>
    public bool Water { get; set; } = true;
    /// <summary>Glasses a day.</summary>
    public int WaterGoal { get; set; } = 8;
    /// <summary>Minutes without a glass after which the island says so; 0 = never.</summary>
    public int WaterEvery { get; set; }

    /// <summary>What a kind is called on screen: the name it was given, or its usual one in the app's language.</summary>
    internal static string Shown(string id, string? name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim() == NameOf(id) ? Lang.T(NameOf(id)) : name.Trim();

    /// <summary>The usual name, in English: that is what the settings keep.</summary>
    internal static string NameOf(string id) => id switch { "focus" => "Focus", "water" => "Water", _ => Day.Trackers.Ready.FirstOrDefault(k => k.Id == id)?.Name ?? id };
}

/// <summary>An event added in the island's calendar. Stays on this PC.</summary>
public sealed class CalendarEvent
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    /// <summary>The day (date part only), wherever you are.</summary>
    public DateTime Date { get; set => field = DateTime.SpecifyKind(value, DateTimeKind.Unspecified); }
    /// <summary>Start time, or null for an all-day event.</summary>
    public TimeSpan? Time { get; set; }
    public string Title { get; set; } = "";
    /// <summary>The event's UID when it came from an imported .ics file (re-importing replaces it); null when typed in.</summary>
    public string? Uid { get; set; }
    /// <summary>The .ics file name it was imported from; null when typed in.</summary>
    public string? Source { get; set; }
    /// <summary>A reminder set from the launcher ("remind me in 20 min to …"): one card at the time, no 10-minute heads-up.</summary>
    public bool AtTimeOnly { get; set; }
    /// <summary>Minutes it takes to get there; 0 = none. With travel, the island counts down to the leaving time instead of the start.</summary>
    public int TravelMinutes { get; set; }
    /// <summary>Whether the dashboard counts down to it. Null: it decides, by whether the event comes round again and again.</summary>
    public bool? Countdown { get; set; }

    [JsonIgnore] public DateTime? Start => Time is { } t ? Date.Date + t : null;
}

/// <summary>User content (notes, tasks, session history). Local only.</summary>
public sealed class UserData
{
    public Dictionary<string, string> Notes { get; set; } = new();
    public Dictionary<string, List<TaskItem>> Tasks { get; set; } = new();
    private static readonly string[] Filled = ["mine", "text", "date", "items", "folder"];

    /// <summary>Somebody put something in this widget: a note, tasks, a text, a day, or a list of pictures or apps.</summary>
    internal bool HasWords(WidgetInstance widget) => Filled.Any(o => widget.Opt(o).Length > 0) || Notes.TryGetValue(widget.Id, out var note) && !string.IsNullOrWhiteSpace(note) || Tasks.TryGetValue(widget.Id, out var tasks) && tasks is { Count: > 0 };
    public List<FocusSession> Sessions { get; set; } = new();
    /// <summary>Clipboard items the user pinned (text only). Unpinned history lives in memory and is never written to disk.</summary>
    public List<string> ClipPins { get; set; } = new();
    /// <summary>How often each launcher result was opened, to rank favourites first. Stays on this PC.</summary>
    public Dictionary<string, int> LaunchCounts { get; set; } = new();
    /// <summary>Drives (and the restart) the island has already spoken about, see <c>Services.Upkeep</c>.</summary>
    public List<string> UpkeepTold { get; set; } = new();
    /// <summary>When each launcher result was last opened (UTC), so old favourites fade behind what you use now. Stays on this PC.</summary>
    public Dictionary<string, DateTime> LaunchedAt { get; set; } = new();
    /// <summary>How often each of them was opened in each three hours of the day, so the launcher can offer it at its time. Stays on this PC.</summary>
    public Dictionary<string, int[]> LaunchParts { get; set; } = new();
    /// <summary>Events added in the island's calendar.</summary>
    public List<CalendarEvent> Events { get; set; } = new();
    /// <summary>Reminders not answered yet. Stays on this PC.</summary>
    public List<Services.WaitingItem> Waiting { get; set; } = new();
    /// <summary>Up to when the calendar was looked through for reminders, so that one whose moment passed while the PC was asleep or off is found.</summary>
    public DateTime? RemindersLooked { get; set; }
    /// <summary>What was already said today, with the moment it was about, so that a restart doesn't say it again. Stays on this PC.</summary>
    public Dictionary<string, DateTime> RemindersSaid { get; set; } = new();
    /// <summary>The shelf's own files that were dragged out with "Use once", and when: they are tidied away a day later.</summary>
    public Dictionary<string, DateTime> ShelfUsed { get; set; } = new();
    /// <summary>What's parked on the island's file shelf: paths to your files (never copies) and dropped text. Stays on this PC.</summary>
    public List<Services.ShelfItem> Shelf { get; set; } = new();
    /// <summary>The day the daily checklist last ran, so a restart doesn't repeat it. Stays on this PC.</summary>
    public DateTime? CheckedOn { get; set; }
    /// <summary>The volume before the sleep timer began to fade, in case the PC goes off before it is back.</summary>
    public Services.SoundBefore? VolumeBeforeSleep { get; set; }

    /// <summary>Tracked time, oldest first, up to 400 days back. Stays on this PC.</summary>
    public List<DaySpan> Spans { get; set; } = new();
    public DayRun? Run { get; set; }
    /// <summary>Glasses of water: for each day ("2026-12-24") the minutes after midnight they were drunk at. Stays on this PC.</summary>
    public Dictionary<string, List<int>> Water { get; set; } = new();
    /// <summary>What was noted for the other trackers, by their id. Stays on this PC.</summary>
    public Dictionary<string, List<DayMark>> Marks { get; set; } = new();
    /// <summary>Days on which half the goal was enough ("2026-12-24").</summary>
    public List<string> LightDays { get; set; } = new();

    [JsonIgnore] public const string IslandNoteKey = "island";
    /// <summary>The task list of the day when no Tasks widget is on the desktop.</summary>
    [JsonIgnore] public const string DayTasksKey = "day";
}

/// <summary>Local, optional screen-edge light and island greetings. Older installations remain quiet.</summary>
public sealed class FeedbackSettings
{
    public bool Glow { get; set; }
    public string Origin { get; set; } = "Bottom";
    public int Strength { get; set; } = 55;
    /// <summary>A ripple runs out from the middle of the screen while the light runs round it.</summary>
    public bool Ripple { get; set; } = true;
    public bool Power { get; set; } = true;
    /// <summary>The battery's level in the middle of the screen when the charger goes in. Not chosen yet: with the screen glow.</summary>
    public bool? ChargeScreen { get; set; }
    /// <summary>Liquid, Tide, Stars, Strings or Eclipse.</summary>
    public string ChargeStyle { get; set; } = "Liquid";
    [System.Text.Json.Serialization.JsonIgnore] public bool ChargeOnScreen => ChargeScreen ?? (Glow && Power);
    public bool Connections { get; set; } = true;
    public bool Work { get; set; } = true;
    public bool Reminders { get; set; } = true;
    public bool Music { get; set; }
    public bool Checklist { get; set; }
    public int CheckHour { get; set; } = 18;
    public bool OnStart { get; set; }
    public bool OnWake { get; set; }
    public string StartText { get; set; } = "";
    public string WakeText { get; set; } = "";
}
