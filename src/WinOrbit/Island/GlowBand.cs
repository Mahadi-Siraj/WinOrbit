using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

// One narrow WPF surface per side. Two reflected gradients share a coordinate system across
// monitors of any aspect ratio. Only existing stops and transforms change during playback.
internal sealed class GlowBand : Grid
{
    private static readonly DependencyProperty TimeProperty = DependencyProperty.Register(
        "Time", typeof(double), typeof(GlowBand), new PropertyMetadata(0d,
            (obj, e) => ((GlowBand)obj).Draw((double)e.NewValue)));

    private static readonly double[] Knots = [-0.32, -0.17, -0.08, -0.032, 0, 0.025, 0.055, 0.09];
    private readonly LinearGradientBrush _reveal, _spark;
    private readonly ScaleTransform _depth = new();
    private readonly TranslateTransform _flow = new();
    private readonly bool _horizontal;
    private readonly double _peak, _travel;

    internal GlowBand(GlowEdge side, GlowPath path, GlowCue cue, int strength, Color? album, bool still)
    {
        _horizontal = side is GlowEdge.Top or GlowEdge.Bottom;
        bool reverse = side is GlowEdge.Bottom or GlowEdge.Left;
        Point Along(double distance)
        {
            double t = path.Along(distance);
            if (reverse) t = 1 - t;
            return _horizontal ? new(t, 0.5) : new(0.5, t);
        }
        Point Inward(double t)
        {
            if (side is GlowEdge.Right or GlowEdge.Bottom) t = 1 - t;
            return _horizontal ? new(0.5, t) : new(t, 0.5);
        }
        LinearGradientBrush Brush(GradientSpreadMethod spread) => new()
        {
            StartPoint = Along(0), EndPoint = Along(1), SpreadMethod = spread
        };

        _peak = Math.Clamp(strength, 10, 100) / 100d;
        _travel = (cue is GlowCue.Disconnected or GlowCue.Low or GlowCue.Failure ? -0.42 : 0.58)
            * (reverse ? -1 : 1) / path.Span;
        var (hue, spread) = EdgeLight.Hues(cue, album);
        var wash = Brush(GradientSpreadMethod.Repeat);
        void Light(double at, double shift, double light) =>
            wash.GradientStops.Add(new GradientStop(ColorMath.FromHsl(hue + spread * shift, 0.96, light), at));
        Light(0, 0, 0.55);
        Light(0.17, 1, 0.64);
        Light(0.36, 0.28, 0.52);
        Light(0.58, -1, 0.57);
        Light(0.73, -0.45, 0.78);
        Light(0.87, 0.16, 0.54);
        Light(1, 0, 0.55);

        // A fine core, a soft inner band, then a long falloff. No desktop blur or capture.
        var mist = new LinearGradientBrush { StartPoint = Inward(0), EndPoint = Inward(1) };
        foreach (var (at, opacity) in new[] { (0d, 1d), (0.04, 1d), (0.07, 0.78), (0.19, 0.52), (0.42, 0.25), (0.72, 0.065), (1, 0) })
            mist.GradientStops.Add(new GradientStop(Colors.White.Alpha(opacity), at));
        mist.Freeze();
        OpacityMask = mist;
        _reveal = Brush(GradientSpreadMethod.Reflect);
        _spark = Brush(GradientSpreadMethod.Reflect);
        if (still)
        {
            Background = wash;
            Opacity = _peak * 0.65;
            return;
        }

        RenderTransformOrigin = Inward(0);
        RenderTransform = _depth;
        wash.RelativeTransform = _flow;
        for (int i = 0; i < Knots.Length; i++)
        {
            _reveal.GradientStops.Add(new GradientStop());
            _spark.GradientStops.Add(new GradientStop());
        }
        Children.Add(new Border { Background = wash, OpacityMask = _reveal });
        Children.Add(new Border { Background = _spark });
        Draw(0);
    }

    internal void Start(TimeSpan duration) =>
        BeginAnimation(TimeProperty, new DoubleAnimation(0, GlowWave.Seconds, duration));

    internal void Draw(double seconds)
    {
        var wave = GlowWave.At(seconds);
        Opacity = wave.Opacity * Math.Min(1, _peak * 1.5);
        if (_horizontal) _depth.ScaleY = wave.Depth;
        else _depth.ScaleX = wave.Depth;
        double shift = _travel * (1 - Math.Pow(1 - seconds / GlowWave.Seconds, 2));
        if (_horizontal) _flow.X = shift;
        else _flow.Y = shift;

        for (int i = 0; i < Knots.Length; i++)
        {
            // Clamp the position first, then sample there. Coincident stops agree at the two
            // midpoints, including when the fronts pass 1 and bounce back into the display.
            double at = Math.Clamp(wave.Front + Knots[i], 0, 1);
            double delta = at - wave.Front;
            var reveal = _reveal.GradientStops[i];
            var spark = _spark.GradientStops[i];
            reveal.Offset = spark.Offset = at;
            double light = GlowWave.Smooth((0.09 - delta) / 0.10);
            double core = GlowWave.Smooth(1 - Math.Abs(delta) / 0.12) * wave.Crest;
            reveal.Color = Colors.White.Alpha(light * (0.76 + 0.24 * core));
            spark.Color = Colors.White.Alpha(0.57 * core * light);
        }
    }
}
