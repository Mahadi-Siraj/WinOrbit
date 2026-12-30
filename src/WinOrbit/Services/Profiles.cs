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
    private string? _rule;       // the profile the fullscreen/app rules last asked for; null while none of them matches
    private readonly Dictionary<string, DateTime> _refused = [];   // you went back from these: their rules leave you alone until then
    private TimeRule? _late;     // a time rule that fell due meanwhile: its turn comes when they end

    // What a switch does beyond the settings, also to a desktop set; tests replace both.
    internal Action Show = Hub.ApplyAll;
    internal Action<int?> Dim;
    /// <summary>"Go back" on the card about the last switch.</summary>
    internal Action GoBack;

    public ProfileService()
    {
        Dim = ApplyBrightness;
        GoBack = RestorePrevious;
        _timeRules.Tick += (_, _) => EvaluateTimeRules(DateTime.Now);
    }

    public void Load()
    {
        UserProfiles.Clear();
        UserProfiles.AddRange(Hub.Store.LoadUserProfiles().Where(p => !p.BuiltIn));
        _rule = null;   // a desktop a rule replaced before WinOrbit closed is in Settings.BeforeRule
        _late = null;
        _refused.Clear();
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

    /// <summary>
    /// Keep the desktop as it is now for "Restore previous desktop" (before a profile or a desktop set replaces it). While
    /// an app or fullscreen rule runs that is the one from before the rule, and the rule no longer brings it back.
    /// </summary>
    /// <param name="glass">Liquid glass is about to change too (a desktop set).</param>
    public void RememberCurrent(bool glass = false)
    {
        var s = Hub.Settings;
        s.Previous = s.BeforeRule ?? Snapshot();
        s.BeforeRule = null;
        if (glass) s.Previous.LiquidGlass = s.General.LiquidGlass;
    }

    /// <summary>
    /// The desktop still is as a set put it, and the one from before the set is kept: trying the next set must not
    /// replace your own desktop with something one click brings back anyway.
    /// </summary>
    public static bool OwnIsKept => Hub.Settings is { Previous: not null, BeforeRule: null, SetAsPlaced.Length: > 0 } s && s.SetAsPlaced == Print();

    /// <summary>The desktop as it stands, as one short text to compare.</summary>
    internal static string Print() => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
        new { Desktop = Snapshot(), Hub.Settings.General.LiquidGlass }, Json.Options)));

    /// <summary>The desktop as it is now, edits included, and the profile it started from.</summary>
    private static Profile Snapshot()
    {
        var now = Capture("Previous desktop");
        now.Id = Hub.Settings.ActiveProfileId;
        return now;
    }

    public void NotifyChanged() => Changed?.Invoke();

    /// <summary>Switch the whole desktop to a profile. The previous state is kept for "Restore previous".</summary>
    public void Apply(Profile p)
    {
        if (p.Id != ActiveId) Refuse();
        Replace(p);
    }

    /// <summary>
    /// Puts a profile in the place of the desktop there is. Your own desktop is kept while you try one after another:
    /// a profile nobody has changed is not worth keeping in its place.
    /// </summary>
    private void Replace(Profile p, string? why = null)
    {
        Action back = RestorePrevious;
        if (!OwnIsKept) RememberCurrent();
        else
        {
            // "Go back" on the island's card means the desktop of a moment ago, not the older one that is kept.
            var (now, set) = (Snapshot(), Hub.Settings.ActiveSetId);
            now.LiquidGlass = Hub.Settings.General.LiquidGlass;
            back = () =>
            {
                if (Hub.Settings.BeforeRule is not null) { RestorePrevious(); return; }   // an app's rule came in between
                Refuse();
                Return(now, set);
                Placed();
            };
        }
        Switch(p, why, back);
        Placed();
    }

    /// <summary>Nobody has changed the desktop since it was put there.</summary>
    private static void Placed()
    {
        Hub.Settings.SetAsPlaced = Print();
        Hub.Store.Save();
    }

    /// <param name="why">What made a rule choose it; the island then says so and offers the way back.</param>
    /// <param name="back">That way, when it is not "Restore previous desktop".</param>
    private void Switch(Profile p, string? why = null, Action? back = null)
    {
        var s = Hub.Settings;
        s.ActiveSetId = "";
        GoBack = back ?? RestorePrevious;
        var copy = Json.Clone(p);

        // Built-in profiles describe widgets with placeholder positions; place them on the primary display.
        // So does a copy of one that was never on a desktop: no widget of it has a display yet.
        if (p.BuiltIn) KeepNumbers(copy);
        if (p.BuiltIn || copy.Widgets.All(w => string.IsNullOrEmpty(w.Monitor))) LayoutBuiltIn(copy);
        foreach (var w in copy.Widgets) if (string.IsNullOrEmpty(w.Monitor)) w.Monitor = Monitors.Primary.Device;

        s.ActiveThemeId = copy.ThemeId;
        s.Island = ForDesktop(copy.Island, s.Island);
        s.Widgets = copy.Widgets;
        s.Layout = copy.Layout;
        s.General.ReducedMotion = copy.ReducedMotion;
        s.ActiveProfileId = p.Id;
        Hub.Store.Save();
        Show();
        Dim(copy.Brightness);
        Log.Info($"Profile applied: {p.Name}{(why is null ? "" : " (automation)")}");
        Changed?.Invoke();
        if (why is null) Hub.Island.Peek(Glyph.Profiles, Lang.F($"{p.Name} profile"));
        else Hub.Island.Card(Glyph.Profiles, Lang.F($"{p.Name} profile"), why, 7, (Lang.T("Go back"), GoBack));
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

    private Task _dimming = Task.CompletedTask;
    private void ApplyBrightness(int? profile) => _dimming = DimAfter(_dimming, profile, Brightness.Get, l => Brightness.Set(l));

    /// <summary>
    /// A monitor can take a second to answer. One switch after another waits its turn, and only then looks at what is
    /// remembered: leaving Night while it still dims has to find the level to go back to.
    /// </summary>
    internal static async Task DimAfter(Task earlier, int? profile, Func<int?> get, Action<int> set)
    {
        await earlier;
        try
        {
            var (level, rememberFirst, forget) = BrightnessPlan(profile, Hub.Settings.BrightnessBeforeProfile);
            if (rememberFirst && await Task.Run(get) is { } before) { Hub.Settings.BrightnessBeforeProfile = before; Hub.Store.Save(); }
            if (level is { } l) await Task.Run(() => set(l));
            if (forget) { Hub.Settings.BrightnessBeforeProfile = null; Hub.Store.Save(); }
        }
        catch (Exception ex) { Log.Warn("Brightness of a profile: " + ex.Message); }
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
        next.EventReminders = current.EventReminders;
        next.KeepReminders = current.KeepReminders;   // a rule must not throw away what waits for an answer
        next.Looks = [.. current.Looks];   // looks belong to the person, not to one desktop
        next.NotificationMuted = [.. current.NotificationMuted];   // so do the apps they silenced or hid
        next.HiddenPlayers = [.. current.HiddenPlayers];
        next.AudioReactive = current.AudioReactive;   // it listens to the speakers
        return next;
    }

    public bool CanRestorePrevious => (Hub.Settings.BeforeRule ?? Hub.Settings.Previous) is not null;

    /// <summary>You chose something else while a rule had its way: it doesn't switch back at the next change of window.</summary>
    private void Refuse()
    {
        if (_rule is not null) _refused[_rule] = DateTime.UtcNow + RefusalLasts;
    }

    internal static readonly TimeSpan RefusalLasts = TimeSpan.FromHours(1);
    internal static bool Refused(IReadOnlyDictionary<string, DateTime> no, string id, DateTime now) => no.TryGetValue(id, out var until) && now < until;

    /// <summary>"photoshop.exe" as a reason to read: "Photoshop is in front".</summary>
    internal static string AppReason(string process)
    {
        var name = process.Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        return Lang.F($"{(name.Length > 0 ? char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..] : name)} is in front");
    }

    public void RestorePrevious()
    {
        Refuse();
        var s = Hub.Settings;
        if (s.BeforeRule is { } own) { EndRule(own); return; }   // the last switch was a rule's
        if (s.Previous is not { } prev) return;
        s.Previous = Snapshot();
        if (prev.LiquidGlass is not null) s.Previous.LiquidGlass = s.General.LiquidGlass;
        Return(prev);
    }

    private void EndRule(Profile own)
    {
        Hub.Settings.BeforeRule = null;
        Return(own);
        Log.Info("The desktop from before the rule is back");
    }

    /// <summary>Back to a desktop kept by <see cref="Snapshot"/>.</summary>
    private void Return(Profile to, string set = "")
    {
        var s = Hub.Settings;
        s.ActiveThemeId = to.ThemeId;
        s.Island = ForDesktop(to.Island, s.Island);
        s.Widgets = to.Widgets;
        s.Layout = to.Layout;
        s.General.ReducedMotion = to.ReducedMotion;
        if (to.LiquidGlass is { } glass) s.General.LiquidGlass = glass;
        s.ActiveProfileId = to.Id;
        s.ActiveSetId = set;
        Hub.Store.Save();
        Show();
        Dim(Find(to.Id)?.Brightness);
        Changed?.Invoke();
    }

    /// <summary>
    /// The widgets of a built-in profile get the same numbers in every run. What is written in a widget is kept under
    /// its number, so with the random ones a new widget has, the tasks would be out of reach after a restart.
    /// </summary>
    private static void KeepNumbers(Profile p)
    {
        var s = Hub.Settings;
        foreach (var w in p.Widgets) w.Id = $"{p.Id}-{w.Kind}";
        if (s.ActiveProfileId != p.Id) return;
        // This profile was put on the desktop when the numbers were still random: its tasks come along. A copy, because
        // the desktop kept for "Restore previous desktop" still has the old widget.
        var tasks = Hub.Store.Data.Tasks;
        foreach (var w in p.Widgets.Where(w => w.Kind == "tasks" && s.Widgets.All(o => o.Id != w.Id)))
        {
            if (tasks.TryGetValue(w.Id, out var has) && has is { Count: > 0 }) continue;
            if (s.Widgets.Find(o => o.Kind == w.Kind) is not { } old || !tasks.TryGetValue(old.Id, out var list) || list is not { Count: > 0 }) continue;
            tasks[w.Id] = Json.Clone(list);
            Hub.Store.SaveData();
        }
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
    private DateTime? _due;

    /// <summary>
    /// Windows' clock or time zone changed. A rule whose time the clock has jumped past is due now (the next occurrence
    /// would already be tomorrow's); otherwise the wait is worked out again.
    /// </summary>
    internal void ClockChanged(DateTime now)
    {
        if (now >= _due) EvaluateTimeRules(now);
        else ArmTimeRules();
    }

    public void ArmTimeRules()
    {
        _timeRules.Stop();
        _due = null;
        var a = Hub.Settings.Automation;
        if (!a.Enabled || !a.TimeRules.Any(r => r.Enabled)) return;
        var now = DateTime.Now;
        var next = a.TimeRules.Where(r => r.Enabled).Select(r => NextOccurrence(r.Time, now)).Min();
        _due = next;
        _timeRules.Interval = next - now + TimeSpan.FromSeconds(1);
        _timeRules.Start();
    }

    /// <summary>
    /// A time of day. TimeSpan also reads "-05:00" and "2.05:00": such a rule would be due in the past, which the timer
    /// refuses with an exception, and WinOrbit then can't start.
    /// </summary>
    internal static bool TryTime(string? text, out TimeSpan time) =>
        TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out time) && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);

    internal static DateTime NextOccurrence(string hhmm, DateTime now)
    {
        if (!TryTime(hhmm, out var t)) t = TimeSpan.FromHours(22);
        var today = now.Date + t;
        return today > now ? today : today.AddDays(1);
    }

    /// <summary>The time rule whose time most recently passed (today or yesterday).</summary>
    internal static TimeRule? CurrentTimeRule(IEnumerable<TimeRule> rules, DateTime now)
    {
        TimeRule? best = null; var bestAt = DateTime.MinValue;
        foreach (var r in rules.Where(r => r.Enabled))
        {
            if (!TryTime(r.Time, out var t)) continue;
            var at = now.Date + t;
            if (at > now) at = at.AddDays(-1);
            if (at > bestAt) { best = r; bestAt = at; }
        }
        return best;
    }

    internal void EvaluateTimeRules(DateTime now)
    {
        var a = Hub.Settings.Automation;
        if (a.Enabled && CurrentTimeRule(a.TimeRules, now) is { } r)
        {
            if (_rule is not null || Hub.Settings.BeforeRule is not null) _late = r;
            else if (Find(r.ProfileId) is { } p && p.Id != ActiveId) Replace(p, TimeReason(r));
        }
        ArmTimeRules();
    }

    private static string TimeReason(TimeRule r) =>
        Lang.F($"It's past {Fmt.Said(DateTime.Today + (TimeSpan.TryParse(r.Time, CultureInfo.InvariantCulture, out var t) ? t : default), Hub.Settings.General.Use24Hour)}");

    /// <summary>Also asked once at start-up: the app a rule is about may be in front already.</summary>
    internal void EvaluateEventRules()
    {
        var a = Hub.Settings.Automation;
        if (!a.Enabled) { Follow(null, false, null); return; }
        Profile? target = null;
        var proc = Hub.Foreground.ProcessName;
        var app = a.AppRules.FirstOrDefault(r => r.Enabled && r.ProcessName.Length > 0 &&
            string.Equals(r.ProcessName.Replace(".exe", "", StringComparison.OrdinalIgnoreCase), proc, StringComparison.OrdinalIgnoreCase));
        if (app is not null) target = Find(app.ProfileId);
        else if (a.FullscreenRule && Hub.Foreground.IsFullscreen) target = Find(a.FullscreenProfileId);

        Follow(target, Hub.Foreground.IsFullscreen, app is not null ? AppReason(app.ProcessName) : Lang.T("Something is full screen"));
    }

    /// <summary>
    /// Follows the app and fullscreen rules. The first one to start puts the desktop as it is, edits and all, in
    /// Settings.BeforeRule (saved, so it survives a restart); others may take over; when none is left it comes back.
    /// Rules act when they start and end, not in between, so a profile picked by hand meanwhile stays.
    /// </summary>
    /// <param name="wanted">The profile the rules ask for now; null when none matches.</param>
    /// <param name="hold">Something still fills the screen, so the rule isn't over yet.</param>
    /// <param name="why">What the island says about the switch.</param>
    internal void Follow(Profile? wanted, bool hold, string? why)
    {
        if (wanted is not null && Refused(_refused, wanted.Id, DateTime.UtcNow)) (wanted, hold) = (null, false);
        var s = Hub.Settings;
        if (wanted is not null)
        {
            if (wanted.Id == _rule) return;
            _rule = wanted.Id;
            if (wanted.Id == ActiveId) return;
            if (s.BeforeRule is { } mine && mine.Id == wanted.Id) { EndRule(mine); return; }   // the user's own version of it, not the saved one
            s.BeforeRule ??= Snapshot();
            Switch(wanted, why);
            return;
        }
        if (hold || _rule is null && s.BeforeRule is null) return;
        var rule = s.Automation.Enabled && _late is { Enabled: true } t && s.Automation.TimeRules.Contains(t) ? t : null;
        var late = rule is null ? null : Find(rule.ProfileId);
        _rule = null;
        _late = null;
        if (late is not null && late.Id != (s.BeforeRule?.Id ?? ActiveId)) Replace(late, TimeReason(rule!));
        else if (s.BeforeRule is { } own)
        {
            EndRule(own);
            if (Find(own.Id) is { } p) Hub.Island.Peek(Glyph.Profiles, Lang.F($"{p.Name} profile"));
        }
    }
}
