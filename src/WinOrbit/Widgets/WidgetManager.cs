using System.Windows;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>Owns every widget window: creation, layout, z-order, visibility, pausing.</summary>
public sealed class WidgetManager
{
    private readonly Dictionary<string, WidgetWindow> _windows = new();
    private bool _paused;

    /// <summary>The set of widgets or their layout changed (for the management UI).</summary>
    public event Action? Changed;
    public void NotifyChanged() => Changed?.Invoke();

    /// <summary>The Widgets page is open: a widget that shows nothing at the moment says where it is.</summary>
    internal bool Editing { get; set { if (field == value) return; field = value; NotifyChanged(); } }

    public WidgetManager(Dispatcher ui)
    {
        Hub.Foreground.ForegroundChanged += UpdateZOrder;
        Hub.Foreground.FullscreenChanged += OnFullscreen;
        Island.MusicMode.CoveredChanged += OnFullscreen;
        Day.Dashboard.CoveredChanged += StepAside;
        Hub.Power.ScreenChanged += () => ui.BeginInvoke(() => { if (_dark != Pace.Dark) OnFullscreen(); });
        Hub.Shell.DisplayChanged += () => ui.BeginInvoke(DispatcherPriority.Background, () =>
        {
            foreach (var w in _windows.Values) w.Place();
            OnFullscreen();   // another number of screens, or a widget now on another one
        });
    }

    public IEnumerable<WidgetWindow> Windows => _windows.Values;
    public WidgetWindow? WindowOf(WidgetInstance i) => _windows.TryGetValue(i.Id, out var w) ? w : null;

    /// <summary>
    /// Give every widget the lettering of the clock (or the HUD look when matching is off or there's no clock).
    /// Widgets are rebuilt only when the lettering actually changes; the clocks themselves never are.
    /// </summary>
    public void RefreshLettering()
    {
        var s = Hub.Settings;
        var lettering = WidgetLook.LetteringFor(s.Layout.MatchClockLettering ? WidgetLook.LeadClock(s.Widgets) : null);
        if (ReferenceEquals(lettering, WidgetLook.Current)) return;
        WidgetLook.Current = lettering;
        foreach (var w in _windows.Values.Where(w => w.Kind.Id != "clock")) w.Rebuild();
    }

    /// <summary>Widgets that show the time or the date, redrawn at once when Windows' clock or time zone changes.</summary>
    internal static bool ShowsTime(string kind) => kind is "clock" or "worldclock" or "calendar" or "prayer" or "moon" or "sun" or "countdown" or "agenda" or "ambient" or "quote";

    /// <summary>Windows' clock or time zone changed: redraw the clocks and calendars now instead of at their next tick.</summary>
    public void RefreshTime()
    {
        foreach (var w in _windows.Values.Where(w => ShowsTime(w.Kind.Id))) w.Rebuild();
        StepAside();   // a remade widget runs, also behind a full-screen app or on a locked PC
    }

    /// <summary>Make the open windows match settings.</summary>
    public void Apply()
    {
        RefreshLettering();
        var s = Hub.Settings;
        var wanted = s.Layout.WidgetsVisible ? s.Widgets.Where(w => w.Visible && WidgetCatalog.Find(w.Kind) is not null && AddOns.ShowsWidget(w.Kind)).ToList() : new List<WidgetInstance>();
        foreach (var id in _windows.Keys.Where(id => wanted.All(w => w.Id != id)).ToList())
        {
            _windows[id].Close();
            _windows.Remove(id);
        }
        foreach (var inst in wanted)
        {
            if (_windows.TryGetValue(inst.Id, out var existing))
            {
                if (!ReferenceEquals(existing.Instance, inst)) { existing.Close(); _windows.Remove(inst.Id); }
                else { existing.ApplySize(); existing.Place(); existing.ApplyAppearance(); continue; }
            }
            try
            {
                var win = new WidgetWindow(inst, WidgetCatalog.Find(inst.Kind)!);
                _windows[inst.Id] = win;
                win.Show();
                if (Rests) win.SetRunning(false);
            }
            catch (Exception ex)   // one that can't be made must not take the others, or the rest of the start, with it
            {
                Log.Error($"Widget '{inst.Kind}'", ex);
                if (_windows.Remove(inst.Id, out var broken)) broken.Close();
            }
        }
        StepAside();
        Changed?.Invoke();
    }

