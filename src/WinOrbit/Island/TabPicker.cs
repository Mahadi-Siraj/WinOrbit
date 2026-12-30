using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Which island tabs are on, in which order, and how crowded the tab bar gets. One place for the rules, used by the
/// island's own "Edit tabs" view and by Settings › Dynamic Island, so both always agree.
/// </summary>
internal static class TabChoice
{
    private static IslandSettings S => Hub.Settings.Island;

    /// <summary>Tabs whose switch lives elsewhere: AI chat has its own setup (and its own network switch), so a chip never turns it on.</summary>
    internal static bool NeedsSetup(string id) => id == "ai";

    internal static bool IsOn(string id) => id switch
    {
        "agents" => S.CodingAgents, "usage" => S.AiUsage, "notifications" => S.Notifications, "ai" => Hub.Settings.Ai.Enabled,
        _ => S.Modules.Contains(id),
    };

    /// <summary>For whatever has just turned notifications on: Windows is asked for access if it has not decided yet.
    /// A no is said on the open panel too, where the tab chips are.</summary>
    internal static async Task AskForNotifications()
    {
        if (!await Services.WinNotifications.AskAsync()) Hub.Island.Say("\uEA8F", Lang.T("Allow notification access in Windows Settings"));
    }

    internal static void Set(string id, bool on)
    {
        switch (id)
        {
            case "agents": S.CodingAgents = on; break;
            case "usage": S.AiUsage = on; break;
            case "notifications": S.Notifications = on; break;
            case "ai": if (!on) { Hub.Settings.Ai.Enabled = false; Hub.AiChat.Clear(); } break;   // turning it on happens in its own section
            default:
                if (on && !S.Modules.Contains(id)) S.Modules.Add(id);
                if (!on) S.Modules.Remove(id);
                break;
        }
    }

    /// <summary>Every tab, in the order you set.</summary>
    internal static List<string> Order() => IslandWindow.Ordered(IslandWindow.TabList.Select(t => t.Id).ToList(), S.TabOrder);

    /// <summary>Moves <paramref name="id"/> to <paramref name="to"/> in <paramref name="order"/> (clamped); returns the new full order.</summary>
    internal static List<string> Moved(IReadOnlyList<string> order, string id, int to)
    {
        var list = order.ToList();
        var from = list.IndexOf(id);
        if (from < 0) return list;
        list.RemoveAt(from);
        list.Insert(Math.Clamp(to, 0, list.Count), id);
        return list;
    }

    /// <summary>Ready-made sets, for one-click picking. AI chat is never in one: it has its own setup.</summary>
    internal static readonly (string Name, string Hint, string[] Ids)[] Presets =
    {
        (Lang.T("Essentials"), Lang.T("Music, controls, calendar and notes"), ["media", "controls", "calendar", "notes"]),
        (Lang.T("Everyday"), Lang.T("The usual set, with timer, weather and clipboard"), ["media", "controls", "focus", "calendar", "weather", "notes", "clipboard"]),
        (Lang.T("Everything"), Lang.T("Every tab except AI chat"), IslandWindow.TabList.Select(t => t.Id).Where(id => !NeedsSetup(id)).ToArray()),
    };

    /// <summary>Turns on exactly the tabs in <paramref name="ids"/> (AI chat stays as it is).</summary>
    internal static void Apply(IEnumerable<string> ids)
    {
        var want = ids.ToHashSet();
        foreach (var (id, _, _) in IslandWindow.TabList)
            if (!NeedsSetup(id)) Set(id, want.Contains(id));
    }

    internal enum Room { Roomy, Snug, Cramped }

    /// <summary>How the tab bar feels with <paramref name="count"/> tabs in <paramref name="available"/> px (see <see cref="IslandWindow.TabFit"/>).</summary>
    internal static Room RoomFor(double available, int count)
    {
        var (pad, icon) = IslandWindow.TabFit(available, count);
        return icon < 14 || pad < 3 ? Room.Cramped : pad < 7 ? Room.Snug : Room.Roomy;
    }

    /// <summary>Width the tab bar gets at the current open size (the panel less its padding and the three buttons).</summary>
    internal static double BarWidth() => IslandWindow.PanelSize(S.PanelWidth, S.PanelHeight).Width - 28 - 134;

