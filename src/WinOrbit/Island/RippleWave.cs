namespace WinOrbit.Island;

/// <summary>
/// Where the glow's ripple is at one moment. Lengths are in units of the screen's shorter side, measured from the
/// middle. It opens as the light sets off along the edge, crosses the screen while the light runs round it and is gone
/// with the last of the light.
/// </summary>
/// <param name="Film">How much colour is left inside the rings.</param>
internal readonly record struct RippleWave(double Radius, double Width, double Power, double Sparks,
    double RearRadius, double RearWidth, double RearPower, double Film)
{
    /// <summary>A moment after the light: the picture of the screen it bends takes about 50 ms to get there.</summary>
    internal const double Opens = 0.03;
    private const double Behind = 0.17;

    /// <param name="aspect">Width over height.</param>
    internal static (double Width, double Height) Size(double aspect) => aspect >= 1 ? (aspect, 1) : (1, 1 / aspect);

    internal static RippleWave At(double seconds, double aspect)
    {
        var (w, h) = Size(aspect);
        double reach = Math.Sqrt(w * w + h * h) / 2 + 0.25;
        var (radius, width, power, t) = Ring(seconds - Opens, reach);
        var (rear, rearWidth, rearPower, _) = Ring(seconds - Opens - Behind, reach);
        double since = Math.Max(0, seconds - Opens);
        return new(radius, width, power, GlowWave.Smooth((since - 0.05) / 0.2) * GlowWave.Smooth((1 - t) / 0.35),
            rear, rearWidth * 0.8, rearPower * 0.6, 0.55 * GlowWave.Smooth(since / 0.1) * (1 - GlowWave.Smooth((since - 0.2) / 0.6)));
    }

    /// <summary>One ring: quick off the mark, it eases as it widens, always past the corners before its time is up.</summary>
    private static (double Radius, double Width, double Power, double T) Ring(double since, double reach)
    {
        double t = Math.Clamp(since / (GlowWave.Seconds - Opens - Behind), 0, 1);
        return (reach * (1 - Math.Pow(1 - t, 1.7)), 0.07 + 0.055 * t,
            GlowWave.Smooth(since / 0.08) * (1 - 0.3 * t) * GlowWave.Smooth((1 - t) / 0.2), t);
    }
}
