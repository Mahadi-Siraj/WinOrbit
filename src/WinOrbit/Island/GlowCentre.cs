using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

internal interface IGlowLayer
{
    void Behind(Brush brush, Geometry? shown);
    void Release();
}

/// <summary>A charging scene: draws itself and says how much of the figure shows and how far it has counted, 0 to 1.</summary>
internal interface IChargeLayer : IGlowLayer
{
    (double Shown, double Counted) Draw(double seconds);
}

/// <summary>One drawing over the whole screen: a plain rectangle, filled with the picture behind it and drawn by its effect.</summary>
internal abstract class GlowLayer<T> : Border, IGlowLayer where T : GlowEffect
{
    protected readonly T Shader;
    protected bool Picture;

    protected GlowLayer(T shader)
    {
        Shader = shader;
        Background = Brushes.Transparent;
        Effect = Shader;
    }

    public void Behind(Brush brush, Geometry? shown)
    {
        Child = new Border { Background = brush, Clip = shown };
        Picture = true;
    }

    public void Release()
    {
        Child = null;
        Effect = null;
        Shader.Release();
    }

    protected static Point4D Of(Color c) => new(c.R / 255d, c.G / 255d, c.B / 255d, 1);
}

/// <summary>The rings, on every event.</summary>
internal sealed class GlowRipple : GlowLayer<GlowRippleEffect>
{
    private readonly double _aspect, _strength, _pixel;
    private readonly bool _single;

    /// <param name="single">Only the first ring runs out; something else takes the place of the second.</param>
    internal GlowRipple(double width, double height, double strength, (Color A, Color B, Color C) colours, bool single) : base(new())
    {
        (_aspect, _pixel, _strength, _single) = (width / height, 1 / Math.Min(width, height), strength, single);
        Shader.SetValue(GlowRippleEffect.HueAProperty, Of(colours.A));
        Shader.SetValue(GlowRippleEffect.HueBProperty, Of(colours.B));
        Shader.SetValue(GlowRippleEffect.HueCProperty, Of(colours.C));
    }

    internal void Draw(double seconds)
    {
        var now = RippleWave.At(seconds, _aspect);
        var (w, h) = RippleWave.Size(_aspect);
        Shader.Set(GlowRippleEffect.ScreenProperty, w, h, _pixel, Picture ? 1 : 0);
        Shader.Set(GlowRippleEffect.WaveProperty, now.Radius, now.Width, now.Power, now.Sparks);
        Shader.Set(GlowRippleEffect.RearProperty, now.RearRadius, now.RearWidth, _single ? 0 : now.RearPower, now.Film);
        var (cos, sin) = GlowCentre.Turn(seconds);
        Shader.Set(GlowRippleEffect.TurnProperty, cos, sin, _strength, 0);
    }
}

/// <summary>The ball of liquid at the battery's level, while charging.</summary>
internal sealed class GlowCharge : GlowLayer<GlowChargeEffect>, IChargeLayer
{
    private readonly double _aspect, _strength, _pixel, _level;
    private readonly Point? _mouth;

    internal GlowCharge(double width, double height, double strength, (Color A, Color B, Color C) colours, int percent, Point? mouth) : base(new())
    {
        (_aspect, _pixel, _strength, _level, _mouth) = (width / height, 1 / Math.Min(width, height), strength, percent / 100d, mouth);
        Shader.SetValue(GlowChargeEffect.HueAProperty, Of(colours.A));
        Shader.SetValue(GlowChargeEffect.HueBProperty, Of(colours.B));
        Shader.SetValue(GlowChargeEffect.HueCProperty, Of(colours.C));
    }

    public (double Shown, double Counted) Draw(double seconds)
    {
        var now = ChargeWave.At(seconds);
        var (w, h) = RippleWave.Size(_aspect);
        Shader.Set(GlowChargeEffect.ScreenProperty, w, h, _pixel, Picture ? 1 : 0);
        Shader.Set(GlowChargeEffect.BallProperty, now.Radius, now.Show, now.Filled * _level, now.Slosh);
        var (cos, sin) = GlowCentre.Turn(seconds);
        Shader.Set(GlowChargeEffect.TurnProperty, cos, sin, _strength, seconds);
        for (var i = 0; i < GlowChargeEffect.BubbleCount; i++)
        {
            var b = ChargeWave.Bubble(i, seconds, _aspect, _mouth);
            Shader.Set(GlowChargeEffect.BubbleProperties[i], b.X, b.Y, b.Radius, b.Neck);
        }
        return (now.Figure, now.Filled);
    }
}

/// <summary>The tide, the stars, the strings and the eclipse.</summary>
internal sealed class GlowScene : GlowLayer<GlowSceneEffect>, IChargeLayer
{
    private readonly double _aspect, _strength, _pixel, _level;
    private readonly ChargeStyle _style;

    internal GlowScene(double width, double height, double strength, (Color A, Color B, Color C) colours, ChargeScene scene) : base(new(scene.Style.ToString()))
    {
        (_aspect, _pixel, _strength, _level, _style) = (width / height, 1 / Math.Min(width, height), strength, scene.Percent / 100d, scene.Style);
        Shader.SetValue(GlowSceneEffect.HueAProperty, Of(colours.A));
        Shader.SetValue(GlowSceneEffect.HueBProperty, Of(colours.B));
        Shader.SetValue(GlowSceneEffect.HueCProperty, Of(colours.C));
    }

