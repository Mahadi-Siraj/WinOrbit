using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinOrbit.Capture;

/// <summary>
/// Finds what people usually hide before they share a picture: email addresses, phone, card and account numbers,
/// network addresses, long keys, and what follows "password:". It works on the words Windows read in the picture, so
/// it can miss some; the window says to look the rest over.
/// </summary>
internal static partial class PrivateBits
{
    // Text recognition sometimes puts a space round "@" and ".", so those are allowed. Too much hidden beats too little.
    [GeneratedRegex(@"[\w.+-]+\s?@\s?[\w-]+(\s?\.\s?[\w-]{2,})+", RegexOptions.IgnoreCase, 200)]
    private static partial Regex Email();
    [GeneratedRegex(@"(?<![\w.,])[+(]{0,2}\d[\d\s().\-/]{6,24}\d(?!\w)", RegexOptions.None, 200)]
    private static partial Regex Digits();
    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(\s?[A-Z0-9]{4}){3,7}(\s?[A-Z0-9]{1,3})?\b", RegexOptions.None, 200)]
    private static partial Regex Account();
    [GeneratedRegex(@"(?<![\w.])\d{1,3}(\.\d{1,3}){3}(?![\w.])", RegexOptions.None, 200)]
    private static partial Regex Address();
    [GeneratedRegex(@"[A-Za-z0-9_\-+/=]{20,}", RegexOptions.None, 200)]
    private static partial Regex Key();
    [GeneratedRegex(@"\b(pass(word|code|phrase)?|pwd|pin|api[ _-]?key|secret|token|(security |verification |login )?code|cvv|cvc)\s?[:=]\s?(?<it>\S.*)", RegexOptions.IgnoreCase, 200)]
    private static partial Regex Named();
    [GeneratedRegex(@"\b(pass(word|code|phrase)|pwd|pin|api[ _-]?key|secret( key)?|token|(security|verification|login) code|cvv|cvc)\s?[:=]?$", RegexOptions.IgnoreCase, 200)]
    private static partial Regex Label();
    [GeneratedRegex(@"^\d{4}[-./ ]\d{1,2}[-./ ]\d{1,2}(\s|$)|^\d{1,2}[-./]\d{1,2}[-./]\d{2,4}(\s|$)", RegexOptions.None, 200)]
    private static partial Regex Date();

    /// <summary>
    /// The boxes to hide, in the picture's pixels, one for each thing found. Windows leaves long keys out of what it
    /// reads, so after a label like "API key" with nothing behind it, the picture itself is asked what stands there.
    /// </summary>
    internal static List<Rect> Find(IEnumerable<ReadLine> lines, BitmapSource? picture = null)
    {
        var found = new List<Rect>();
        foreach (var line in lines)
        {
            foreach (var (start, end) in Spans(line.Text))
            {
                var box = Rect.Empty;
                var at = 0;
                foreach (var word in line.Words)
                {
                    if (at < end && at + word.Text.Length > start) box.Union(word.Box);   // the whole word, also when only part of it matched
                    at += word.Text.Length + 1;
                }
                if (box.IsEmpty) continue;
                // Boxes hug the letters, and tails (g, y) can hang out of them.
                box.Inflate(Math.Max(3, box.Height * 0.2), Math.Max(3, box.Height * 0.25));
                found.Add(box);
            }
            if (picture is not null && line.Words.Count > 0 && EndsWithLabel(line.Text) && Beside(picture, line.Words[^1].Box) is { } unread) found.Add(unread);
        }
        return found;
    }

    /// <summary>Where the private parts of a line start and end, in reading order and without overlaps.</summary>
    internal static List<(int Start, int End)> Spans(string text)
    {
        var all = new List<(int Start, int End)>();
        try
        {
            foreach (var regex in new[] { Email(), Account(), Address() })
                all.AddRange(regex.Matches(text).Select(m => (m.Index, m.Index + m.Length)));
            all.AddRange(Named().Matches(text).Select(m => m.Groups["it"]).Select(g => (g.Index, g.Index + g.Length)));
            all.AddRange(Digits().Matches(text).Where(m => IsNumber(m.Value)).Select(m => (m.Index, m.Index + m.Length)));
            all.AddRange(Key().Matches(text).Where(m => m.Value.Count(char.IsDigit) >= 3 && m.Value.Any(char.IsLetter)).Select(m => (m.Index, m.Index + m.Length)));
        }
        catch (RegexMatchTimeoutException) { return [(0, text.Length)]; }   // a line that odd is hidden whole
        var spans = new List<(int Start, int End)>();
        foreach (var (start, end) in all.OrderBy(s => s.Start))
        {
            if (spans.Count > 0 && start <= spans[^1].End) spans[^1] = (spans[^1].Start, Math.Max(spans[^1].End, end));
            else spans.Add((start, end));
        }
        return spans;
    }

    internal static bool EndsWithLabel(string text)
    {
        try { return Label().IsMatch(text.TrimEnd()); }
        catch (RegexMatchTimeoutException) { return false; }
    }

    /// <summary>Whatever is drawn to the right of a word, on its own row, up to the first wide gap; null when nothing is.</summary>
    internal static Rect? Beside(BitmapSource picture, Rect word)
    {
        var tall = Math.Max(8, word.Height);
        var area = Markup.Pixels(new Rect(word.Right + 2, Math.Max(0, word.Y - tall * 0.3), Math.Max(1, picture.PixelWidth), tall * 1.6), picture.PixelWidth, picture.PixelHeight);
        if (area.Width < 2 || area.Height < 2) return null;
        BitmapSource part = new CroppedBitmap(picture, area);
        if (part.Format != PixelFormats.Bgr32) part = new FormatConvertedBitmap(part, PixelFormats.Bgr32, null, 0);
        var px = new byte[area.Width * area.Height * 4];
        part.CopyPixels(px, area.Width * 4, 0);

        int first = -1, last = -1;
        for (var x = 0; x < area.Width; x++)
        {
            // A form may leave a good space after its label; words behind it stand close together.
            if (first < 0 ? x > tall * 10 : x - last > tall * 1.6) break;
            if (!Drawn(x)) continue;
            if (first < 0) first = x;
            last = x;
        }
        return first < 0 ? null : new Rect(area.X + Math.Max(0, first - 3), area.Y, Math.Min(area.Width, last + 4) - Math.Max(0, first - 3), area.Height);

        // Compared with the paper right beside the label, so it works on dark and light alike.
        bool Drawn(int x)
        {
            var paper = area.Height / 2 * area.Width * 4;
            for (var y = 0; y < area.Height; y++)
            {
                var p = (y * area.Width + x) * 4;
                if (Math.Abs(px[p] - px[paper]) + Math.Abs(px[p + 1] - px[paper + 1]) + Math.Abs(px[p + 2] - px[paper + 2]) > 90) return true;
            }
            return false;
        }
    }

    /// <summary>A phone or card number, and not a date or a time.</summary>
    private static bool IsNumber(string text) => text.Count(char.IsDigit) is >= 9 and <= 24 && !Date().IsMatch(text);
}
