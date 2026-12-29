using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Day;

internal enum DayPlace { Island, Medium, Large }

/// <summary>
/// The whole day in one place: the line, time per kind, water, what is next and what is left to do. The island tab and
/// the desktop widget are both this view, so they always show the same. It looks again when something changed and once
/// a minute, and only between <see cref="Start"/> and <see cref="Stop"/>.
/// </summary>
internal sealed class DayBoard : Grid
{
    private readonly DayPlace _place;
    internal DayPlace Place => _place;
    private readonly DayLine _line;
    private readonly WaterGlass _glass = new();
    /// <summary>The first trackers of your list, and the glass.</summary>
    private readonly Grid _kinds = new();
    private string _listed = "-";
    private readonly TextBlock _date, _sum = WidgetLook.Data("", 11, "T.Text2");
    private readonly Button _undo;
    private readonly WeekBars? _week;
    private readonly DayTasks? _tasks;
    private readonly DayBox? _box;
    private readonly Grid? _next;
    private readonly DayPulse _pulse;

    /// <summary>The box to type into (the island only).</summary>
    internal TextBox? Box => _box?.Box;

    /// <summary>A stretch's menu is about to open.</summary>
    internal Action<ContextMenu>? MenuOpening { get; init; }

    /// <summary>Opens the calendar on a day; null where there is nothing to open.</summary>
    internal Action<DateTime>? OpenCalendar { get; init; }
    internal Func<bool>? CanOpenCalendar { get; init; }

    internal DayBoard(DayPlace place)
    {
        _place = place;
        _pulse = new DayPulse(Dispatcher, Render);
        _line = new DayLine { Breathes = place == DayPlace.Island, MenuFor = span => Menu(span, MenuOpening) };
        _undo = Ui.Button("Undo", () => Hub.Day.Undo(), "Button.Ghost");
        _undo.Padding = new Thickness(8, 1, 8, 2);
        _undo.FontSize = 11;
        _undo.MinHeight = 0;
        _undo.Margin = new Thickness(6, -3, -6, -3);
        AutomationProperties.SetName(_undo, Lang.T("Undo the last correction of your day"));

        // The day and what it holds so far.
        var head = Ui.Grid("*,auto,auto,auto");
        if (place == DayPlace.Island) { _date = WidgetLook.Caps(""); head.Children.Add(_date); }
        else
        {
            var h = WidgetLook.Head("Day", out _date);
            h.Margin = new Thickness(0);
            head.Children.Add(h);
        }
        _sum.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(_sum.At(0, 1));
        head.Children.Add(_undo.At(0, 2));
        if (place == DayPlace.Island)
        {
            var large = Ui.IconButton("\uE740", "Open the dashboard", Dashboard.Open, 24);
            large.FontSize = 11;
            large.Margin = new Thickness(6, -5, -6, -5);
            head.Children.Add(large.At(0, 3));
        }

        _glass.Margin = new Thickness(2, 0, 0, 0);

        void Row(UIElement e, GridLength height)
        {
            RowDefinitions.Add(new RowDefinition { Height = height });
            Children.Add(e.At(RowDefinitions.Count - 1, 0));
        }

        if (place == DayPlace.Medium)
        {
            // Little room: the line and the buttons, no list.
            head.Margin = new Thickness(0, 0, 0, 2);
            Row(head, GridLength.Auto);
            Row(_line, new GridLength(1, GridUnitType.Star));
            _kinds.Margin = new Thickness(-8, 2, -4, -8);   // the buttons' padding lines their text up with the rest
            Row(_kinds, GridLength.Auto);
            return;
        }

        head.Margin = new Thickness(0, 0, 0, 6);
        Row(head, GridLength.Auto);
        _line.Height = place == DayPlace.Island ? 88 : 84;
        Row(_line, GridLength.Auto);
        _kinds.Margin = new Thickness(-8, 6, -4, 6);
        Row(_kinds, GridLength.Auto);

        var below = Ui.Grid(place == DayPlace.Island ? "2*,16,3*" : "*,16,*");
        _next = new Grid { VerticalAlignment = VerticalAlignment.Top };
        _tasks = new DayTasks { VerticalAlignment = VerticalAlignment.Top, Usual = place == DayPlace.Island ? 250 : 144, Heading = place == DayPlace.Island ? 10 : null };
        if (place == DayPlace.Large)
        {
            var left = new StackPanel { Children = { _next, _tasks.With(t => t.Margin = new Thickness(0, 6, 0, 0)) }, ClipToBounds = true };
            below.Children.Add(left);
            _week = new WeekBars();
            below.Children.Add(_week.At(0, 2));
        }
        else
        {
            below.Children.Add(_next);
            below.Children.Add(_tasks.At(0, 2));
        }
        below.ClipToBounds = true;
        // A taller island has room for more tasks, a lower one for fewer.
        if (place == DayPlace.Island) below.SizeChanged += (_, e) =>
        {
            var rows = Math.Clamp((int)((e.NewSize.Height - 17) / 22), 1, 8);
            if (rows == _tasks.Rows) return;
            _tasks.Rows = rows;
            _pulse.Queue();
        };
        Row(below, new GridLength(1, GridUnitType.Star));

        if (place == DayPlace.Large) return;
        _box = new DayBox { Margin = new Thickness(0, 6, 0, 0) };
        Row(_box, GridLength.Auto);
    }

