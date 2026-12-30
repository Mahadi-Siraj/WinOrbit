using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Editing the Control Centre where it stands: the pencil in the header, a long press on it, the island's menu, or
/// Settings. Every control stays in view and can be dragged, pulled to another size or taken out; a free place offers to
/// add one. The tools stand where the tabs were. Each change is kept at once and can be undone until you're done.
/// </summary>
public partial class IslandWindow
{
    private bool _editingControls;
    private readonly Stack<List<Placed>> _undoControls = new();
    private List<Placed>? _before;     // the layout a drag began with: every step of it is worked out from there
    private Point _taken;              // where the dragged one stood
    private string? _picked;
    private readonly List<(Press Ring, int Row, int Column)> _freeUnits = new();
    private TextBlock? _editNote;
    private StackPanel? _editSizes;
    private Button? _editUndo;

    private const double HoldMs = 550, HoldSlack = 6;

    /// <summary>A long press on a switch, the song or a gap edits, as on a phone. A slider is only ever dragged.</summary>
    private void HookControlEdit()
    {
        var hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoldMs) };
        Point at = default;
        hold.Tick += (_, _) => { hold.Stop(); if (Mouse.LeftButton == MouseButtonState.Pressed && _expanded && _tab == "controls") EditControls(); };
        TabControls.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_editingControls || _mixerOpen || _boxes.Values.Any(b => b.Place.IsSlider && b.IsMouseOver)) return;
            at = e.GetPosition(this);
            hold.Start();
        };
        TabControls.PreviewMouseMove += (_, e) => { if (hold.IsEnabled && (e.GetPosition(this) - at).Length > HoldSlack) hold.Stop(); };
        TabControls.PreviewMouseLeftButtonUp += (_, _) => hold.Stop();
        TabControls.MouseLeave += (_, _) => hold.Stop();
    }

    internal void EditControls()
    {
        if (_editingControls || !ActiveTabs().Contains("controls")) return;
        Expand(true);
        if (!_expanded) return;
        if (_tab != "controls" || _editingTabs) ShowTab("controls");
        if (_mixerOpen) ShowMixer(false);
        _editingControls = true;
        _undoControls.Clear();
        _picked = null;
        SetControlRows();
        FitControls();
        AddFreeUnits();
        foreach (var box in _boxes.Values) Cover(box);
        BuildEditBar();
        Header.Visibility = Visibility.Collapsed;
        ControlEditBar.Visibility = Visibility.Visible;
        Motion.Enter(ControlEditBar, 6, 200);
    }

    /// <summary>Back to using it. A drag that was still going on is taken back.</summary>
    /// <param name="keep">False when the settings hold another layout by now: the one on screen must not go over it.</param>
    private void CloseControlEdit(bool keep = true)
    {
        if (!_editingControls) return;
        if (_before is { } before) { _before = null; ShowLayout(before); }
        if (keep && ControlLayout.Closed(_layout) is var closed && !closed.SequenceEqual(_layout)) { ShowLayout(closed); SaveControls(); }
        _editingControls = false;
        foreach (var box in _boxes.Values) box.Edit(false);
        foreach (var (ring, _, _) in _freeUnits) QShortcuts.Children.Remove(ring);
        _freeUnits.Clear();
        SetControlRows();
        FitControls();
        ControlEditBar.Visibility = Visibility.Collapsed;
        ControlEditBar.Child = null;
        Header.Visibility = Visibility.Visible;
        if (_undoControls.Count > 0 && Hub.Island.Windows.Count > 1) Dispatcher.BeginInvoke(Hub.Island.Apply);   // the islands on other screens
        _undoControls.Clear();
    }

    private void SetControlRows()
    {
        var rows = _editingControls ? ControlLayout.Rows : ControlLayout.RowsUsed(_layout);
        if (QShortcuts.RowDefinitions.Count == rows * 2 - 1) return;
        QShortcuts.RowDefinitions.Clear();
        for (var r = 0; r < rows * 2 - 1; r++)
            QShortcuts.RowDefinitions.Add(new RowDefinition { Height = r % 2 == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(ControlGrid.Gap) });
    }

    /// <summary>
    /// The Control Centre's panel is as tall as its rows; <paramref name="full"/> is the height for all of them. Without
    /// text the rows come closer too: no unit is taller than it is wide.
    /// </summary>
    internal static double ControlsPanel(double full, double width, int rows, bool text)
    {
        var unit = ControlGrid.Unit(full - ControlsAround, ControlLayout.Rows);
        if (!text) unit = Math.Min(unit, ControlGrid.Unit(width - ControlsBeside, ControlLayout.Columns));
        return ControlsAround + ControlGrid.Span(rows, unit);
    }

    // What the header and the margins take of the panel round the grid.
    private const double ControlsAround = 72, ControlsBeside = 22;

    /// <summary>The panel takes the height its Control Centre needs now.</summary>
    private void FitControls()
    {
        if (!_expanded || _tab != "controls") return;
        Expanded.Height = HeightFor(_tab) - 24;
        Springs.To(Pill, HeightProperty, HeightFor(_tab), Feel.FitResponse, Feel.FitDamping);
    }

    // ------------------------------------------------------------------ changing it

    private void Cover(ControlBox box)
    {
        if (box.Editing) return;
        box.Edit(true);
        if (box.Tag is not null) return;   // it listens already, from an earlier edit
        box.Tag = this;
        box.Picked += () => Pick(box.Id);
        box.Removed += () =>
        {
            var focused = box.IsKeyboardFocusWithin;
            Change(ControlLayout.Remove(_layout, box.Id), Lang.T("One control always stays"));
            if (focused && !_boxes.ContainsKey(box.Id)) _boxes[ControlLayout.Next(_layout, box.Place)].Focus();   // the keyboard goes on from there
        };
        box.NextSize += () => { Pick(box.Id); Change(ControlLayout.NextSize(_layout, box.Id)); };
        box.Stepped += (rows, columns) => Change(ControlLayout.Move(_layout, box.Id, box.Place.Row + rows, box.Place.Column + columns));
        box.Carried += by =>
        {
            if (_before is null) (_before, _taken) = (_layout, Origin(box.Place));
            var (wide, tall) = Unit();
            var to = _taken + by;
            if (ControlLayout.Move(_before, box.Id, ControlGrid.At(to.Y, tall), ControlGrid.At(to.X, wide)) is { } next) ShowLayout(next, box);
            box.Carry(to - Origin(box.Place));
        };
        box.Pulled += size =>
        {
            _before ??= _layout;
            var (wide, tall) = Unit();
            var asked = ControlLayout.Pulled(box.Id, size.Width, size.Height, wide, tall);
            if (asked == box.Place.Size) return;
            if (ControlLayout.Resize(_before, box.Id, asked) is { } next) { ShowLayout(next); UpdateEditBar(); }
        };
        box.Dropped += () =>
        {
            box.Slide(new Vector());
            if (_before is { } before) { _before = null; Keep(before); }
        };
        box.LetGo += () =>
        {
            box.Slide(new Vector());
            if (_before is { } before) { _before = null; ShowLayout(before); UpdateEditBar(); }
        };
    }

    private void Change(List<Placed>? next, string? otherwise = null)
    {
        if (_before is not null) return;   // a key pressed in the middle of a drag
        if (next is null) { UpdateEditBar(); Tell(otherwise ?? Lang.T("No room. Remove one or make it smaller.")); return; }
        var before = _layout;
        ShowLayout(next);
        Keep(before);
    }

    private void Keep(List<Placed> before)
    {
        if (!before.SequenceEqual(_layout))
        {
            _undoControls.Push(before);
            SaveControls();
        }
        UpdateEditBar();
    }

    private void UndoControls()
    {
        if (_before is not null || !_undoControls.TryPop(out var before)) return;
        ShowLayout(before);
        SaveControls();
        UpdateEditBar();
    }

    private void SaveControls()
    {
        S.ControlLayout = ControlLayout.Save(_layout);
        Hub.Store.Save();
    }

    /// <summary>Draws this layout: only what changed is touched, and what moved is seen to move. The one in your hand stays there.</summary>
    private void ShowLayout(List<Placed> next, ControlBox? held = null)
    {
        var made = false;
        foreach (var id in _boxes.Keys.Except(next.Select(p => p.Id)).ToList())
        {
            QShortcuts.Children.Remove(_boxes[id]);
            _boxes.Remove(id);
            _quick.Remove(id);
            if (id == "volume") { _volPill = null; _quick.Remove("mixer"); }
            else if (id == "brightness") _brightPill = null;
            else if (id == "media") (_nowPlaying, _songSwitch) = (null, null);
        }
        foreach (var p in next)
        {
            if (!_boxes.TryGetValue(p.Id, out var box)) { AddBox(p).Intro(0); made = true; continue; }
            if (box.Place == p) continue;
            if (box.Place.Size != p.Size) { Fill(box, p.Size); made = true; }
            var way = Origin(box.Place) - Origin(p);
            box.Put(p);
            if (box != held) box.Slide(way);
        }
        _layout = next;
        ShowFreeUnits();
        if (_picked is not null && !_boxes.ContainsKey(_picked)) _picked = null;
        if (made) { RetintQuick(); RefreshControls(); }
    }

    private (double Wide, double Tall) Unit() => (ControlGrid.Unit(QShortcuts.ActualWidth, ControlLayout.Columns), ControlGrid.Unit(QShortcuts.ActualHeight, ControlLayout.Rows));

    private Point Origin(Placed p)
    {
        var (wide, tall) = Unit();
        return new(p.Column * (wide + ControlGrid.Gap), p.Row * (tall + ControlGrid.Gap));
    }

    // ------------------------------------------------------------------ adding

    /// <summary>A quiet ring with a plus on every free unit.</summary>
    private void AddFreeUnits()
    {
        _freeUnits.Clear();
        for (var row = 0; row < ControlLayout.Rows; row++)
            for (var column = 0; column < ControlLayout.Columns; column++)
            {
                var (r, c) = (row, column);
                var ring = new Press { Focusable = false, Opacity = 0.75, Width = 34, Height = 34, CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(1), ToolTip = Lang.T("Add a control here"), Child = Ui.Icon(Glyph.Add, 11, "T.CellText2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }) };
                ring.SetResourceReference(Border.BackgroundProperty, "T.Cell");
                ring.SetResourceReference(Border.BorderBrushProperty, "T.CellRim");
                ring.Pressed += () => AddMenu(ring, (r, c));
                AutomationProperties.SetName(ring, Lang.T("Add a control here"));
                QShortcuts.Children.Insert(0, ring.At(r * 2, c * 2));
                _freeUnits.Add((ring, r, c));
            }
        ShowFreeUnits();
    }

    private void ShowFreeUnits()
    {
        var free = ControlLayout.Free(_layout).ToHashSet();
        foreach (var (ring, row, column) in _freeUnits) ring.Visibility = free.Contains((row, column)) ? Visibility.Visible : Visibility.Hidden;
    }

    private void AddMenu(UIElement from, (int Row, int Column)? at)
    {
        var menu = new ContextMenu { PlacementTarget = from, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (id, glyph, name) in ControlLayout.All.Where(c => !_boxes.ContainsKey(c.Id)))
            menu.Items.Add(new MenuItem { Header = name, Icon = QuickSwitch.Icon(glyph, 16) }.With(m => m.Click += (_, _) =>
            {
                Change(ControlLayout.Add(_layout, id, at));
                if (_boxes.ContainsKey(id)) Pick(id);
            }));
        if (menu.Items.Count == 0) { Tell(Lang.T("Everything is here already")); return; }
        OpenHeld(menu);
    }

    // ------------------------------------------------------------------ its tools

    private void Pick(string id)
    {
        _picked = id;
        UpdateEditBar();
    }

    private void BuildEditBar()
    {
        _editNote = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 0, 8, 0) };
        _editNote.SetResourceReference(StyleProperty, "Text.Caption");
        AutomationProperties.SetLiveSetting(_editNote, AutomationLiveSetting.Polite);
        _editSizes = new StackPanel { Orientation = Orientation.Horizontal };
        var sizes = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Child = new SelectionTrack { Radius = 8, Children = { _editSizes } } };
        sizes.SetResourceReference(Border.BackgroundProperty, "T.Input");
        _editUndo = Tool(Glyph.Undo, "Undo", UndoControls);
        var add = Tool(Glyph.Add, "Add a control", () => { });
        add.Click += (_, _) => AddMenu(add, null);
        var more = Tool(Glyph.More, "Rows and text", () => { });
        more.Click += (_, _) => MoreMenu(more);
        var done = new Button { Content = Lang.T("Done"), Padding = new Thickness(14, 3, 14, 3), FontSize = 12, MinHeight = 26, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        done.SetResourceReference(StyleProperty, "Button.Accent");
        done.Click += (_, _) => CloseControlEdit();
        AutomationProperties.SetName(done, Lang.T("Done editing"));
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { sizes, new Border { Width = 6 }, _editUndo, more, add, done } };
        DockPanel.SetDock(tools, Dock.Right);
        ControlEditBar.Child = new DockPanel { Children = { tools, _editNote } };
        UpdateEditBar();

        static Button Tool(string glyph, string name, Action run) => Ui.IconButton(glyph, name, run, 30).With(b => { b.FontSize = 12; b.VerticalAlignment = VerticalAlignment.Center; });
    }

    /// <summary>Changes to all of it at once.</summary>
    private void MoreMenu(UIElement from)
    {
        var menu = new ContextMenu { PlacementTarget = from, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        Add("Show names and text", () => { S.ControlLabels = !S.ControlLabels; Hub.Store.Save(); Hub.Island.Apply(); }).IsChecked = S.ControlLabels;
        menu.Items.Add(new Separator());
        Add("Fit into 2 rows", () => Into(2));
        Add("Fit into 3 rows", () => Into(3));
        Add("The usual layout", () => Change(ControlLayout.Usual()));
        OpenHeld(menu);

        MenuItem Add(string name, Action run)
        {
            var item = new MenuItem { Header = Lang.T(name) };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
            return item;
        }

        void Into(int rows)
        {
            var before = _layout.Count;
            Change(ControlLayout.Into(_layout, rows));
            if (before - _layout.Count is > 0 and var gone) Tell(Lang.F($"No room for {gone}. Undo brings everything back."));
        }
    }

    private void Tell(string text) { if (_editNote is not null) _editNote.Text = text; }

    /// <summary>The name of the picked one and its shapes, or what there is to do.</summary>
    private void UpdateEditBar()
    {
        if (!_editingControls || _editNote is null || _editSizes is null) return;
        foreach (var box in _boxes.Values) box.Pick(box.Id == _picked);
        _editUndo!.IsEnabled = _undoControls.Count > 0;
        Tell(_picked is null ? Lang.T("Drag to move, pick one to resize") : ControlLayout.Of(_picked).Name);
        ((UIElement)((FrameworkElement)_editSizes.Parent).Parent).Visibility = _picked is null ? Visibility.Collapsed : Visibility.Visible;
        if (_picked is not { } id) return;
        if (_editSizes.Tag as string != id)
        {
            _editSizes.Tag = id;
            _editSizes.Children.Clear();
            foreach (var size in Enum.GetValues<ControlSize>())
            {
                var pick = new RadioButton { GroupName = "ControlSize" + GetHashCode(), Tag = size, Padding = new Thickness(8, 6, 8, 6), MinHeight = 26, Content = Outline(new Placed(id, size, 0, 0)), ToolTip = ControlBox.SizeName(size) };
                pick.SetResourceReference(StyleProperty, "Segment");
                AutomationProperties.SetName(pick, ControlBox.SizeName(size));
                // Checked, not Click: a screen reader only selects. A moment later, so a refused one is set back after the track went there.
                pick.Checked += (_, _) => Dispatcher.BeginInvoke(() => { if (_picked == id && _boxes[id].Place.Size != size) Change(ControlLayout.Resize(_layout, id, size)); });
                _editSizes.Children.Add(pick);
            }
        }
        foreach (var pick in _editSizes.Children.OfType<RadioButton>()) pick.IsChecked = (ControlSize)pick.Tag == _boxes[id].Place.Size;

        // A small drawing of the shape it would take.
        static Border Outline(Placed p)
        {
            var (wide, tall) = p.Size == ControlSize.Tall ? (7.0, 16.0) : p.IsSlider ? (p.Wide * 4, 6) : (p.Wide * 8, p.Tall * 8);
            var outline = new Border { Width = wide, Height = tall, CornerRadius = new CornerRadius(Math.Min(4, Math.Min(wide, tall) / 2)), VerticalAlignment = VerticalAlignment.Center };
            outline.SetResourceReference(Border.BackgroundProperty, "T.Text");
            return outline;
        }
    }
}
