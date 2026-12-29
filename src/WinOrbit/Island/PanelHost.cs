using System.Windows;
using System.Windows.Controls;

namespace WinOrbit.Island;

/// <summary>
/// Holds the open island's content at its own full size while the glass round it is still growing. WPF would cut an
/// element that is larger than its place; here the cutting is a choice (<see cref="UIElement.ClipToBounds"/>), so that
/// content without a pane behind it can stand free of the pane's edges.
/// </summary>
internal sealed class PanelHost : Decorator
{
    protected override Size MeasureOverride(Size available)
    {
        Child?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size();   // the glass sets the size, never the content
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (Child is not FrameworkElement child) return size;
        var want = child.DesiredSize;
        child.Arrange(new Rect(Along((int)child.HorizontalAlignment, size.Width, want.Width), Along((int)child.VerticalAlignment, size.Height, want.Height), want.Width, want.Height));
        return size;
    }

    /// <summary>Where content of <paramref name="want"/> starts in <paramref name="room"/>: against the near side (0), in the middle (1), against the far side (2).</summary>
    internal static double Along(int side, double room, double want) => side switch { 0 => 0, 2 => room - want, _ => (room - want) / 2 };
}