    // ----- life -----

    internal void Start()
    {
        if (_pulse.Started) return;
        _tasks?.Forget();
        _box?.Reset();
        _pulse.Start();
        _line.DrawIn();
    }

    internal void Stop()
    {
        if (!_pulse.Started) return;
        _pulse.Stop();
        _line.Rest();
        _glass.Rest();
    }

    // ----- showing -----

    internal void Render()
    {
        var now = DateTime.Now;
        var pieces = Hub.Day.Pieces(now.Date);
        var events = IslandWindow.EventsOn(Hub.Store.Data.Events, now.Date);
        var sips = Hub.Day.Sips(now);
        _line.Show(pieces, events, sips, now.TimeOfDay);
        List();
        foreach (var button in _kinds.Children.OfType<KindButton>()) button.Show();
        _glass.Show(sips.Count, Hub.Day.WaterGoal);
        _undo.Visibility = Hub.Day.CanUndo ? Visibility.Visible : Visibility.Collapsed;

        var streak = Hub.Day.Streak();
        _sum.Text = DayNow.Sum(DayMath.Time(pieces), streak, _place != DayPlace.Island);
        WidgetLook.SetCaps(_date, _place == DayPlace.Island ? Fmt.On(now, "ddd d MMM") : "Day");
        if (_next is not null) ShowNext(DayNow.Next(Hub.Store.Data.Events, now), now);
        _tasks?.Show();
        _week?.Show(now.Date, Hub.Day.Pieces);
    }

