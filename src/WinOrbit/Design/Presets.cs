using WinOrbit.Core;

namespace WinOrbit.Design;

/// <summary>The built-in themes. Each one is a complete, hand-tuned set for both dark and light.</summary>
public static class Presets
{
    /// <summary>
    /// Built-in themes that looked too much like another one. They keep working for anyone using them (and for their
    /// copies), but the gallery and tray menu only show them while one is in use.
    /// </summary>
    public static readonly HashSet<string> Retired = new(StringComparer.Ordinal) { "frosted-glass", "minimal-dark" };

    /// <summary>The themes to offer: everything except retired built-ins, unless that one is the theme in use.</summary>
    internal static IEnumerable<Theme> Offered(IEnumerable<Theme> all, string currentId) =>
        all.Where(t => !(t.BuiltIn && Retired.Contains(t.Id)) || t.Id == currentId);

    private static Theme T(string id, string name, string desc, ThemeMode mode, Action<Theme> tune)
    {
        var t = new Theme { Id = id, Name = name, Description = desc, BuiltIn = true, Mode = mode };
        tune(t);
        return t;
    }

    public static readonly List<Theme> All = new()
    {
        T("pure-liquid-glass", "Pure Liquid Glass", "The signature look: deep blur, lit rims and wallpaper-matched colour.", ThemeMode.Auto, t =>
        {
            t.Dark = new GlassParams { Tint = "#11141B", TintOpacity = 0.44, Blur = 44, BackdropSaturation = 1.35, BorderIntensity = 0.6, HighlightIntensity = 0.55, Glow = 0.22, ShadowIntensity = 0.45, Refraction = 0.06 };
            t.Light = new GlassParams { Tint = "#F7F9FD", TintOpacity = 0.52, Blur = 44, BackdropSaturation = 1.25, BorderIntensity = 0.8, HighlightIntensity = 0.75, Glow = 0.12, ShadowIntensity = 0.3, Refraction = 0.06 };
        }),
        T("liquid-clear", "Liquid Clear", "Nearly clear liquid glass: a thick rounded rim that bends the wallpaper round its edges, and moves when the glass does.", ThemeMode.Auto, t =>
        {
            t.Dark = new GlassParams { Tint = "#0C0F15", TintOpacity = 0.12, Blur = 4, BackdropSaturation = 1.2, BorderIntensity = 0.22, HighlightIntensity = 0.2, Glow = 0.06, ShadowIntensity = 0.38, Refraction = 0.02, Liquid = 1 };
            t.Light = new GlassParams { Tint = "#FFFFFF", TintOpacity = 0.16, Blur = 4, BackdropSaturation = 1.15, BorderIntensity = 0.35, HighlightIntensity = 0.3, Glow = 0.04, ShadowIntensity = 0.22, Refraction = 0.02, Liquid = 1 };
            t.Gradient.Opacity = 0.2;
        }),
        T("liquid-frosted", "Liquid Frosted", "Liquid glass with a soft frost: the same living rim, with calmer, easier-to-read middles.", ThemeMode.Auto, t =>
        {
            t.Dark = new GlassParams { Tint = "#10131A", TintOpacity = 0.3, Blur = 18, BackdropSaturation = 1.3, BorderIntensity = 0.3, HighlightIntensity = 0.3, Glow = 0.12, ShadowIntensity = 0.42, Refraction = 0.03, Liquid = 0.8 };
            t.Light = new GlassParams { Tint = "#F8FAFE", TintOpacity = 0.38, Blur = 18, BackdropSaturation = 1.2, BorderIntensity = 0.45, HighlightIntensity = 0.45, Glow = 0.08, ShadowIntensity = 0.26, Refraction = 0.03, Liquid = 0.8 };
            t.Gradient.Opacity = 0.35;
        }),
        T("wallpaper-adaptive", "Wallpaper Adaptive", "Lets the wallpaper lead: thinner tint, stronger wash and vivid extracted accents.", ThemeMode.Auto, t =>
        {
            t.Dark = new GlassParams { Tint = "#0E1118", TintOpacity = 0.32, Blur = 52, BackdropSaturation = 1.6, BorderIntensity = 0.55, HighlightIntensity = 0.5, Glow = 0.4, ShadowIntensity = 0.4, Refraction = 0.08 };
            t.Light = new GlassParams { Tint = "#FAFBFF", TintOpacity = 0.42, Blur = 52, BackdropSaturation = 1.45, BorderIntensity = 0.8, HighlightIntensity = 0.7, Glow = 0.25, ShadowIntensity = 0.28, Refraction = 0.08 };
            t.Gradient.Opacity = 0.85; t.Gradient.Saturation = 1.2;
        }),
        T("frosted-glass", "Frosted Glass", "Heavier frost and softer highlights for maximum legibility.", ThemeMode.Auto, t =>
        {
            t.Dark = new GlassParams { Tint = "#1A1E27", TintOpacity = 0.62, Blur = 64, BackdropSaturation = 1.1, BorderIntensity = 0.45, HighlightIntensity = 0.35, Glow = 0.1, ShadowIntensity = 0.4, Refraction = 0.02 };
            t.Light = new GlassParams { Tint = "#FFFFFF", TintOpacity = 0.68, Blur = 64, BackdropSaturation = 1.05, BorderIntensity = 0.7, HighlightIntensity = 0.55, Glow = 0.06, ShadowIntensity = 0.26, Refraction = 0.02 };
            t.Gradient.Opacity = 0.35;
        }),
        T("minimal-dark", "Minimal Dark", "Quiet charcoal surfaces, one restrained accent, almost no ornament.", ThemeMode.Dark, t =>
        {
            t.AccentFromWallpaper = false; t.AccentDark = "#9DB4D6"; t.AccentLight = "#3B5B8C";
            t.Dark = new GlassParams { Tint = "#15171C", TintOpacity = 0.78, Blur = 30, BackdropSaturation = 0.9, BorderIntensity = 0.3, HighlightIntensity = 0.2, Glow = 0, ShadowIntensity = 0.35, Refraction = 0 };
            t.Gradient.Opacity = 0.18; t.Gradient.Saturation = 0.6; t.CornerRadius = 16; t.Animation = 0.8;
        }),
        T("soft-light", "Soft Light", "Airy, warm-white glass with gentle shadows. Designed for daylight.", ThemeMode.Light, t =>
        {
            // Opaque enough to stay white over a dark wallpaper instead of turning grey.
            t.Light = new GlassParams { Tint = "#FFFDF9", TintOpacity = 0.76, Blur = 48, BackdropSaturation = 1.15, BorderIntensity = 0.85, HighlightIntensity = 0.8, Glow = 0.1, ShadowIntensity = 0.22, Refraction = 0.04 };
            t.Gradient.Opacity = 0.5; t.CornerRadius = 24;
        }),
        T("midnight", "Midnight", "Inky blue-black glass with a cool indigo accent for late hours.", ThemeMode.Dark, t =>
        {
            t.AccentFromWallpaper = false; t.AccentDark = "#8C9BFF"; t.AccentLight = "#3F4FC4";
            t.Dark = new GlassParams { Tint = "#080B16", TintOpacity = 0.66, Blur = 46, BackdropSaturation = 0.95, BorderIntensity = 0.4, HighlightIntensity = 0.3, Glow = 0.3, ShadowIntensity = 0.55, Refraction = 0.04 };
            t.Gradient.FromWallpaper = false; t.Gradient.Angle = 140; t.Gradient.Opacity = 0.6;
            t.Gradient.Stops = new() { new("#4B5BFF", 0), new("#27307A", 0.5), new("#0B1030", 1) };
        }),
        T("neon", "Neon", "Synthwave after dark: violet liquid glass, a hot-pink glow and a pink-to-cyan sheen.", ThemeMode.Dark, t =>
        {
            t.AccentFromWallpaper = false; t.AccentDark = "#FF5FD2"; t.AccentLight = "#C2188F";
            t.Dark = new GlassParams { Tint = "#120A1F", TintOpacity = 0.6, Blur = 36, BackdropSaturation = 1.25, BorderIntensity = 0.55, HighlightIntensity = 0.4, Glow = 0.48, ShadowIntensity = 0.5, Refraction = 0.05, Liquid = 0.6 };
            t.Light.Liquid = 0.6;   // a dark-only look, but a copy switched to light keeps the rim
            t.Gradient.FromWallpaper = false; t.Gradient.Angle = 125; t.Gradient.Opacity = 0.55;
            t.Gradient.Stops = new() { new("#FF3EA5", 0), new("#7B2FF7", 0.5), new("#00C8FF", 1) };
            t.CornerRadius = 20;
        }),
        T("sakura", "Sakura", "Cherry-blossom liquid glass: blush pink by day, deep plum at night.", ThemeMode.Auto, t =>
        {
            t.AccentFromWallpaper = false; t.AccentDark = "#FF9EC4"; t.AccentLight = "#C23A78";
            t.Dark = new GlassParams { Tint = "#1D1219", TintOpacity = 0.6, Blur = 40, BackdropSaturation = 1.15, BorderIntensity = 0.45, HighlightIntensity = 0.4, Glow = 0.3, ShadowIntensity = 0.42, Refraction = 0.04, Liquid = 0.6 };
            t.Light = new GlassParams { Tint = "#FFF4F8", TintOpacity = 0.7, Blur = 40, BackdropSaturation = 1.1, BorderIntensity = 0.8, HighlightIntensity = 0.75, Glow = 0.12, ShadowIntensity = 0.22, Refraction = 0.04, Liquid = 0.6 };
            t.Gradient.FromWallpaper = false; t.Gradient.Angle = 160; t.Gradient.Opacity = 0.45;
            t.Gradient.Stops = new() { new("#FFB7D5", 0), new("#C86B98", 0.5), new("#3A1F35", 1) };
            t.CornerRadius = 24; t.Animation = 0.9;
        }),
        T("amoled-black", "AMOLED Black", "True black, or plain white in light mode. Nothing see-through, so it costs the least to draw.", ThemeMode.Dark, t =>
        {
            t.Light = new GlassParams { Tint = "#FFFFFF", TintOpacity = 1.0, Blur = 0, BackdropSaturation = 1, BorderIntensity = 0.5, HighlightIntensity = 0.2, Glow = 0.06, ShadowIntensity = 0.2, Refraction = 0 };
            t.Dark = new GlassParams { Tint = "#000000", TintOpacity = 1.0, Blur = 0, BackdropSaturation = 1, BorderIntensity = 0.28, HighlightIntensity = 0.08, Glow = 0.12, ShadowIntensity = 0.2, Refraction = 0 };
            t.Gradient.Opacity = 0.12; t.CornerRadius = 18; t.Animation = 0.7;
        }),
        T("productivity", "Productivity", "Neutral, dense and calm. High contrast text, dependable blue accent.", ThemeMode.Auto, t =>
        {
            t.AccentFromWallpaper = false; t.AccentDark = "#6AA9FF"; t.AccentLight = "#1F5FD0";
            t.Dark = new GlassParams { Tint = "#161920", TintOpacity = 0.7, Blur = 36, BackdropSaturation = 1.0, BorderIntensity = 0.4, HighlightIntensity = 0.3, Glow = 0.08, ShadowIntensity = 0.4, Refraction = 0.02 };
            t.Light = new GlassParams { Tint = "#FBFCFE", TintOpacity = 0.74, Blur = 36, BackdropSaturation = 1.0, BorderIntensity = 0.7, HighlightIntensity = 0.5, Glow = 0.05, ShadowIntensity = 0.24, Refraction = 0.02 };
            t.Gradient.Opacity = 0.25; t.CornerRadius = 14; t.Animation = 0.75;
        }),
        T("gaming", "Gaming", "Dark smoked glass with a sharp accent. Minimal motion, minimal cost.", ThemeMode.Dark, t =>
        {
            t.AccentFromWallpaper = false; t.AccentDark = "#5FE3C0"; t.AccentLight = "#0B8C6E";
            t.Dark = new GlassParams { Tint = "#0B0D11", TintOpacity = 0.82, Blur = 24, BackdropSaturation = 1.1, BorderIntensity = 0.35, HighlightIntensity = 0.2, Glow = 0.28, ShadowIntensity = 0.35, Refraction = 0 };
            t.Gradient.FromWallpaper = false; t.Gradient.Opacity = 0.3;
            t.Gradient.Stops = new() { new("#19C2A0", 0), new("#1B3A4B", 0.55), new("#0B0D11", 1) };
            t.CornerRadius = 12; t.Animation = 0.5;
        }),
        T("ember", "Ember", "Charcoal glass with a molten-orange glow. Built for late-night games.", ThemeMode.Dark, t =>
        {
            t.AccentFromWallpaper = false; t.AccentDark = "#FF7A3D"; t.AccentLight = "#C2410C";
            t.Dark = new GlassParams { Tint = "#140C09", TintOpacity = 0.74, Blur = 30, BackdropSaturation = 1.1, BorderIntensity = 0.4, HighlightIntensity = 0.25, Glow = 0.4, ShadowIntensity = 0.45, Refraction = 0.02 };
            t.Gradient.FromWallpaper = false; t.Gradient.Angle = 135; t.Gradient.Opacity = 0.4;
            t.Gradient.Stops = new() { new("#FF5A1F", 0), new("#7A1E12", 0.5), new("#140C09", 1) };
            t.CornerRadius = 14; t.Animation = 0.8;
        }),
        T("study", "Study", "Warm, low-stimulation paper tones that stay out of the way.", ThemeMode.Auto, t =>
        {
            t.AccentFromWallpaper = false; t.AccentDark = "#E6B47A"; t.AccentLight = "#9A5F1E";
            t.Dark = new GlassParams { Tint = "#1B1814", TintOpacity = 0.72, Blur = 44, BackdropSaturation = 0.8, BorderIntensity = 0.35, HighlightIntensity = 0.25, Glow = 0.1, ShadowIntensity = 0.38, Refraction = 0.02 };
            t.Light = new GlassParams { Tint = "#FBF6EC", TintOpacity = 0.76, Blur = 44, BackdropSaturation = 0.85, BorderIntensity = 0.7, HighlightIntensity = 0.5, Glow = 0.05, ShadowIntensity = 0.22, Refraction = 0.02 };
            t.Gradient.Opacity = 0.22; t.Gradient.Saturation = 0.7; t.CornerRadius = 20; t.Animation = 0.7;
        }),

        // Well-known colour palettes, each with its own background, text and accent (and its light flavour where it
        // has one). Nearly solid, with only a hint of their own colours washed in, so each palette's background reads as
        // itself on any wallpaper instead of all of them turning into the wallpaper's colour.
        Palette("catppuccin", "Catppuccin", "Soothing pastels: Mocha at night, Latte by day, with a mauve accent.",
            dark: ("#1E1E2E", "#CDD6F4", "#CBA6F7"), light: ("#EFF1F5", "#4C4F69", "#8839EF"),
            stops: ("#CBA6F7", "#89B4FA", "#1E1E2E"), radius: 18),
        Palette("nord", "Nord", "Arctic frost: Polar Night and Snow Storm with calm frost-blue accents.",
            dark: ("#2E3440", "#ECEFF4", "#88C0D0"), light: ("#ECEFF4", "#2E3440", "#5E81AC"),
            stops: ("#88C0D0", "#5E81AC", "#2E3440"), radius: 14),
        Palette("dracula", "Dracula", "The classic dark palette: deep purple-grey, soft white text and a violet glow.",
            dark: ("#282A36", "#F8F8F2", "#BD93F9"), light: ("#FFFBEB", "#1F1F1F", "#644AC9"),
            stops: ("#FF79C6", "#BD93F9", "#282A36"), radius: 16, mode: ThemeMode.Dark),
        Palette("tokyo-night", "Tokyo Night", "Neon city after dark: navy glass, lavender text and an electric blue accent.",
            dark: ("#1A1B26", "#C0CAF5", "#7AA2F7"), light: ("#D5D6DB", "#343B58", "#34548A"),
            stops: ("#7AA2F7", "#BB9AF7", "#1A1B26"), radius: 16),
        Palette("gruvbox", "Gruvbox", "Retro groove: warm earthy browns, cream text and a golden accent.",
            dark: ("#282828", "#EBDBB2", "#FABD2F"), light: ("#FBF1C7", "#3C3836", "#B57614"),
            stops: ("#FABD2F", "#D65D0E", "#282828"), radius: 12),
        Palette("rose-pine", "Rosé Pine", "All natural pine, faux fur and a bit of soho vibes: muted plum with a rose accent.",
            dark: ("#191724", "#E0DEF4", "#EBBCBA"), light: ("#FAF4ED", "#575279", "#D7827E"),
            stops: ("#EBBCBA", "#C4A7E7", "#191724"), radius: 20),
        Palette("solarized", "Solarized", "Precision colours: the deep teal and warm paper bases with a clear blue accent.",
            dark: ("#002B36", "#EEE8D5", "#268BD2"), light: ("#FDF6E3", "#073642", "#1F6FB5"),
            stops: ("#268BD2", "#2AA198", "#002B36"), radius: 14),
    };

