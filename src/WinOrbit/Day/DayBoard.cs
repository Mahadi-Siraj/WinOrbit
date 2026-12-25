using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
    private readonly Dictionary<string, KindButton> _kinds = [];
    private readonly TextBlock _date, _sum = WidgetLook.Data("", 11, "T.Text2");
    private readonly Button _undo;
    private readonly WeekBars? _week;
    private readonly StackPanel? _tasks;
    private readonly Grid? _next;
    private readonly DayPulse _pulse;
    private readonly HashSet<TaskItem> _ticked = [];   // done just now: they stay, struck out, until the board is opened again
    private int _rows = 3;

    /// <summary>The box to type into (the island only).</summary>
    internal TextBox? Box { get; }
    private readonly TextBlock? _hint;
    internal static readonly string Hint = Lang.T("water · study 45m · dentist fri 3pm · a task");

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
        var head = Ui.Grid("*,auto,auto");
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

        var kinds = Ui.Grid("*,*,*,auto");
        kinds.Margin = new Thickness(-8, 0, -4, 0);   // the buttons' padding lines their text up with the rest
        var column = 0;
        foreach (var id in DayBook.KindIds)
        {
            _kinds[id] = new KindButton(id, place != DayPlace.Medium, place == DayPlace.Island ? 24 : 21);
            kinds.Children.Add(_kinds[id].At(0, column++));
        }
        _glass.Margin = new Thickness(2, 0, 0, 0);
        kinds.Children.Add(_glass.At(0, 3));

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
            kinds.Margin = new Thickness(-8, 2, -4, -8);
            Row(kinds, GridLength.Auto);
            return;
        }

        head.Margin = new Thickness(0, 0, 0, 6);
        Row(head, GridLength.Auto);
        _line.Height = place == DayPlace.Island ? 88 : 84;
        Row(_line, GridLength.Auto);
        kinds.Margin = new Thickness(-8, 6, -4, 6);
        Row(kinds, GridLength.Auto);

        var below = Ui.Grid(place == DayPlace.Island ? "2*,16,3*" : "*,16,*");
        _next = new Grid { VerticalAlignment = VerticalAlignment.Top };
        _tasks = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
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
            if (rows == _rows) return;
            _rows = rows;
            _pulse.Queue();
        };
        Row(below, new GridLength(1, GridUnitType.Star));

        if (place == DayPlace.Large) return;
        Box = new TextBox { FontSize = 12.5, MaxLength = 200, MinHeight = 0, Height = 32, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(Box, Lang.T("Add to your day"));
        AutomationProperties.SetHelpText(Box, Lang.T("Type water, study 45m, an event with a day and time, or a task, and press Enter"));
        Box.KeyDown += (_, e) => { if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(Box.Text)) { Say(Add(Box.Text)); Box.Clear(); e.Handled = true; } };
        Box.TextChanged += (_, _) => _hint!.Visibility = Box.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        _hint = Ui.Text(Hint, "Text.Caption", 12, null, "T.Text2");
        _hint.IsHitTestVisible = false;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.Margin = new Thickness(11, 0, 8, 0);
        _hint.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetLiveSetting(_hint, AutomationLiveSetting.Polite);
        Row(new Grid { Margin = new Thickness(0, 6, 0, 0), Children = { Box, _hint } }, GridLength.Auto);
    }

    // ----- life -----

    internal void Start()
    {
        if (_pulse.Started) return;
        _ticked.Clear();
        if (_hint is not null) _hint.Text = Hint;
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
        foreach (var (id, button) in _kinds) button.Show(DayMath.Time(pieces, id), Hub.Day.Run?.Kind == id);
        _glass.Show(sips.Count, Hub.Day.WaterGoal);
        _undo.Visibility = Hub.Day.CanUndo ? Visibility.Visible : Visibility.Collapsed;

        var streak = Hub.Day.Streak();
        _sum.Text = DayNow.Sum(DayMath.Time(pieces), streak, _place != DayPlace.Island);
        WidgetLook.SetCaps(_date, _place == DayPlace.Island ? Fmt.On(now, "ddd d MMM") : "Day");
        if (_next is not null) ShowNext(DayNow.Next(Hub.Store.Data.Events, now), now);
        if (_tasks is not null) ShowTasks();
        _week?.Show(now.Date, Hub.Day.Pieces);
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
        stack.Children.Add(WidgetLook.Caps(next is null || _place == DayPlace.Large ? when : Lang.F($"Next · {when}"), 10).With(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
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

    private void ShowTasks()
    {
        var focused = _tasks!.Children.OfType<CheckBox>().FirstOrDefault(c => c.IsKeyboardFocused)?.Tag;
        _tasks.Children.Clear();
        var all = TaskLists.Everything(Hub.Settings, Hub.Store.Data).ToList();
        // The check box gives its text all the width it asks for, so the text has to know where to end.
        var wide = _tasks.ActualWidth > 60 ? _tasks.ActualWidth : _place == DayPlace.Island ? 250 : 144;
        var show = all.Where(t => TaskLists.Open(t.Task) || t.Task.Done && _ticked.Contains(t.Task)).ToList();
        var open = show.Count(t => TaskLists.Open(t.Task));
        if (_place == DayPlace.Island) _tasks.Children.Add(WidgetLook.Caps(open == 0 ? "To do" : Lang.F($"To do · {open} left"), 10));
        if (show.Count == 0)
        {
            var none = Ui.Text(all.Any(t => t.Task.Done) ? Lang.T("All done") : Lang.T("Nothing to do"), "Text.Body", 13, null, "T.Text2");
            none.Margin = new Thickness(0, 3, 0, 0);
            _tasks.Children.Add(none);
            return;
        }
        // Open ones first, so what was ticked off makes room.
        foreach (var (widget, task) in show.OrderBy(t => t.Task.Done).Take(_rows))
        {
            var text = new TextBlock { Text = task.Text, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = wide - 32, Opacity = task.Done ? 0.6 : 1, TextDecorations = task.Done ? TextDecorations.Strikethrough : null };
            var check = new CheckBox { IsChecked = task.Done, Content = text, Tag = task, Margin = new Thickness(0, 2, 0, 0), ToolTip = task.Text };
            AutomationProperties.SetName(check, task.Text);
            check.Click += (_, _) =>
            {
                if (check.IsChecked == true) _ticked.Add(task);
                TaskLists.Change(widget, task, check.IsChecked == true);
            };
            _tasks.Children.Add(check);
            if (ReferenceEquals(task, focused)) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => check.Focus());
        }
    }

    // ----- typing -----

    /// <summary>Does what the line says and returns a few words about it.</summary>
    internal static string Add(string text)
    {
        text = text.Trim();
        if (DayWords.Read(text, Hub.Settings.Day.Kinds, Hub.Day.Run is not null) is { } ask)
        {
            return Do(ask);
        }
        if (DayNow.Event(text, DateTime.Now) is { } ev)
        {
            Hub.Store.Data.Events.Add(ev);
            Hub.Store.SaveData();
            Hub.Island?.RefreshCalendar();
            return Lang.F($"In your calendar: {ev.Title}, {DayNow.When(ev, DateTime.Now, Hub.Settings.General.Use24Hour)}");
        }
        TaskLists.Add(TaskLists.Visible(Hub.Settings).FirstOrDefault(), text);
        return Lang.T("Added to your tasks");
    }

    /// <summary>Does it and says what is so now.</summary>
    internal static string Do(DayAsk ask)
    {
        var time = Hub.Day.Run is { } run ? $"{Hub.Day.Name(run.Kind)} · {DayMath.Long(Hub.Day.RunTime)}" : Lang.T("Nothing was running");
        DayWords.Do(ask);
        return ask.Act switch
        {
            DayAct.Water => Lang.F($"Glass {Hub.Day.Sips(DateTime.Now).Count} of {Hub.Day.WaterGoal}"),
            DayAct.Stop => time,
            _ => ask.Minutes > 0 ? Lang.F($"{Hub.Day.Name(ask.Kind)} for {DayMath.Long(TimeSpan.FromMinutes(ask.Minutes))}") : Lang.F($"{Hub.Day.Name(ask.Kind)} is running")
        };
    }

    private void Say(string words)
    {
        _hint!.Text = words;
        System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(_hint)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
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
        foreach (var id in DayBook.KindIds)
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
        if (minutes is > 0 and < 180) return Lang.F($"in {LeaveBy.Length(minutes)}");
        var at = Fmt.Time(s, h24);
        return s.Date == now.Date ? at : s.Date == now.Date.AddDays(1) ? Lang.F($"tomorrow {at}") : Fmt.On(s, "ddd d MMM ") + at;
    }

    internal static string Sum(TimeSpan time, int streak, bool brief)
    {
        var t = time >= TimeSpan.FromMinutes(1) ? DayMath.Long(time) : "";
        var s = streak < 2 ? "" : brief ? Lang.F($"{streak} days") : Lang.F($"{streak} days in a row");
        return t.Length > 0 && s.Length > 0 ? $"{t} · {s}" : t + s;
    }

    /// <summary>A line with a day or a time is an event; one that is only words is not.</summary>
    internal static CalendarEvent? Event(string text, DateTime now)
    {
        if (Launcher.PlanCommand.Read(text, now, null) is { } plan) return plan.Event();
        var (ev, _) = IslandWindow.QuickAdd(text, now.Date, now);
        return ev.Time is null ? null : ev;
    }
}