    public WidgetInstance Add(string kindId, string? monitor = null) => Add(kindId, "", null, monitor);

    /// <summary>Add a widget in a given style (a clock style from the gallery, say), with options such as "style" = "bare".</summary>
    public WidgetInstance Add(string kindId, string variant, IReadOnlyDictionary<string, string>? options, string? monitor = null, string? sizeId = null)
    {
        var kind = WidgetCatalog.Find(kindId) ?? WidgetCatalog.All[0];
        var mon = Monitors.Find(monitor);
        var (w, h) = sizeId is null ? (kind.Width, kind.Height) : (WidgetSizes.Of(sizeId).Width, WidgetSizes.Of(sizeId).Height);
        var inst = new WidgetInstance { Kind = kind.Id, Monitor = mon.Device, Width = w, Height = h, Variant = variant };
        if (kind.DefaultStyle.Length > 0) inst.Options["style"] = kind.DefaultStyle;
        if (options is not null) foreach (var (k, v) in options) inst.Options[k] = v;
        (inst.X, inst.Y) = FindFreeSpot(inst, mon);
        Hub.Settings.Widgets.Add(inst);
        Hub.Settings.Layout.WidgetsVisible = true;
        Hub.Store.Save();
        Apply();
        WindowOf(inst)?.Introduce();
        return inst;
    }

    /// <summary><c>--demo words</c>: the Words widget with a made-up song, until it is asked for again. Never saved.</summary>
    internal void DemoWords()
    {
        const string id = "demo-words";
        if (_windows.Remove(id, out var open)) { open.Close(); return; }
        var kind = WidgetCatalog.Find("words")!;
        var mon = Monitors.Find(null);
        var inst = new WidgetInstance { Id = id, Kind = kind.Id, Monitor = mon.Device, Width = kind.Width, Height = kind.Height, Options = { ["style"] = kind.DefaultStyle } };
        (inst.X, inst.Y) = FindFreeSpot(inst, mon);
        var song = new Island.SamplePlayer();
        var win = new WidgetWindow(inst, kind with { Create = i => new WordsWidget(i, song) });
        win.Closed += (_, _) => song.Dispose();
        _windows[id] = win;
        win.Show();
        win.Introduce();
        if (Rests) win.SetRunning(false);
    }

