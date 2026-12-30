using System.Windows.Media;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// Phone-style colours for the Control Centre: each switch can light up in its own colour when it's on (blue Wi-Fi,
/// orange Airplane, green Energy saver), the way liquid-glass control centres do, instead of every switch using the accent.
/// </summary>
internal static class ControlTint
{
    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    /// <summary>The fill of a connectivity switch when it's on, or null to use the accent.</summary>
    internal static Color? Fill(string id) => id switch
    {
        "wifi" or "bt" => Rgb(0x0A, 0x84, 0xFF),
        "airplane" => Rgb(0xFF, 0x9F, 0x0A),
        "dnd" => Rgb(0x5E, 0x5C, 0xE6),
        _ => null,
    };

    /// <summary>The icon colour of a tile that's on, shown on a white tile; null keeps the ink colour (Dark mode's icon stays black).</summary>
    internal static Color? Icon(string id) => id switch
    {
        "wifi" or "bt" => Rgb(0x0A, 0x7A, 0xF0),
        "airplane" => Rgb(0xC4, 0x6A, 0x00),
        "dnd" => Rgb(0x58, 0x56, 0xD6),
        "night" => Rgb(0xC4, 0x5A, 0x00),
        "saver" => Rgb(0x1E, 0x87, 0x3A),
        "power" => Rgb(0xA8, 0x62, 0x00),
        "mic" => Rgb(0xD7, 0x00, 0x15),
        "awake" => Rgb(0x96, 0x55, 0x2A),
        "focus" => Rgb(0x4B, 0x49, 0xD6),
        "widgets" => Rgb(0x0A, 0x6C, 0xDB),
        "timer" => Rgb(0xA8, 0x62, 0x00),
        _ => null,
    };

    /// <summary>The filled part of a slider beside white switches: white on dark glass; on light glass, where white would vanish, blue or plain ink.</summary>
    internal static Color Level(bool colourful, bool dark) => dark ? Lit : colourful ? Rgb(0x0A, 0x6E, 0xE0) : Ink;

    /// <summary>Coloured icons only make sense on a light (white) "on" fill; on a coloured or dark accent they would clash.</summary>
    internal static bool TintIcons(Color accent, bool colourful) => colourful && ColorMath.Luminance(accent) > 0.6;

    /// <summary>A lit switch, the way a phone's control centre lights one: white, with a coloured icon.</summary>
    internal static readonly Color Lit = Rgb(0xF8, 0xFA, 0xFD);
    internal static readonly Color Ink = Rgb(0x0B, 0x10, 0x18);

    /// <summary>
    /// How a switch looks while it's on: its fill (null = the accent) and its icon (null = whatever reads on the fill).
    /// </summary>
    internal static (Color? Fill, Color? Icon) Look(string id, bool white, bool colourful, Color accent) =>
        white ? (Lit, colourful ? Icon(id) ?? Ink : Ink)
        : colourful && Fill(id) is { } own ? (own, null)
        : (null, TintIcons(accent, colourful) ? Icon(id) : null);

    /// <summary>White on a fill dark enough for it, otherwise near-black, so the glyph always reads.</summary>
    internal static Color GlyphOn(Color fill) => ColorMath.Contrast(fill, Colors.White) >= 3 ? Colors.White : Ink;
}
