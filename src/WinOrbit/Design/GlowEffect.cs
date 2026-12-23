using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace WinOrbit.Design;

/// <summary>
/// A pixel shader 3.0 drawing over the whole screen for the glow. The element's own fill is the picture of the screen
/// behind it (or nothing). What each number means is written beside the constants in the shader's source
/// (compile with tools/compile-shader.ps1 -Profile ps_3_0). Needs a GPU.
/// </summary>
internal abstract class GlowEffect : ShaderEffect
{
    protected static PixelShader Load(string name)
    {
        var ps = new PixelShader { UriSource = new Uri($"pack://application:,,,/WinOrbit;component/Design/Shaders/{name}.ps"), ShaderRenderMode = ShaderRenderMode.HardwareOnly };
        ps.Freeze();
        return ps;
    }

    protected static DependencyProperty Input(Type owner) => RegisterPixelShaderSamplerProperty("Input", owner, 0);

    protected static DependencyProperty Number(Type owner, string name, int register) => DependencyProperty.Register(name, typeof(Point4D),
        owner, new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(register)));

    protected void Use(PixelShader shader, params DependencyProperty[] constants)
    {
        PixelShader = shader;
        foreach (var p in constants) UpdateShaderValue(p);
    }

    internal void Set(DependencyProperty p, double x, double y, double z, double w) => SetValue(p, new Point4D(x, y, z, w));

    /// <summary>
    /// Lets go of the shared shader. The shader lives as long as the app and holds on to every effect that uses it, and
    /// with the effect its element, its window and the picture of the screen.
    /// </summary>
    internal void Release() => PixelShader = null;

    /// <summary>Whether this PC draws it now: pixel shader 3.0 on a GPU, and not in low memory mode, which draws on the CPU.</summary>
    internal static bool Available => RenderCapability.IsPixelShaderVersionSupported(3, 0) && RenderCapability.Tier >> 16 >= 2 &&
        RenderOptions.ProcessRenderMode != System.Windows.Interop.RenderMode.SoftwareOnly;
}

/// <summary>The rings that run out from the middle (Design/Shaders/GlowRipple.fx).</summary>
internal sealed class GlowRippleEffect : GlowEffect
{
    private static readonly PixelShader Shader = Load("GlowRipple");
    private static DependencyProperty Number(string name, int register) => Number(typeof(GlowRippleEffect), name, register);

    public static readonly DependencyProperty InputProperty = Input(typeof(GlowRippleEffect));
    internal static readonly DependencyProperty ScreenProperty = Number("Screen", 0), WaveProperty = Number("Wave", 1),
        RearProperty = Number("Rear", 2), TurnProperty = Number("Turn", 3), HueAProperty = Number("HueA", 4),
        HueBProperty = Number("HueB", 5), HueCProperty = Number("HueC", 6);

    public GlowRippleEffect() => Use(Shader, InputProperty, ScreenProperty, WaveProperty, RearProperty, TurnProperty, HueAProperty, HueBProperty, HueCProperty);
}

/// <summary>The ball of liquid and its bubbles while charging (Design/Shaders/GlowCharge.fx).</summary>
internal sealed class GlowChargeEffect : GlowEffect
{
    internal const int BubbleCount = 10;
    private static readonly PixelShader Shader = Load("GlowCharge");
    private static DependencyProperty Number(string name, int register) => Number(typeof(GlowChargeEffect), name, register);

    public static readonly DependencyProperty InputProperty = Input(typeof(GlowChargeEffect));
    internal static readonly DependencyProperty ScreenProperty = Number("Screen", 0), BallProperty = Number("Ball", 1),
        TurnProperty = Number("Turn", 2), HueAProperty = Number("HueA", 3), HueBProperty = Number("HueB", 4), HueCProperty = Number("HueC", 5);
    internal static readonly DependencyProperty[] BubbleProperties = [.. Enumerable.Range(0, BubbleCount).Select(i => Number("Bubble" + i, 6 + i))];

    public GlowChargeEffect() => Use(Shader, [InputProperty, ScreenProperty, BallProperty, TurnProperty, HueAProperty, HueBProperty, HueCProperty, .. BubbleProperties]);
}

/// <summary>The other charging scenes: one source (Design/Shaders/GlowScenes.fx), a shader for each, the same numbers.</summary>
internal sealed class GlowSceneEffect : GlowEffect
{
    // A shader is loaded once, when its scene is first shown.
    private static readonly Dictionary<string, PixelShader> Shaders = [];
    private static DependencyProperty Number(string name, int register) => Number(typeof(GlowSceneEffect), name, register);

    public static readonly DependencyProperty InputProperty = Input(typeof(GlowSceneEffect));
    internal static readonly DependencyProperty ScreenProperty = Number("Screen", 0), BeatProperty = Number("Beat", 1),
        TurnProperty = Number("Turn", 2), HueAProperty = Number("HueA", 3), HueBProperty = Number("HueB", 4), HueCProperty = Number("HueC", 5),
        RingProperty = Number("Ring", 6);

    internal GlowSceneEffect(string scene)
    {
        if (!Shaders.TryGetValue(scene, out var shader)) Shaders[scene] = shader = Load("Glow" + scene);
        Use(shader, InputProperty, ScreenProperty, BeatProperty, TurnProperty, HueAProperty, HueBProperty, HueCProperty, RingProperty);
    }
}
