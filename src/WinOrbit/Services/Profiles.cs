using System.Globalization;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Services;

/// <summary>
/// Desktop profiles: a theme + island configuration + widget layout + motion preference, saved and switched as one.
/// Automation (time of day, fullscreen apps, specific apps) is off until the user turns it on.
/// </summary>
public sealed class ProfileService
{
    public List<Profile> UserProfiles { get; } = new();
    public IEnumerable<Profile> All => BuiltIn.Concat(UserProfiles);
    public string ActiveId => Hub.Settings.ActiveProfileId;
    public event Action? Changed;

    private readonly DispatcherTimer _timeRules = new();
    private string? _beforeAutomaticId;      // profile to return to when a fullscreen/app rule stops matching
    private bool _ruleActive;
    private (string Id, DateTime Until)? _refused;   // you went back from this one: its rule leaves you alone for a while

    public ProfileService()
    {
        _timeRules.Tick += (_, _) => EvaluateTimeRules();
    }

    public void Load()
    {
        UserProfiles.Clear();
        UserProfiles.AddRange(Hub.Store.LoadUserProfiles().Where(p => !p.BuiltIn));
        _beforeAutomaticId = null;
        _ruleActive = false;
        _refused = null;
        Hub.Foreground.FullscreenChanged -= EvaluateEventRules;
        Hub.Foreground.ForegroundChanged -= EvaluateEventRules;
        Hub.Foreground.FullscreenChanged += EvaluateEventRules;
        Hub.Foreground.ForegroundChanged += EvaluateEventRules;
        ArmTimeRules();
    }

