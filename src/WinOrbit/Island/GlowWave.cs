using WinOrbit.Design;

namespace WinOrbit.Island;

internal enum GlowEdge { Top, Right, Bottom, Left }

// Distances use half the physical perimeter. The origin is 0, the opposite midpoint is 1.
// Folding at both ends lets a single reflected gradient carry two fronts through the corners.
internal readonly record struct GlowPath(double Offset, double Span)
{
    internal static GlowPath For(GlowEdge side, GlowEdge origin, double width, double height)
    {
        double horizontal = width / (width + height);
        double Start(GlowEdge edge) => edge switch
        {
            GlowEdge.Top => 0, GlowEdge.Right => horizontal,
            GlowEdge.Bottom => 1, _ => 1 + horizontal
        };
        double Length(GlowEdge edge) => edge is GlowEdge.Top or GlowEdge.Bottom ? horizontal : 1 - horizontal;
        return new(Start(side) - Start(origin) - Length(origin) / 2, Length(side));
    }

    internal double Along(double distance) => (distance - Offset) / Span;
}

internal readonly record struct GlowWave(double Front, double Depth, double Opacity, double Crest)
{
    internal const double Seconds = 2.1;
    internal const double Arrival = 0.84;
    internal static readonly string[] Origins = ["Bottom", "Top", "Left", "Right", "Island edge"];

    internal static GlowEdge Origin(string? choice, string islandEdge) =>
        (choice == "Island edge" ? islandEdge : choice) switch
        {
            "Top" => GlowEdge.Top, "Left" => GlowEdge.Left, "Right" => GlowEdge.Right, _ => GlowEdge.Bottom
        };

    // Evaluate at absolute time. Delayed frames and differently sized displays stay in phase.
    internal static GlowWave At(double seconds)
    {
        double u = Math.Clamp(seconds / Arrival, 0, 1);
        double front = u * u * (2 - u);
        double depth = 0.10, launch = 2.8;
        Springs.Advance(ref depth, ref launch, 0.62, 16, 0.35, seconds);
        double impact = Math.Max(0, seconds - Arrival);
        if (impact > 0)
        {
            // Keep the arrival velocity. Overshoot spreads into the desktop and recoils.
            double velocity = 1 / Arrival;
            Springs.Advance(ref front, ref velocity, 1, 13, 0.24, impact);
            depth += 5.6 * (front - 1);
        }
        double opacity = Smooth(seconds / 0.10) * Smooth((Seconds - seconds) / 0.93);
        return new(front, Math.Clamp(depth, 0.05, 1), opacity, 1 - Smooth(impact / 0.52));
    }

    internal static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }
}
