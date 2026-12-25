using System.Windows;
using WinOrbit.Wallpaper;

namespace WinOrbit.Capture;

/// <summary>One recognised word and where it sits, in the picture's own pixels.</summary>
public sealed record ReadWord(string Text, Rect Box);

/// <summary>One recognised line: its words in reading order.</summary>
public sealed record ReadLine(IReadOnlyList<ReadWord> Words)
{
    public Rect Box => ScreenText.Union(Words.Select(w => w.Box));
    public string Text => string.Join(" ", Words.Select(w => w.Text));
}

/// <summary>
/// The decisions behind "Copy text from screen", kept apart from the window so they can be tested: which words a
/// drag picks, which line a click lands on, how the picked words become text, and how much to enlarge a small area
/// before reading it again.
/// </summary>
public static class ScreenText
{
    /// <summary>Pointer travel (in DIPs) below which a press counts as a click, not a drag.</summary>
    public const double ClickSlop = 4;

    /// <summary>The rectangle between where a drag started and where the pointer is now, whichever way it went.</summary>
    internal static Rect Between(Point a, Point b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    /// <summary>Whether a press that ended here was a click (it barely moved).</summary>
    internal static bool IsClick(Point down, Point up) => Math.Abs(down.X - up.X) <= ClickSlop && Math.Abs(down.Y - up.Y) <= ClickSlop;

    /// <summary>
    /// Whether a drag rectangle takes a word: its centre is inside, or the rectangle covers at least 40 % of it.
    /// Brushing the edge of a word doesn't take it; dragging across most of it does.
    /// </summary>
    internal static bool Takes(Rect selection, Rect word)
    {
        if (selection.IsEmpty || word.IsEmpty || word.Width <= 0 || word.Height <= 0) return false;
        var centre = new Point(word.X + word.Width / 2, word.Y + word.Height / 2);
        if (selection.Contains(centre)) return true;
        var overlap = Rect.Intersect(selection, word);
        return !overlap.IsEmpty && overlap.Width * overlap.Height >= 0.4 * word.Width * word.Height;
    }

    /// <summary>The words a drag rectangle takes, line by line, keeping lines that end up with none out.</summary>
    internal static List<ReadLine> Picked(IEnumerable<ReadLine> lines, Rect selection)
    {
        var picked = new List<ReadLine>();
        foreach (var line in lines)
        {
            var words = line.Words.Where(w => Takes(selection, w.Box)).ToList();
            if (words.Count > 0) picked.Add(new ReadLine(words));
        }
        return picked;
    }

    /// <summary>
    /// The line under a click, if any. A line's box is widened by <paramref name="slack"/> so a click just above,
    /// below or beside short text still counts; when two widened boxes overlap, the nearer line wins.
    /// </summary>
    internal static ReadLine? LineAt(IEnumerable<ReadLine> lines, Point p, double slack = 4)
    {
        ReadLine? best = null;
        var bestDistance = double.MaxValue;
        foreach (var line in lines)
        {
            var box = line.Box;
            if (box.IsEmpty) continue;
            box.Inflate(slack, slack);
            if (!box.Contains(p)) continue;
            var dy = Math.Abs(p.Y - (box.Y + box.Height / 2));
            if (dy < bestDistance) { bestDistance = dy; best = line; }
        }
        return best;
    }

    /// <summary>
    /// The picked words as text: one line per line (or all on one line, separated by spaces, when
    /// <paramref name="oneLine"/>), tidied like any other recognised text.
    /// </summary>
    internal static string Join(IEnumerable<ReadLine> lines, bool oneLine = false)
    {
        var text = Services.PictureText.Tidy(lines.Select(l => l.Text));
        if (!oneLine) return text;
        var joined = string.Join(" ", text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()));
        return Services.PictureText.Tidy(new[] { joined });
    }

    /// <summary>The smallest rectangle holding all of them (empty if there are none).</summary>
    internal static Rect Union(IEnumerable<Rect> rects)
    {
        var all = Rect.Empty;
        foreach (var r in rects) if (!r.IsEmpty) all.Union(r);
        return all;
    }

