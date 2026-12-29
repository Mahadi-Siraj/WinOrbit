using System.Windows;
using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>A star with a small moon on a tilted orbit. The moon goes round once when it appears, then everything rests.</summary>
public sealed class StarMark : FrameworkElement
{
    private const double Tilt = -24;

    private static readonly DependencyProperty TurnProperty = DependencyProperty.Register(nameof(Turn), typeof(double), typeof(StarMark),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How far round the moon is: 0 at the start, 1 back where it began.</summary>
    private double Turn => (double)GetValue(TurnProperty);

    private static readonly Geometry Star = MakeStar();

    public StarMark()
    {
        Width = Height = 52;
        IsHitTestVisible = false;
        Loaded += (_, _) =>
        {
            if (Motion.Still) return;
            SetValue(TurnProperty, 0.0);
            Motion.To(this, TurnProperty, 1, 1500, Motion.EaseInOut);
        };
    }

    /// <summary>Five points in a circle of radius 1; the rounded pen round it softens them.</summary>
    private static Geometry MakeStar()
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (var i = 0; i < 10; i++)
            {
                var angle = Math.PI * (i / 5.0 - 0.5);
                var r = i % 2 == 0 ? 1 : 0.5;
                var p = new Point(r * Math.Cos(angle), r * Math.Sin(angle));
                if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
            }
        return g.Frozen();
    }

    /// <summary>Where the moon is on its flat orbit (radius 1), and whether it is in front of the star.</summary>
    internal static (Point At, bool Front) Moon(double turn)
    {
        var angle = 2 * Math.PI * turn - Math.PI / 5;
        return (new Point(Math.Cos(angle), Math.Sin(angle)), Math.Sin(angle) >= 0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var accent = TryFindResource("T.Accent") as Brush ?? Brushes.DodgerBlue;
        var line = TryFindResource("T.StrokeStrong") as Brush ?? Brushes.Gray;
        var moon = TryFindResource("T.Text") as Brush ?? Brushes.White;
        var size = Math.Min(ActualWidth, ActualHeight);
        double wide = size * 0.46, tall = size * 0.15, star = size * 0.235;
        var (at, front) = Moon(Turn);

        dc.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
        void Half(bool near)
        {
            dc.PushTransform(new RotateTransform(Tilt));
            var arc = new StreamGeometry();
            using (var c = arc.Open())
            {
                c.BeginFigure(new Point(-wide, 0), false, false);
                c.ArcTo(new Point(wide, 0), new Size(wide, tall), 0, false, near ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, true);
            }
            dc.DrawGeometry(null, new Pen(line, 1.5), arc);
            if (front == near) dc.DrawEllipse(moon, null, new Point(at.X * wide, at.Y * tall), size * 0.05, size * 0.05);
            dc.Pop();
        }

        Half(false);
        dc.PushTransform(new ScaleTransform(star, star));
        dc.DrawGeometry(accent, new Pen(accent, 0.32) { LineJoin = PenLineJoin.Round }, Star);
        dc.Pop();
        Half(true);
        dc.Pop();
    }
}
