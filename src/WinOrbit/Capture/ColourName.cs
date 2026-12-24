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
        if (most < 14) return "black";
        if (l > 0.985) return "white";
        // Near the ends of the scale a tiny difference counts as fully saturated, so greys go by the spread itself.
        if (spread < 10 || s < 0.09)
        {
            var tone = l switch { < 0.14 => "near black", < 0.35 => "dark grey", < 0.62 => "grey", < 0.86 => "light grey", _ => "off-white" };
            return spread < 5 || l is < 0.14 or >= 0.86 ? tone : (h is < 75 or > 320 ? "warm " : "cool ") + tone;
        }
        // Brown is a dark orange, and nobody calls it that.
        if (h is >= 12 and < 48 && l < 0.42 && (s < 0.75 || l < 0.3)) return l < 0.2 ? "dark brown" : "brown";
        if (h is >= 20 and < 60 && s < 0.75 && l is > 0.6 and < 0.9) return l > 0.78 ? "cream" : "sand";
        var hue = h switch
        {
            < 12 or >= 346 => l > 0.72 ? "pink" : "red",
            < 22 => l > 0.68 ? "coral" : "vermilion",
            < 38 => "orange",
            < 50 => "amber",
            < 66 => l < 0.35 ? "olive" : "yellow",
            < 88 => l < 0.35 ? "olive green" : "lime",
            < 152 => "green",
            < 170 => "sea green",
            < 188 => "teal",
            < 202 => "sky blue",
            < 238 => "blue",
            < 258 => "indigo",
            < 286 => "violet",
            < 312 => "magenta",
            _ => "pink",
        };
        var how = l < 0.22 ? "very dark " : l < 0.36 ? "deep " : l > (hue == "pink" ? 0.93 : 0.84) ? "very pale " : l > 0.72 && hue != "pink" ? "pale " : s < 0.32 ? "muted " : s > 0.85 && l is > 0.42 and < 0.65 ? "bright " : "";
        return how + hue;
    }

    /// <summary>How well one can be read on the other, in the words of the web's contrast rule.</summary>
    internal static string Reads(Color a, Color b)
    {
        var ratio = ColorMath.Contrast(a, b);
        // Rounded down, so 4.49 never looks like a pass.
        var text = (Math.Floor(ratio * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + " : 1";
        return text + (ratio >= 7 ? " · easy to read" : ratio >= 4.5 ? " · readable" : ratio >= 3 ? " · only for large text" : " · hard to read");
    }
}