    /// <summary>The well-known palettes, shown as their own group in the theme gallery.</summary>
    public static readonly HashSet<string> Palettes = new(StringComparer.Ordinal) { "catppuccin", "nord", "dracula", "tokyo-night", "gruvbox", "rose-pine", "solarized" };

    private static Theme Palette(string id, string name, string desc, (string Base, string Text, string Accent) dark, (string Base, string Text, string Accent) light,
        (string, string, string) stops, double radius, ThemeMode mode = ThemeMode.Auto) => T(id, name, desc, mode, t =>
    {
        t.AccentFromWallpaper = false;
        t.AccentDark = dark.Accent; t.AccentLight = light.Accent;
        t.TextDark = dark.Text; t.TextLight = light.Text;
        t.Dark = new GlassParams { Tint = dark.Base, TintOpacity = 0.93, Blur = 34, BackdropSaturation = 1.0, BorderIntensity = 0.38, HighlightIntensity = 0.2, Glow = 0.12, ShadowIntensity = 0.42, Refraction = 0.02 };
        t.Light = new GlassParams { Tint = light.Base, TintOpacity = 0.93, Blur = 34, BackdropSaturation = 1.0, BorderIntensity = 0.7, HighlightIntensity = 0.45, Glow = 0.06, ShadowIntensity = 0.24, Refraction = 0.02 };
        t.Gradient.FromWallpaper = false; t.Gradient.Angle = 135; t.Gradient.Opacity = 0.16;
        t.Gradient.Stops = new() { new(stops.Item1, 0), new(stops.Item2, 0.5), new(stops.Item3, 1) };
        t.CornerRadius = radius; t.Animation = 0.85;
    });
}
