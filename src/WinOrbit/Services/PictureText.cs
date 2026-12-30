using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace WinOrbit.Services;

/// <summary>
/// Reads the text in a picture with Windows' own text recognition (Windows.Media.Ocr). It runs entirely on this PC,
/// in the languages installed in Windows; nothing is sent anywhere and nothing is kept: the text goes to the clipboard.
/// </summary>
public static class PictureText
{
    /// <summary>What reading a picture gave.</summary>
    public enum Outcome { Read, NoText, NoLanguage, Failed }

    /// <summary>Reads the picture's text off the UI thread. <c>Text</c> is set only when the outcome is <see cref="Outcome.Read"/>.</summary>
    public static Task<(Outcome Outcome, string Text)> ReadAsync(string path) => Task.Run(async () =>
    {
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine is null) return (Outcome.NoLanguage, "");
            using var bitmap = Prepare(path, (int)OcrEngine.MaxImageDimension);
            var result = await engine.RecognizeAsync(bitmap);
            var text = Tidy(result.Lines.Select(l => l.Text));
            return text.Length == 0 ? (Outcome.NoText, "") : (Outcome.Read, text);
        }
        catch (Exception ex) { Core.Log.Warn("Picture text: " + ex.Message); return (Outcome.Failed, ""); }
    });

    /// <summary>The largest picture side the recogniser takes (Windows reports it; 2600 if it can't say).</summary>
    public static int MaxSide
    {
        get { try { return (int)OcrEngine.MaxImageDimension; } catch { return 2600; } }
    }

    /// <summary>
    /// Reads part of a picture already in memory (a frozen screen capture), enlarged by <paramref name="scale"/>
    /// first, and gives every word with its box in the picture's own pixels. Runs off the UI thread; nothing is kept.
    /// </summary>
    public static Task<(Outcome Outcome, IReadOnlyList<Capture.ReadLine> Lines)> ReadLinesAsync(BitmapSource picture, Int32Rect area, double scale) => Task.Run(async () =>
    {
        IReadOnlyList<Capture.ReadLine> none = Array.Empty<Capture.ReadLine>();
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine is null) return (Outcome.NoLanguage, none);
            if (area.IsEmpty) area = new Int32Rect(0, 0, picture.PixelWidth, picture.PixelHeight);
            BitmapSource img = new CroppedBitmap(picture, area);
            img.Freeze();
            var max = MaxSide;
            scale = Math.Min(scale, (double)max / Math.Max(area.Width, area.Height));
            if (scale < 1 || scale > 1.01)   // any shrink is needed to fit; a tiny enlargement isn't
            {
                var big = new TransformedBitmap(img, new ScaleTransform(scale, scale));
                big.Freeze();
                img = big;
            }
            var (px, w, h) = Bgra(img);
            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(px.AsBuffer(), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore);
            var result = await engine.RecognizeAsync(bitmap);
            var lines = result.Lines
                .Select(l => new Capture.ReadLine(l.Words
                    .Select(word => new Capture.ReadWord(word.Text, new System.Windows.Rect(
                        area.X + word.BoundingRect.X / scale, area.Y + word.BoundingRect.Y / scale,
                        word.BoundingRect.Width / scale, word.BoundingRect.Height / scale)))
                    .ToList()))
                .Where(l => l.Words.Count > 0)
                .ToList();
            return (lines.Count == 0 ? Outcome.NoText : Outcome.Read, (IReadOnlyList<Capture.ReadLine>)lines);
        }
        catch (Exception ex) { Core.Log.Warn("Screen text: " + ex.Message); return (Outcome.Failed, none); }
    });

    /// <summary>The picture, upright and at a size the recogniser reads well, as the BGRA bitmap it takes.</summary>
    private static SoftwareBitmap Prepare(string path, int max)
    {
        BitmapSource img = FileShelf.Load(path, max);
        var scale = ReadingScale(img.PixelWidth, img.PixelHeight, max);
        if (scale != 1)
        {
            img = new TransformedBitmap(img, new ScaleTransform(scale, scale));
            img.Freeze();
        }
        var (px, w, h) = Bgra(img);
        FileShelf.OnWhite(px);   // text on a see-through background reads as black on black otherwise
        return SoftwareBitmap.CreateCopyFromBuffer(px.AsBuffer(), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore);
    }

    private static (byte[] Px, int W, int H) Bgra(BitmapSource img)
    {
        var bgra = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight;
        var px = new byte[w * h * 4];
        bgra.CopyPixels(px, w * 4, 0);
        return (px, w, h);
    }

    /// <summary>
    /// How much to scale a picture before reading it: small screenshots are doubled (the recogniser misses text under
    /// about ten pixels tall), and nothing may exceed the recogniser's largest size.
    /// </summary>
    internal static double ReadingScale(int width, int height, int max)
    {
        var longest = Math.Max(width, height);
        if (longest <= 0) return 1;
        if (longest > max) return (double)max / longest;
        if (longest < 1200) return Math.Min(2, (double)max / longest);
        return 1;
    }

    /// <summary>
    /// The recognised lines as text: one line per line, blank ones dropped, and no spaces between Chinese or Japanese
    /// characters (the recogniser puts one between every "word", which for those scripts is every character; Korean
    /// keeps its spaces, because it really has them).
    /// </summary>
    internal static string Tidy(IEnumerable<string> lines)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (sb.Length > 0) sb.Append(Environment.NewLine);
            for (var i = 0; i < line.Length; i++)
            {
                if (line[i] == ' ' && i > 0 && i + 1 < line.Length && IsCjk(line[i - 1]) && IsCjk(line[i + 1])) continue;
                sb.Append(line[i]);
            }
        }
        return sb.ToString();
    }

    internal static bool IsCjk(char c) =>
        c is >= '぀' and <= 'ヿ'      // Hiragana, Katakana
          or >= '㐀' and <= '䶿'      // CJK extension A
          or >= '一' and <= '鿿'      // CJK ideographs
          or >= '　' and <= '〿'      // CJK punctuation
          or >= '＀' and <= '￯';     // full-width forms

    /// <summary>The note shown on the island once the text is on the clipboard.</summary>
    internal static string CopiedNote(string text)
    {
        var lines = text.Split('\n').Length;
        return lines == 1 ? Lang.T("Text copied — press Ctrl+V to paste") : Lang.F($"{lines} lines of text copied — press Ctrl+V to paste");
    }
}
