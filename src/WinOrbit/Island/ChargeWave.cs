using System.Windows;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// The charging scene at one moment, in <see cref="RippleWave"/>'s units and clock. The second ring stays in the middle as
/// a ball of glass, liquid runs in to the battery's level while the figure counts up, bubbles slip out and rise, and at the
/// end the ball boils away into the last of them. They all go the same way: into the island when it is at the top.
/// </summary>
/// <param name="Filled">How much of the battery's level has run in, 0 to 1.</param>
/// <param name="Slosh">Height of the waves, as part of the radius.</param>
internal readonly record struct ChargeWave(double Radius, double Show, double Filled, double Slosh, double Figure)
{
    internal const double Seconds = 3.7, Rest = 0.17;
    /// <summary>When the ball starts to boil away: the figure has stood still for a second by then.</summary>
    internal const double Parts = 2.45;
    private const double Forms = 0.27, Fills = 0.45, Full = 1.4;
    private const int Early = 5;

    internal static ChargeWave At(double seconds)
    {
        double radius = 0, speed = 0.75;
        if (seconds > Forms) Springs.Advance(ref radius, ref speed, Rest, 10, 0.5, seconds - Forms);
        double left = 1 - GlowWave.Smooth((seconds - Parts) / 0.75);
        double run = Math.Max(0, seconds - Fills);
        double slosh = 0.02 + 0.13 * GlowWave.Smooth(run / 0.2) * Math.Exp(-1.7 * run) + 0.10 * GlowWave.Smooth((seconds - Parts + 0.2) / 0.3);
        return new(Math.Max(0, radius) * left, GlowWave.Smooth((seconds - Forms) / 0.12),
            GlowWave.Smooth((seconds - Fills) / (Full - Fills)), slosh,
            GlowWave.Smooth((seconds - Fills) / 0.25) * (1 - GlowWave.Smooth((seconds - Parts + 0.05) / 0.2)));
    }

    /// <summary>One bubble: its place, size and how far its neck reaches. The first few leave one by one, the rest boil off as the ball shrinks.</summary>
    /// <param name="mouth">Where they go; null for off the top of the screen.</param>
    internal static (double X, double Y, double Radius, double Neck) Bubble(int index, double seconds, double aspect, Point? mouth)
    {
        bool early = index < Early;
        int k = early ? index : index - Early;
        double starts = early ? 1.15 + 0.23 * k : Parts - 0.1 + 0.12 * k, takes = early ? 1.35 : 0.8;
        double u = (seconds - starts) / takes;
        if (u is <= 0 or >= 1) return (0, 0, 0, 0.01);
        double size = early ? 0.013 + 0.004 * (k * 2 % Early) : 0.016 + 0.004 * (k * 2 % Early);
        double x = (early ? 0.09 : 0.06) * Math.Sin(k * 2.4 + 0.6), y = early ? 0.09 : -0.06 + 0.015 * k;
        // Buoyant: slow in the liquid, faster and faster above it, swaying a little on the way.
        double climb = 0.35 * u + 0.65 * u * u;
        double top = mouth?.Y ?? -RippleWave.Size(aspect).Height / 2 - size - 0.03;
        double drawn = mouth is null ? 0 : GlowWave.Smooth((u - 0.25) / 0.7);
        double sway = 0.016 * Math.Sin(seconds * 6 + k * 1.9) * (1 - drawn);
        double spread = mouth is null ? 1 + 1.1 * climb : 1;
        double shrink = mouth is null ? 1 : 1 - 0.75 * GlowWave.Smooth((u - 0.6) / 0.4);
        return (x * spread + ((mouth?.X ?? 0) - x) * drawn + sway, y + (top - y) * climb, size * GlowWave.Smooth(u / 0.16) * shrink, 0.03);
    }
}
