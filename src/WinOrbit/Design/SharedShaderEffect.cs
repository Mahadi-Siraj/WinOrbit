using System.Windows.Media.Effects;

namespace WinOrbit.Design;

/// <summary>
/// An effect whose shader is shared by everything that uses it, so the graphics driver builds it once. The price: WPF lets
/// a shader hold on to every effect that uses it, and with the effect its element and the whole window round it. A shared
/// shader lives as long as the app, so each effect has to be released once nothing wears it any more.
/// </summary>
public abstract class SharedShaderEffect : ShaderEffect
{
    /// <param name="mode">Shaders that need a graphics card say so; the curved edge can fall back to the processor.</param>
    protected static PixelShader Load(string name, ShaderRenderMode mode = ShaderRenderMode.HardwareOnly)
    {
        var ps = new PixelShader { UriSource = new Uri($"pack://application:,,,/WinOrbit;component/Design/Shaders/{name}.ps"), ShaderRenderMode = mode };
        ps.Freeze();
        return ps;
    }

    /// <summary>Lets go of the shared shader. Take the effect off its element first; it draws nothing after this.</summary>
    internal void Release() => PixelShader = null;
}