    public (double Shown, double Counted) Draw(double seconds)
    {
        var now = SceneWave.At(_style, seconds);
        var (w, h) = RippleWave.Size(_aspect);
        Shader.Set(GlowSceneEffect.ScreenProperty, w, h, _pixel, Picture ? 1 : 0);
        Shader.Set(GlowSceneEffect.BeatProperty, now.In, now.Filled * _level, now.Out, now.Moves);
        var (cos, sin) = GlowCentre.Turn(seconds);
        Shader.Set(GlowSceneEffect.TurnProperty, cos, sin, _strength, seconds);
        Shader.Set(GlowSceneEffect.RingProperty, now.Ring, now.Figure, 0, 0);
        return (now.Figure, now.Filled);
    }
}

/// <summary>What happens in the middle of one screen: the ripple and, while charging, a scene with the battery's level.</summary>
internal sealed class GlowCentre : Grid
{
    private readonly GlowRipple? _ripple;
    private readonly IChargeLayer? _scene;
    private readonly TextBlock? _figure;
    private readonly int _percent;
    private int _shown = -1;

    /// <param name="width">The screen's size in pixels.</param>
    /// <param name="ripple">Whether rings run out, on their own or before the scene.</param>
    /// <param name="scene">The battery's level and how to show it; null for the ripple alone.</param>
    /// <param name="mouth">Where the island takes the bubbles in, in <see cref="RippleWave"/>'s units; null lets them rise off the screen.</param>
    internal GlowCentre(double width, double height, GlowCue cue, int strength, Color? album, bool ripple = true, ChargeScene? scene = null, Point? mouth = null)
    {
        IsHitTestVisible = false;
        var colours = Colours(cue, album);
        double light = Strength(strength);
        if (ripple) Children.Add(_ripple = new GlowRipple(width, height, light, colours, scene is not null));
        if (scene is { } charge)
        {
            _percent = charge.Percent;
            _scene = charge.Style == ChargeStyle.Liquid ? new GlowCharge(width, height, light, colours, _percent, mouth)
                : new GlowScene(width, height, light, colours, charge);
            Children.Add((UIElement)_scene);
            _figure = new TextBlock
            {
                Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontWeight = FontWeights.Light,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Documents.Typography.SetNumeralAlignment(_figure, FontNumeralAlignment.Tabular);
            Children.Add(_figure);
            SizeChanged += (_, e) => _figure.FontSize = Math.Max(1, Math.Min(e.NewSize.Width, e.NewSize.Height) * ChargeWave.Rest * 0.62);
        }
        Draw(0);
    }

    /// <summary>
    /// The event's own colour, a neighbour and a light from the other side of the wheel, so it always has depth. News that
    /// asks for care stays warm all round: a green side would say the opposite.
    /// </summary>
    internal static (Color Main, Color Near, Color Far) Colours(GlowCue cue, Color? album)
    {
        var (hue, spread) = EdgeLight.Hues(cue, album);
        bool warm = cue is GlowCue.Low or GlowCue.Failure or GlowCue.Disconnected or GlowCue.Attention;
        double near = warm ? 20 : 38 + spread * 0.4, far = warm ? -46 : 168;
        return (ColorMath.FromHsl(hue, 0.98, 0.56), ColorMath.FromHsl(hue + near, 0.98, 0.62), ColorMath.FromHsl(hue + far, 0.96, 0.70));
    }

    /// <summary>Follows the slider on the same curve as the light on the edges, but never so faint that it looks like a fault.</summary>
    internal static double Strength(int percent)
    {
        double peak = Math.Clamp(percent, 10, 100) / 100d;
        return Math.Max(0.2, peak * (2 - peak));
    }

    internal static (double Cos, double Sin) Turn(double seconds) => (Math.Cos(0.6 + seconds * 2.3), Math.Sin(0.6 + seconds * 2.3));

    /// <summary>Gives it the screen behind to bend. Without one it is only light.</summary>
    /// <param name="missing">Windows on the screen that aren't in the picture, as parts of it from 0 to 1.</param>
    internal void Behind(ImageSource picture, IReadOnlyList<Rect> missing)
    {
        var brush = new ImageBrush(picture) { Stretch = Stretch.Fill };
        brush.Freeze();
        Geometry? shown = missing.Count > 0 ? new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)) : null;
        foreach (var part in missing)
            shown = new CombinedGeometry(GeometryCombineMode.Exclude, shown,
                new RectangleGeometry(new Rect(part.X * ActualWidth, part.Y * ActualHeight, part.Width * ActualWidth, part.Height * ActualHeight)));
        shown?.Freeze();
        _ripple?.Behind(brush, shown);
        _scene?.Behind(brush, shown);
    }

    /// <summary>Drops the picture and everything that would keep this in memory. It can't be drawn afterwards.</summary>
    internal void Release()
    {
        _ripple?.Release();
        _scene?.Release();
    }

    internal void Draw(double seconds)
    {
        // The rings end with the light; the scene stays longer.
        if (seconds < GlowWave.Seconds) _ripple?.Draw(seconds);
        else if (_ripple is not null) _ripple.Visibility = Visibility.Collapsed;
        if (_scene is null || _figure is null) return;
        var (shown, counted) = _scene.Draw(seconds);
        _figure.Opacity = shown;
        int count = (int)Math.Round(_percent * counted);
        if (count == _shown) return;
        _shown = count;
        _figure.Text = $"{count}%";
    }
}