    /// <summary>
    /// The area to read again, closely, after a drag: the drag rectangle grown to the whole lines it took words from
    /// (so no word at the edge is read cut in half; <see cref="Grown"/> then keeps only what the drag covered), plus a
    /// few pixels of margin, kept inside the picture.
    /// </summary>
    internal static Int32Rect ReadArea(Rect selection, IEnumerable<ReadLine> picked, int width, int height, int margin = 6, IEnumerable<ReadLine>? allLines = null)
    {
        var area = selection;
        var pickedList = picked.ToList();
        var words = Union(pickedList.SelectMany(l => l.Words).Select(w => w.Box));
        if (!words.IsEmpty) area.Union(words);
        // Whole lines: the full lines these words belong to (when known), else the picked parts.
        foreach (var line in allLines ?? Enumerable.Empty<ReadLine>())
            if (line.Words.Any(w => pickedList.Any(p => p.Words.Contains(w)))) area.Union(line.Box);
        area.Inflate(margin, margin);
        var x = (int)Math.Floor(Math.Max(0, area.X));
        var y = (int)Math.Floor(Math.Max(0, area.Y));
        var right = (int)Math.Ceiling(Math.Min(width, area.Right));
        var bottom = (int)Math.Ceiling(Math.Min(height, area.Bottom));
        return right <= x || bottom <= y ? Int32Rect.Empty : new Int32Rect(x, y, right - x, bottom - y);
    }

    /// <summary>What the close read may take from: the drag rectangle grown to the whole words the first read gave it.</summary>
    internal static Rect Grown(Rect selection, IEnumerable<ReadLine> picked)
    {
        var grown = selection;
        var words = Union(picked.SelectMany(l => l.Words).Select(w => w.Box));
        if (!words.IsEmpty) grown.Union(words);
        return grown;
    }

    /// <summary>
    /// How much to enlarge an area before reading it closely. Screen text is small (about 9 to 14 pixels tall) and the
    /// recogniser reads best at two to three times that, so small areas are tripled and larger ones doubled, never
    /// past the recogniser's largest picture.
    /// </summary>
    internal static double CloseReadScale(int width, int height, int max)
    {
        var longest = Math.Max(width, height);
        if (longest <= 0 || max <= 0) return 1;
        var scale = longest <= 900 ? 3.0 : 2.0;
        return Math.Max(1, Math.Min(scale, (double)max / longest));
    }

    /// <summary>
    /// Where the hint goes: away from the island, so the two never sit on top of each other. With the island on the
    /// top edge (the default) the hint sits at the bottom, above the taskbar; otherwise at the top.
    /// </summary>
    internal static bool HintAtBottom(bool islandOn, string islandEdge) => islandOn && islandEdge.Equals("Top", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A strong version of the theme's accent for marking picked text: the accent's hue, saturated and mid-light, so it
    /// shows on white pages and dark ones even when the theme's accent is a pale pastel. Greys get a calm blue.
    /// </summary>
    internal static System.Windows.Media.Color Vivid(System.Windows.Media.Color accent)
    {
        var (h, s, _) = ColorMath.ToHsl(accent);
        return s < 0.08 ? ColorMath.FromHsl(214, 0.85, 0.52) : ColorMath.FromHsl(h, Math.Max(0.72, s), 0.52);
    }

    /// <summary>What the island says once the text is on the clipboard: how much, and the start of it.</summary>
    internal static (string Title, string Preview) Copied(string text)
    {
        var lines = text.Split('\n').Length;
        var words = text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
        var title = lines > 1 ? Lang.F($"Copied {lines} lines") : words == 1 ? Lang.T("Copied a word") : Lang.F($"Copied {words} words");
        var first = text.Split('\n')[0].Trim();
        if (first.Length > 64) first = first[..61].TrimEnd() + "…";
        return (title, first);
    }
}
