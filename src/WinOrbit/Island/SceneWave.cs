using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>What fills the screen while the battery's level is shown.</summary>
internal enum ChargeStyle { Liquid, Tide, Stars, Strings, Eclipse }

/// <summary>The battery's level in the middle of the screen, and how it is drawn.</summary>
internal readonly record struct ChargeScene(int Percent, ChargeStyle Style)
{
    internal static readonly (ChargeStyle Style, string Name, string About)[] Styles =
    [
        (ChargeStyle.Liquid, Lang.T("Liquid"), Lang.T("A glass ball fills up, then bubbles away")),
        (ChargeStyle.Tide, Lang.T("Tide"), Lang.T("The whole screen fills to your level")),
        (ChargeStyle.Stars, Lang.T("Stars"), Lang.T("A hundred stars, one for every percent")),
        (ChargeStyle.Strings, Lang.T("Strings"), Lang.T("Strings of light, plucked and lit")),
        (ChargeStyle.Eclipse, Lang.T("Eclipse"), Lang.T("A corona runs round a dark sun"))
    ];

    /// <summary>A name from the settings file, whatever the language (2.1's first builds saved the translated one); one this version doesn't know is the liquid ball.</summary>
    internal static ChargeStyle Named(string? name) => Enum.TryParse<ChargeStyle>(name, true, out var style) && Enum.IsDefined(style) ? style : Styles.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Style;
}

/// <summary>
/// One moment of the four scenes in GlowScenes.fx, on <see cref="ChargeWave"/>'s clock. Each comes in, runs up to the
/// battery's level, stands still for most of a second so the figure can be read, and leaves in its own way.
/// </summary>
/// <param name="In">How far it has come in, 0 to 1.</param>
/// <param name="Filled">How much of the battery's level it shows, 0 to 1.</param>
/// <param name="Out">How far it has left, 0 to 1.</param>
/// <param name="Moves">How much it still swings.</param>
/// <param name="Ring">Radius of what stands in the middle, in <see cref="RippleWave"/>'s units.</param>
internal readonly record struct SceneWave(double In, double Filled, double Out, double Moves, double Ring, double Figure)
{
    /// <summary>Everything has arrived by the first of these and begins to leave at the second.</summary>
    internal const double Settled = 1.75, Parts = 2.6;

    internal static SceneWave At(ChargeStyle style, double seconds)
    {
        // From, to: coming in, filling, leaving. When the middle opens, and when it is plucked or lit.
        var (inFrom, inTo, fillFrom, fillTo, outTo, opens) = style switch
        {
            ChargeStyle.Tide => (0.10, 0.40, 0.20, 1.55, 3.60, 0.35),
            ChargeStyle.Stars => (0.12, 1.25, 0.75, 1.70, 3.45, 0.30),
            ChargeStyle.Strings => (0.10, 0.70, 0.55, 1.60, 3.50, 0.55),
            _ => (0.18, 0.60, 0.50, 1.65, 3.55, 0.20)
        };
        double ring = 0, speed = 0.75, run = Math.Max(0, seconds - opens);
        if (run > 0) Springs.Advance(ref ring, ref speed, ChargeWave.Rest, 10, 0.55, run);
        double moves = style switch
        {
            ChargeStyle.Tide => 0.13 * GlowWave.Smooth(run / 0.3) * Math.Exp(-1.5 * run) + 0.05 * GlowWave.Smooth((seconds - Parts + 0.1) / 0.5),
            ChargeStyle.Strings => 0.24 * GlowWave.Smooth(run / 0.08) * Math.Exp(-2.6 * run),
            _ => Math.Exp(-3.2 * run) * GlowWave.Smooth(run / 0.1)
        };
        return new(GlowWave.Smooth((seconds - inFrom) / (inTo - inFrom)), GlowWave.Smooth((seconds - fillFrom) / (fillTo - fillFrom)),
            Math.Clamp((seconds - Parts) / (outTo - Parts), 0, 1), moves, Math.Max(0, ring),
            GlowWave.Smooth((seconds - fillFrom) / 0.3) * (1 - GlowWave.Smooth((seconds - Parts) / 0.25)));
    }
}
