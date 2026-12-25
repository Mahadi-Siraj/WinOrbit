using System.Globalization;
using System.Windows.Media;
using WinOrbit.Wallpaper;

namespace WinOrbit.Capture;

/// <summary>A colour the way people and programs write it.</summary>
internal static class ColourName
{
    internal static readonly string[] Formats = ["hex", "rgb", "hsl"];

    internal static string Write(Color c, string format)
    {
        var (h, s, l) = ColorMath.ToHsl(c);
        return format switch
        {
            "rgb" => $"rgb({c.R}, {c.G}, {c.B})",
            "hsl" => string.Create(CultureInfo.InvariantCulture, $"hsl({Math.Round(h) % 360}, {Math.Round(s * 100)}%, {Math.Round(l * 100)}%)"),
            _ => $"#{c.R:X2}{c.G:X2}{c.B:X2}",
        };
    }

    internal static string Next(string format) => Formats[(Array.IndexOf(Formats, format) + 1) % Formats.Length];

    /// <summary>Two or three plain words: "deep teal", "pale pink", "warm grey".</summary>
    internal static string Words(Color c)
    {
        var (h, s, l) = ColorMath.ToHsl(c);
        int most = Math.Max(c.R, Math.Max(c.G, c.B)), spread = most - Math.Min(c.R, Math.Min(c.G, c.B));
        if (most < 14) return Lang.T("black");
        if (l > 0.985) return Lang.T("white");
        // Near the ends of the scale a tiny difference counts as fully saturated, so greys go by the spread itself.
        if (spread < 10 || s < 0.09)
        {
            var tone = l switch { < 0.14 => Lang.T("near black"), < 0.35 => Lang.T("dark grey"), < 0.62 => Lang.T("grey"), < 0.86 => Lang.T("light grey"), _ => Lang.T("off-white") };
            return spread < 5 || l is < 0.14 or >= 0.86 ? tone : h is < 75 or > 320 ? Lang.F($"warm {tone}") : Lang.F($"cool {tone}");
        }
        // Brown is a dark orange, and nobody calls it that.
        if (h is >= 12 and < 48 && l < 0.42 && (s < 0.75 || l < 0.3)) return l < 0.2 ? Lang.T("dark brown") : Lang.T("brown");
        if (h is >= 20 and < 60 && s < 0.75 && l is > 0.6 and < 0.9) return l > 0.78 ? Lang.T("cream") : Lang.T("sand");
        var name = h switch
        {
            < 12 or >= 346 => l > 0.72 ? Lang.T("pink") : Lang.T("red"),
            < 22 => l > 0.68 ? Lang.T("coral") : Lang.T("vermilion"),
            < 38 => Lang.T("orange"),
            < 50 => Lang.T("amber"),
            < 66 => l < 0.35 ? Lang.T("olive") : Lang.T("yellow"),
            < 88 => l < 0.35 ? Lang.T("olive green") : Lang.T("lime"),
            < 152 => Lang.T("green"),
            < 170 => Lang.T("sea green"),
            < 188 => Lang.T("teal"),
            < 202 => Lang.T("sky blue"),
            < 238 => Lang.T("blue"),
            < 258 => Lang.T("indigo"),
            < 286 => Lang.T("violet"),
            < 312 => Lang.T("magenta"),
            _ => Lang.T("pink"),
        };
        var pink = h >= 312 || (h < 12 || h >= 346) && l > 0.72;
        return l < 0.22 ? Lang.F($"very dark {name}") : l < 0.36 ? Lang.F($"deep {name}") : l > (pink ? 0.93 : 0.84) ? Lang.F($"very pale {name}")
            : l > 0.72 && !pink ? Lang.F($"pale {name}") : s < 0.32 ? Lang.F($"muted {name}") : s > 0.85 && l is > 0.42 and < 0.65 ? Lang.F($"bright {name}") : name;
    }

    /// <summary>How well one can be read on the other, in the words of the web's contrast rule.</summary>
    internal static string Reads(Color a, Color b)
    {
        var ratio = ColorMath.Contrast(a, b);
        // Rounded down, so 4.49 never looks like a pass.
        var text = (Math.Floor(ratio * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + " : 1";
        return text + (ratio >= 7 ? Lang.T(" · easy to read") : ratio >= 4.5 ? Lang.T(" · readable") : ratio >= 3 ? Lang.T(" · only for large text") : Lang.T(" · hard to read"));
    }
}
