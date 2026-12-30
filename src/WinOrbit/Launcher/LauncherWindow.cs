using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;
using WinOrbit.Shell;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Launcher;

/// <summary>
/// The launcher: press the shortcut, type, press Enter. Finds apps (desktop and Store), Windows and WinOrbit
/// settings, quick actions, recent files, does maths and unit conversion, and falls back to a web search in
/// your own browser. Liquid Glass like the island; hides the moment it loses focus.
/// </summary>
public sealed class LauncherWindow : Window
{
    private const double Pad = 30, PanelWidth = 640, SearchRow = 66;
    private readonly GlassSurface _glass = new() { SampleWallpaper = true, CornerRadius = new CornerRadius(26), ShadowSize = 30 };
    private readonly LauncherStage _stage;
    private readonly TextBox _box = new();
    private readonly TextBlock _hint = new();
    private readonly StackPanel _list = new();
    private readonly SelectionTrack _track = new() { Radius = 14, Inset = 1, Margin = new Thickness(10, 8, 10, 4) };
    private readonly List<(TextBlock Subtitle, TextBlock Enter, ToggleButton? Switch)> _labels = [];
    private CancellationTokenSource? _session;
    private readonly TextBlock _footer = new();
    private (int X, int Y) _corner;   // the window's, in screen pixels
    private int _opened;   // times, so there is something else to try each time
    private List<LauncherItem> _results = new();
    private List<LauncherItem> _snapshot = new();
    private int _selected;
    private bool _navigated;
    private string? _armed;

