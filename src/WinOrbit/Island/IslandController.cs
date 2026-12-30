using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// Optional download activity: watches the Downloads folder for browsers' temporary files.
/// Opt-in, local only, and it reads nothing but file names.
/// </summary>
public sealed class DownloadWatcher : IDisposable
{
    private static readonly string[] TempExtensions = { ".crdownload", ".part", ".download", ".opdownload", ".partial" };
    private FolderWatch? _watch;
    private readonly Dispatcher _ui;
    private readonly Dictionary<string, DateTime> _active = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _stale;

    /// <summary>The name of the download on show, or null when none runs.</summary>
    public string? Active { get; private set; }
    private string? _shown;   // its temporary file
    /// <summary>The newest finished download since WinOrbit started, and when it was done.</summary>
    internal (string Path, DateTime At)? Last { get; private set; }
    /// <summary>The full path of the file that has just finished, while <see cref="Changed"/> runs.</summary>
    public string? JustCompletedPath { get; private set; }
    public event Action? Changed;

    public DownloadWatcher(Dispatcher ui)
    {
        _ui = ui;
        _stale = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _stale.Tick += (_, _) => Sweep();
    }

    public void SetEnabled(bool on)
    {
        if (on == (_watch?.On == true)) return;
        if (!on) { _watch?.Dispose(); _active.Clear(); _stale.Stop(); Active = null; Last = null; return; }
        _watch ??= new FolderWatch("Download watcher", Folder, NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite, w =>
        {
            w.Created += (_, e) => _ui.BeginInvoke(() => Touch(e.FullPath));
            w.Changed += (_, e) => _ui.BeginInvoke(() => Touch(e.FullPath));
            w.Deleted += (_, e) => _ui.BeginInvoke(() => Finish(e.FullPath, null));
            w.Renamed += (_, e) => _ui.BeginInvoke(() => Finish(e.OldFullPath, e.FullPath));
        }, _ui);
        _watch.Start();
    }

    /// <summary>Where Windows says it is: many keep it on another drive.</summary>
    private static string Folder() => Native.KnownFolder(new Guid("374DE290-123F-4565-9164-39C4925E467B")) is { Length: > 0 } dir ? dir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    private static bool IsTemp(string path) => TempExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private void Touch(string path)
    {
        if (!IsTemp(path)) return;
        _active[path] = DateTime.UtcNow;
        var changed = Name(Shown(_shown, _active));
        _stale.Start();
        if (changed) Changed?.Invoke();
    }

    /// <summary>Makes this the download on show. Returns whether its name changed.</summary>
    private bool Name(string path)
    {
        _shown = path;
        var name = Path.GetFileNameWithoutExtension(path);
        if (name.StartsWith("Unconfirmed", StringComparison.OrdinalIgnoreCase)) name = Lang.T("Downloading…");
        var changed = Active != name;
        Active = name;
        return changed;
    }

    /// <summary>
    /// The file to show: the one already on show for as long as it is still downloading, so that two downloads don't
    /// take turns; else the one written to last.
    /// </summary>
    internal static string Shown(string? shown, IReadOnlyDictionary<string, DateTime> active) =>
        shown is not null && active.ContainsKey(shown) ? shown : active.MaxBy(x => x.Value).Key;

    private void Finish(string oldPath, string? newPath)
    {
        var known = _active.Remove(oldPath);
        var (moved, completed) = Renamed(oldPath, newPath);
        if (moved is not null) { Touch(moved); return; }
        if (!known && completed is null) return;
        JustCompletedPath = completed;
        if (completed is not null) Last = (completed, DateTime.Now);
        if (_active.Count == 0) { Active = null; _stale.Stop(); }
        else Name(Shown(_shown, _active));
        Changed?.Invoke();
        JustCompletedPath = null;
    }

    /// <summary>
    /// What a rename (or, with no new path, a removal) of a file means: a browser giving its unfinished file another name, or
    /// a finished download. A finished one counts even after it was quiet for so long that it had been given up on.
    /// </summary>
    internal static (string? Moved, string? Completed) Renamed(string oldPath, string? newPath) =>
        newPath is null || !IsTemp(oldPath) ? (null, null) : IsTemp(newPath) ? (newPath, null) : (null, newPath);

    private void Sweep()
    {
        foreach (var key in _active.Where(kv => (DateTime.UtcNow - kv.Value).TotalSeconds > 20 || !File.Exists(kv.Key)).Select(kv => kv.Key).ToList()) _active.Remove(key);
        if (_active.Count == 0) { Active = null; _stale.Stop(); Changed?.Invoke(); }
        else if (Name(Shown(_shown, _active))) Changed?.Invoke();
    }