    /// <summary>What somebody wrote in it goes with it, so that asks first.</summary>
    public void AskRemove(WidgetInstance inst) => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        if (Hub.Store.Data.HasWords(inst) && !KeptElsewhere(inst.Id) && !Dialogs.Confirm("Remove this widget?", "What you put in it goes too; your files stay where they are. Hide the widget instead to keep it.", "Remove", defaultCancel: true)) return;
        Remove(inst);
    });

    private static bool KeptElsewhere(string id) => KeptIn(id, [.. Hub.Profiles.UserProfiles, Hub.Settings.Previous, Hub.Settings.BeforeRule]);

    /// <summary>Whether a saved desktop has this widget too: its words are kept once, under its number, for all of them.</summary>
    internal static bool KeptIn(string id, IEnumerable<Profile?> desktops) => desktops.Any(p => p?.Widgets.Any(w => w.Id == id) ?? false);

    public void Remove(WidgetInstance inst)
    {
        Hub.Settings.Widgets.RemoveAll(w => w.Id == inst.Id);
        if (!KeptElsewhere(inst.Id))
        {
            Hub.Store.Data.Notes.Remove(inst.Id);
            Hub.Store.Data.Tasks.Remove(inst.Id);
        }
        Hub.Store.Save();
        Hub.Store.SaveData();
        Apply();
    }

    public void SetVisible(WidgetInstance inst, bool visible)
    {
        inst.Visible = visible;
        Hub.Store.Save();
        Apply();
    }

    public void ToggleAll()
    {
        Hub.Settings.Layout.WidgetsVisible = !Hub.Settings.Layout.WidgetsVisible;
        Hub.Store.Save();
        Apply();
    }

    public void CloseAll()
    {
        foreach (var w in _windows.Values.ToList()) w.Close();
        _windows.Clear();
    }

    // ----- placement -----
    /// <summary>Snap a proposed position (monitor-relative, physical px) to the grid and to the screen margins.</summary>
    public static (double X, double Y) Snap(double x, double y, WidgetInstance inst, MonitorInfo mon, bool bypass)
    {
        var l = Hub.Settings.Layout;
        if (!bypass && l.SnapToGrid)
        {
            var grid = Math.Max(4, l.GridSize) * mon.Scale;
            x = Math.Round(x / grid) * grid;
            y = Math.Round(y / grid) * grid;
            // Magnetic screen margins on the work area (so widgets line up clear of the taskbar).
            double margin = l.Margin * mon.Scale, w = inst.Width * mon.Scale, h = inst.Height * mon.Scale, pull = 14 * mon.Scale;
            double left = mon.Work.Left - mon.Bounds.Left + margin, top = mon.Work.Top - mon.Bounds.Top + margin;
            double right = mon.Work.Right - mon.Bounds.Left - margin - w, bottom = mon.Work.Bottom - mon.Bounds.Top - margin - h;
            if (Math.Abs(x - left) < pull) x = left; else if (Math.Abs(x - right) < pull) x = right;
            if (Math.Abs(y - top) < pull) y = top; else if (Math.Abs(y - bottom) < pull) y = bottom;
        }
        return (Math.Round(x), Math.Round(y));
    }

    private static (double, double) FindFreeSpot(WidgetInstance inst, MonitorInfo mon)
    {
        var l = Hub.Settings.Layout;
        double scale = mon.Scale, margin = l.Margin * scale, gap = l.Spacing * scale;
        double w = inst.Width * scale, h = inst.Height * scale;
        double left = mon.Work.Left - mon.Bounds.Left + margin, top = mon.Work.Top - mon.Bounds.Top + margin + 46 * scale;   // keep clear of the island
        double right = mon.Work.Right - mon.Bounds.Left - margin - w, bottom = mon.Work.Bottom - mon.Bounds.Top - margin - h;
        var others = Hub.Settings.Widgets.Where(o => o.Visible && AddOns.ShowsWidget(o.Kind) && Monitors.Find(o.Monitor).Device == mon.Device)
            .Select(o => new Rect(o.X - gap, o.Y - gap, o.Width * scale + gap * 2, o.Height * scale + gap * 2)).ToList();
        var step = Math.Max(8, l.GridSize) * scale;
        // Fill columns from the right-hand side, the conventional home of desktop widgets.
        for (var x = right; x >= left; x -= step)
        for (var y = top; y <= bottom; y += step)
        {
            var r = new Rect(x, y, w, h);
            if (!others.Any(o => o.IntersectsWith(r))) return (Math.Round(x), Math.Round(y));
        }
        return (Math.Round(Math.Max(left, right)), Math.Round(top));
    }

    /// <summary>The widgets on each side of each screen in neat columns, one width and even gaps (see <see cref="Tidy"/>).</summary>
    public void TidyUp() => Move(() =>
    {
        foreach (var group in Shown())
        {
            var mon = Monitors.Find(group.Key);
            double scale = mon.Scale, left = mon.Bounds.Left, top = mon.Bounds.Top;
            var room = new Tidy.Room((mon.Work.Left - left) / scale, (mon.Work.Top - top) / scale, (mon.Work.Right - left) / scale, (mon.Work.Bottom - top) / scale);
            var pieces = group.Select(w => (Widget: w, Kind: WidgetCatalog.Find(w.Kind)!)).Select(w =>
                new Tidy.Piece(w.Widget.Id, w.Widget.X / scale, w.Widget.Y / scale, Math.Max(w.Widget.Width, w.Kind.MinWidth), Math.Max(w.Widget.Height, w.Kind.MinHeight), w.Kind.MinWidth, w.Kind.MinHeight)).ToList();
            foreach (var p in Tidy.Up(pieces, room, Hub.Settings.Layout.Spacing))
            {
                var w = group.First(o => o.Id == p.Id);
                (w.Monitor, w.X, w.Y, w.Width, w.Height) = (mon.Device, Math.Round(p.X * scale), Math.Round(p.Y * scale), p.W, p.H);
            }
        }
    }, true);

    /// <summary>The last tidying, until the app closes: where every widget it moved was, and where it put it.</summary>
    private (List<WidgetInstance> Of, Dictionary<string, (Spot Was, Spot Now)> Moved)? _tidied;
    private readonly record struct Spot(string Monitor, double X, double Y, double Width, double Height)
    {
        internal static Spot Of(WidgetInstance w) => new(w.Monitor, w.X, w.Y, w.Width, w.Height);
    }

    /// <summary>The widgets that still stand where the last tidying put them. After a change of profile or set there are none.</summary>
    private IEnumerable<(WidgetInstance Widget, Spot Was)> StillTidy() =>
        _tidied is { } t && ReferenceEquals(t.Of, Hub.Settings.Widgets)
            ? t.Of.Where(w => t.Moved.TryGetValue(w.Id, out var m) && m.Now == Spot.Of(w)).Select(w => (w, t.Moved[w.Id].Was)).ToList() : [];
    internal bool CanPutBack => StillTidy().Any();

    /// <summary>Undoes the last tidying. What was moved by hand or added since stays where it is.</summary>
    public void PutBack()
    {
        var back = StillTidy();
        _tidied = null;
        Move(() => { foreach (var (w, was) in back) (w.Monitor, w.X, w.Y, w.Width, w.Height) = (was.Monitor, was.X, was.Y, was.Width, was.Height); });
    }

    private static IEnumerable<IGrouping<string, WidgetInstance>> Shown() =>
        Hub.Settings.Widgets.Where(w => w.Visible && WidgetCatalog.Find(w.Kind) is not null && AddOns.ShowsWidget(w.Kind)).GroupBy(w => Monitors.Find(w.Monitor).Device).ToList();

    /// <summary>Moves widgets about and shows them there. If nothing moved, nothing happens, and an earlier undo stays.</summary>
    private void Move(Action change, bool undoable = false)
    {
        var was = Hub.Settings.Widgets.Select(w => (Widget: w, Spot: Spot.Of(w))).ToList();
        change();
        var moved = was.Where(w => w.Spot != Spot.Of(w.Widget)).GroupBy(w => w.Widget.Id).ToDictionary(g => g.Key, g => (Was: g.First().Spot, Now: Spot.Of(g.First().Widget)));
        if (moved.Count == 0) return;
        if (undoable) _tidied = (Hub.Settings.Widgets, moved);
        Hub.Store.Save();
        Apply();
        // Some widgets lay themselves out differently at another size.
        foreach (var w in _windows.Values)
            if (moved.TryGetValue(w.Instance.Id, out var m) && (m.Was.Width, m.Was.Height) != (m.Now.Width, m.Now.Height)) w.Rebuild();
        StepAside();   // a remade widget runs, also behind a full-screen app
    }

    /// <summary>Re-flow all visible widgets on each display into tidy columns using the margin and spacing settings.</summary>
    public void Arrange(bool alignRight) => Move(() =>
    {
        var l = Hub.Settings.Layout;
        foreach (var group in Shown())
        {
            var mon = Monitors.Find(group.Key);
            double scale = mon.Scale, margin = l.Margin * scale, gap = l.Spacing * scale;
            double top = mon.Work.Top - mon.Bounds.Top + margin + 46 * scale, bottom = mon.Work.Bottom - mon.Bounds.Top - margin;
            double edge = alignRight ? mon.Work.Right - mon.Bounds.Left - margin : mon.Work.Left - mon.Bounds.Left + margin;
            double y = top, columnWidth = 0;
            foreach (var w in group.OrderBy(w => alignRight ? -w.X : w.X).ThenBy(w => w.Y))
            {
                double ww = w.Width * scale, hh = w.Height * scale;
                if (y + hh > bottom && y > top)
                {
                    edge += alignRight ? -(columnWidth + gap) : columnWidth + gap;
                    y = top; columnWidth = 0;
                }
                w.Monitor = mon.Device;
                w.X = Math.Round(alignRight ? edge - ww : edge);
                w.Y = Math.Round(y);
                y += hh + gap;
                columnWidth = Math.Max(columnWidth, ww);
            }
        }
    }, true);

    // ----- z-order & pausing -----
    /// <summary>
    /// Widgets live at the bottom of the z-order. When the user invokes "Show desktop" (Win+D) the shell lifts the
    /// desktop above everything, which would bury them, so while that mode is active they are lifted too.
    /// </summary>
    private void UpdateZOrder()
    {
        if (_windows.Count == 0) return;
        var fg = Native.GetForegroundWindow();
        var showDesktop = false;
        if (Hub.Foreground.DesktopForeground)
        {
            var probe = _windows.Values.FirstOrDefault(w => !w.Instance.Pinned && w.Handle != IntPtr.Zero);
            if (probe is not null)
            {
                var h = probe.Handle;
                for (var i = 0; i < 2000 && h != IntPtr.Zero; i++)
                {
                    h = Native.GetWindow(h, Native.GW_HWNDPREV);
                    if (h == fg) { showDesktop = true; break; }
                }
                if (probe.Raised) showDesktop = true;     // already lifted and the desktop is still in front
            }
        }
        foreach (var w in _windows.Values.Where(w => !w.Instance.Pinned && w.Handle != IntPtr.Zero))
        {
            if (showDesktop && !w.Raised)
            {
                w.Raised = true;
                Native.SetWindowPos(w.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            else if (!showDesktop && w.Raised)
            {
                Native.SetWindowPos(w.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                w.Raised = false;
                Native.SetWindowPos(w.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }
    }

    private void OnFullscreen()
    {
        // Music Mode over the only screen hides every widget; with a second screen they may still be in view.
        var covered = Island.MusicMode.CoveredDevice is not null && Monitors.All().Count == 1;
        var pause = (Hub.Foreground.IsFullscreen || covered) && Hub.Settings.General.PauseInFullscreen;
        if (pause != _paused || _dark != Pace.Dark)
        {
            (_paused, _dark) = (pause, Pace.Dark);
            Hub.Monitor.Paused = Rests;
            foreach (var w in _windows.Values) w.SetRunning(!Rests);
        }
        StepAside();
    }

    /// <summary>The screen is off or locked, so no widget is seen, whatever is in front.</summary>
    private bool _dark;
    private bool Rests => _paused || _dark;

    /// <summary>Whether a widget has anything to do, and whether it must hide: hidden or covered it does nothing, and only one kept on top would lie over what covers it.</summary>
    internal static (bool Run, bool Aside) Covered(bool paused, bool pinned, bool under) => (!paused && !under, pinned && (paused || under));

    /// <summary>Widgets kept on top would lie over a full-screen app; over Music Mode or the dashboard only those on its screen.</summary>
    private void StepAside()
    {
        var steps = Hub.Settings.General.PauseInFullscreen;
        string? music = steps ? Island.MusicMode.CoveredDevice : null, day = steps ? Day.Dashboard.CoveredDevice : null;
        foreach (var w in _windows.Values)
        {
            var under = (music ?? day) is not null && Monitors.FromWindow(w.Handle).Device is var on && (on == music || on == day);
            var (run, aside) = Covered(_paused, w.Instance.Pinned, under);
            w.SetRunning(run && !_dark);
            if (aside == w.Aside) continue;
            w.Aside = aside;
            if (aside) w.Hide(); else { w.Show(); w.Place(); }
        }
    }
}
