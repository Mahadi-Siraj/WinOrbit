namespace WinOrbit.Design;

/// <summary>One-click accent colours for Design › Accent colour. Each has a dark-mode and a light-mode shade;
/// <see cref="Wallpaper.ColorMath.ForMode"/> still guards contrast when they are applied.</summary>
internal static class AccentPresets
{
    internal sealed record Preset(string Name, string Dark, string Light);

    internal static readonly IReadOnlyList<Preset> All =
    [
        new("White", "#EEF1F5", "#1C2128"),
        new("Blue", "#7FB5FF", "#2463EB"),
        new("Purple", "#B79CFF", "#6D3FD9"),
        new("Pink", "#FF8FC8", "#C23A78"),
        new("Red", "#FF7A7A", "#C42B2B"),
        new("Orange", "#FFA65C", "#C2410C"),
        new("Yellow", "#FFD45C", "#8A6100"),
        new("Green", "#6FE39A", "#167A3E"),
        new("Teal", "#5FE3D0", "#0B7E75"),
    ];
}