    internal static string RoomText(int count, Room room)
    {
        var word = room switch
        {
            Room.Roomy => Lang.T("roomy"),
            Room.Snug => Lang.T("snug"),
            _ => Lang.T("cramped: the icons shrink. Turn a few off, or make the island wider"),
        };
        return count == 1 ? Lang.F($"{count} tab · {word}") : Lang.F($"{count} tabs · {word}");
    }
}

/// <summary>
/// One tab as a glass chip: its icon in a bead, its name, and (in Settings) a line about what it's for. On chips are
/// lit with the accent and carry a tick, so on and off differ by more than colour. Click or Space switches it;
/// drag it (or Ctrl + arrow keys) to move it.
/// </summary>
internal sealed class TabChip : ToggleButton
{
    public string Id { get; }
    private readonly Border _card, _bead;
    private readonly TextBlock _icon, _name, _tick;
    private readonly TranslateTransform _shift = new();
    private readonly ScaleTransform _scale = new(1, 1);
    internal bool SuppressClick;

    public TabChip(string id, string glyph, string name, string? blurb, bool compact)
    {
        Id = id;
        Focusable = true;
        Cursor = Cursors.Hand;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _scale, _shift } };
        Template = Plain;
        AutomationProperties.SetName(this, name);
        AutomationProperties.SetHelpText(this, Lang.T("Space shows or hides this tab. Ctrl and the arrow keys move it."));
        ToolTip = blurb is null ? name : null;

        _bead = new Border { Width = compact ? 28 : 32, Height = compact ? 28 : 32, CornerRadius = new CornerRadius(compact ? 14 : 16), VerticalAlignment = VerticalAlignment.Center };
        _icon = new TextBlock { Text = glyph, FontSize = compact ? 14 : 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        _bead.Child = _icon;

        _name = new TextBlock { Text = name, FontSize = compact ? 10.5 : 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        // On the island: an icon with its name under it, like a phone's edit screen. In Settings: icon, name and what it's for.
        if (compact) { _name.HorizontalAlignment = HorizontalAlignment.Center; _name.TextAlignment = TextAlignment.Center; }
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = compact ? new Thickness(0, 4, 0, 0) : new Thickness(10, 0, 18, 0) };
        text.Children.Add(_name);
        if (blurb is { Length: > 0 } && !compact)
        {
            var about = new TextBlock { Text = blurb, FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxHeight = 30, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            about.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
            text.Children.Add(about);
        }

        _tick = new TextBlock { Text = Glyph.Check, FontSize = 9, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = compact ? new Thickness(0, 5, 6, 0) : new Thickness(0, 7, 8, 0) };
        _tick.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        _tick.SetResourceReference(TextBlock.ForegroundProperty, "T.Accent");

        Panel row;
        if (compact)
        {
            _bead.HorizontalAlignment = HorizontalAlignment.Center;
            row = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _bead, text } };
        }
        else
        {
            row = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(_bead, Dock.Left);
            row.Children.Add(_bead);
            row.Children.Add(text);
        }
        _card = new Border
        {
            CornerRadius = new CornerRadius(compact ? 13 : 16), BorderThickness = new Thickness(1),
            Padding = compact ? new Thickness(3, 5, 3, 4) : new Thickness(10, 9, 6, 9),
            Child = new Grid { Children = { row, _tick } },
        };
        Content = _card;
        MinHeight = compact ? 54 : 58;
        Margin = new Thickness(compact ? 2 : 3);
        Paint();
        Checked += (_, _) => Paint();
        Unchecked += (_, _) => Paint();
        MouseEnter += (_, _) => _card.SetResourceReference(Border.BorderBrushProperty, IsChecked == true ? "T.Accent" : "T.StrokeStrong");
        MouseLeave += (_, _) => Paint();
        GotKeyboardFocus += (_, _) => _card.SetResourceReference(Border.BorderBrushProperty, "T.Accent");
        LostKeyboardFocus += (_, _) => Paint();
    }

    /// <summary>A template with no chrome of its own: the chip draws itself.</summary>
    private static readonly ControlTemplate Plain = MakePlain();
    private static ControlTemplate MakePlain()
    {
        var t = new ControlTemplate(typeof(ToggleButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        t.Seal();
        return t;
    }

    private void Paint()
    {
        var on = IsChecked == true;
        // Off chips are clear glass, so the lit ones stand out in light and dark alike.
        if (on) _card.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft");
        else _card.Background = Brushes.Transparent;
        _card.SetResourceReference(Border.BorderBrushProperty, on ? "T.Accent" : "T.Stroke");
        _bead.SetResourceReference(Border.BackgroundProperty, on ? "T.Accent" : "T.Track");
        _icon.SetResourceReference(TextBlock.ForegroundProperty, on ? "T.OnAccent" : "T.Text2");
        _name.SetResourceReference(TextBlock.ForegroundProperty, on ? "T.Text" : "T.Text2");
        _tick.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        AutomationProperties.SetItemStatus(this, on ? Lang.T("Shown") : Lang.T("Hidden"));
    }

    /// <summary>Raised when the chip is switched by a click, the keyboard or a screen reader (all of them come through OnToggle).</summary>
    public event Action<TabChip>? Toggled;

    protected override void OnClick()
    {
        if (SuppressClick) { SuppressClick = false; return; }   // a drag is not a click
        base.OnClick();
    }

    protected override void OnToggle()
    {
        base.OnToggle();
        Pop();
        Toggled?.Invoke(this);
    }

    /// <summary>A small spring when switched, the same feel as the Control Centre's tiles.</summary>
    internal void Pop()
    {
        Springs.KickScale(_scale, IsChecked == true ? 1.1 : -0.7, 1, 0.3, 0.55);
    }

    /// <summary>Lifted while dragged: follows the pointer, a little larger and in front.</summary>
    internal void Lift(Vector by)
    {
        _shift.X = by.X; _shift.Y = by.Y;
        _scale.ScaleX = _scale.ScaleY = 1.05;
        Panel.SetZIndex(this, 10);
        Opacity = 0.92;
    }

    internal void Land()
    {
        Springs.To(_shift, TranslateTransform.XProperty, 0, 0.32, Springs.Snappy);
        Springs.To(_shift, TranslateTransform.YProperty, 0, 0.32, Springs.Snappy);
        Springs.Scale(_scale, 1, 0.3, Springs.Snappy);
        Panel.SetZIndex(this, 0);
        Opacity = 1;
    }

    /// <summary>Marks the chip a dragged one will land on.</summary>
    internal void Target(bool on)
    {
        if (on) _card.SetResourceReference(Border.BorderBrushProperty, "T.Accent");
        else Paint();
        _card.BorderThickness = new Thickness(on ? 2 : 1);
    }
}

/// <summary>
/// Every island tab as a grid of chips. Click to show or hide one, drag one onto another to move it there (or Ctrl and
/// the arrow keys). Changes are saved straight away and <see cref="Changed"/> fires so the tab bar can follow.
/// </summary>
internal sealed class TabPicker : UniformGrid
{
    private readonly bool _compact;
    private readonly Func<string, string?> _blurb;
    public event Action? Changed;
    /// <summary>Raised when someone clicks a tab that has to be set up elsewhere first (AI chat).</summary>
    public event Action<string>? NeedsSetup;

    private TabChip? _dragging;
    private TabChip? _over;
    private Point _downAt;
    private bool _moved;

    public TabPicker(bool compact, Func<string, string?> blurb)
    {
        _compact = compact;
        _blurb = blurb;
        Columns = compact ? 5 : 3;
        if (!compact) SizeChanged += (_, e) => { var c = e.NewSize.Width >= 640 ? 3 : 2; if (Columns != c) Columns = c; };
        Build();
    }

    public void Build()
    {
        Children.Clear();
        foreach (var id in TabChoice.Order())
        {
            var (_, glyph, name) = IslandWindow.TabList.First(t => t.Id == id);
            var chip = new TabChip(id, glyph, name, _compact ? null : _blurb(id), _compact) { IsChecked = TabChoice.IsOn(id) };
            chip.Toggled += Toggle;
            chip.PreviewMouseLeftButtonDown += (_, e) => { chip.SuppressClick = false; _dragging = chip; _downAt = e.GetPosition(this); _moved = false; };
            chip.PreviewMouseMove += (_, e) => DragMove(chip, e);
            chip.PreviewMouseLeftButtonUp += (_, _) => DragEnd();
            chip.LostMouseCapture += (_, _) => { if (_moved) DragEnd(); };
            chip.PreviewKeyDown += (_, e) => Keys(chip, e);
            Children.Add(chip);
        }
    }

    private void Toggle(TabChip chip)
    {
        var on = chip.IsChecked == true;
        if (on && TabChoice.NeedsSetup(chip.Id)) { chip.IsChecked = false; NeedsSetup?.Invoke(chip.Id); return; }
        // The island always keeps at least one tab.
        if (!on && !Children.OfType<TabChip>().Any(c => c.IsChecked == true))
        {
            chip.IsChecked = true;
            Hub.Island.Say(Glyph.Info, Lang.T("The island needs at least one tab"));
            return;
        }
        var had = Hub.Settings.Island.Notifications;
        TabChoice.Set(chip.Id, on);
        Changed?.Invoke();
        if (!had && Hub.Settings.Island.Notifications) _ = TabChoice.AskForNotifications();
    }

    private void DragMove(TabChip chip, MouseEventArgs e)
    {
        if (_dragging != chip || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this);
        var by = p - _downAt;
        if (!_moved && Math.Abs(by.X) < 6 && Math.Abs(by.Y) < 6) return;
        if (!_moved) { _moved = true; chip.CaptureMouse(); }
        chip.Lift(by);
        var over = ChipAt(p, chip);
        if (over != _over) { _over?.Target(false); _over = over; _over?.Target(true); }
    }

    private TabChip? ChipAt(Point p, TabChip except)
    {
        foreach (var c in Children.OfType<TabChip>())
        {
            if (c == except) continue;
            var topLeft = c.TranslatePoint(new Point(0, 0), this);
            if (new Rect(topLeft, c.RenderSize).Contains(p)) return c;
        }
        return null;
    }

    private void DragEnd()
    {
        var chip = _dragging;
        _dragging = null;
        if (chip is null || !_moved) return;
        _moved = false;
        chip.SuppressClick = true;   // a drag is not a click
        if (chip.IsMouseCaptured) chip.ReleaseMouseCapture();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => chip.SuppressClick = false);   // only this release: Space comes later
        var target = _over;
        _over?.Target(false);
        _over = null;
        chip.Land();
        if (target is null) return;
        var order = Children.OfType<TabChip>().Select(c => c.Id).ToList();
        Hub.Settings.Island.TabOrder = TabChoice.Moved(order, chip.Id, order.IndexOf(target.Id));
        Rebuild(chip.Id);
    }

    private void Keys(TabChip chip, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        var by = e.Key switch { Key.Left or Key.Up => -1, Key.Right or Key.Down => 1, _ => 0 };
        if (by == 0) return;
        e.Handled = true;
        var order = Children.OfType<TabChip>().Select(c => c.Id).ToList();
        Hub.Settings.Island.TabOrder = TabChoice.Moved(order, chip.Id, order.IndexOf(chip.Id) + by);
        Rebuild(chip.Id);
    }

    private void Rebuild(string focus)
    {
        Build();
        Children.OfType<TabChip>().FirstOrDefault(c => c.Id == focus)?.Focus();
        Changed?.Invoke();
    }
}