    public Profile? Find(string id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>Snapshot what is on screen right now as a profile (not yet saved).</summary>
    public static Profile Capture(string name) => new()
    {
        Name = name,
        ThemeId = Hub.Settings.ActiveThemeId,
        Island = ForDesktop(Hub.Settings.Island, new IslandSettings()),
        Widgets = Hub.Settings.Widgets.Select(w => w.Clone()).ToList(),
        Layout = Hub.Settings.Layout.Clone(),
        ReducedMotion = Hub.Settings.General.ReducedMotion
    };

    public Profile SaveCurrentAs(string name)
    {
        var p = Capture(name);
        Hub.Store.SaveProfile(p);
        UserProfiles.Add(p);
        Hub.Settings.ActiveProfileId = p.Id;
        Hub.Store.Save();
        Changed?.Invoke();
        return p;
    }

    public void UpdateFromCurrent(Profile p)
    {
        if (p.BuiltIn) return;
        var c = Capture(p.Name);
        c.Id = p.Id;
        c.Glyph = p.Glyph;
        c.Description = p.Description;
        c.Brightness = p.Brightness;
        Hub.Store.SaveProfile(c);
        p.ThemeId = c.ThemeId; p.Island = c.Island; p.Widgets = c.Widgets; p.Layout = c.Layout; p.ReducedMotion = c.ReducedMotion;
        Changed?.Invoke();
    }

    public void Rename(Profile p, string name)
    {
        if (p.BuiltIn) return;
        var updated = Json.Clone(p);
        updated.Name = name;
        Hub.Store.SaveProfile(updated);
        p.Name = name;
        Changed?.Invoke();
    }

    public void Delete(Profile p)
    {
        if (p.BuiltIn) return;
        Hub.Store.DeleteProfile(p);
        UserProfiles.RemoveAll(x => x.Id == p.Id);
        if (Hub.Settings.ActiveProfileId == p.Id) Hub.Settings.ActiveProfileId = "";
        Hub.Store.Save();
        Changed?.Invoke();
    }

    public Profile Duplicate(Profile p, string name)
    {
        var copy = Json.Clone(p);
        copy.Id = Guid.NewGuid().ToString("N")[..10];
        copy.Name = name;
        copy.BuiltIn = false;
        foreach (var w in copy.Widgets) w.Id = Guid.NewGuid().ToString("N")[..10];
        Hub.Store.SaveProfile(copy);
        UserProfiles.Add(copy);
        Changed?.Invoke();
        return copy;
    }

    /// <summary>Keep the desktop as it is now for "Restore previous desktop" (before a profile or a desktop set replaces it).</summary>
    public void RememberCurrent()
    {
        var s = Hub.Settings;
        s.Previous = Capture("Previous desktop");
        s.Previous.Id = s.ActiveProfileId;
    }

    public void NotifyChanged() => Changed?.Invoke();

    /// <summary>Switch the whole desktop to a profile. The previous state is kept for "Restore previous".</summary>
    /// <param name="why">What made a rule choose it; the island then says so and offers the way back.</param>
    public void Apply(Profile p, bool automatic = false, string? why = null)
    {
        var s = Hub.Settings;
        if (!automatic && p.Id != ActiveId) Refuse();
        RememberCurrent();
        s.ActiveSetId = "";
        var copy = Json.Clone(p);

        // Built-in profiles describe widgets with placeholder positions; place them on the primary display.
        if (p.BuiltIn) LayoutBuiltIn(copy);
        foreach (var w in copy.Widgets) if (string.IsNullOrEmpty(w.Monitor)) w.Monitor = Monitors.Primary.Device;

        s.ActiveThemeId = copy.ThemeId;
        s.Island = ForDesktop(copy.Island, s.Island);
        s.Widgets = copy.Widgets;
        s.Layout = copy.Layout;
        s.General.ReducedMotion = copy.ReducedMotion;
        s.ActiveProfileId = p.Id;
        Hub.Store.Save();
        Hub.ApplyAll();
        ApplyBrightness(copy.Brightness);
        Log.Info($"Profile applied: {p.Name}{(automatic ? " (automation)" : "")}");
        Changed?.Invoke();
        if (why is null) Hub.Island.Peek(Glyph.Profiles, Lang.F($"{p.Name} profile"));
        else Hub.Island.Card(Glyph.Profiles, Lang.F($"{p.Name} profile"), why, 7, (Lang.T("Go back"), RestorePrevious));
    }

    /// <summary>A profile by id or by name, ignoring case and spaces ("lofi", "Lo-fi", "night").</summary>
    internal static Profile? Find(IEnumerable<Profile> all, string key)
    {
        static string Norm(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        var k = Norm(key);
        if (k.Length == 0) return null;
        var list = all.ToList();
        return list.FirstOrDefault(p => Norm(p.Id) == k) ?? list.FirstOrDefault(p => Norm(p.Name) == k);
    }

    /// <summary>
    /// What a profile does to the screen brightness: its own level (remembering the current one first, unless one is
    /// already remembered), or, for a profile without one, the remembered level back, so leaving Night undims the screen.
    /// </summary>
    internal static (int? Set, bool RememberFirst, bool Forget) BrightnessPlan(int? profile, int? remembered) =>
        profile is { } b ? (b, remembered is null, false)
        : remembered is { } back ? (back, false, true)
        : (null, false, false);

    private void ApplyBrightness(int? profile)
    {
        var s = Hub.Settings;
        var (set, rememberFirst, forget) = BrightnessPlan(profile, s.BrightnessBeforeProfile);
        if (forget) { s.BrightnessBeforeProfile = null; Hub.Store.Save(); }
        if (set is not { } level) return;
        var ui = System.Windows.Application.Current.Dispatcher;
        _ = Task.Run(() =>
        {
            var before = rememberFirst ? Brightness.Get() : null;
            Brightness.Set(level);
            if (before is { } n) ui.BeginInvoke(() => { s.BrightnessBeforeProfile = n; Hub.Store.Save(); });
        });
    }

    // Profiles (including automatic switches and old snapshots) cannot grant or revoke access.
    internal static IslandSettings ForDesktop(IslandSettings saved, IslandSettings current)
    {
        var next = saved.Clone();
        next.ClipboardHistory = current.ClipboardHistory;
        next.AppCards = current.AppCards;
        next.AppActivities = current.AppActivities;
        next.Notifications = current.Notifications;
        next.NotificationText = current.NotificationText;
        next.AiUsage = current.AiUsage;
        next.ShelfSendTo = current.ShelfSendTo;
        next.WatchDownloads = current.WatchDownloads;
        next.ScreenshotCards = current.ScreenshotCards;
        next.CodingAgents = current.CodingAgents;
        next.ClipboardHours = current.ClipboardHours;
        next.ClipboardForgetOnLock = current.ClipboardForgetOnLock;
        next.UsbAlerts = current.UsbAlerts;
        next.LanguageAlerts = current.LanguageAlerts;
        next.Looks = [.. current.Looks];   // looks belong to the person, not to one desktop
        return next;
    }

    public bool CanRestorePrevious => Hub.Settings.Previous is not null;

    /// <summary>You chose something else while a rule had its way: it doesn't switch back at the next change of window.</summary>
    private void Refuse()
    {
        if (!_ruleActive) return;
        _refused = (ActiveId, DateTime.UtcNow + RefusalLasts);
        _ruleActive = false;
    }

    internal static readonly TimeSpan RefusalLasts = TimeSpan.FromHours(1);
    internal static bool Refused((string Id, DateTime Until)? no, string id, DateTime now) => no is { } r && r.Id == id && now < r.Until;

    /// <summary>"photoshop.exe" as a reason to read: "Photoshop is in front".</summary>
    internal static string AppReason(string process)
    {
        var name = process.Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        return Lang.F($"{(name.Length > 0 ? char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..] : name)} is in front");
    }

    public void RestorePrevious()
    {
        Refuse();
        var prev = Hub.Settings.Previous;
        if (prev is null) return;
        var s = Hub.Settings;
        var current = Capture("Previous desktop");
        current.Id = s.ActiveProfileId;
        s.ActiveThemeId = prev.ThemeId;
        s.Island = ForDesktop(prev.Island, s.Island);
        s.Widgets = prev.Widgets;
        s.Layout = prev.Layout;
        s.General.ReducedMotion = prev.ReducedMotion;
        s.ActiveProfileId = prev.Id;
        s.ActiveSetId = "";
        s.Previous = current;
        Hub.Store.Save();
        Hub.ApplyAll();
        Changed?.Invoke();
    }

    private static void LayoutBuiltIn(Profile p)
    {
        var mon = Monitors.Primary;
        double scale = mon.Scale, margin = p.Layout.Margin * scale, gap = p.Layout.Spacing * scale;
        double right = mon.Work.Right - mon.Bounds.Left - margin, top = mon.Work.Top - mon.Bounds.Top + margin + 46 * scale;
        double y = top, centreY = mon.Bounds.Height * 0.3;
        foreach (var w in p.Widgets)
        {
            w.Monitor = mon.Device;
            if (w.Opt("place") == "center")
            {
                // Centred widgets stack down the middle (a clock with its music under it).
                w.X = Math.Round((mon.Bounds.Width - w.Width * scale) / 2);
                w.Y = Math.Round(centreY);
                centreY += w.Height * scale + gap;
                continue;
            }
            w.X = Math.Round(right - w.Width * scale);
            w.Y = Math.Round(y);
            y += w.Height * scale + gap;
        }
    }

    // ----- built-in profiles -----
    private static WidgetInstance W(string kind, double w, double h, string variant = "", params (string, string)[] opts)
    {
        var i = new WidgetInstance { Kind = kind, Width = w, Height = h, Variant = variant };
        foreach (var (k, v) in opts) i.Options[k] = v;
        return i;
    }

    public static readonly List<Profile> BuiltIn = new()
    {
        new Profile
        {
            Id = "study", Name = Lang.T("Study"), BuiltIn = true, Glyph = Glyph.Education, ThemeId = "study",
            Description = Lang.T("Clean desktop, a calm clock, focus timer and calendar. Notifications-free island."),
            Island = new IslandSettings { ShowMedia = false, PeekOnMediaChange = false, ModulesVersion = IslandSettings.LatestTabs, Modules = new() { "focus", "calendar", "notes", "media" } },
            Widgets = new() { W("clock", 260, 128, "stacked"), W("focus", 256, 264), W("calendar", 272, 268) },
            Layout = new LayoutSettings { Margin = 36, Spacing = 18 }
        },
        new Profile
        {
            Id = "gaming", Name = Lang.T("Gaming"), BuiltIn = true, Glyph = Glyph.Game, ThemeId = "gaming",
            Description = Lang.T("Island tucked away and hidden in fullscreen, a compact monitor, minimal motion."),
            Island = new IslandSettings { AutoHide = true, HideInFullscreen = true, ShowDate = false, ShowSystem = true, PeekOnMediaChange = false, ModulesVersion = IslandSettings.LatestTabs, Modules = new() { "system", "media", "controls" } },
            Widgets = new() { W("system", 272, 250, "rings") },
            Layout = new LayoutSettings(), ReducedMotion = true
        },
        new Profile
        {
            Id = "productivity", Name = Lang.T("Productivity"), BuiltIn = true, Glyph = Glyph.Work, ThemeId = "productivity",
            Description = Lang.T("Calendar, tasks, notes, media controls and a system monitor."),
            Island = new IslandSettings { ModulesVersion = IslandSettings.LatestTabs, Modules = new() { "media", "calendar", "focus", "notes", "system", "controls" } },
            Widgets = new() { W("calendar", 272, 268), W("tasks", 272, 250), W("media", 336, 128), W("system", 272, 250) },
            Layout = new LayoutSettings { Margin = 24, Spacing = 14 }
        },
        new Profile
        {
            Id = "lofi", Name = Lang.T("Lo-fi"), BuiltIn = true, Glyph = Glyph.Music, ThemeId = "neon",
            Description = Lang.T("Music up front: a big clock, a visualiser and now playing in Neon glass. New songs pop up on the island."),
            Island = new IslandSettings { ShowMedia = true, PeekOnMediaChange = true, ModulesVersion = IslandSettings.LatestTabs, Modules = new() { "media", "calendar", "controls" } },
            Widgets = new() { W("clock", 336, 160, "heavy", ("place", "center")), W("visualiser", 512, 96, "", ("place", "center")), W("media", 336, 128, "", ("place", "center")) },
            Layout = new LayoutSettings { Margin = 32, Spacing = 16 }
        },
        new Profile
        {
            Id = "minimal", Name = Lang.T("Minimal"), BuiltIn = true, Glyph = Glyph.Personalize, ThemeId = "pure-liquid-glass",
            Description = Lang.T("Just your wallpaper, one elegant clock and a quiet island."),
            Island = new IslandSettings { ShowDate = false, ShowMedia = true, ModulesVersion = IslandSettings.LatestTabs, Modules = new() { "media", "calendar", "controls" } },
            Widgets = new() { W("clock", 360, 150, "", ("place", "center")) },
            Layout = new LayoutSettings()
        },
        new Profile
        {
            Id = "night", Name = Lang.T("Night"), BuiltIn = true, Glyph = Glyph.Moon, ThemeId = "midnight",
            Description = Lang.T("Dark Midnight glass, reduced motion, dimmer display where supported."),
            Island = new IslandSettings { Opacity = 0.9, PeekOnMediaChange = false, ModulesVersion = IslandSettings.LatestTabs, Modules = new() { "media", "calendar", "controls" } },
            Widgets = new() { W("clock", 260, 128, "date") },
            Layout = new LayoutSettings(), ReducedMotion = true, Brightness = 35
        },
    };

    // ----- automation -----
    public void ArmTimeRules()
    {
        _timeRules.Stop();
        var a = Hub.Settings.Automation;
        if (!a.Enabled || !a.TimeRules.Any(r => r.Enabled)) return;
        var now = DateTime.Now;
        var next = a.TimeRules.Where(r => r.Enabled).Select(r => NextOccurrence(r.Time, now)).Min();
        _timeRules.Interval = next - now + TimeSpan.FromSeconds(1);
        _timeRules.Start();
    }

    internal static DateTime NextOccurrence(string hhmm, DateTime now)
    {
        if (!TimeSpan.TryParse(hhmm, CultureInfo.InvariantCulture, out var t)) t = TimeSpan.FromHours(22);
        var today = now.Date + t;
        return today > now ? today : today.AddDays(1);
    }

    /// <summary>The time rule whose time most recently passed (today or yesterday).</summary>
    internal static TimeRule? CurrentTimeRule(IEnumerable<TimeRule> rules, DateTime now)
    {
        TimeRule? best = null; var bestAt = DateTime.MinValue;
        foreach (var r in rules.Where(r => r.Enabled))
        {
            if (!TimeSpan.TryParse(r.Time, CultureInfo.InvariantCulture, out var t)) continue;
            var at = now.Date + t;
            if (at > now) at = at.AddDays(-1);
            if (at > bestAt) { best = r; bestAt = at; }
        }
        return best;
    }

    private void EvaluateTimeRules()
    {
        var a = Hub.Settings.Automation;
        if (a.Enabled && !_ruleActive && CurrentTimeRule(a.TimeRules, DateTime.Now) is { } r && Find(r.ProfileId) is { } p && p.Id != ActiveId)
            Apply(p, true, Lang.F($"It's past {Fmt.Said(DateTime.Today + (TimeSpan.TryParse(r.Time, CultureInfo.InvariantCulture, out var t) ? t : default), Hub.Settings.General.Use24Hour)}"));
        ArmTimeRules();
    }

    private void EvaluateEventRules()
    {
        var a = Hub.Settings.Automation;
        if (!a.Enabled) { _ruleActive = false; return; }
        Profile? target = null;
        var proc = Hub.Foreground.ProcessName;
        var app = a.AppRules.FirstOrDefault(r => r.Enabled && r.ProcessName.Length > 0 &&
            string.Equals(r.ProcessName.Replace(".exe", "", StringComparison.OrdinalIgnoreCase), proc, StringComparison.OrdinalIgnoreCase));
        if (app is not null) target = Find(app.ProfileId);
        else if (a.FullscreenRule && Hub.Foreground.IsFullscreen) target = Find(a.FullscreenProfileId);

        if (target is not null)
        {
            if (target.Id == ActiveId || Refused(_refused, target.Id, DateTime.UtcNow)) return;
            if (!_ruleActive) _beforeAutomaticId = ActiveId;
            _ruleActive = true;
            Apply(target, true, app is not null ? AppReason(app.ProcessName) : Lang.T("Something is full screen"));
        }
        else if (_ruleActive && !Hub.Foreground.IsFullscreen)
        {
            _ruleActive = false;
            var back = _beforeAutomaticId is { Length: > 0 } id ? Find(id) : null;
            if (back is not null) Apply(back, true); else RestorePrevious();
        }
    }
}