    /// <summary>Lays the trackers out again when the list has changed.</summary>
    private void List()
    {
        var all = Hub.Day.Shown;
        var some = all.Where(k => k.Id != Trackers.Water).Take(Trackers.Front).ToList();
        var water = Hub.Settings.Day.Water;
        var now = Trackers.Sign(some) + water;
        if (now == _listed) return;
        _listed = now;
        _kinds.Children.Clear();
        _kinds.ColumnDefinitions.Clear();
        foreach (var kind in some)
        {
            _kinds.ColumnDefinitions.Add(new ColumnDefinition());
            var size = _place == DayPlace.Island ? 24 : 21;
            var button = _place == DayPlace.Island ? new KindButton(kind, true, size) { MenuOpening = MenuOpening ?? (_ => { }) } : new KindButton(kind, _place != DayPlace.Medium, size);
            _kinds.Children.Add(button.At(0, _kinds.ColumnDefinitions.Count - 1));
        }
        if (some.Count == 0)
        {
            _kinds.ColumnDefinitions.Add(new ColumnDefinition());
            _kinds.Children.Add(Ui.Button("Choose what to keep track of", TrackerDesk.Choose, "Button.Ghost").With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        }
        if (!water) return;
        _kinds.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _kinds.Children.Add(_glass.At(0, _kinds.ColumnDefinitions.Count - 1));
    }

    private (string, string?, DateTime?, bool) _nextShown;

    private void ShowNext(CalendarEvent? next, DateTime now)
    {
        var when = next is null ? Lang.T("Next") : DayNow.When(next, now, Hub.Settings.General.Use24Hour);
        var opens = next is not null && OpenCalendar is not null && CanOpenCalendar?.Invoke() != false;
        var shown = (when, next?.Title, next?.Date, opens);
        if (_next!.Children.Count > 0 && shown == _nextShown) return;   // the same button stays, and the focus on it
        _nextShown = shown;
        var focused = _next.Children.OfType<Button>().Any(b => b.IsKeyboardFocused);
        _next.Children.Clear();
        var stack = new StackPanel();
        stack.Children.Add(WidgetLook.Caps(next is null || _place == DayPlace.Large || next.Date.Date != now.Date ? when : Lang.F($"Next · {when}"), 10).With(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        var title = Ui.Text(next?.Title ?? Lang.T("Nothing planned"), "Text.Body", 13, null, next is null ? "T.Text2" : "T.Text");
        title.TextWrapping = _place == DayPlace.Island ? TextWrapping.Wrap : TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.MaxHeight = _place == DayPlace.Island ? 36 : 18;
        title.Margin = new Thickness(0, 3, 0, 0);
        stack.Children.Add(title);
        if (!opens) { _next.Children.Add(stack); return; }
        var press = new Button { Content = stack, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(-8, -4, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Left, ToolTip = Lang.T("Open the calendar") };
        press.SetResourceReference(StyleProperty, "Button.Ghost");
        AutomationProperties.SetName(press, Lang.F($"Next: {next!.Title}, {DayNow.When(next, now, Hub.Settings.General.Use24Hour)}. Open the calendar"));
        press.Click += (_, _) => OpenCalendar!(next.Date);
        _next.Children.Add(press);
        if (focused) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => press.Focus());
    }

    // ----- typing -----

    /// <summary>Does what the line says and returns a few words about it.</summary>
    /// <param name="shown">The day that is looked at: a count goes to it, and so does an event whose words name no day.</param>
    internal static string Add(string text, DateTime? shown = null)
    {
        text = text.Trim();
        if (DayWords.Read(text, Hub.Settings.Day.Kinds, Hub.Day.Run is not null, Hub.Settings.Day.Water) is { } ask)
        {
            return Do(ask, shown);
        }
        if (DayNow.Event(text, DateTime.Now, shown) is { } ev)
        {
            Hub.Store.Data.Events.Add(ev);
            return Kept(ev);
        }
        TaskLists.Add(TaskLists.Visible(Hub.Settings).FirstOrDefault(), text);
        return Lang.T("Added to your tasks");
    }

    /// <summary>Puts something at a time of a day, or moves it there, and says so.</summary>
    internal static string Plan(string title, DateTime when, CalendarEvent? moved = null, bool dropped = false)
    {
        var events = Hub.Store.Data.Events;
        var was = events.ConvertAll(e => (Event: e, e.Date, e.Time));
        var ev = DayNow.Plan(events, title, when, DateTime.Now, moved is null ? null : Now(moved), dropped);
        var old = was.FindIndex(w => ReferenceEquals(w.Event, ev));
        if (old < 0) return Kept(ev);
        return Kept(ev, () => (ev.Date, ev.Time) = (was[old].Date, was[old].Time));
    }

    /// <summary>The event as it is in the calendar: an import puts a new one, with the same id, in the place of the old.</summary>
    internal static CalendarEvent Now(CalendarEvent e)
    {
        var events = Hub.Store.Data.Events;
        return events.Contains(e) ? e : events.FirstOrDefault(o => o.Id == e.Id) ?? e;
    }

    /// <summary>Takes an event out of the calendar; undo puts it back.</summary>
    internal static void Remove(CalendarEvent ev) => Remove([ev]);

    internal static void Remove(IEnumerable<CalendarEvent> evs)
    {
        if (Taken(Hub.Store.Data.Events, [.. evs.Select(Now)]) is { } back) Changed(back);
    }

    /// <summary>Takes them out of the list; what it returns puts each back where it was. Null when none was in it.</summary>
    internal static Action? Taken(List<CalendarEvent> events, HashSet<CalendarEvent> gone)
    {
        var were = events.Index().Where(e => gone.Contains(e.Item)).ToList();
        if (were.Count == 0) return null;
        events.RemoveAll(gone.Contains);
        return () => { foreach (var (at, e) in were) events.Insert(Math.Min(at, events.Count), e); };
    }

    /// <param name="back">How it was before; null: it was not there.</param>
    private static string Kept(CalendarEvent ev, Action? back = null)
    {
        Changed(back ?? (() => Hub.Store.Data.Events.Remove(ev)));
        return Lang.F($"In your calendar: {ev.Title}, {DayNow.When(ev, DateTime.Now, Hub.Settings.General.Use24Hour)}");
    }

    private static void Changed(Action back)
    {
        Hub.Day.Changing(() => { back(); Hub.Island?.RefreshCalendar(); });
        Hub.Store.SaveData();
        Hub.Island?.RefreshCalendar();
    }

    /// <summary>Does it and says what is so now.</summary>
    internal static string Do(DayAsk ask, DateTime? shown = null)
    {
        var day = shown is { } d && d.Date < DateTime.Today ? d.Date : DateTime.Today;   // nothing can be counted for a day to come
        var time = Hub.Day.Run is { } run ? $"{Hub.Day.Name(run.Kind)} · {DayMath.Long(Hub.Day.RunTime)}" : Lang.T("Nothing was running");
        DayWords.Do(ask, day);
        return ask.Act switch
        {
            DayAct.Water => Lang.F($"Glass {Hub.Day.Sips(DateTime.Now).Count} of {Hub.Day.WaterGoal}"),
            DayAct.Stop => time,
            DayAct.Note when day != DateTime.Today => $"{Lang.Capital(Fmt.On(day, "dddd d MMMM"))}: {Hub.Day.State(Hub.Day.Kind(ask.Kind), day).Say}",
            DayAct.Note => Hub.Day.State(Hub.Day.Kind(ask.Kind), day).Say,
            _ => ask.Minutes > 0 ? Lang.F($"{Hub.Day.Name(ask.Kind)} for {DayMath.Long(TimeSpan.FromMinutes(ask.Minutes))}") : Lang.F($"{Hub.Day.Name(ask.Kind)} is running")
        };
    }

    // ----- correcting -----

    internal static ContextMenu Menu(DaySpan span, Action<ContextMenu>? opening = null)
    {
        var menu = new ContextMenu();
        MenuItem Item(string text, Action act)
        {
            var i = new MenuItem { Header = text };
            i.Click += (_, _) => act();
            return i;
        }
        var length = span.End - span.Start;
        foreach (var minutes in new[] { 5, 15, 30, 60 })
            if (length > TimeSpan.FromMinutes(minutes)) menu.Items.Add(Item(Lang.F($"Ended {DayMath.Long(TimeSpan.FromMinutes(minutes))} earlier"), () => Hub.Day.Shorten(span, minutes)));
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        foreach (var id in Hub.Day.KindIds)
            if (id != span.Kind) menu.Items.Add(Item(Lang.F($"Change to {Hub.Day.Name(id)}"), () => Hub.Day.Change(span, id)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Lang.T("Remove"), () => Hub.Day.Remove(span)));
        opening?.Invoke(menu);
        return menu;
    }
}

/// <summary>The words around the day, kept apart from the drawing so they can be tested.</summary>
internal static class DayNow
{
    /// <summary>The next event with a time from now to tomorrow's end, or one that began at most five minutes ago.</summary>
    internal static CalendarEvent? Next(IEnumerable<CalendarEvent> events, DateTime now) =>
        events.Where(e => e.Start is { } s && s > now.AddMinutes(-5) && s < now.Date.AddDays(2)).MinBy(e => e.Start);

    internal static string When(CalendarEvent e, DateTime now, bool h24)
    {
        if (e.Start is not { } s) return e.Date.Date == now.Date ? Lang.T("today") : Fmt.On(e.Date, "ddd d MMM");
        var minutes = (int)Math.Ceiling((s - now).TotalMinutes);
        if (minutes <= 0 && minutes > -5) return Lang.T("now");
        if (minutes is > 0 and < 180) return Lang.F($"in {Fmt.Length(minutes)}");
        var at = Fmt.Said(s, h24);
        return s.Date == now.Date ? at : s.Date == now.Date.AddDays(1) ? Lang.F($"tomorrow {at}") : Fmt.On(s, "ddd d MMM ") + at;
    }

    /// <summary>
    /// Something gets a time: the event that is moved, else a new one. A task that is <paramref name="dropped"/> twice on one day
    /// moves what it became there; what you type never changes something else of the same name.
    /// </summary>
    internal static CalendarEvent Plan(List<CalendarEvent> events, string title, DateTime when, DateTime now, CalendarEvent? moved = null, bool dropped = false)
    {
        title = title.Trim();
        var ev = moved is not null && events.Contains(moved) ? moved
            : dropped ? events.FirstOrDefault(e => e.Source is null && e.Start > now && e.Date.Date == when.Date && e.Title.Equals(title, StringComparison.OrdinalIgnoreCase)) : null;
        if (ev is null) events.Add(ev = new CalendarEvent { Title = title });
        (ev.Date, ev.Time) = (when.Date, when.TimeOfDay);
        return ev;
    }

    /// <summary>What the rest of today looks like, in a sentence.</summary>
    internal static string Ahead(IEnumerable<CalendarEvent> events, DateTime now)
    {
        if (events.Where(e => e.Start is { } s && s > now && s.Date == now.Date).MinBy(e => e.Start) is not { } next) return Lang.T("Nothing more planned today");
        var minutes = (int)Math.Ceiling((next.Start!.Value - now).TotalMinutes);
        return minutes < 10 ? Lang.F($"{next.Title} in {Fmt.Length(minutes)}") : Lang.F($"{Fmt.Length(minutes)} free, then {next.Title}");
    }

    internal static string Sum(TimeSpan time, int streak, bool brief)
    {
        var t = time >= TimeSpan.FromMinutes(1) ? DayMath.Long(time) : "";
        var s = streak < 2 ? "" : brief ? Lang.F($"streak {streak}") : Lang.F($"streak of {streak} days");
        return t.Length > 0 && s.Length > 0 ? $"{t} · {s}" : t + s;
    }

    /// <summary>A line with a day or a time is an event; one that is only words is not. A time alone is of the day <paramref name="shown"/>, when that is still to come.</summary>
    internal static CalendarEvent? Event(string text, DateTime now, DateTime? shown = null)
    {
        DateTime? later = shown is { } d && d.Date > now.Date ? d.Date : null;
        if (Launcher.PlanCommand.Read(text, now, later) is { } plan) return plan.Event();
        var (ev, _) = IslandWindow.QuickAdd(text, later ?? now.Date, now);
        if (ev.Time is null) return null;
        if (later is null && ev.Start <= now) ev.Date = ev.Date.AddDays(1);   // as Read does: a time that has passed is tomorrow's
        return ev;
    }
}