/// <summary>A live miniature of the island's tab bar: the icons of the tabs that are on, in order, and how roomy it is.</summary>
internal sealed class TabBarPreview : StackPanel
{
    private readonly StackPanel _icons = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _room = new() { FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly Ellipse _dot = new() { Width = 8, Height = 8, Margin = new Thickness(0, 6, 6, 0), VerticalAlignment = VerticalAlignment.Center };

    public TabBarPreview()
    {
        if (Hub.Ready) Resources.MergedDictionaries.Add(Hub.Theme.ChosenAccent);   // as on the island, not as in Settings
        var bar = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Left, Child = _icons };
        bar.SetResourceReference(Border.BackgroundProperty, "T.Input");
        AutomationProperties.SetName(bar, Lang.T("Tab bar preview"));
        Children.Add(bar);
        _room.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _dot, _room } });
        Refresh();
    }

    public void Refresh()
    {
        _icons.Children.Clear();
        var on = TabChoice.Order().Where(TabChoice.IsOn).ToList();
        var width = TabChoice.BarWidth();
        var (pad, size) = IslandWindow.TabFit(width, on.Count);
        foreach (var id in on)
        {
            var (_, glyph, name) = IslandWindow.TabList.First(t => t.Id == id);
            var t = new TextBlock { Text = glyph, FontSize = size, Margin = new Thickness(pad + 2, 6, pad + 2, 6), ToolTip = name };
            t.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
            t.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
            _icons.Children.Add(t);
        }
        var room = TabChoice.RoomFor(width, on.Count);
        _room.Text = TabChoice.RoomText(on.Count, room);
        _dot.SetResourceReference(Shape.FillProperty, room switch { TabChoice.Room.Roomy => "T.Good", TabChoice.Room.Snug => "T.Warn", _ => "T.Danger" });
    }
}
