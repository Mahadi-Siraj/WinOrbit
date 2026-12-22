using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>Keep the hit target fixed. The inner pane alone compresses and tilts under a pointer.
/// TemplateBinding to IsPressed also covers keyboard input, cancellation and capture loss.</summary>
public sealed class ActionSurface : Decorator
{
    public static readonly DependencyProperty PressedProperty = DependencyProperty.Register(nameof(Pressed),
        typeof(bool), typeof(ActionSurface), new PropertyMetadata(false, (d, _) => ((ActionSurface)d).React()));
    public bool Pressed { get => (bool)GetValue(PressedProperty); set => SetValue(PressedProperty, value); }
    public bool Primary { get; set; }

    private ScaleTransform? _scale;
    private TranslateTransform? _shift;
    private RotateTransform? _tilt;
    private bool _over;

    public ActionSurface()
    {
        IsEnabledChanged += (_, _) => React();
        Unloaded += (_, _) => { _over = false; React(true); };
    }

    protected override void OnRender(DrawingContext dc) =>
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _over = true;
        React();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _over = false;
        React();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_shift is null || !_over || !IsEnabled || Pressed || Motion.Intensity <= 0.01) return;
        var p = e.GetPosition(this);
        var x = SurfaceTokens.Attraction(p.X, ActualWidth, SurfaceTokens.MagnetX);
        var y = SurfaceTokens.Attraction(p.Y, ActualHeight, SurfaceTokens.MagnetY);
        SurfaceTokens.Follow.Move(_shift, TranslateTransform.XProperty, x);
        SurfaceTokens.Follow.Move(_shift, TranslateTransform.YProperty, y);
        SurfaceTokens.Follow.Move(_tilt!, RotateTransform.AngleProperty, x * 0.25);
    }

    private void React(bool reset = false)
    {
        if (Child is null) return;
        var enabled = !reset && IsEnabled && Motion.Intensity > 0.01;
        var down = enabled && Pressed;
        var hover = enabled && _over;
        if (_scale is null)
        {
            if (!down && !hover) return;
            _scale = new ScaleTransform();
            var transforms = new TransformGroup { Children = { _scale } };
            if (Primary)
            {
                transforms.Children.Add(_tilt = new RotateTransform());
                transforms.Children.Add(_shift = new TranslateTransform());
            }
            Child.RenderTransformOrigin = new Point(0.5, 0.5);
            Child.RenderTransform = transforms;
        }
        var depth = SurfaceTokens.Depth(Math.Max(ActualWidth, ActualHeight), Primary);
        var scale = down ? 1 - depth : hover ? 1 + depth * (Primary ? 0.34 : 0.18) : 1;
        var spring = !enabled ? default : down ? SurfaceTokens.Press : SurfaceTokens.Release;
        spring.Move(_scale, ScaleTransform.ScaleXProperty, scale);
        spring.Move(_scale, ScaleTransform.ScaleYProperty, scale);
        if (_shift is null || (hover && !down)) return;
        spring.Move(_shift, TranslateTransform.XProperty, 0);
        spring.Move(_shift, TranslateTransform.YProperty, 0);
        spring.Move(_tilt!, RotateTransform.AngleProperty, 0);
    }
}
