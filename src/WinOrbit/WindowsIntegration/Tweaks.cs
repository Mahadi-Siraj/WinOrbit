using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Interop;
using WinOrbit.Wallpaper;
using Microsoft.Win32;

namespace WinOrbit.WindowsIntegration;

public enum TweakTier { Supported, Tweak }

/// <summary>
/// A per-user Windows appearance setting. Every tweak here only writes values under HKEY_CURRENT_USER
/// (the same ones the Settings app writes) or calls a documented API, needs no administrator rights,
/// and records the original value before the first change so it can be reverted.
/// </summary>
public sealed class Tweak
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string SideEffects { get; init; } = "";
    public TweakTier Tier { get; init; }
    public bool Disruptive { get; init; }
    public string[] Options { get; init; } = { "Off", "On" };
    public Func<int> Read { get; init; } = () => 0;
    public Action<int> Write { get; init; } = _ => { };
    /// <summary>Registry locations this tweak touches, for the backup.</summary>
    public (string Key, string Value)[] Touches { get; init; } = Array.Empty<(string, string)>();
}

public static class Tweaks
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string Dwm = @"Software\Microsoft\Windows\DWM";
    private const string Search = @"Software\Microsoft\Windows\CurrentVersion\Search";

    public static string BackupFile => Path.Combine(Paths.Backups, "windows-settings-backup.json");

    public static readonly List<Tweak> All = new()
    {
        new Tweak
        {
            Id = "apps-theme", Name = Lang.Key("App mode"), Tier = TweakTier.Supported, Options = new[] { "Dark", "Light" },
            Description = Lang.Key("Whether apps use dark or light mode (Settings › Personalisation › Colours)."),
            SideEffects = Lang.Key("Open apps switch immediately."),
            Read = () => ReadInt(Personalize, "AppsUseLightTheme", 0) == 1 ? 1 : 0,
            Write = v => { SetInt(Personalize, "AppsUseLightTheme", v); Native.BroadcastSettingChange("ImmersiveColorSet"); },
            Touches = new[] { (Personalize, "AppsUseLightTheme") }
        },
        new Tweak
        {
            Id = "system-theme", Name = Lang.Key("Windows mode"), Tier = TweakTier.Supported, Options = new[] { "Dark", "Light" },
            Description = Lang.Key("Dark or light for the taskbar, Start and system flyouts."),
            SideEffects = Lang.Key("The taskbar redraws; accent on taskbar is unavailable in light mode."),
            Read = () => ReadInt(Personalize, "SystemUsesLightTheme", 0) == 1 ? 1 : 0,
            Write = v => { SetInt(Personalize, "SystemUsesLightTheme", v); Native.BroadcastSettingChange("ImmersiveColorSet"); },
            Touches = new[] { (Personalize, "SystemUsesLightTheme") }
        },
        new Tweak
        {
            Id = "transparency", Name = Lang.Key("Transparency effects"), Tier = TweakTier.Supported,
            Description = Lang.Key("Windows' own translucency for the taskbar, Start and Mica windows. WinOrbit's glass works either way."),
            SideEffects = Lang.Key("Turning it off makes system surfaces opaque and saves a little GPU work."),
            Read = () => ReadInt(Personalize, "EnableTransparency", 1),
            Write = v => { SetInt(Personalize, "EnableTransparency", v); Native.BroadcastSettingChange("ImmersiveColorSet"); },
            Touches = new[] { (Personalize, "EnableTransparency") }
        },
        new Tweak
        {
            Id = "accent-taskbar", Name = Lang.Key("Accent on Start and taskbar"), Tier = TweakTier.Supported,
            Description = Lang.Key("Tint Start and the taskbar with the accent colour. Requires Windows mode = Dark."),
            SideEffects = Lang.Key("Ignored by Windows while Windows mode is Light."),
            Read = () => ReadInt(Personalize, "ColorPrevalence", 0),
            Write = v => { SetInt(Personalize, "ColorPrevalence", v); Native.BroadcastSettingChange("ImmersiveColorSet"); },
            Touches = new[] { (Personalize, "ColorPrevalence") }
        },
        new Tweak
        {
            Id = "accent-titlebars", Name = Lang.Key("Accent on title bars and borders"), Tier = TweakTier.Supported,
            Description = Lang.Key("Colour window title bars and borders with the accent colour."),
            SideEffects = Lang.Key("Applies to apps that use the standard Windows frame."),
            Read = () => ReadInt(Dwm, "ColorPrevalence", 0),
            Write = v => { SetInt(Dwm, "ColorPrevalence", v); Native.BroadcastSettingChange("ImmersiveColorSet"); },
            Touches = new[] { (Dwm, "ColorPrevalence") }
        },
        new Tweak
        {
            Id = "animations", Name = Lang.Key("Animation effects"), Tier = TweakTier.Supported,
            Description = Lang.Key("Windows' own window and control animations (SPI_SETCLIENTAREAANIMATION)."),
            SideEffects = Lang.Key("Off makes Windows feel snappier and also enables Reduced Motion in apps that respect it."),
            Read = () => { var v = 0; RequireSuccess(Native.SystemParametersInfoBool(Native.SPI_GETCLIENTAREAANIMATION, 0, ref v, 0)); return v != 0 ? 1 : 0; },
            Write = v => RequireSuccess(Native.SystemParametersInfoSet(Native.SPI_SETCLIENTAREAANIMATION, 0, new IntPtr(v), Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE)),
        },
        new Tweak
        {
            Id = "taskbar-align", Name = Lang.Key("Taskbar alignment"), Tier = TweakTier.Tweak, Options = new[] { "Left", "Centre" },
            Description = Lang.Key("Position of the taskbar icons. WinOrbit's island looks best with centred icons."),
            SideEffects = Lang.Key("The taskbar re-lays out its icons."),
            Read = () => ReadInt(Advanced, "TaskbarAl", 1),
            Write = v => { SetInt(Advanced, "TaskbarAl", v); Native.BroadcastSettingChange("TraySettings"); },
            Touches = new[] { (Advanced, "TaskbarAl") }
        },
        new Tweak
        {
            Id = "taskbar-autohide", Name = Lang.Key("Automatically hide the taskbar"), Tier = TweakTier.Supported, Disruptive = true,
            Description = Lang.Key("Hides the taskbar until the pointer touches the bottom edge (documented AppBar API)."),
            SideEffects = Lang.Key("Maximised windows grow to fill the screen; widgets placed near the bottom may need re-arranging."),
            Read = () => { var d = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>() }; return ((int)Native.SHAppBarMessage(Native.ABM_GETSTATE, ref d) & Native.ABS_AUTOHIDE) != 0 ? 1 : 0; },
            Write = v =>
            {
                var d = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = Native.FindWindow("Shell_TrayWnd", null) };
                d.lParam = new IntPtr(v == 1 ? Native.ABS_AUTOHIDE : Native.ABS_ALWAYSONTOP);
                RequireSuccess(d.hWnd != IntPtr.Zero && Native.SHAppBarMessage(Native.ABM_SETSTATE, ref d) != UIntPtr.Zero);
            }
        },
        new Tweak
        {
            Id = "taskbar-search", Name = Lang.Key("Taskbar search"), Tier = TweakTier.Tweak, Options = new[] { "Hidden", "Icon", "Box", Lang.T("Icon and label") },
            Description = Lang.Key("How search appears on the taskbar. Hiding it gives a cleaner, more minimal bar."),
            SideEffects = Lang.Key("Search remains available from Start and with Win+S."),
            Read = () => ReadInt(Search, "SearchboxTaskbarMode", 2),
            Write = v => { SetInt(Search, "SearchboxTaskbarMode", v); Native.BroadcastSettingChange("TraySettings"); },
            Touches = new[] { (Search, "SearchboxTaskbarMode") }
        },
        new Tweak
        {
            Id = "taskview", Name = Lang.Key("Task view button"), Tier = TweakTier.Tweak,
            Description = Lang.Key("Show or hide the Task view button on the taskbar."),
            SideEffects = Lang.Key("Task view stays available with Win+Tab."),
            Read = () => ReadInt(Advanced, "ShowTaskViewButton", 1),
            Write = v => { SetInt(Advanced, "ShowTaskViewButton", v); Native.BroadcastSettingChange("TraySettings"); },
            Touches = new[] { (Advanced, "ShowTaskViewButton") }
        },
    };

    private static void RequireSuccess(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Windows did not accept the settings request.");
    }

    private static int ReadInt(string key, string name, int fallback)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name) switch
        {
            null => fallback, int value => value,
            _ => throw new InvalidDataException("Unexpected Windows setting type.")
        };
    }

    // Display-only callers may use a fallback. Recovery must read the original or fail before writing.
    public static int GetInt(string key, string name, int fallback)
    {
        try { return ReadInt(key, name, fallback); }
        catch (Exception ex) { Log.WarnOnce("Reading Windows appearance", ex); return fallback; }
    }

    public static void SetInt(string key, string name, int value)
    {
        EnsureWritable();
        using var k = Registry.CurrentUser.CreateSubKey(key);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }

    /// <summary>
    /// Refuse to write a Windows setting where Windows would keep the write private to the Store package: Windows wouldn't
    /// change, and WinOrbit would read its own copy back from then on (<see cref="AppPackage.CanChangeWindowsSettings"/>).
    /// </summary>
    public static void EnsureWritable()
    {
        if (!AppPackage.CanChangeWindowsSettings) throw new InvalidOperationException(AppPackage.WindowsSettingsNote);
    }

    /// <summary>Whether this tweak writes the registry (blocked where <see cref="EnsureWritable"/> refuses) rather than calling an API.</summary>
    public static bool WritesRegistry(Tweak t) => t.Touches.Length > 0;

    // ----- backup / revert -----
    public sealed class Backup
    {
        public DateTime Taken { get; set; }
        [System.Text.Json.Serialization.JsonRequired]   // every record has it; without it the file is damaged, not empty
        public Dictionary<string, int> Values { get; set; } = new();   // tweak id → original option
        public string? AccentColor { get; set; }
        /// <summary>Whether Windows picked the accent from the wallpaper itself, as its own setting stores it ("1" or "0").</summary>
        public string? AccentAutomatic { get; set; }
        public string? Wallpaper { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public int Count => Values.Count + (AccentColor is null ? 0 : 1) + (Wallpaper is null ? 0 : 1);
    }

    private static WindowsRecovery Recovery => new(BackupFile);
    public static Backup LoadBackup() => Recovery.Read();

    public static void Apply(Tweak t, int value) => Recovery.Apply([(t, value)]);

    internal static void ApplyLook(bool dark, Color? accent = null)
    {
        var mode = dark ? 0 : 1;
        var batch = new List<(Tweak, int)> { (Find("apps-theme"), mode), (Find("system-theme"), mode) };
        if (accent is { } colour)
        {
            batch.Add((Find("transparency"), 1));
            batch.Add((Find("accent-titlebars"), 1));
            Recovery.Apply(batch, () => ColorMath.Hex(CurrentSystemAccent()), () => WriteAccent(colour), ReadAutomatic);
        }
        else Recovery.Apply(batch);

        static Tweak Find(string id) => All.First(t => t.Id == id);
    }

    internal static WindowsRecovery.Result RevertAll() => Recovery.Restore(All, hex =>
    {
        if (hex.Length != 7 || hex[0] != '#' || !hex.Skip(1).All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid saved accent.");
        WriteAccent(ColorMath.Parse(hex));
    }, path => (path.Length == 0 || File.Exists(path)) && WallpaperEngine.SetWallpaper(path), WindowsRecovery.Gone, WriteAutomatic);

    // ----- system accent colour -----
    public static Color CurrentSystemAccent()
    {
        var v = ReadInt(Dwm, "AccentColor", unchecked((int)0xFFD77800));
        var u = unchecked((uint)v);   // ABGR
        return Color.FromRgb((byte)(u & 0xFF), (byte)((u >> 8) & 0xFF), (byte)((u >> 16) & 0xFF));
    }

    /// <summary>
    /// Set the Windows accent colour the way Settings does: DWM accent values plus the Explorer accent palette.
    /// Title bars update at once; Start and the taskbar pick it up on the colour-set broadcast.
    /// </summary>
    public static void SetSystemAccent(Color c) =>
        Recovery.Apply([], () => ColorMath.Hex(CurrentSystemAccent()), () => WriteAccent(c), ReadAutomatic);

    private static string? ReadAutomatic()
    {
        using var d = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        return d?.GetValue("AutoColorization")?.ToString();
    }

    private static void WriteAutomatic(string value)
    {
        using var d = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop");
        // Windows keeps it as text or as a number, depending on what last wrote it.
        if (d.GetValue("AutoColorization") is int && int.TryParse(value, out var n)) d.SetValue("AutoColorization", n, RegistryValueKind.DWord);
        else d.SetValue("AutoColorization", value);
    }

    private static void WriteAccent(Color c)
    {
        EnsureWritable();
        var abgr = unchecked((int)(0xFF000000u | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R));
        var argb = unchecked((int)(0xC4000000u | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B));
        SetInt(Dwm, "AccentColor", abgr);
        SetInt(Dwm, "ColorizationColor", argb);
        SetInt(Dwm, "ColorizationAfterglow", argb);

        // Palette of 8 shades, light → dark, as Settings stores it (RGBA, 4 bytes each).
        var (h, s, _) = ColorMath.ToHsl(c);
        var lights = new[] { 0.86, 0.76, 0.64, ColorMath.ToHsl(c).L, 0.38, 0.28, 0.2, 0.5 };
        var palette = new byte[32];
        for (var i = 0; i < 8; i++)
        {
            var shade = i == 3 ? c : ColorMath.FromHsl(h, s, lights[i]);
            palette[i * 4] = shade.R; palette[i * 4 + 1] = shade.G; palette[i * 4 + 2] = shade.B; palette[i * 4 + 3] = 0;
        }
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
        {
            k.SetValue("AccentPalette", palette, RegistryValueKind.Binary);
            var dark = palette.AsSpan(16, 4);
            k.SetValue("AccentColorMenu", abgr, RegistryValueKind.DWord);
            k.SetValue("StartColorMenu", unchecked((int)(0xFF000000u | ((uint)dark[2] << 16) | ((uint)dark[1] << 8) | dark[0])), RegistryValueKind.DWord);
        }
        WriteAutomatic("0");
        Native.BroadcastSettingChange("ImmersiveColorSet");
        Log.Info("System accent set to " + ColorMath.Hex(c));
    }

    // ----- wallpaper from gradient -----
    /// <summary>Render a gradient as a PNG at the primary display's resolution and make it the wallpaper.</summary>
    public static string ApplyGradientWallpaper(Brush gradient, int width, int height)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new System.Windows.Rect(0, 0, width, height));
            var g = gradient.Clone(); g.Opacity = 1;
            dc.DrawRectangle(g, null, new System.Windows.Rect(0, 0, width, height));
            // Fine noise-free vignette for depth.
            var v = new RadialGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(90, 0, 0, 0)) { RadiusX = 0.9, RadiusY = 0.9 };
            dc.DrawRectangle(v, null, new System.Windows.Rect(0, 0, width, height));
        }
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var dir = Path.Combine(Paths.Root, "wallpapers");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"gradient-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        using (var fs = File.Create(file))
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            enc.Save(fs);
        }
        Recovery.ApplyWallpaper(() =>
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            return key?.GetValue("WallPaper") as string ?? "";
        }, () => RequireSuccess(WallpaperEngine.SetWallpaper(file)));
        return file;
    }
}

