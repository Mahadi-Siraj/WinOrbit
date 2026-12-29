using System.Text.Json.Serialization;

namespace WinOrbit.Core;

// Plain serialisable state. Everything here is stored locally as JSON and nowhere else.

public enum ThemeMode { Dark, Light, Auto, Scheduled }

public enum GradientKind { Linear, Radial }

public sealed class GradientStopDef
{
    public string Color { get; set; } = "#4C8DFF";
    public double Offset { get; set; }
    public GradientStopDef() { }
    public GradientStopDef(string color, double offset) { Color = color; Offset = offset; }
}

public sealed class GradientDef
{
    /// <summary>True: stops are regenerated from the wallpaper palette. False: Stops are user-authored.</summary>
    public bool FromWallpaper { get; set; } = true;
    public GradientKind Kind { get; set; } = GradientKind.Linear;
    public double Angle { get; set; } = 135;
    public double Opacity { get; set; } = 0.55;
    public double Saturation { get; set; } = 1.0;
    public List<GradientStopDef> Stops { get; set; } = new();

    public GradientDef Clone() => new()
    {
        FromWallpaper = FromWallpaper, Kind = Kind, Angle = Angle, Opacity = Opacity, Saturation = Saturation,
        Stops = Stops.Select(s => new GradientStopDef(s.Color, s.Offset)).ToList()
    };
}

/// <summary>Glass material parameters. Dark and light each own a full, independent set.</summary>
public sealed class GlassParams
{
    public string Tint { get; set; } = "#12151C";
    public double TintOpacity { get; set; } = 0.46;
    public double Blur { get; set; } = 40;
    public double BackdropSaturation { get; set; } = 1.3;
    public double BorderIntensity { get; set; } = 0.55;
    public double HighlightIntensity { get; set; } = 0.5;
    public double Glow { get; set; } = 0.2;
    public double ShadowIntensity { get; set; } = 0.45;
    public double Refraction { get; set; } = 0.05;
    /// <summary>
    /// The liquid lens (0..1): 0 keeps the classic curved edge; above it, a thick rounded rim that gathers in and bends
    /// what lies beyond the glass (the Liquid looks). Older settings files have none, so they load as 0.
    /// </summary>
    public double Liquid { get; set; } = 0;

    public GlassParams Clone() => (GlassParams)MemberwiseClone();
}

public sealed class Theme
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Untitled";
    /// <summary>The name as it is shown: a changed copy says so in the chosen language, while the file keeps the English mark.</summary>
    [JsonIgnore] public string Shown => Name.EndsWith(" (custom)", StringComparison.Ordinal) ? Name[..^9] + Lang.T(" (custom)") : Name;
    public string Description { get; set; } = "";
    public bool BuiltIn { get; set; }
    /// <summary>Built-in theme this one was customised from, used by "Reset to default".</summary>
    public string BasedOn { get; set; } = "";
    public ThemeMode Mode { get; set; } = ThemeMode.Auto;
    public string LightAt { get; set; } = "07:00";
    public string DarkAt { get; set; } = "19:00";
    public bool AccentFromWallpaper { get; set; } = true;
    public string AccentDark { get; set; } = "#7FB5FF";
    public string AccentLight { get; set; } = "#2463EB";
    /// <summary>
    /// Text colour in dark and light mode, for looks that follow a well-known palette (Nord's snow, Catppuccin's text).
    /// Empty means WinOrbit's own near-white and near-black. A colour too faint on the look's tint is ignored.
    /// </summary>
    public string TextDark { get; set; } = "";
    public string TextLight { get; set; } = "";
    public GlassParams Dark { get; set; } = new();
    public GlassParams Light { get; set; } = new() { Tint = "#F6F8FC", TintOpacity = 0.58, BorderIntensity = 0.75, HighlightIntensity = 0.7, ShadowIntensity = 0.28, Glow = 0.12, BackdropSaturation = 1.15 };
    public GradientDef Gradient { get; set; } = new();
    public double CornerRadius { get; set; } = 22;
    public string FontFamily { get; set; } = "Segoe UI Variable Display";
    public double FontScale { get; set; } = 1.0;
    public double Animation { get; set; } = 1.0;

    public Theme Clone()
    {
        var t = (Theme)MemberwiseClone();
        t.Dark = Dark.Clone();
        t.Light = Light.Clone();
        t.Gradient = Gradient.Clone();
        return t;
    }
}