    public void Dispose() { _watch?.Dispose(); _stale.Stop(); }
}

/// <summary>Creates one island per target display and keeps them in sync with settings.</summary>
public sealed class IslandController
{
    private readonly List<IslandWindow> _windows = new();
    public DownloadWatcher Downloads { get; }
    public ScreenshotWatcher Screenshots { get; }
    public RainAlerts Rain { get; }
    internal Upkeep Upkeep { get; }
    public KeyboardLanguage Language { get; }
    /// <summary>Cards from your scripts and apps (opt-in local pipe).</summary>
    public IslandPipe Pipe { get; }
    /// <summary>Coding-agent sessions reported through the pipe (in memory only).</summary>
    public AgentBoard Agents { get; } = new();
    /// <summary>Live activities scripts and apps run through the pipe (in memory only).</summary>
    public ActivityBoard Activities { get; } = new();
    private DispatcherTimer? _activityPrune, _agentPrune;
    /// <summary>Windows notifications (opt-in), read through Windows' notification listener.</summary>
    public WinNotifications Notes { get; }
    public IReadOnlyList<IslandWindow> Windows => _windows;

    internal IslandFeedback Feedback { get; }
    /// <summary>The dot that goes once round the screen during a focus session (opt-in).</summary>
    internal OneLap Lap { get; }
    /// <summary>Quiet, or out of sight, for a while.</summary>
    internal IslandRest Rest { get; } = new();
    /// <summary>What waits for an answer, for every screen.</summary>
    internal Reminders Reminders { get; }
    private readonly DispatcherTimer _restEnds;