/// <summary>
/// Run at sign-in. The installer and portable copies use the per-user Run key (no scheduled tasks, no services, no admin).
/// The Store build uses the startup task declared in its package manifest instead: a Run-key entry would point into a folder
/// that changes with every update and that only the package may start, and Windows keeps a packaged app's registry writes
/// to itself unless told otherwise. People can also switch the task in Windows' own Startup apps list, so its state is
/// always read back from Windows.
/// </summary>
public static class Startup
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "WinOrbit";
    /// <summary>The startup task's id in packaging/msix/AppxManifest.xml.</summary>
    public const string TaskId = "WinOrbitStartup";

    private static bool? _task;

    /// <summary>On or off. For the Store build, the state last read from Windows (<see cref="RefreshAsync"/> runs at start).</summary>
    public static bool Enabled => AppPackage.Packaged ? _task ?? false : RunKeyEnabled;

    private static bool RunKeyEnabled
    {
        get { try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) is string; } catch { return false; } }
    }

    /// <summary>Read the Store build's startup task from Windows. Does nothing for the other builds.</summary>
    public static async Task RefreshAsync()
    {
        if (!AppPackage.Packaged) return;
        try { _task = IsOn((await Windows.ApplicationModel.StartupTask.GetAsync(TaskId)).State); }
        catch (Exception ex) { Log.Warn("Startup task: " + ex.Message); }
    }

    /// <summary>Turn start-at-sign-in on or off. Returns null when it's done, or a sentence saying why Windows didn't do it.</summary>
    public static async Task<string?> SetAsync(bool on)
    {
        if (!AppPackage.Packaged) { SetRunKey(on); return null; }
        var task = await Windows.ApplicationModel.StartupTask.GetAsync(TaskId);
        var state = task.State;
        if (on && state == Windows.ApplicationModel.StartupTaskState.Disabled) state = await task.RequestEnableAsync();
        else if (!on && state == Windows.ApplicationModel.StartupTaskState.Enabled) { task.Disable(); state = task.State; }
        _task = IsOn(state);
        Log.Info($"Startup task → {state}");
        return Problem(state, on);
    }

    internal static bool IsOn(Windows.ApplicationModel.StartupTaskState state) =>
        state is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;

    /// <summary>What to tell someone whose switch Windows didn't follow; null when the task ended up as they asked.</summary>
    internal static string? Problem(Windows.ApplicationModel.StartupTaskState state, bool wanted) => (wanted, state) switch
    {
        _ when IsOn(state) == wanted => null,
        (true, Windows.ApplicationModel.StartupTaskState.DisabledByUser) =>
            Lang.T("WinOrbit was switched off in Windows' Startup apps, and only you can switch it back on there: Settings › Apps › Startup."),
        (true, Windows.ApplicationModel.StartupTaskState.DisabledByPolicy) => Lang.T("A policy on this PC (set by your organisation or an administrator) stops apps from starting at sign-in."),
        (false, Windows.ApplicationModel.StartupTaskState.EnabledByPolicy) => Lang.T("A policy on this PC (set by your organisation or an administrator) starts WinOrbit at sign-in."),
        _ => Lang.T("Windows didn't change it. Try Settings › Apps › Startup."),
    };

    private static void SetRunKey(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (on) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --startup");
        else if (k.GetValue(Name) is not null) k.DeleteValue(Name);
    }

    /// <summary>The app used to be called Glasswave: replace its start-up entry with ours, keeping the user's choice.</summary>
    public static void MigrateLegacy()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key, true);
            const string legacy = "Glass" + "wave";
            if (k?.GetValue(legacy) is null) return;
            k.DeleteValue(legacy);
            if (!Environment.ProcessPath!.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase)) SetRunKey(true);
        }
        catch (Exception ex) { Log.Warn("Old start-up entry: " + ex.Message); }
    }
}

