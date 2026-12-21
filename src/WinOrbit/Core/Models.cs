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
    /// <summary>Island edge: "Glass" (the plain illuminated rim) or a coloured gradient preset.</summary>
    public string Rim { get; set; } = "Glass";
    /// <summary>A soft coloured glow around the island in the rim's colours.</summary>
    public bool RimGlow { get; set; }
    /// <summary>"Capsule", "Rounded", "Square", "Notch" (flush with the top edge) or "Drop" (rounder at the bottom).</summary>
    public string Shape { get; set; } = "Capsule";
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
    /// <summary>Equaliser bars follow what is actually playing (Windows' output meter) instead of a loop.</summary>
    public bool AudioReactive { get; set; } = true;
    /// <summary>Show a dot while an app uses the microphone or camera, like phones do.</summary>
    public bool PrivacyDot { get; set; } = true;
    /// <summary>While an app uses the microphone, the capsule shows it with your voice level and a mute button.</summary>
    public bool CallPill { get; set; } = true;
    /// <summary>Swipe sideways on the island (two fingers on a touchpad, or tilt the mouse wheel) to skip tracks.</summary>
    public bool SwipeToSkip { get; set; } = true;
    /// <summary>While the capsule shows music, a call or a timer, short alerts split off into a bubble beside it.</summary>
    public bool SplitAlerts { get; set; } = true;
    /// <summary>Scripts and apps you run can show a short card through the local pipe \\.\pipe\WinOrbit.Island. Off by default.</summary>
    public bool AppCards { get; set; }
    /// <summary>The Agents tab: status of AI coding tools on this PC (Claude Code, Codex…) reported by their hooks. Off by default.</summary>
    public bool CodingAgents { get; set; }
    /// <summary>Show the current lyric line in the capsule while music plays (needs Lyrics in Privacy).</summary>
    public bool LyricsInCapsule { get; set; } = true;
    /// <summary>Keep a history of copied text, links and images in memory. Off by default.</summary>
    public bool ClipboardHistory { get; set; }
    /// <summary>Delay before hover-expanding, so passing the cursor over the top of the screen doesn't open it.</summary>
    public int HoverDelayMs { get; set; } = 260;
    /// <summary>One-time migrations of the module list for tabs added in later versions.</summary>
    public int ModulesVersion { get; set; }
    /// <summary>Per-display offsets, keyed by device name, used when Monitor is "all".</summary>
    public Dictionary<string, double[]> PerMonitorOffset { get; set; } = new();
    public double Scale { get; set; } = 1.0;
    public double Opacity { get; set; } = 1.0;
    /// <summary>"Glass" (wallpaper-sampled), "Smoked" (dense tint), "Solid" (opaque theme colour) or "Black" (plain true black).</summary>
    public string Material { get; set; } = "Glass";
    public bool AutoHide { get; set; }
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
    public bool ShowSystem { get; set; }
    /// <summary>
    /// What the collapsed capsule shows when nothing is happening: "clock" (time and date, as set above), "system"
    /// (CPU and memory), "status" (Wi-Fi, Bluetooth, battery), "eyes" (follow the pointer) or "quiet" (nothing).
    /// Settings from before 2.0 have no value and keep the clock.
    /// </summary>
    public string Glance { get; set; } = "clock";
    public bool WatchDownloads { get; set; }
    public List<string> Modules { get; set; } = new() { "media", "system", "controls", "focus", "calendar", "notes" };

    public IslandSettings Clone()
    {
        var c = (IslandSettings)MemberwiseClone();
        c.Modules = new List<string>(Modules);
        c.PerMonitorOffset = PerMonitorOffset.ToDictionary(k => k.Key, v => (double[])v.Value.Clone());
        return c;
    }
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

