using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinOrbit.Design;

/// <summary>Code-driven animation so motion honours the theme's intensity and Reduced Motion.</summary>
public static class Motion
{
    /// <summary>The theme's "Animation intensity": 0 disables animation entirely; 1 is the designed motion; more is livelier.</summary>
    public static double Intensity { get; set; } = 1;

    /// <summary>Reduced Motion, or a theme with no motion: show the end state at once.</summary>
    public static bool Still => Intensity <= 0.01;

    /// <summary>
    /// How long motion takes compared with its design, for the current intensity: every duration and spring period is
    /// multiplied by this. Livelier is quicker, calmer is slower (see <see cref="TimeScaleFor"/>).
    /// </summary>
    public static double TimeScale => TimeScaleFor(Intensity);

    /// <summary>
    /// The time stretch for an intensity. The slider promises "how lively transitions feel", so 150 % must be quicker
    /// and 50 % slower; it used to be the other way round (durations were multiplied by the intensity), which made a
    /// "livelier" theme crawl and the calm built-in themes rush. A square root keeps the change gentle, and the limits
    /// stop any theme from making motion snap or drag (0.75× to 1.35×).
    /// </summary>
    internal static double TimeScaleFor(double intensity) =>
        intensity <= 0.01 ? 1 : Math.Clamp(1 / Math.Sqrt(intensity), 0.75, 1.35);

    public static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut }.Frozen();
    public static readonly IEasingFunction EaseInOut = new CubicEase { EasingMode = EasingMode.EaseInOut }.Frozen();
    public static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.32 }.Frozen();
    public static readonly IEasingFunction Settle = new QuinticEase { EasingMode = EasingMode.EaseOut }.Frozen();

    public static void To(IAnimatable target, DependencyProperty property, double to, int ms, IEasingFunction? ease = null, Action? done = null)
    {
        // The "spring" and "settle" curves are real physics now: interruptible, velocity-preserving, and
        // (for Spring) with a natural bounce instead of a canned overshoot curve.
        if (target is DependencyObject obj && ms > 0 && (ReferenceEquals(ease, Spring) || ReferenceEquals(ease, Settle)))
        {
            if (ReferenceEquals(ease, Spring)) Springs.To(obj, property, to, ms / 1000.0, Springs.Snappy, done);
            else Springs.To(obj, property, to, ms / 1000.0 * 0.7, Springs.Smooth, done);
            return;
        }
        if (target is DependencyObject d) Springs.Stop(d, property);
        if (Still || ms <= 0)
        {
            target.BeginAnimation(property, null);
            ((DependencyObject)target).SetValue(property, to);
            done?.Invoke();
            return;
        }
        // The end value is the property's own from the start and the animation lets go when it is over: held for ever, it
        // would hide every value set later.
        var on = (DependencyObject)target;
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms * TimeScale)) { EasingFunction = ease ?? EaseOut, FillBehavior = FillBehavior.Stop };
        if (on.GetValue(property) is double now && !double.IsNaN(now)) anim.From = now;
        if (done is not null) anim.Completed += (_, _) => done();
        target.BeginAnimation(property, anim, HandoffBehavior.SnapshotAndReplace);
        on.SetValue(property, to);
    }

    /// <summary>A colour changes to another, at the theme's pace.</summary>
    public static void Tint(SolidColorBrush brush, Color to, int ms)
    {
        var from = brush.Color;
        brush.BeginAnimation(SolidColorBrush.ColorProperty, Still || ms <= 0 ? null
            : new ColorAnimation(from, to, TimeSpan.FromMilliseconds(ms * TimeScale)) { EasingFunction = EaseOut, FillBehavior = FillBehavior.Stop });
        brush.Color = to;
    }

    /// <summary>Critical fade, spring lift. A new entrance clears any animation still holding opacity.</summary>
    public static void Enter(FrameworkElement el, double offsetY = 14, int ms = 320)
    {
        el.BeginAnimation(UIElement.OpacityProperty, null);
        Springs.Stop(el, UIElement.OpacityProperty);
        if (Still) { el.Opacity = 1; el.RenderTransform = Transform.Identity; return; }
        var tt = new TranslateTransform(0, offsetY);
        el.RenderTransform = tt;
        el.Opacity = 0;
        Springs.To(el, UIElement.OpacityProperty, 1, ms * 0.00074, Springs.Smooth);
        Springs.To(tt, TranslateTransform.YProperty, 0, (ms + 60) / 1000.0, SurfaceTokens.Reflow.Damping);
    }

    // Move only elements we own and only the first few visible sections. No timer or opacity override.
    internal static void Cascade(System.Windows.Controls.Panel panel)
    {
        if (Still) return;
        int index = 0;
        foreach (UIElement item in panel.Children)
        {
            if (item.Visibility != Visibility.Visible || item.RenderTransform != Transform.Identity) continue;
            var tt = new TranslateTransform(0, 9);
            item.RenderTransform = tt;
            Springs.To(tt, TranslateTransform.YProperty, 0, SurfaceTokens.Reflow.Period, SurfaceTokens.Reflow.Damping,
                () => { if (item.RenderTransform == tt) item.ClearValue(UIElement.RenderTransformProperty); },
                index++ * SurfaceTokens.StaggerMs);
            if (index == SurfaceTokens.CascadeLimit) break;
        }
    }
}
