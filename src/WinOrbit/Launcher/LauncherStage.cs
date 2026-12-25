using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Launcher;

/// <summary>
/// Where the launcher's glass is while it opens. It leaves the island at the island's own size and pours out into the
/// search panel: the middle travels a little ahead of the size, so it reads as a drop landing and spreading. What's in the
/// panel keeps its full width the whole time and the glass uncovers it from the left: the magnifier rides along in the
/// drop, and the search line unrolls beside it. Nothing is laid out twice and nothing is squashed.
/// </summary>
internal sealed class LauncherStage : FrameworkElement
{
    /// <summary>The largest piece of the island to start from, so an open island panel doesn't fly across whole.</summary>
    internal static readonly Size Most = new(360, 76);

    private static readonly DependencyProperty MoveProperty = DependencyProperty.Register("Move", typeof(double), typeof(LauncherStage),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    private static readonly DependencyProperty GrowProperty = DependencyProperty.Register("Grow", typeof(double), typeof(LauncherStage),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private readonly GlassSurface _glass;
    private readonly Uncovered _inside;
    private readonly double _width, _pad;
    private Rect? _from;
    private Size _room;     // at least this much window, so the way from the island fits in it
    private Point _home;    // the panel's top left corner, in here
    private double _height; // the panel's, as last laid out

    /// <param name="row">How high the search row at the top is: it stays in the middle of glass lower than itself.</param>
    internal LauncherStage(GlassSurface glass, FrameworkElement content, double width, double pad, double row)
    {
        (_glass, _width, _pad, _home) = (glass, width, pad, new Point(pad, pad));
        glass.Content = _inside = new Uncovered(this, content, width, row);
        AddVisualChild(glass);
        AddLogicalChild(glass);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _glass;
    protected override IEnumerator LogicalChildren => new[] { _glass }.GetEnumerator();

    /// <summary>
    /// Sets the scene for a panel whose corner is at <paramref name="home"/> on the screen, coming out of
    /// <paramref name="from"/> (or nowhere). Returns where the window's corner goes and how wide it has to be.
    /// </summary>
    internal Rect Set(Rect? from, Point home)
    {
        var window = Window(from, home, _width, _pad);
        _home = home - (Vector)window.TopLeft;
        _room = from is null ? default : window.Size;
        _from = from is { } f ? new Rect(f.TopLeft - (Vector)window.TopLeft, f.Size) : null;
        Stop();
        InvalidateMeasure();
        return window;
    }

    /// <summary>Pours the glass out of the island.</summary>
    internal void Fly()
    {
        if (_from is null) return;
        SetValue(MoveProperty, 0.0);
        SetValue(GrowProperty, 0.0);
        Springs.To(this, MoveProperty, 1, 0.3, 0.86);
        Springs.To(this, GrowProperty, 1, 0.4, 0.84, () => _glass.UpdateBackdrop());
        _inside.Child.Opacity = 0;
        Motion.To(_inside.Child, OpacityProperty, 1, 120);
    }

    internal void Stop()
    {
        Springs.Stop(this, MoveProperty);
        Springs.Stop(this, GrowProperty);
        SetValue(MoveProperty, 1.0);
        SetValue(GrowProperty, 1.0);
        _inside.Child.BeginAnimation(OpacityProperty, null);
        _inside.Child.Opacity = 1;
    }

    private Rect Now(double height) => _from is { } from
        ? Between(from, new Rect(_home, new Size(_width, height)), (double)GetValue(MoveProperty), (double)GetValue(GrowProperty))
        : new Rect(_home, new Size(_width, height));

    protected override Size MeasureOverride(Size available)
    {
        var height = _height = _inside.Full();
        _glass.Measure(Now(height).Size);
        return new Size(Math.Max(_room.Width, _home.X + _width + _pad), Math.Max(_room.Height, _home.Y + height + _pad));
    }

    protected override Size ArrangeOverride(Size final)
    {
        _glass.Arrange(Now(_inside.Full()));
        return final;
    }

    // ---- the sums ----

    /// <summary>The window: the panel with room for its shadow, and the way there from the island. Its height is a least one.</summary>
    internal static Rect Window(Rect? from, Point home, double width, double pad)
    {
        var panel = new Rect(home.X, home.Y, width, 0);
        if (from is { } f) panel.Union(f);
        panel.Inflate(pad, pad);
        return panel;
    }

    /// <summary>
    /// The piece of the island to start from: its middle, no larger than <see cref="Most"/>. None when it is (partly) off
    /// the screen, as it is while tucked away.
    /// </summary>
    internal static Rect? Start(Rect? island, Rect screen)
    {
        if (island is not { } i || i.Width < 1 || i.Height < 1) return null;
        var middle = new Point(i.X + i.Width / 2, i.Y + i.Height / 2);
        if (!screen.Contains(middle)) return null;
        double w = Math.Min(i.Width, Most.Width), h = Math.Min(i.Height, Most.Height);
        return new Rect(middle.X - w / 2, middle.Y - h / 2, w, h);
    }

    /// <summary>The glass on its way: <paramref name="move"/> of the way over and <paramref name="grow"/> of the way to full size (either may swing past 1).</summary>
    internal static Rect Between(Rect from, Rect to, double move, double grow)
    {
        double w = Math.Max(1, from.Width + (to.Width - from.Width) * grow), h = Math.Max(1, from.Height + (to.Height - from.Height) * grow);
        double fx = from.X + from.Width / 2, fy = from.Y + from.Height / 2, tx = to.X + to.Width / 2, ty = to.Y + to.Height / 2;
        return new Rect(fx + (tx - fx) * move - w / 2, fy + (ty - fy) * move - h / 2, w, h);
    }

    /// <summary>Holds the panel's insides at full width behind glass of any size: from the top left, cut off at the edge.</summary>
    private sealed class Uncovered : FrameworkElement
    {
        private readonly LauncherStage _stage;
        private readonly double _width, _row;
        internal FrameworkElement Child { get; }

        internal Uncovered(LauncherStage stage, FrameworkElement child, double width, double row)
        {
            (_stage, Child, _width, _row, ClipToBounds) = (stage, child, width, row, true);
            AddVisualChild(child);
            AddLogicalChild(child);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => Child;
        protected override IEnumerator LogicalChildren => new[] { Child }.GetEnumerator();

        internal double Full()
        {
            Child.Measure(new Size(_width, double.PositiveInfinity));
            return Child.DesiredSize.Height;
        }

        protected override Size MeasureOverride(Size available)
        {
            var height = Full();
            // The glass only ever offers its own size, so it wouldn't notice that there is more to show now.
            if (height != _stage._height) _stage.InvalidateMeasure();
            return new Size(Math.Min(available.Width, _width), Math.Min(available.Height, height));
        }

        protected override Size ArrangeOverride(Size final)
        {
            Child.Arrange(new Rect(0, Math.Min(0, (final.Height - _row) / 2), _width, Child.DesiredSize.Height));
            return final;
        }
    }
}