public sealed class GeneralSettings
{
    public bool RunAtStartup { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool ReducedMotion { get; set; }
    public bool PauseInFullscreen { get; set; } = true;
    public bool Use24Hour { get; set; } = true;
    public string HotkeyIsland { get; set; } = "Ctrl+Alt+Space";
    public string HotkeyWidgets { get; set; } = "Ctrl+Alt+W";
    public string HotkeyMain { get; set; } = "Ctrl+Alt+G";
    /// <summary>Opens the launcher. Alt+Space is what PowerToys Run and Flow Launcher use; a free fallback is chosen if taken.</summary>
    public string HotkeyLauncher { get; set; } = "Alt+Space";
    /// <summary>Web search in the launcher opens this engine in the user's own browser: duckduckgo, google or bing.</summary>
    public string SearchEngine { get; set; } = "duckduckgo";
    /// <summary>The welcome card (choose a starting style) was completed or dismissed.</summary>
    public bool WelcomeDone { get; set; }
    /// <summary>Main window material: "acrylic" (blurs what is behind), "mica" (wallpaper tint) or "glass" (WinOrbit's own).</summary>
    public string WindowMaterial { get; set; } = "acrylic";
    /// <summary>Render the settings window on the CPU. Only needed when a graphics driver misbehaves; WinOrbit also detects that itself.</summary>
    public bool ForceSoftwareRendering { get; set; }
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
    public bool FirstRunDone { get; set; }
}

public sealed class PrivacySettings
{
    /// <summary>Master network switch. Off by default; while off WinOrbit opens no sockets at all.</summary>
    public bool NetworkAllowed { get; set; }

    // Only the master switch resumes all paused features. A shortcut grants one permission.
    private void OpenForShortcut()
    {
        if (NetworkAllowed) return;
        WeatherEnabled = LyricsEnabled = UpdateCheck = false;
        NetworkAllowed = true;
    }

    internal void SetAutomaticUpdates(bool on)
    {
        if (on) OpenForShortcut();
        UpdateAsked = true;
        UpdateCheck = on;
    }

    internal void SetWelcomeLyrics(bool on)
    {
        if (on) OpenForShortcut();
        LyricsEnabled = on;
    }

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
    /// <summary>The screen brightness before a profile (Night) changed it, put back by the next profile that doesn't set one.</summary>
    public int? BrightnessBeforeProfile { get; set; }
    public bool WallpaperAutoExtract { get; set; } = true;
    /// <summary>When Wallpaper Engine or Lively draws the desktop, snapshot that layer (in memory only) so glass matches it.</summary>
    public bool LiveWallpaperCapture { get; set; } = true;
    public IslandSettings Island { get; set; } = new();
    public List<WidgetInstance> Widgets { get; set; } = new();
    public LayoutSettings Layout { get; set; } = new();
    public GeneralSettings General { get; set; } = new();
    public PrivacySettings Privacy { get; set; } = new();
    public AutomationSettings Automation { get; set; } = new();
    public RainmeterPrefs Rainmeter { get; set; } = new();
    /// <summary>Snapshot taken before the last profile was applied, for "Restore previous".</summary>
    public Profile? Previous { get; set; }
}

public sealed class TaskItem
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public sealed class FocusSession
{
    public DateTime Start { get; set; }
    public int Minutes { get; set; }
    public string Label { get; set; } = "Focus";
}

/// <summary>An event added in the island's calendar. Stays on this PC.</summary>
public sealed class CalendarEvent
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    /// <summary>The day (date part only).</summary>
    public DateTime Date { get; set; }
    /// <summary>Start time, or null for an all-day event.</summary>
    public TimeSpan? Time { get; set; }
    public string Title { get; set; } = "";
    /// <summary>The event's UID when it came from an imported .ics file (re-importing replaces it); null when typed in.</summary>
    public string? Uid { get; set; }
    /// <summary>The .ics file name it was imported from; null when typed in.</summary>
    public string? Source { get; set; }
    /// <summary>A reminder set from the launcher ("remind me in 20 min to …"): one card at the time, no 10-minute heads-up.</summary>
    public bool AtTimeOnly { get; set; }

    [JsonIgnore] public DateTime? Start => Time is { } t ? Date.Date + t : null;
}

/// <summary>User content (notes, tasks, session history). Local only.</summary>
public sealed class UserData
{
    public Dictionary<string, string> Notes { get; set; } = new();
    public Dictionary<string, List<TaskItem>> Tasks { get; set; } = new();
    public List<FocusSession> Sessions { get; set; } = new();
    /// <summary>Clipboard items the user pinned (text only). Unpinned history lives in memory and is never written to disk.</summary>
    public List<string> ClipPins { get; set; } = new();
    /// <summary>How often each launcher result was opened, to rank favourites first. Stays on this PC.</summary>
    public Dictionary<string, int> LaunchCounts { get; set; } = new();
    /// <summary>Events added in the island's calendar.</summary>
    public List<CalendarEvent> Events { get; set; } = new();

    [JsonIgnore] public const string IslandNoteKey = "island";
}