/// <summary>Reputable third-party tools for the parts of Windows no supported setting can restyle. Information only.</summary>
public static class ThirdParty
{
    public sealed record Tool(string Name, string What, string Url, string Note);

    public static readonly Tool[] Tools =
    {
        new("TranslucentTB", Lang.T("Makes the taskbar transparent, blurred or acrylic."), "https://github.com/TranslucentTB/TranslucentTB",
            Lang.T("Open source, available on the Microsoft Store. Works without modifying system files.")),
        new("Windhawk", Lang.T("Mods for Explorer, taskbar and Start, including rounded/floating taskbar styles."), "https://windhawk.net",
            Lang.T("Open source, but works by injecting code into Explorer. Powerful; use with care and only mods you trust.")),
        new(Lang.T("Mica For Everyone"), Lang.T("Applies Mica/Acrylic backdrops to apps that don't use them."), "https://github.com/MicaForEveryone/MicaForEveryone",
            Lang.T("Open source. Uses documented DWM attributes on other apps' windows; some apps render oddly.")),
        new("Rainmeter", Lang.T("Skinnable desktop widgets — WinOrbit manages it on the Rainmeter page."), "https://www.rainmeter.net",
            Lang.T("Open source (GPL). WinOrbit never installs it for you.")),
    };

    public static void Open(string url)
    {
        // Opens in the user's own browser. WinOrbit itself makes no network request here.
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { Log.Warn("Open url: " + ex.Message); }
    }
}
