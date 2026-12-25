using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Day;

/// <summary>What is left to do, from every list, to tick off. What was just ticked stays, struck out, until <see cref="Forget"/>.</summary>
internal sealed class DayTasks : StackPanel
{
    private readonly HashSet<TaskItem> _ticked = [];

    internal int Rows { get; set; } = 3;
    internal double Size { get; init; } = 12.5;
    /// <summary>How wide a line may be before the list has been measured.</summary>
    internal double Usual { get; init; } = 144;
    /// <summary>A heading with how many are left; null for a list that has one already.</summary>
    internal double? Heading { get; init; }

    /// <summary>The first so many stand out, and the rest wait behind them. 0: all are the same.</summary>
    internal int Core { get; init; }

    /// <summary>A task is being dragged away, to be put somewhere. Null: they stay where they are.</summary>
    internal Action<string>? Carried { get; init; }

    internal void Forget() => _ticked.Clear();

    /// <summary>Returns how many are left to do.</summary>
    internal int Show()
    {
        var focused = Children.OfType<CheckBox>().FirstOrDefault(c => c.IsKeyboardFocused)?.Tag;
        Children.Clear();
        var all = TaskLists.Everything(Hub.Settings, Hub.Store.Data).ToList();
        // The check box gives its text all the width it asks for, so the text has to know where to end.
        var wide = ActualWidth > 60 ? ActualWidth : Usual;
        var show = all.Where(t => TaskLists.Open(t.Task) || t.Task.Done && _ticked.Contains(t.Task)).ToList();
        var open = show.Count(t => TaskLists.Open(t.Task));
        if (Heading is { } size) Children.Add(WidgetLook.Caps(open == 0 ? "To do" : Lang.F($"To do · {open} left"), size));
        if (show.Count == 0)
        {
            var none = Ui.Text(all.Any(t => t.Task.Done) ? Lang.T("All done") : Lang.T("Nothing to do"), "Text.Body", Size + 0.5, null, "T.Text2");
            none.Margin = new Thickness(0, 3, 0, 0);
            Children.Add(none);
            return 0;
        }
        // Open ones first, so what was ticked off makes room.
        int place = 0;
        foreach (var (widget, task) in TaskLists.InOrder(show, t => t.Task).Take(Rows))
        {
            bool core = place++ < Core && !task.Done, rest = Core > 0 && !core;
            var text = new TextBlock { Text = task.Text, FontSize = core ? Size + 2 : Size, FontWeight = core ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = wide - 32, Opacity = task.Done ? 0.6 : 1, TextDecorations = task.Done ? TextDecorations.Strikethrough : null };
            var check = new CheckBox { IsChecked = task.Done, Content = text, Tag = task, Margin = new Thickness(0, core ? 8 : rest && place == Core + 1 ? 12 : Size > 13 ? 5 : 2, 0, 0), ToolTip = Carried is null || task.Done ? task.Text : Lang.F($"{task.Text}\nDrag it onto the day to give it a time") };
            if (Carried is not null && !task.Done) Pull.On(check, () => Carried(task.Text));
            if (rest) text.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
            AutomationProperties.SetName(check, task.Text);
            if (Core > 0 && !task.Done)
            {
                check.ContextMenu = new ContextMenu();
                void Item(string words, bool first) { var i = new MenuItem { Header = words }; i.Click += (_, _) => TaskLists.PutFirst(widget, task, first, DateTime.Now); check.ContextMenu.Items.Add(i); }
                Item(Lang.T("Put it first"), true);
                if (task.First is not null) Item(Lang.T("Back to its place"), false);
            }
            // Not Click: a screen reader ticks a box without one.
            check.Checked += (_, _) => { _ticked.Add(task); TaskLists.Change(widget, task, true); };
            check.Unchecked += (_, _) => TaskLists.Change(widget, task, false);
            Children.Add(check);
            if (ReferenceEquals(task, focused)) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => check.Focus());
        }
        if (Carried is not null && open > 0 && show.Count < Math.Min(Rows, Core > 0 ? Core + 1 : Rows))
        {
            var how = Ui.Text(Lang.T("Drag one onto the day to give it a time"), "Text.Caption", 12, null, "T.Text2");
            how.Margin = new Thickness(0, 12, 0, 0);
            Children.Add(how);
        }
        return open;
    }
}

