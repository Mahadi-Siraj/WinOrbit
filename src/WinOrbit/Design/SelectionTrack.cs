using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>One moving pane behind a set of real controls. Its canvas contributes no desired size.
/// Positions come from arranged children, including hidden pages, unequal labels and scroll offsets.</summary>
public sealed class SelectionTrack : Grid
{
    private readonly TranslateTransform _offset = new();
    private readonly Border _pane;
    private Rect _goal = Rect.Empty;
    private FrameworkElement? _target;
    private bool _snap = true;

    public double Inset { get; set; } = 2;
    public double Radius { get; set; } = 10;

    /// <summary>Says what the choices are about ("Focus sound"), where that has a name.</summary>
    protected override System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() =>
        System.Windows.Automation.AutomationProperties.GetName(this).Length > 0 ? new Peer(this) : null;

    private sealed class Peer(SelectionTrack owner) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(owner)
    {
        protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.Group;
        protected override string GetClassNameCore() => nameof(SelectionTrack);
    }

    public SelectionTrack()
    {
        _pane = new Border
        {
            Visibility = Visibility.Hidden, BorderThickness = new Thickness(1),
            RenderTransform = _offset, IsHitTestVisible = false
        };
        _pane.SetResourceReference(Border.BackgroundProperty, "T.Selection");
        _pane.SetResourceReference(Border.BorderBrushProperty, "T.SelectionRim");
        Children.Add(new Canvas { ClipToBounds = true, IsHitTestVisible = false, Children = { _pane } });
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, args) =>
        {
            if (args.OriginalSource is RadioButton radio) Select(radio);
        }));
        AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, args) =>
        {
            if (args.OriginalSource is ListBox list) Select(list.SelectedItem as FrameworkElement);
        }));
        AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => Align(true)));
        Loaded += (_, _) => Align(true);
        Unloaded += (_, _) => _snap = true;
    }

    public void Select(FrameworkElement? target, bool immediate = false)
    {
        _target = target;
        _snap |= immediate;
        if (target is null)
        {
            _pane.Visibility = Visibility.Hidden;
            _goal = Rect.Empty;
        }
        else if (IsArrangeValid && target.IsArrangeValid) Align(_snap);
        else InvalidateArrange();
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var size = base.ArrangeOverride(arrangeSize);
        // IsChecked can be set before the buttons join the visual tree.
        if ((_target is null || !IsAncestorOf(_target)) && Children.Count == 2 && Children[1] is StackPanel strip)
            _target = strip.Children.OfType<RadioButton>().FirstOrDefault(b => b.IsChecked == true);
        Align(_snap);
        return size;
    }

    private void Align(bool snap)
    {
        var item = _target;
        if (item is null || !IsAncestorOf(item) || item.Visibility != Visibility.Visible ||
            item.ActualWidth <= Inset * 2 || item.ActualHeight <= Inset * 2)
        {
            _pane.Visibility = Visibility.Hidden;
            _goal = Rect.Empty;
            return;
        }
        var pt = item.TranslatePoint(new Point(Inset, Inset), this);
        var next = new Rect(pt.X, pt.Y, item.ActualWidth - Inset * 2, item.ActualHeight - Inset * 2);
        if (next == _goal && !snap) return;
        var move = snap || _goal.IsEmpty || !IsVisible ? default : SurfaceTokens.Selection;
        _goal = next;
        _snap = false;
        _pane.Visibility = Visibility.Visible;
        _pane.CornerRadius = new CornerRadius(Radius);
        move.Move(_offset, TranslateTransform.XProperty, next.X);
        move.Move(_offset, TranslateTransform.YProperty, next.Y);
        var size = move == default ? default : SurfaceTokens.Reflow;
        size.Move(_pane, WidthProperty, next.Width);
        size.Move(_pane, HeightProperty, next.Height);
    }
}
