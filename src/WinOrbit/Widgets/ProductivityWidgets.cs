using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

internal sealed class FocusWidget : WidgetView
{
    private readonly Ring _ring = new() { Thickness = 8 };
    private readonly TextBlock _time = Ui.Text("25:00", "Text.Display", 34), _mode = Ui.Text(Lang.T("Focus"), "Text.Caption", 12), _stats = Ui.Text("", "Text.Caption", 11.5);
    private readonly Button _start;

    public FocusWidget(WidgetInstance i) : base(i)
    {
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var dial = new Grid { MaxWidth = 190, MaxHeight = 190 };
        dial.Children.Add(_ring);
        var centre = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        _time.HorizontalAlignment = HorizontalAlignment.Center; _mode.HorizontalAlignment = HorizontalAlignment.Center;
        _mode.MaxWidth = 96; _mode.TextTrimming = TextTrimming.CharacterEllipsis; _mode.TextWrapping = TextWrapping.NoWrap;   // a long timer name must not shrink the clock
        centre.Children.Add(_time); centre.Children.Add(_mode);
        dial.Children.Add(new Viewbox { Child = centre, Margin = new Thickness(26) });
        Children.Add(dial);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        _start = Ui.Button("Start", () => Hub.Timers.Toggle(), "Button.Accent");
        _start.MinWidth = 84;
        buttons.Children.Add(_start);
        buttons.Children.Add(Ui.IconButton(Glyph.Refresh, "Reset", () => Hub.Timers.Reset()).With(b => b.Margin = new Thickness(8, 0, 0, 0)));
        Children.Add(buttons.At(1, 0));
        _stats.HorizontalAlignment = HorizontalAlignment.Center; _stats.Margin = new Thickness(0, 9, 0, 0); _stats.TextAlignment = TextAlignment.Center;
        Children.Add(_stats.At(2, 0));
    }

    private void Update()
    {
        var t = Hub.Timers;
        _time.Text = t.Display;
        _mode.Text = t.ModeLabel;
        _ring.Value = t.Mode == TimerMode.Stopwatch ? (t.Elapsed.TotalSeconds % 60) / 60.0 : 1 - t.Progress;
        _start.Content = t.Running ? Lang.T("Pause") : t.IsActive ? Lang.T("Resume") : Lang.T("Start");
        _stats.Text = t.CompletedToday == 0 ? Lang.T("No sessions yet today") : (t.CompletedToday == 1 ? Lang.F($"Today: {t.CompletedToday} session · {t.MinutesToday} min") : Lang.F($"Today: {t.CompletedToday} sessions · {t.MinutesToday} min"));
    }

    protected override void OnStart() { Hub.Timers.Changed += Update; Update(); }
    protected override void OnStop() => Hub.Timers.Changed -= Update;

    public override void BuildMenu(ItemCollection items)
    {
        var t = Hub.Timers;
        var mode = new MenuItem { Header = Lang.T("Mode") };
        mode.Items.Add(Item("Focus (Pomodoro)", () => t.SetMode(TimerMode.Focus), t.Mode is TimerMode.Focus or TimerMode.Break));
        mode.Items.Add(Item("Countdown", () => t.SetMode(TimerMode.Countdown), t.Mode == TimerMode.Countdown));
        mode.Items.Add(Item("Stopwatch", () => t.SetMode(TimerMode.Stopwatch), t.Mode == TimerMode.Stopwatch));
        items.Add(mode);
        var len = new MenuItem { Header = Lang.T("Length") };
        foreach (var m in new[] { 5, 10, 15, 25, 45, 50, 60, 90 })
            len.Items.Add(Item(Lang.F($"{m} minutes"), () => t.SetMode(t.Mode is TimerMode.Stopwatch or TimerMode.Break ? TimerMode.Focus : t.Mode, m), Math.Abs(t.Total.TotalMinutes - m) < 0.01 && t.Mode != TimerMode.Stopwatch));
        items.Add(len);
        var brk = new MenuItem { Header = Lang.T("Break length") };
        foreach (var m in new[] { 3, 5, 10, 15 }) brk.Items.Add(Item(Lang.F($"{m} minutes"), () => t.BreakMinutes = m, t.BreakMinutes == m));
        items.Add(brk);
    }
}

// =====================================================================================
internal sealed class NotesWidget : WidgetView
{
    private readonly TextBox _box = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 13.5 };
    private readonly TextBlock _hint = Ui.Text(Lang.T("Write a note…"), "Text.Caption", 13.5, null, "T.Text3");
    private bool _loading;

    public NotesWidget(WidgetInstance i) : base(i)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Children.Add(WidgetLook.Head(Instance.Opt("title", Lang.T("Notes"))));
        _box.SetResourceReference(StyleProperty, "TextBox.Bare");
        System.Windows.Automation.AutomationProperties.SetName(_box, Lang.T("Note text"));
        _hint.IsHitTestVisible = false;
        Children.Add(_hint.At(1, 0));
        Children.Add(_box.At(1, 0));
        _box.TextChanged += (_, _) =>
        {
            _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_loading) return;
            Hub.Store.Data.Notes[Instance.Id] = _box.Text;
            Hub.Store.SaveData();
        };
    }

    protected override void OnStart()
    {
        _loading = true;
        _box.Text = Hub.Store.Data.Notes.TryGetValue(Instance.Id, out var t) ? t : "";
        _loading = false;
    }

    protected override void OnStop() { }

    public override void BuildMenu(ItemCollection items) => items.Add(Item("Rename…", () =>
    {
        if (Dialogs.Prompt("Rename note", "Title shown at the top of this note.", Instance.Opt("title", Lang.T("NOTES"))) is { Length: > 0 } t) { Instance.Options["title"] = t.ToUpperInvariant(); Save(); Host?.Rebuild(); }
    }));
}