/// <summary>Tells a drag from a click: the pointer went down on something and moved away from there.</summary>
internal static class Pull
{
    private const double Far = 6;

    internal static void On(UIElement what, Action pulled)
    {
        Point? down = null;
        what.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(what);
        what.PreviewMouseLeftButtonUp += (_, _) => down = null;
        what.PreviewMouseMove += (_, e) =>
        {
            if (down is not { } from) return;
            if (e.LeftButton != MouseButtonState.Pressed) { down = null; return; }
            if ((e.GetPosition(what) - from).Length < Far) return;
            down = null;
            e.Handled = true;
            pulled();   // whoever carries it takes the mouse, so the click that began here never happens
        };
    }
}

/// <summary>One line to type into: water, a time, an event or a task. It answers in the same place.</summary>
internal sealed class DayBox : Grid
{
    internal static readonly string Hint = Lang.T("water · study 45m · dentist fri 3 PM · a task");
    private readonly TextBlock _hint;

    internal TextBox Box { get; }

    /// <summary>What is typed next goes to this time of this day.</summary>
    internal DateTime? For { get; private set; }
    internal event Action? ForChanged;
    /// <summary>The day that is looked at, where that can be another one than today.</summary>
    internal Func<DateTime>? Shown { get; init; }
    private (DayKind Kind, DateTime Day)? _amount;

    /// <summary>It waits for something in particular.</summary>
    internal bool Asks => For is not null || _amount is not null;

    internal DayBox(double size = 12.5, double height = 32)
    {
        Box = new TextBox { FontSize = size, MaxLength = 200, MinHeight = 0, Height = height, Padding = new Thickness(10.5, 0, 10.5, 0), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(Box, Lang.T("Add to your day"));
        AutomationProperties.SetHelpText(Box, Lang.T("Type water, study 45m, an event with a day and time, or a task, and press Enter"));
        Box.KeyDown += (_, e) => { if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(Box.Text))
        {
            e.Handled = true;
            if (_amount is { } a)
            {
                if (TrackerDesk.Take(a.Kind, a.Day, Box.Text) is not { } said) { Box.Clear(); Say(Lang.F($"No number in that. {TrackerDesk.Hint(a.Kind)}")); return; }
                _amount = null;
                Say(said);
                Box.Clear();
                return;
            }
            var words = For is { } when ? DayBoard.Plan(Box.Text, when) : DayBoard.Add(Box.Text, Shown?.Invoke());
            Ask(null);
            Say(words);
            Box.Clear();
        } };
        Box.TextChanged += (_, _) => _hint!.Visibility = Box.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        _hint = Ui.Text(Hint, "Text.Caption", size - 0.5, null, "T.Text2");
        _hint.IsHitTestVisible = false;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.Margin = new Thickness(14, 0, 12, 0)   /* where the typed words begin */;
        _hint.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetLiveSetting(_hint, AutomationLiveSetting.Polite);
        Children.Add(Box);
        Children.Add(_hint);
    }

    internal void Reset() => _hint.Text = Hint;

    /// <summary>Asks what happens at a time; null: no longer.</summary>
    internal void Ask(DateTime? when)
    {
        if (when is null && !Asks) return;
        _amount = null;
        For = when;
        _hint.Text = when is { } w ? Lang.F($"What is at {Fmt.Said(w, Hub.Settings.General.Use24Hour)}?") : Hint;
        if (when is not null) Box.Focus();
        ForChanged?.Invoke();
    }

    /// <summary>Asks how much of a tracker.</summary>
    internal void Ask(DayKind kind, DateTime day)
    {
        Ask(null);
        _amount = (kind, day);
        Box.Clear();
        Box.Focus();
        Say(TrackerDesk.Hint(kind));
    }

    internal void Say(string words)
    {
        _hint.Text = words;
        System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(_hint)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }
}
