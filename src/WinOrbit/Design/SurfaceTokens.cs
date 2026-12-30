using System.Windows;
using System.Windows.Media;
using WinOrbit.Wallpaper;

namespace WinOrbit.Design;

/// <summary>Unit-mass spring. Stiffness = ω² and viscous damping = 2ζω, where ω = 2π / period.</summary>
internal readonly record struct Response(double Period, double Damping)
{
    internal void Move(DependencyObject target, DependencyProperty property, double value) =>
        Springs.To(target, property, value, Period, Damping);
}

internal static class SurfaceTokens
{
    internal static readonly Response Press = new(0.15, 0.94);
    internal static readonly Response Release = new(0.32, 0.57);
    internal static readonly Response Follow = new(0.19, 0.88);
    internal static readonly Response Selection = new(0.34, 0.72);
    internal static readonly Response Reflow = new(0.39, 0.82);
    internal static readonly Response Lift = new(0.42, 0.68);
    internal const double MagnetX = 2.4, MagnetY = 1.5;
    internal const int StaggerMs = 26, CascadeLimit = 6;

    internal static double Attraction(double coordinate, double length, double travel) =>
        length <= 0 || !double.IsFinite(coordinate) ? 0 :
        Math.Clamp(2 * coordinate / length - 1, -1, 1) * Math.Min(travel, length * 0.04);

    internal static double Depth(double extent, bool primary) =>
        Math.Clamp((primary ? 4.4 : 3.2) / Math.Max(1, extent), 0.008, 0.075);

    internal static double MotionLevel(double requested, bool reduced, bool animate, bool highContrast) =>
        reduced || !animate || highContrast || !double.IsFinite(requested) ? 0 : Math.Clamp(requested, 0, 1.6);

    internal static Color OnAccent(Color accent) => ColorMath.Contrast(accent, Colors.White) >= 4.5
        ? Colors.White : Colors.Black;

    internal static LinearGradientBrush Diagonal(params (Color Colour, double Stop)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        foreach (var (colour, stop) in stops) brush.GradientStops.Add(new GradientStop(colour, stop));
        brush.Freeze();
        return brush;
    }

    /// <summary>Light from above: a gradient straight down.</summary>
    private static LinearGradientBrush Down(params (Color Colour, double Stop)[] stops)
    {
        var brush = new LinearGradientBrush(new GradientStopCollection(stops.Select(s => new GradientStop(s.Colour, s.Stop))), 90);
        brush.Freeze();
        return brush;
    }

    /// <summary>The sliding pane behind the chosen item.</summary>
    internal static void ApplySelection(ResourceDictionary r, bool dark, Color accent)
    {
        var reflection = ColorMath.Lerp(accent, Colors.White, 0.58);
        r["T.Selection"] = Diagonal(
            (accent.Alpha(dark ? 0.25 : 0.18), 0),
            (accent.Alpha(dark ? 0.12 : 0.08), 0.65),
            (reflection.Alpha(dark ? 0.16 : 0.32), 1));
        r["T.SelectionRim"] = Diagonal(
            (Colors.White.Alpha(dark ? 0.56 : 0.96), 0), (reflection.Alpha(0.44), 0.18),
            (accent.Alpha(0.18), 0.46), (Colors.Black.Alpha(0.12), 0.74), (reflection.Alpha(0.55), 1));
    }

    /// <summary>How thick the Control Centre's frost is: thinner on stronger glass, so the bent picture behind it shows there too.</summary>
    internal static double FrostFor(double glass, bool dark)
    {
        var usual = dark ? 0.6 : 0.5;
        glass = double.IsFinite(glass) ? Math.Clamp(glass, 0, 2) : 1;
        return glass > 1 ? usual - 0.32 * (glass - 1) : usual + 0.25 * (1 - glass);
    }

    // Build once per theme. The two reflections follow the current accent, even on custom looks.
    internal static void Apply(ResourceDictionary r, bool dark, Color tint, Color accent, double border, double highlight, double glass = 1)
    {
        var white = Colors.White;
        var black = Colors.Black;
        var strength = Math.Clamp(border, 0.5, 1.4);
        var reflection = ColorMath.Lerp(accent, white, 0.58);
        r["T.Rim"] = Diagonal(
            (white.Alpha((dark ? 0.36 : 0.96) * strength), 0),
            (reflection.Alpha((dark ? 0.18 : 0.55) * strength), 0.22),
            ((dark ? white : black).Alpha(0.055), 0.51),
            (black.Alpha(dark ? 0.18 : 0.12), 0.84),
            (reflection.Alpha(dark ? 0.14 : 0.38), 1));
        r["T.Dock"] = Diagonal(
            (ColorMath.Lerp(tint, white, dark ? 0.075 : 0.54).Alpha(dark ? 0.76 : 0.84), 0),
            (tint.Alpha(dark ? 0.54 : 0.64), 0.52),
            (ColorMath.Lerp(tint, accent, 0.075).Alpha(0.74), 1));
        ApplySelection(r, dark, accent);
        // The Control Centre: a frosted pane with a clear line round it, and what stands on it.
        r["T.Frost"] = tint.Alpha(FrostFor(glass, dark)).Solid();
        r["T.FrostRim"] = Down((white.Alpha(dark ? 0.5 : 0.95), 0), (white.Alpha(dark ? 0.2 : 0.6), 0.4), (white.Alpha(dark ? 0.3 : 0.8), 1));
        r["T.Cell"] = (dark ? white.Alpha(0.12) : black.Alpha(0.06)).Solid();
        r["T.CellText2"] = (dark ? white.Alpha(0.74) : black.Alpha(0.68)).Solid();   // the grey text on it; plain T.Text2 is too faint on a light one
        r["T.CellRim"] = Down((white.Alpha(dark ? 0.24 : 0.75), 0), (white.Alpha(dark ? 0.06 : 0.2), 0.45), (white.Alpha(dark ? 0.09 : 0.35), 1));
        r["G.Border"] = Diagonal(
            (white.Alpha((dark ? 0.78 : 1) * border), 0),
            (reflection.Alpha((dark ? 0.26 : 0.58) * border), 0.27),
            (white.Alpha(0.09 * border), 0.5),
            (black.Alpha(0.21 * border), 0.78),
            (white.Alpha((dark ? 0.42 : 0.8) * border), 1));
        var glint = new RadialGradientBrush { RadiusX = 0.42, RadiusY = 0.92 };
        glint.GradientStops.Add(new GradientStop(white.Alpha(0.88 * highlight), 0));
        glint.GradientStops.Add(new GradientStop(reflection.Alpha(0.62 * highlight), 0.46));
        glint.GradientStops.Add(new GradientStop(accent.Alpha(0), 1));
        glint.Freeze();
        r["G.Glint"] = glint;
    }
}