    /// <summary>How long a setting flipped here can be put back.</summary>
    internal static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(300), BetweenPages = TimeSpan.FromMilliseconds(15);
    private readonly DispatcherTimer _undoOffer = new() { Interval = UndoTime };
    private readonly DispatcherTimer _learn = new(DispatcherPriority.ApplicationIdle);
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromMilliseconds(140) };   // a pause between letters
    private readonly Button _undo;
    private (PlainSwitch Setting, bool Was)? _flipped;

    public LauncherWindow()
    {
        Title = "WinOrbit Launcher";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "F.Family");
        SetResourceReference(ForegroundProperty, "T.Text");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        // search row
        var search = new Grid { Height = SearchRow - 8, Margin = new Thickness(20, 4, 20, 4) };
        search.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        search.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        search.Children.Add(Ui.Icon(Glyph.Search, 18, "T.Accent").With(t => { t.Margin = new Thickness(0, 0, 14, 0); }));
        _box.SetResourceReference(StyleProperty, "TextBox.Bare");
        _box.FontSize = 21;
        _box.VerticalContentAlignment = VerticalAlignment.Center;
        _box.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(_box, Lang.T("Search apps, settings and actions"));
        AutomationProperties.SetHelpText(_box, Lang.T("Use Up and Down to choose a result, Enter to select, Control Enter to turn a setting on or off, Control K for more actions, Escape to clear or close."));
        _box.TextChanged += (_, _) =>
        {
            Refresh();
            if (IsVisible && _box.Text.Length > 0) AnnounceSelection();
        };
        _box.PreviewKeyDown += OnKey;
        // With Tab the keyboard can be on a suggestion instead: these keys still belong to the list.
        PreviewKeyDown += (_, e) =>
        {
            if (_box.IsKeyboardFocusWithin || e.Key is not (Key.Escape or Key.Up or Key.Down)) return;
            _box.Focus();
            OnKey(_box, e);
        };
        // The Menu key and Shift+F10 mean the chosen result; a right click in the box keeps the box's own menu.
        _box.PreviewKeyUp += (_, e) => { if (e.Key == Key.Apps) e.Handled = ShowMore(); };
        _hint.Text = Lang.T("Search apps, settings, files — or type a sum");
        _hint.FontSize = 21;
        _hint.IsHitTestVisible = false;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.Margin = new Thickness(2, 0, 0, 0);
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "T.Text3");
        var boxHost = new Grid { Children = { _hint, _box } };
        Grid.SetColumn(boxHost, 1);
        search.Children.Add(boxHost);

        var divider = new Border { Height = 1, Margin = new Thickness(18, 0, 18, 0) };
        divider.SetResourceReference(Border.BackgroundProperty, "T.Divider");

        _track.Children.Add(_list);
        _footer.FontSize = 11;
        _footer.VerticalAlignment = VerticalAlignment.Center;
        _footer.TextTrimming = TextTrimming.CharacterEllipsis;
        _footer.SetResourceReference(TextBlock.ForegroundProperty, "T.Text3");
        _undo = Kit.Btn("Undo", () => UndoFlip());
        _undo.SetResourceReference(StyleProperty, "Button.Ghost");
        _undo.Padding = new Thickness(10, 2, 10, 2);
        _undo.FontSize = 11.5;
        _undo.Focusable = false;   // the keys stay in the box: Ctrl+Z
        _undo.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(_undo, Dock.Right);
        // As high as the button, so the window doesn't jump when it comes and goes.
        var foot = new DockPanel { Height = 24, Margin = new Thickness(22, 0, 14, 7), Children = { _undo, _footer } };
        _undoOffer.Tick += (_, _) => EndUndoOffer();
        _learn.Tick += (_, _) => Learn();
        _look.Tick += (_, _) => LookForFiles();

        var stack = new StackPanel { Children = { search, divider, _track, foot } };
        Content = _stage = new LauncherStage(_glass, stack, PanelWidth, Pad, SearchRow);

        Hub.Clipboard.Changed += RefreshClipboard;
        Hub.Shelf.Changed += RefreshShelf;
        Closed += (_, _) =>
        {
            EndSession();
            _learn.Stop();
            _look.Stop();
            EndUndoOffer();
            Hub.Clipboard.Changed -= RefreshClipboard;
            Hub.Shelf.Changed -= RefreshShelf;
        };
        Deactivated += (_, _) => Dismiss();
        LocationChanged += (_, _) => _glass.UpdateBackdrop();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        SizeChanged += (_, _) => _glass.UpdateBackdrop();
    }

    /// <summary>
    /// Open on the monitor under the mouse, a quarter of the way down, with the text selected. It grows out of that
    /// monitor's island when there is one showing, and you can type from the first moment.
    /// </summary>
    public void Open()
    {
        _snapshot = LauncherIndex.Snapshot();
        _opened++;
        EndSession();
        _session = new();
        _ = RefreshAfterIndex(LauncherIndex.RefreshApps(), _session.Token);
        _ = RefreshAfterIndex(LauncherIndex.RefreshRecent(), _session.Token);
        Native.GetCursorPos(out var cursor);
        var mon = Monitors.All().FirstOrDefault(m => cursor.X >= m.Bounds.Left && cursor.X < m.Bounds.Right && cursor.Y >= m.Bounds.Top && cursor.Y < m.Bounds.Bottom) ?? Monitors.Primary;
        var scale = mon.Scale <= 0 ? 1 : mon.Scale;
        var home = new Point((mon.Bounds.Left + mon.Bounds.Width / 2.0) / scale - PanelWidth / 2, (mon.Bounds.Top + mon.Bounds.Height * 0.2) / scale);
        var from = !Motion.Still ? LauncherStage.Start(Hub.Island?.PillOn(mon.Device), new Rect(mon.Bounds.Left, mon.Bounds.Top, mon.Bounds.Width, mon.Bounds.Height)) : null;
        if (from is { } pill) from = new Rect(pill.X / scale, pill.Y / scale, pill.Width / scale, pill.Height / scale);
        var corner = _stage.Set(from, home).TopLeft;
        _corner = ((int)Math.Round(corner.X * scale), (int)Math.Round(corner.Y * scale));
        new WindowInteropHelper(this).EnsureHandle();
        Place();
        _armed = null;
        Refresh();
        if (from is not null) _stage.Fly();
        Show();
        Place();   // again: another scaling makes Windows propose a place of its own
        Activate();
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.SetForegroundWindow(hwnd);
        _box.Focus();
        _box.SelectAll();
        _glass.BeginAnimation(OpacityProperty, null);
        _glass.Opacity = 1;
        _glass.RenderTransform = Transform.Identity;
        if (from is not null) Hub.Island?.Nod(mon.Device);
        else if (!Motion.Still)
        {
            _glass.Opacity = 0;
            var st = new ScaleTransform(0.97, 0.97);
            _glass.RenderTransformOrigin = new Point(0.5, 0);
            _glass.RenderTransform = st;
            Motion.To(_glass, OpacityProperty, 1, 160);
            Motion.To(st, ScaleTransform.ScaleXProperty, 1, 260, Motion.Spring);
            Motion.To(st, ScaleTransform.ScaleYProperty, 1, 260, Motion.Spring);
        }
        _glass.UpdateBackdrop();
    }

    /// <summary>
    /// To its corner in the screen's own pixels. Left and Top won't do: WPF reads those with the scaling of the screen the
    /// window was on last, which puts it elsewhere on a screen with another one.
    /// </summary>
    private void Place() =>
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, _corner.X, _corner.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);

    private void EndSession()
    {
        _session?.Cancel();
        _session?.Dispose();
        _session = null;
    }

    private async Task RefreshAfterIndex(Task warming, CancellationToken session)
    {
        if (warming.IsCompleted) return;
        try
        {
            await warming.WaitAsync(session);
            if (!session.IsCancellationRequested && IsVisible && !_navigated && _armed is null && (!LocalQuery(_box.Text) || ClipSearch.Term(_box.Text) is not null))
                Refresh();
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { return; }
        catch (Exception ex) { Log.WarnOnce("Refreshing launcher results", ex); }
    }

    internal static bool LocalQuery(string text) =>
        ClipSearch.Term(text) is not null || ShelfSearch.Term(text) is not null || TaskCommand.Matches(text.TrimStart());

    public void Dismiss()
    {
        if (!IsVisible) return;
        EndSession();
        _learn.Stop();
        _look.Stop();
        FileSearch.Clear();
        EndUndoOffer();
        _stage.Stop();
        Hide();
        if (LocalQuery(_box.Text)) _box.Clear();
        _armed = null;
    }

    private void RefreshShelf()
    {
        if (ShelfSearch.Term(_box.Text) is not null) Refresh();
    }

    private void RefreshClipboard()
    {
        if (ClipSearch.Term(_box.Text) is not null) Refresh();
    }

    private void Refresh()
    {
        _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _results = LauncherIndex.Search(_box.Text, _snapshot);
        _selected = 0;
        _navigated = false;
        _armed = null;
        _learn.Stop();
        _look.Stop();
        if (FileSearch.Enabled && AskFor(_box.Text) is not null) _look.Start();
        // The pages are read the first time someone types a sentence, and only once they pause.
        if (!SettingsSearch.Learned && !LocalQuery(_box.Text) && PlainWords.Read(_box.Text) is not null)
        {
            _learn.Interval = TypingPause;
            _learn.Start();
        }
        Render();
    }

    /// <summary>The name to look for among the files; null while typing a command, or too little.</summary>
    internal static string? AskFor(string typed)
    {
        var q = typed.Trim();
        var name = FileSearch.Term(q) ?? (LocalQuery(q) ? null : q);
        return name is not null && FileSearch.Worth(name) ? name : null;
    }

    private async void LookForFiles()
    {
        _look.Stop();
        if (AskFor(_box.Text) is not { } name || _session is not { } session) return;
        try
        {
            var stop = session.Token;
            if (!await FileSearch.Look(name, stop) || stop.IsCancellationRequested) return;
            // A choice already made stays where it is.
            if (IsVisible && !_navigated && _armed is null && AskFor(_box.Text) == name) { Refresh(); AnnounceSelection(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.WarnOnce("Looking for files", new InvalidOperationException(ex.GetType().Name)); }
    }

    /// <summary>One page per tick, so a key pressed in between is never held up by more than one of them.</summary>
    private void Learn()
    {
        _learn.Interval = BetweenPages;
        if (!SettingsSearch.LearnPage()) return;
        _learn.Stop();
        if (!IsVisible || _navigated || _armed is not null) return;
        Refresh();
        AnnounceSelection();   // it may be another one now
    }

    private void Render()
    {
        _track.Select(null);
        _labels.Clear();
        _list.Children.Clear();
        ShowHint();
        if (_results.Count == 0)
        {
            _list.Children.Add(Ui.Text(_box.Text.Length == 0 ? Lang.T("Start typing. The apps you open most will show up here. Or try one of these:") : Lang.T("No matches."), "Text.Caption", 12.5).With(t => t.Margin = new Thickness(12, 6, 12, 8)));
            if (_box.Text.Length == 0) _list.Children.Add(ToTry());
            return;
        }
        for (var i = 0; i < _results.Count; i++)
        {
            var row = Row(_results[i], i);
            // A little air between what is going on now and what you usually open.
            if (i > 0 && _results[i - 1].Kind is ItemKind.Now && _results[i].Kind is not (ItemKind.Now or ItemKind.File or ItemKind.Clip)) row.Margin = new Thickness(0, 7, 0, 1);
            _list.Children.Add(row);
        }
        SelectRow(_selected, true);
    }

    /// <summary>Lines to try while the launcher doesn't know you yet: one click types it.</summary>
    private WrapPanel ToTry()
    {
        var panel = new WrapPanel { Margin = new Thickness(9, 0, 9, 6) };
        foreach (var line in RightNow.ToTry)
        {
            var chip = Kit.Btn(line, () => { _box.Text = line; _box.CaretIndex = line.Length; _box.Focus(); });
            chip.Margin = new Thickness(3);
            chip.Padding = new Thickness(11, 5, 11, 5);
            chip.FontSize = 12;
            AutomationProperties.SetName(chip, Lang.F($"Try {line}"));
            panel.Children.Add(chip);
        }
        return panel;
    }

    private void ShowHint()
    {
        var flip = Selected?.Switch is { } plain ? (plain.IsOn(Hub.Settings) ? Lang.T("     Ctrl+Enter  Turn off") : Lang.T("     Ctrl+Enter  Turn on")) : "";
        if (Selected is { } s && HasMore(s)) flip += Lang.T("     Ctrl+K  More");
        var undo = UndoOffered ? Lang.T("     Ctrl+Z  Undo") : "";
        _footer.Text = _box.Text.Length == 0 && !UndoOffered ? (_results.Count == 0 ? "" : Lang.F($"Try  {string.Join("   ·   ", RightNow.Three(_opened))}")) :
            Lang.F($"↑ ↓  Choose     Enter  Select{flip}{undo}     Esc  Clear");
        _undo.Visibility = UndoOffered ? Visibility.Visible : Visibility.Collapsed;
    }

    internal LauncherItem? Selected => _selected >= 0 && _selected < _results.Count ? _results[_selected] : null;
    internal string Hint => _footer.Text;
    internal bool UndoOffered => _flipped is not null;
    internal void Type(string text) => _box.Text = text;

    /// <summary>Flips the setting in the selected row and stays open. False when this row has nothing to flip.</summary>
    internal bool FlipSelected()
    {
        if (Selected?.Switch is not { } plain) return false;
        Flip(plain, !plain.IsOn(Hub.Settings));
        return true;
    }

    private void Flip(PlainSwitch plain, bool on)
    {
        var was = plain.IsOn(Hub.Settings);
        if (was == on || !Set(plain, on)) { ShowSwitches(); return; }
        _flipped = (plain, was);
        _undoOffer.Stop();
        _undoOffer.Start();
        AutomationProperties.SetName(_undo, Lang.F($"Undo {Lang.T(plain.Label)}"));
        ShowSwitches();
        Say((on ? Lang.F($"{Lang.T(plain.Label)} on. Control Z to undo.") : Lang.F($"{Lang.T(plain.Label)} off. Control Z to undo.")));
    }

    internal void UndoFlip()
    {
        if (_flipped is not { } last) return;
        EndUndoOffer();
        if (Set(last.Setting, last.Was)) Say((last.Was ? Lang.F($"{Lang.T(last.Setting.Label)} on again.") : Lang.F($"{Lang.T(last.Setting.Label)} off again.")));
        ShowSwitches();
    }

    internal void EndUndoOffer()
    {
        _undoOffer.Stop();
        _flipped = null;
        ShowHint();
    }

    private static bool Set(PlainSwitch plain, bool on)
    {
        try { return App.Current is { } app ? app.Flip(plain, on) : PlainSwitches.Set(plain, on, null); }
        catch (Exception ex) { Log.Warn($"Launcher could not switch {plain.Label}: {ex.Message}"); return false; }
    }

    /// <summary>Every switch in the list shows what the settings say now.</summary>
    private void ShowSwitches()
    {
        for (var i = 0; i < _labels.Count; i++)
            if (_labels[i].Switch is { } shown && _results[i].Switch is { } plain) shown.IsChecked = plain.IsOn(Hub.Settings);
        ShowHint();
    }

    private void Say(string message) => SearchFeedback.Announce(_box, "WinOrbit.Launcher.Selection", message);

    private FrameworkElement Row(LauncherItem item, int index)
    {
        var row = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand, Background = Brushes.Transparent };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        FrameworkElement icon;
        var img = item.AppId is not null ? AppIcons.Get(item.AppId) : null;
        if (img is not null) icon = new Image { Source = img, Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left };
        else
        {
            var picture = new Image { Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left };
            var bead = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), HorizontalAlignment = HorizontalAlignment.Left };
            bead.SetResourceReference(Border.BackgroundProperty, "T.Input");
            bead.Child = Ui.Icon(item.Glyph, 14, item.Kind is ItemKind.Calc or ItemKind.Now ? "T.Accent" : "T.Text2");
            icon = new Grid { Children = { bead, picture } };
            if (item.Kind is ItemKind.Recent or ItemKind.File && item.File?.Invoke() is { } file) ShowPicture(file.Path, picture, bead);
        }
        g.Children.Add(icon);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(item.Title, "Text.Body", item.Kind == ItemKind.Calc ? 17 : 14, FontWeights.SemiBold).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
        var sub = Ui.Text(item.Subtitle, "Text.Caption", 11.5);
        sub.TextTrimming = TextTrimming.CharacterEllipsis;
        sub.TextWrapping = TextWrapping.NoWrap;
        text.Children.Add(sub);
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        var enter = Ui.Text("↵", "Text.Caption", 15);
        enter.Margin = new Thickness(8, 0, 0, 0);
        enter.VerticalAlignment = VerticalAlignment.Center;
        enter.Visibility = Visibility.Hidden;
        var end = new StackPanel { Orientation = Orientation.Horizontal };
        ToggleButton? flip = null;
        if (item.Switch is { } plain)
        {
            flip = Kit.Switch(plain.IsOn(Hub.Settings), on => { if (on != plain.IsOn(Hub.Settings)) Flip(plain, on); }, item.Title);
            flip.Resources.MergedDictionaries.Add(Hub.Theme.SettingsAccent);   // green when the accent is white, as in Settings
            flip.Focusable = false;
            flip.Margin = new Thickness(12, 0, 0, 0);
            end.Children.Add(flip);
        }
        end.Children.Add(enter);
        Grid.SetColumn(end, 2);
        g.Children.Add(end);
        _labels.Add((sub, enter, flip));
        row.Child = g;
        // A stationary pointer must not steal a keyboard selection when results change underneath it.
        row.MouseMove += (_, _) => { if (_selected != index) SelectRow(index); };
        row.MouseRightButtonUp += (_, e) => { if (_selected != index) SelectRow(index); e.Handled = ShowMore(); };
        row.MouseLeftButtonUp += (_, _) => { if (_selected != index) SelectRow(index); Run(); };
        return row;
    }

    /// <summary>A recent file shows itself: the picture, the first page, or the icon of its kind.</summary>
    private static async void ShowPicture(string path, Image picture, Border bead)
    {
        if (await AppIcons.PictureAsync(path) is not { } image) return;   // no answer: the plain sign stays
        picture.Source = image;
        bead.Visibility = Visibility.Hidden;
    }

    // ----- what else can be done with a result -----

    /// <summary>Asked for the hint on every step, so without asking Windows: a Store app (its id has a "!") has no file to show.</summary>
    private static bool HasMore(LauncherItem item) => item.AppId?.Contains('!') == false || item.File is not null || Hub.Store.Data.LaunchCounts.ContainsKey(item.Key);

    /// <summary>The chosen result's other actions, in a menu under its row. False when there are none.</summary>
    internal bool ShowMore()
    {
        if (Selected is not { } item || !HasMore(item)) return false;
        var extras = ResultActions.For(item);
        if (extras.Count == 0) return false;
        var menu = new ContextMenu { PlacementTarget = _list.Children[_selected], Placement = PlacementMode.Bottom };
        foreach (var extra in extras)
        {
            var row = new MenuItem { Header = extra.Label, Icon = Ui.Icon(extra.Glyph, 13, "T.Text2"), InputGestureText = extra.Keys };
            AutomationProperties.SetAcceleratorKey(row, extra.Keys);
            row.Click += (_, _) => RunExtra(extra);
            menu.Items.Add(row);
        }
        menu.Closed += (_, _) => { if (IsVisible) _box.Focus(); };
        menu.IsOpen = true;
        return true;
    }

    /// <summary>One of them by its shortcut, without the menu.</summary>
    private bool RunExtra(string id)
    {
        if (Selected is not { } item || !HasMore(item) || ResultActions.For(item).FirstOrDefault(x => x.Id == id) is not { } extra) return false;
        RunExtra(extra);
        return true;
    }

    private void RunExtra(ResultActions.Extra extra)
    {
        if (extra.Id == "forget") { extra.Run(); Refresh(); Say(Lang.T("Forgotten.")); return; }
        Dismiss();
        try { extra.Run(); }
        catch (Exception ex)
        {
            Log.Warn($"Launcher action {extra.Id} failed: {ex.GetType().Name}");
            Hub.Island.Peek(Glyph.Warning, Lang.T("Windows couldn't do that"));
        }
    }

    private void SelectRow(int index, bool initial = false)
    {
        if (!initial)
        {
            _navigated = true;
            var previous = _labels[_selected];
            previous.Enter.Visibility = Visibility.Hidden;
            if (_armed is not null)
            {
                previous.Subtitle.Text = _results[_selected].Subtitle;
                previous.Subtitle.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
            }
        }
        _armed = null;
        _selected = index;
        _labels[index].Enter.Visibility = Visibility.Visible;
        ShowHint();
        _track.Select((FrameworkElement)_list.Children[index], initial);
    }

    internal static string Announcement(LauncherItem item, int index, int count, bool confirm)
    {
        var name = item.Kind switch
        {
            ItemKind.Web => Lang.T("Web search"),
            ItemKind.Recent => Lang.T("Recent file"),
            ItemKind.File when item.File is not null => Lang.T("File"),
            ItemKind.Clip => Lang.T("Clipboard result"),
            ItemKind.Checklist => Lang.T("Task result"),
            ItemKind.Shelf => Lang.T("Shelf result"),
            ItemKind.Option when item.Switch is { } plain => $"{item.Title}, {(plain.IsOn(Hub.Settings) ? Lang.T("on") : Lang.T("off"))}",
            _ => item.Title
        };
        return confirm ? Lang.F($"{name}. Select again to confirm.") : Lang.F($"{name}, {index + 1} of {count}.");
    }

    private void AnnounceSelection()
    {
        var message = _results.Count == 0 ? Lang.T("No matches.") :
            Announcement(_results[_selected], _selected, _results.Count, _armed is not null);
        Say(message);
    }

    private void MoveSelection(int delta)
    {
        if (_results.Count == 0) return;
        if (Waiting) { AnnounceSelection(); return; }
        SelectRow((_selected + delta + _results.Count) % _results.Count);
        AnnounceSelection();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                if (_box.Text.Length > 0) _box.Clear(); else Dismiss();
                e.Handled = true; break;
            case Key.Down:
                MoveSelection(1);
                e.Handled = true; break;
            case Key.Up:
                MoveSelection(-1);
                e.Handled = true; break;
            case Key.Enter when e.IsRepeat:
                e.Handled = true; break;   // held down, it would answer "Press Enter again" by itself, or flip a switch back and forth
            case Key.System when e.SystemKey == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift:
                e.Handled = ShowMore(); break;
            case Key.K when Keyboard.Modifiers == ModifierKeys.Control:
                ShowMore(); e.Handled = true; break;
            case Key.O when Keyboard.Modifiers == ModifierKeys.Control:
                e.Handled = RunExtra("folder"); break;
            case Key.C when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift):
                e.Handled = RunExtra("path"); break;
            case Key.Enter when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift):
                RunExtra("admin");
                e.Handled = true; break;
            case Key.Enter:
                if (Keyboard.Modifiers != ModifierKeys.Control || !FlipSelected()) Run();
                e.Handled = true; break;
            case Key.Z when UndoOffered && Keyboard.Modifiers == ModifierKeys.Control:
                UndoFlip(); e.Handled = true; break;
        }
    }

    /// <summary>"Looking…" or "No file of that name": something to read, not to choose.</summary>
    private bool Waiting => _selected >= 0 && _selected < _results.Count && _results[_selected].Key == FileSearch.NoneKey;

    private void Run()
    {
        if (_selected < 0 || _selected >= _results.Count || Waiting) return;
        var item = _results[_selected];
        if (item.Confirm && _armed != item.Key)
        {
            _armed = item.Key;
            var label = _labels[_selected].Subtitle;
            label.Text = Lang.T("Select again to confirm");
            label.SetResourceReference(TextBlock.ForegroundProperty, "T.Warn");
            AnnounceSelection();
            return;
        }
        _armed = null;
        Dismiss();
        try
        {
            LauncherIndex.Used(item);
            item.Run();
            if (item.Copies) Hub.Island.Peek(Glyph.Copy, Lang.T("Result copied"));
        }
        catch (Exception ex)
        {
            if (item.Copies && ex is System.Runtime.InteropServices.ExternalException)   // another program holds the clipboard
            {
                Log.Warn("Copying a result: " + ex.GetType().Name);
                Hub.Island.Peek(Glyph.Warning, Lang.T("The clipboard is busy. Try again."));
                return;
            }
            if (item.Kind is ItemKind.Clip or ItemKind.Checklist or ItemKind.Shelf)
            {
                Log.Warn("Local launcher action failed: " + ex.GetType().Name);
                Hub.Island.Peek(Glyph.Warning, Lang.T("Item unavailable"));
                return;
            }
            Log.Warn($"Launcher could not open one ({item.Kind}): {Log.Kind(ex)}");   // never its name: it can be a private file
            Dialogs.Message("Couldn't open that", ex.Message);
        }
    }
}
