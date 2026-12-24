using System.Windows;
using System.Windows.Media;
using WinOrbit.Services;

namespace WinOrbit.Design;

/// <summary>
/// The line under a song. It remembers how loud the song was where you have heard it: thin in the verse, full in the chorus,
/// and still plain where the song has yet to go. Without a shape it is an ordinary groove.
/// </summary>
internal sealed class SongLine : FrameworkElement
{
    internal static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(SongLine),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    internal static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(SongLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    internal static readonly DependencyProperty RestProperty = DependencyProperty.Register(nameof(Rest), typeof(Brush), typeof(SongLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Outline _outline = new();

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>What has been played, and what is still to come.</summary>
    public Brush? Ink { get => (Brush?)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public Brush? Rest { get => (Brush?)GetValue(RestProperty); set => SetValue(RestProperty, value); }
    /// <summary>Half the slider's bead: its middle is what points at the place in the song.</summary>
    public double Inset { get; set; }

    public SongLine() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 2 * Inset || h <= 0) return;
        _outline.Draw(dc, Hub.SongReliefs?.Current, w, h, 5, Inset, Value, Ink, Rest);
    }

    /// <summary>The drawing itself, for any element that shows a song's line. It rebuilds its shape only when that changed.</summary>
    internal sealed class Outline
    {
        private Geometry? _geometry;
        private (SongRelief? Shape, int Version, double Width, double Height, double Thin) _of;

        internal void Draw(DrawingContext dc, SongRelief? shape, double width, double height, double thin, double inset, double value, Brush? ink, Brush? rest)
        {
            var of = (shape, shape?.Version ?? 0, width, height, thin);
            if (_geometry is null || of != _of) (_geometry, _of) = (Build(shape?.Heights(), width, height, thin, inset), of);
            var x = inset + (width - 2 * inset) * Math.Clamp(value, 0, 1);
            dc.PushClip(new RectangleGeometry(new Rect(x, 0, Math.Max(0, width - x), height)));
            dc.DrawGeometry(rest, null, _geometry);
            dc.Pop();
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, x, height)));
            dc.DrawGeometry(ink, null, _geometry);
            dc.Pop();
        }
    }

    /// <summary>One closed outline around the middle: every place's height above and below it, with round ends.</summary>
    internal static Geometry Build(double[]? heights, double width, double height, double thin, double inset)
    {
        var middle = height / 2;
        if (heights is null || !heights.Any(v => v > 0))
        {
            var plain = new RectangleGeometry(new Rect(0, middle - thin / 2, width, thin), thin / 2, thin / 2);
            plain.Freeze();
            return plain;
        }
        var top = new List<Point> { new(thin / 2, middle - thin / 2) };
        var step = (width - 2 * inset) / heights.Length;
        for (var i = 0; i < heights.Length; i++) top.Add(new Point(inset + step * (i + 0.5), middle - (thin + (height - thin) * Soft(heights, i)) / 2));
        top.Add(new Point(width - thin / 2, middle - thin / 2));

        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(top[0], true, true);
            // Through the middles of neighbours, so it swells instead of jumping.
            for (var i = 1; i < top.Count - 1; i++) c.QuadraticBezierTo(top[i], new Point((top[i].X + top[i + 1].X) / 2, (top[i].Y + top[i + 1].Y) / 2), false, true);
            c.LineTo(top[^1], false, true);
            c.ArcTo(Mirror(top[^1]), new Size(thin / 2, thin / 2), 0, false, SweepDirection.Clockwise, false, true);
            for (var i = top.Count - 2; i > 0; i--) { Point a = Mirror(top[i]), b = Mirror(top[i - 1]); c.QuadraticBezierTo(a, new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), false, true); }
            c.LineTo(Mirror(top[0]), false, true);
            c.ArcTo(top[0], new Size(thin / 2, thin / 2), 0, false, SweepDirection.Clockwise, false, true);
        }
        g.Freeze();
        return g;
        Point Mirror(Point p) => new(p.X, 2 * middle - p.Y);
    }

    /// <summary>A place with a little of its neighbours. One not heard yet stays flat.</summary>
    internal static double Soft(double[] h, int i)
    {
        if (h[i] <= 0) return 0;
        double sum = 2 * h[i], n = 2;
        if (i > 0 && h[i - 1] > 0) { sum += h[i - 1]; n++; }
        if (i < h.Length - 1 && h[i + 1] > 0) { sum += h[i + 1]; n++; }
        return sum / n;
    }
}