    public IslandController(Dispatcher ui)
    {
        Feedback = new IslandFeedback(this, ui);
        Lap = new OneLap(ui, LapFrom);
        _restEnds = new DispatcherTimer(DispatcherPriority.Background, ui);
        _restEnds.Tick += (_, _) => { _restEnds.Stop(); Rest.Check(); WaitForRest(); };
        Rest.Changed += () => { WaitForRest(); foreach (var w in _windows) { w.ApplyVisibility(); w.WaitingChanged(); } };
        Reminders = new Reminders(ui);
        Reminders.List.Changed += () => { foreach (var w in _windows) w.WaitingChanged(); };
        Rest.Over += (missed, quiet) =>
        {
            if (missed.Length > 0)
            {
                foreach (var w in Telling()) w.TellMissed(missed);
            }
            else if (quiet && !Rest.Away && !Rest.Quiet) Peek(Glyph.Moon, Lang.T("No longer quiet"));
        };
        Hub.Privacy.Changed += FollowCall;
        Downloads = new DownloadWatcher(ui);
        Screenshots = new ScreenshotWatcher(ui);
        Rain = new RainAlerts(ui);
        Upkeep = new Upkeep(ui);
        Language = new KeyboardLanguage(ui);
        Pipe = new IslandPipe(ui);
        Notes = new WinNotifications(ui);
        Notes.Arrived += n => { foreach (var w in _windows) w.NotificationArrived(n); };
        Notes.Changed += () => { foreach (var w in _windows) w.OnNotificationsChanged(); };
        Pipe.Received += ShowAppCard;
        Pipe.AgentReceived += e => { if (Hub.Settings.Island.CodingAgents) Agents.Apply(e); };
        Agents.NeedsYou += s => { foreach (var w in _windows) w.AgentNeedsYou(s); };
        Agents.Finished += s => { foreach (var w in _windows) w.AgentFinished(s); };
        Agents.Changed += () =>
        {
            // One check a minute for sessions whose window was closed, only while there are some.
            _agentPrune ??= new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => Agents.Prune(), ui);
            if (Agents.Sessions.Count > 0) _agentPrune.Start(); else _agentPrune.Stop();
            foreach (var w in _windows) w.OnAgentsChanged();
        };
        Pipe.ActivityHandler = (sender, u) => Hub.Settings.Island.AppActivities ? Activities.Apply(sender, u, DateTime.UtcNow) : "error: live activities from scripts and apps are turned off in WinOrbit";
        Activities.Changed += () =>
        {
            // One check a minute for activities nobody updates any more, only while there are some.
            _activityPrune ??= new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => Activities.Prune(DateTime.UtcNow), ui);
            if (Activities.Items.Count > 0) _activityPrune.Start(); else _activityPrune.Stop();
            foreach (var w in _windows) w.OnActivitiesChanged();
        };
        Activities.Finished += a => { foreach (var w in _windows) w.ActivityFinished(a); };
        Activities.NeedsYou += a => { foreach (var w in _windows) w.ActivityNeedsYou(a); };
        Hub.Shell.DisplayChanged += () => ui.BeginInvoke(DispatcherPriority.Background, Apply);
        Hub.Shell.WorkAreaChanged += () => ui.BeginInvoke(DispatcherPriority.Background, () => { foreach (var w in _windows) w.Place(); });
    }

    private static bool CallsForQuiet => Hub.Settings.Island is { Enabled: true, QuietInCalls: true } && Hub.Privacy.Microphone.Count > 0;
    private void FollowCall() => Rest.Call(CallsForQuiet);

    /// <summary>One timer for the moment a rest ends; an hour at most, so that a changed clock is noticed.</summary>
    private void WaitForRest()
    {
        _restEnds.Stop();
        if (Rest.Next is not { } next) return;
        _restEnds.Interval = TimeSpan.FromMilliseconds(Math.Clamp(next.TotalMilliseconds + 50, 50, 3_600_000));
        _restEnds.Start();
    }

    /// <summary>"Keep quiet" and "Hide the island" for the island's menu and the tray's.</summary>
    internal IEnumerable<MenuItem> RestMenus(Action hideForGood)
    {
        var (now, h24) = (DateTime.Now, Hub.Settings.General.Use24Hour);
        static MenuItem Item(string header, Action run) { var i = new MenuItem { Header = header }; i.Click += (_, _) => run(); return i; }
        MenuItem Lengths(string header, bool hide)
        {
            var menu = new MenuItem { Header = header };
            menu.Items.Add(Item(Lang.T("For an hour"), () => Launcher.RestCommand.StartFor(hide, 1)));
            menu.Items.Add(Item(Lang.T("For three hours"), () => Launcher.RestCommand.StartFor(hide, 3)));
            menu.Items.Add(Item(Lang.F($"Until {IslandRest.Said(IslandRest.Morning(now), now, h24)}"), () => Launcher.RestCommand.Start(hide, IslandRest.Morning(DateTime.Now))));
            if (hide) return menu;
            var calls = Item(Lang.T("Quiet during calls"), () => { Hub.Settings.Island.QuietInCalls ^= true; Hub.Store.Save(); FollowCall(); });
            calls.IsChecked = Hub.Settings.Island.QuietInCalls;
            menu.Items.Add(new Separator());
            menu.Items.Add(calls);
            return menu;
        }
        yield return Rest.QuietUntil is { } quiet ? Item(Lang.F($"End quiet (until {IslandRest.Said(quiet, now, h24)})"), Rest.EndQuiet) : Lengths(Lang.T("Keep quiet"), false);
        if (Rest.AwayUntil is { } away) { yield return Item(Lang.F($"Bring the island back (hidden until {IslandRest.Said(away, now, h24)})"), Rest.ComeBack); yield break; }
        var hidden = Lengths(Lang.T("Hide the island"), true);
        hidden.Items.Add(new Separator());
        hidden.Items.Add(Item(Lang.T("Until I turn it back on"), hideForGood));
        yield return hidden;
    }

    public void Apply()
    {
        var s = Hub.Settings.Island;
        Downloads.SetEnabled(s.Enabled && s.WatchDownloads);
        Screenshots.SetEnabled(s.Enabled && s.ScreenshotCards);
        Upkeep.SetEnabled(s.Enabled && s.UpkeepAlerts);
        Rain.SetEnabled(s.Enabled && (s.RainAlerts || s.WeatherInGlass == "Weather"));
        Language.SetEnabled(s.Enabled && s.LanguageAlerts);
        Notes.SetEnabled(s.Enabled && s.Notifications);
        Pipe.Cards = s.AppCards;
        Pipe.Agents = s.CodingAgents;
        Pipe.Activities = s.AppActivities;
        Pipe.SetEnabled(s.Enabled && (s.AppCards || s.CodingAgents || s.AppActivities));
        if (!s.CodingAgents || !s.Enabled) Agents.Clear();   // turning it off forgets every session at once
        if (!s.AppActivities || !s.Enabled) { if (Activities.Items.Any(a => a.Sender != PreviewSender)) Activities.Clear(); }
        Hub.Devices?.Apply();
        FollowCall();
        var targets = !s.Enabled ? new List<string>()
            : s.Monitor == "all" ? Monitors.All().Select(m => m.Device).ToList()
            : new List<string> { s.Monitor == "primary" ? Monitors.Primary.Device : Monitors.Find(s.Monitor).Device };

        foreach (var w in _windows.Where(w => !targets.Contains(w.Device)).ToList()) { w.Close(); _windows.Remove(w); }
        foreach (var device in targets.Where(d => _windows.All(w => w.Device != d)))
        {
            var w = new IslandWindow(device, Downloads);
            _windows.Add(w);
            w.Show();
        }
        foreach (var w in _windows) w.ApplySettings();
        Feedback.Apply();
        Lap.Apply();
        Reminders.Apply();
    }

    /// <summary>One Lap keeps to one island: the one on this screen, else the open one, where Start was pressed, else the main screen's.</summary>
    private LapStart? LapFrom(string? device) =>
        (_windows.FirstOrDefault(w => w.Device == device) ?? _windows.FirstOrDefault(w => w.IsOpen)
            ?? _windows.FirstOrDefault(w => w.Device == Monitors.Primary.Device) ?? _windows.FirstOrDefault())?.LapFrom();

    /// <summary>Every island that can show a card now. With none free, one owes it (if possible one you can see), and shows it once it is back or closed.</summary>
    private List<IslandWindow> Telling() => _windows.Where(w => w.CanSay).ToList() is { Count: > 0 } free ? free : [.. _windows.OrderByDescending(w => w.IsVisible).Take(1)];

    /// <summary>The island to open when you ask for it: the one on the pointer's display, else one you can see. Hidden for a while, it comes back early.</summary>
    private IslandWindow? Called()
    {
        if (_windows.Count == 0) return null;
        if (Rest.Away) Rest.ComeBack();
        Native.GetCursorPos(out var p);
        var device = Monitors.FromPoint(p.X, p.Y).Device;
        return _windows.FirstOrDefault(w => w.Device == device && w.IsVisible) ?? _windows.FirstOrDefault(w => w.IsVisible) ?? _windows[0];
    }

    /// <param name="tab">Open on this tab, and close only from it.</param>
    public void Toggle(bool keyboard, string? tab = null) => Called()?.Toggle(keyboard, tab);

    /// <summary>Opens the island on this tab, or just opens it when the tab isn't among the user's own.</summary>
    internal void OpenTab(string tab) => Called()?.ExpandOn(tab);
    public void Expand() => Called()?.Expand(false);
    /// <summary>The answer to something done on the island itself, also while it is open.</summary>
    public void Say(string glyph, string text) { foreach (var w in _windows) w.Say(glyph, text, 3); }
    public void Peek(string glyph, string text) { foreach (var w in _windows) w.Peek(glyph, text); }
    /// <summary>Windows' microphone mute on or off, and every island says so. When none can, two notes do.</summary>
    /// <param name="shown">Whoever asks shows the answer itself.</param>
    public void ToggleMic(bool shown = false)
    {
        var muted = Audio.GetMicMute();
        if (muted is { } was) Audio.SetMicMute(!was);
        var now = Audio.GetMicMute();
        var worked = now != muted;
        foreach (var w in _windows) shown |= w.MicChanged(now, worked);
        if (!shown) MicTone.Play(worked ? now : null);
    }
    /// <summary>One of WinOrbit's own cards (an update is out, say); clicking it runs <paramref name="onClick"/>.</summary>
    public void Card(string glyph, string title, string subtitle, Color color, double seconds, Action onClick)
    {
        foreach (var w in Telling()) w.ShowOrOwe(() => w.ShowCard(glyph, title, subtitle, color, seconds, onClick: onClick));
    }
    /// <summary>WinOrbit did something by itself: what, why, and one way to answer.</summary>
    internal void Card(string glyph, string title, string subtitle, double seconds, (string Name, Action Do) action)
    {
        foreach (var w in _windows) w.ShowCard(glyph, title, subtitle, w.AccentColor(), seconds, actions: [(Design.Glyph.Undo, action.Name, action.Do)]);
    }
    /// <summary>A desk being saved or put back: its picture on every island, each pane filling as its window lands.</summary>
    internal void DeskCard(Services.WindowPlaces.Run run, string title, string subtitle, double seconds, (string Name, Action Do)? action = null)
    {
        foreach (var w in _windows)
            w.ShowCard(Design.Glyph.Tiles, title, subtitle, w.AccentColor(), seconds, picture: new Design.DeskMap(run, 78, 44), actions: action is { } a ? [("", a.Name, a.Do)] : null);
    }
    /// <summary>A screenshot or recording WinOrbit made: its card on every island that is free. False when there is no island.</summary>
    public bool Captured(string? path, ImageSource? thumb, bool video, string detail, bool copied = false)
    {
        foreach (var w in Telling()) w.ShowCaptured(path, thumb, video, detail, copied);
        return _windows.Count > 0;
    }
    /// <summary>Where the island on <paramref name="device"/> is (screen pixels), or null when that display has none showing.</summary>
    public Point? CapsuleOn(string device) => _windows.FirstOrDefault(w => w.Device == device)?.CapsuleCentre();
    /// <summary>The same, with its size.</summary>
    internal Rect? PillOn(string device) => _windows.FirstOrDefault(w => w.Device == device)?.PillBounds();
    /// <summary>A small pulse of the island on that screen.</summary>
    internal void Nod(string device) => _windows.FirstOrDefault(w => w.Device == device)?.Nod();
    /// <summary>Some island is on screen, so it can show a recording's stop button.</summary>
    public bool Showing => _windows.Any(w => w.IsVisible);
    /// <summary>An island came into sight or went out of it.</summary>
    internal event Action? ShowingChanged;
    internal void TellShowing() => ShowingChanged?.Invoke();
    public void Centre() { foreach (var w in _windows) w.Centre(); }
    public void EditControls() => Called()?.EditControls();
    public void Demo(string what)
    {
        if (what == "activity") { DemoActivity(); return; }
        if (what == "lap") { Lap.Preview(); return; }
        foreach (var w in _windows) w.Demo(what);
    }

    /// <summary>The sender name of the Preview's pretend activity (shown even while the switch is off).</summary>
    internal const string PreviewSender = "Preview";
    private DispatcherTimer? _activityDemo;

    /// <summary>
    /// Preview: a pretend "Backup" fills its ring over seven seconds, then finishes with a card, exactly as a script
    /// sending updates would. Real activities are left alone.
    /// </summary>
    private void DemoActivity()
    {
        if (_activityDemo is not null) return;
        var start = DateTime.UtcNow;
        ActivityUpdate Step(double p) => new("backup", ActivityState.Running, Lang.T("Backup"), Lang.T("Photos to the NAS"), "cloud", "teal", ActivityLook.Progress, p, "", default);
        Activities.Apply(PreviewSender, Step(0), start);
        _activityDemo = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) =>
        {
            var now = DateTime.UtcNow;
            var t = (now - start).TotalSeconds / 7;
            if (t < 1) { Activities.Apply(PreviewSender, Step(t), now); return; }
            _activityDemo!.Stop();
            _activityDemo = null;
            Activities.Apply(PreviewSender, new ActivityUpdate("backup", ActivityState.Done, Lang.T("Backup finished"), Lang.T("740 photos"), null, null, null, 0, "", default), now);
        }, Dispatcher.CurrentDispatcher);
        _activityDemo.Start();
    }
    public void PreviewSize() { if (_windows.Count > 0) _windows[0].PreviewSize(); }

    /// <summary>Whether another island (on another display) still shows the Usage tab, so its file watch must stay.</summary>
    public bool AnyShowingUsage(IslandWindow except) => _windows.Any(w => w != except && w.ShowingUsage);
    /// <summary>Files arrived on the shelf from outside the island (Explorer's Send to): confirm it on the capsule.</summary>
    public void Shelved(int added) { foreach (var w in _windows) w.ShowShelved(added); }
    /// <summary>Events changed outside the island (an import): redraw the month marks and the open day.</summary>
    public void RefreshCalendar() { foreach (var w in _windows) w.RefreshCalendar(); }
    public void CloseAll() { Lap.Close(); Feedback.Close(); Pipe.SetEnabled(false); foreach (var w in _windows.ToList()) w.Close(); _windows.Clear(); }

    /// <summary>
    /// A card from the local pipe. The sending program's name always leads the second line, so a card can't pass
    /// itself off as one of WinOrbit's own; the card has no click action, link or buttons.
    /// </summary>
    private void ShowAppCard(PipeCard card)
    {
        if (!Hub.Settings.Island.AppCards || Rest.Holds("app card")) return;
        var (glyph, color) = AppCardLook(card.Icon);
        var line = card.Text.Length > 0 ? $"{card.Sender} · {card.Text}" : card.Sender;
        foreach (var w in _windows) w.ShowCard(glyph, card.Title, line, color, card.Seconds);
    }

    internal static (string Glyph, Color Color) AppCardLook(string icon) => icon switch
    {
        "done" => ("", Color.FromRgb(0x34, 0xC7, 0x59)),
        "warning" => ("", Color.FromRgb(0xFF, 0x9F, 0x0A)),
        "error" => ("", Color.FromRgb(0xFF, 0x45, 0x3A)),
        "bell" => ("", Color.FromRgb(0x5E, 0x9E, 0xFF)),
        _ => ("", Color.FromRgb(0x5E, 0x9E, 0xFF)),
    };
}
