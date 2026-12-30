using System.Windows;

namespace WinOrbit.Capture;

/// <summary>Moving and resizing the chosen area, and where the label with its size goes.</summary>
internal static class CaptureArea
{
    /// <summary>Which part of the chosen area a press at <paramref name="p"/> takes: edges ("l", "t", "tr"…), "move" inside, or "" outside.</summary>
    internal static string GrabAt(Rect sel, Point p, double reach)
    {
        var grown = sel; grown.Inflate(reach, reach);
        if (!grown.Contains(p)) return "";
        var left = Math.Abs(p.X - sel.Left) <= reach;
        var right = !left && Math.Abs(p.X - sel.Right) <= reach;
        var top = Math.Abs(p.Y - sel.Top) <= reach;
        var bottom = !top && Math.Abs(p.Y - sel.Bottom) <= reach;
        var edge = (top ? "t" : bottom ? "b" : "") + (left ? "l" : right ? "r" : "");
        if (edge.Length > 0) return edge;
        return sel.Contains(p) ? "move" : "";
    }

    /// <summary>The area after dragging <paramref name="grab"/> by <paramref name="by"/>: moved (kept on screen) or resized (never below <paramref name="min"/>).</summary>
    internal static Rect Adjust(Rect start, string grab, Vector by, Rect bounds, double min)
    {
        if (grab == "move")
        {
            var x = Math.Clamp(start.X + by.X, bounds.Left, Math.Max(bounds.Left, bounds.Right - start.Width));
            var y = Math.Clamp(start.Y + by.Y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - start.Height));
            return new Rect(x, y, start.Width, start.Height);
        }
        double l = start.Left, t = start.Top, r = start.Right, b = start.Bottom;
        // An area smaller than the minimum can stand against the screen's edge: the edge wins, so the limits never cross.
        if (grab.Contains('l')) l = Math.Clamp(l + by.X, bounds.Left, Math.Max(bounds.Left, r - min));
        if (grab.Contains('r')) r = Math.Clamp(r + by.X, Math.Min(bounds.Right, l + min), bounds.Right);
        if (grab.Contains('t')) t = Math.Clamp(t + by.Y, bounds.Top, Math.Max(bounds.Top, b - min));
        if (grab.Contains('b')) b = Math.Clamp(b + by.Y, Math.Min(bounds.Bottom, t + min), bounds.Bottom);
        return new Rect(new Point(l, t), new Point(r, b));
    }

    /// <summary>
    /// Where the size pill goes: under the area, else above it, else inside its top, else inside its bottom — the first
    /// place that's on the screen and clear of the bar (<paramref name="avoid"/>).
    /// </summary>
    internal static Rect PillAt(Rect area, Size pill, Size screen, Rect avoid)
    {
        var x = Math.Clamp(area.Left + area.Width / 2 - pill.Width / 2, 6, Math.Max(6, screen.Width - pill.Width - 6));
        var clear = avoid.IsEmpty ? avoid : Rect.Inflate(avoid, 6, 6);
        Rect? first = null;
        foreach (var y in new[] { area.Bottom + 8, area.Top - pill.Height - 8, area.Top + 8, area.Bottom - pill.Height - 8 })
        {
            var r = new Rect(new Point(x, y), pill);
            if (r.Top < 4 || r.Bottom > screen.Height - 4) continue;
            first ??= r;
            if (clear.IsEmpty || !r.IntersectsWith(clear)) return r;
        }
        return first ?? new Rect(new Point(x, 4), pill);
    }
}