// =====================================================================================
internal sealed class TasksWidget : WidgetView
{
    /// <summary>How long "Undo deletion" stays in the list; the right-click menu keeps undo after that.</summary>
    internal static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(10);
    private readonly DispatcherTimer _undoOffer = new() { Interval = UndoTime };
    private Button? _undoButton;
    private readonly TaskUndo _undo = new();
    private readonly StackPanel _list = new();
    private readonly TextBox _input = new() { FontSize = 13 };
    private readonly TextBlock _count = WidgetLook.Data("", 10.5, "T.Text3");
    private List<TaskItem> Items
    {
        get
        {
            if (!Hub.Store.Data.Tasks.TryGetValue(Instance.Id, out var l)) Hub.Store.Data.Tasks[Instance.Id] = l = new List<TaskItem>();
            return l;
        }
    }

    public TasksWidget(WidgetInstance i) : base(i)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var head = WidgetLook.Head(TaskLists.Title(Instance), _count);
        head.Margin = new Thickness(0, 0, 4, 8);
        Children.Add(head);
        Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list, Focusable = false }.At(1, 0));
        _input.Margin = new Thickness(0, 8, 4, 0);
        _input.ToolTip = Lang.T("Type a task and press Enter");
        System.Windows.Automation.AutomationProperties.SetName(_input, Lang.T("New task"));
        _input.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || string.IsNullOrWhiteSpace(_input.Text)) return;
            TaskLists.Add(Instance, _input.Text);
            _input.Clear();
            e.Handled = true;
        };
        Children.Add(_input.At(2, 0));
        _undoOffer.Tick += (_, _) => EndUndoOffer();
    }

    internal bool UndoOffered => _undoOffer.IsEnabled;

    /// <summary>Takes the button away and leaves the rest of the list alone.</summary>
    internal void EndUndoOffer()
    {
        _undoOffer.Stop();
        if (_undoButton is null) return;
        _list.Children.Remove(_undoButton);
        _undoButton = null;
    }

    internal void Remove(TaskItem? task)
    {
        if (!_undo.Remove(Items, task)) return;
        _undoOffer.Stop();
        _undoOffer.Start();
        Hub.Store.SaveData();
        Render();
    }

    private void Undo()
    {
        if (!_undo.Restore(Items)) return;
        EndUndoOffer();
        Hub.Store.SaveData();
        Render();
    }

    internal void Render()
    {
        _list.Children.Clear();
        var items = Items;
        foreach (var task in items)
        {
            var row = Ui.Grid("*,auto");
            row.Margin = new Thickness(0, 3, 0, 3);
            var text = new TextBlock { Text = task.Text, TextWrapping = TextWrapping.Wrap, FontSize = 13, Opacity = task.Done ? 0.5 : 1, TextDecorations = task.Done ? TextDecorations.Strikethrough : null };
            var check = new CheckBox { IsChecked = task.Done, Content = text };
            System.Windows.Automation.AutomationProperties.SetName(check, task.Text);
            check.Checked += (_, _) => TaskLists.Change(Instance, task, true);
            check.Unchecked += (_, _) => TaskLists.Change(Instance, task, false);
            row.Children.Add(check);
            var del = Ui.IconButton(Glyph.Cancel, "Delete task", () => Remove(task), 24).At(0, 1);
            del.Opacity = 0;
            row.MouseEnter += (_, _) => del.Opacity = 0.8;
            row.MouseLeave += (_, _) => del.Opacity = del.IsKeyboardFocusWithin ? 1 : 0;
            del.IsKeyboardFocusWithinChanged += (_, _) => del.Opacity = del.IsKeyboardFocusWithin || row.IsMouseOver ? 1 : 0;
            row.Background = Brushes.Transparent;
            row.Children.Add(del);
            _list.Children.Add(row);
        }
        _undoButton = null;
        if (_undoOffer.IsEnabled)
        {
            _undoButton = new Button
            {
                Content = _undo.Count == 1 ? Lang.T("Undo deletion") : Lang.F($"Restore {_undo.Count} tasks"),
                HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12, Padding = new Thickness(9, 4, 9, 4)
            };
            _undoButton.Click += (_, _) => Undo();
            _list.Children.Insert(0, _undoButton);
        }
        if (items.Count == 0) _list.Children.Add(Ui.Text(Lang.T("Nothing here yet. Add your first item below."), "Text.Caption", 12, null, "T.Text3"));
        _count.Text = items.Count == 0 ? "" : $"{items.Count(t => t.Done)}/{items.Count}";
    }

    protected override void OnStart() => Render();
    protected override void OnStop() => EndUndoOffer();

    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Choice("Kind", "variant", ("Tasks", ""), (Lang.T("Daily objectives"), "objectives")));
        if (Items.Any(t => t.Done)) items.Add(Item("Clear completed", () => Remove(null)));
        if (_undo.Count > 0) items.Add(Item("Undo task removal", Undo));
    }
}
