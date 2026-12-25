using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Design;

namespace WinOrbit.Capture;

internal enum MarkKind { Hide, Arrow, Box, Pen, Marker, Number, Text }

/// <summary>One thing put on a picture, in the picture's own pixels.</summary>
internal sealed record Mark(MarkKind Kind, Color Colour, IReadOnlyList<Point> Points, string Text = "")
{
    internal Point From => Points[0];
    internal Point To => Points[^1];
    internal Rect Area => new(From, To);
    /// <summary>For a hidden area: what stands there instead of the picture.</summary>
    internal BitmapSource? Frost { get; init; }
}

/// <summary>Draws marks on a picture, the same way on screen and in the finished copy.</summary>
internal static class Markup
{
    /// <summary>The colours to mark with. They sit on other people's pictures, so they are the same in every theme.</summary>
    internal static readonly (string Name, Color Colour)[] Colours =
    [
        (Lang.T("Red"), Color.FromRgb(0xFF, 0x3B, 0x30)), (Lang.T("Orange"), Color.FromRgb(0xFF, 0x95, 0x00)), (Lang.T("Yellow"), Color.FromRgb(0xFF, 0xD6, 0x0A)),
        (Lang.T("Green"), Color.FromRgb(0x30, 0xD1, 0x58)), (Lang.T("Blue"), Color.FromRgb(0x0A, 0x84, 0xFF)), (Lang.T("Black"), Color.FromRgb(0x11, 0x13, 0x18)), (Lang.T("White"), Colors.White),
    ];

    /// <summary>How thick a line is: enough to see on a full screen, not too much on a small cut-out.</summary>
    internal static double Thick(double width, double height) => Math.Clamp(Math.Sqrt(Math.Max(1, width * height)) / 220, 3, 9);

    internal static BitmapSource Render(BitmapSource picture, IReadOnlyList<Mark> marks)
    {
        int w = picture.PixelWidth, h = picture.PixelHeight;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawImage(picture, new Rect(0, 0, w, h));
            Draw(dc, marks, Thick(w, h));
        }
        var done = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        done.Render(v);
        done.Freeze();
        return done;
    }

    /// <summary>What hides comes first, so an arrow can point at it.</summary>
    internal static void Draw(DrawingContext dc, IReadOnlyList<Mark> marks, double thick)
    {
        foreach (var m in marks) if (m.Kind == MarkKind.Hide) DrawMark(dc, m, thick, 0);
        foreach (var m in marks) if (m.Kind == MarkKind.Marker) DrawMark(dc, m, thick, 0);
        var number = 0;
        foreach (var m in marks) if (m.Kind is not (MarkKind.Hide or MarkKind.Marker)) DrawMark(dc, m, thick, m.Kind == MarkKind.Number ? ++number : 0);
    }

    private static void DrawMark(DrawingContext dc, Mark m, double thick, int number)
    {
        var fill = Frozen(m.Colour);
        // A thin edge in the opposite tone keeps every mark readable on a picture of its own colour.
        var edge = new Pen(Frozen(EdgeOf(m.Colour)), Math.Max(1.5, thick * 0.4)) { LineJoin = PenLineJoin.Round };
        edge.Freeze();
        switch (m.Kind)
        {
            case MarkKind.Hide:
                if (m.Frost is null) break;
                dc.DrawImage(m.Frost, m.Area);
                break;
            case MarkKind.Arrow:
                if (Arrow(m.From, m.To, thick) is { } arrow) { dc.DrawGeometry(null, new Pen(edge.Brush, edge.Thickness * 2) { LineJoin = PenLineJoin.Round }, arrow); dc.DrawGeometry(fill, null, arrow); }
                break;
            case MarkKind.Box:
                var round = Math.Min(thick * 2.2, Math.Min(m.Area.Width, m.Area.Height) / 2);
                dc.DrawRoundedRectangle(null, new Pen(edge.Brush, thick + edge.Thickness * 2), m.Area, round, round);
                dc.DrawRoundedRectangle(null, new Pen(fill, thick), m.Area, round, round);
                break;
            case MarkKind.Pen:
                var line = Smooth(m.Points);
                dc.DrawGeometry(null, Round(edge.Brush, thick + edge.Thickness * 2), line);
                dc.DrawGeometry(null, Round(fill, thick), line);
                break;
            case MarkKind.Marker:
                dc.PushOpacity(0.42);
                dc.DrawGeometry(null, new Pen(fill, thick * 5) { LineJoin = PenLineJoin.Round }, Smooth(m.Points));
                dc.Pop();
                break;
            case MarkKind.Number:
                var r = thick * 4.2;
                dc.DrawEllipse(fill, edge, m.From, r, r);
                var n = Words(number.ToString(CultureInfo.InvariantCulture), r * 1.15, OnColour(m.Colour));
                dc.DrawText(n, new Point(m.From.X - n.Width / 2, m.From.Y - n.Height / 2));
                break;
            case MarkKind.Text:
                if (m.Text.Length == 0) break;
                var t = Words(m.Text, TextSize(thick), OnColour(m.Colour));
                double px = thick * 2.4, py = thick * 1.3;
                var label = new Rect(m.From.X, m.From.Y, t.Width + px * 2, t.Height + py * 2);
                dc.DrawRoundedRectangle(fill, edge, label, thick * 2.4, thick * 2.4);
                dc.DrawText(t, new Point(label.X + px, label.Y + py));
                break;
        }
    }

    internal static double TextSize(double thick) => thick * 5.2;

    private static FormattedText Words(string text, double size, Color colour) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, Frozen(colour), 1);

    private static Color OnColour(Color c) => SurfaceTokens.OnAccent(c);
    private static Color EdgeOf(Color c) => Wallpaper.ColorMath.Contrast(c, Colors.White) < 1.6 ? Color.FromArgb(0x90, 0, 0, 0) : Color.FromArgb(0xD8, 255, 255, 255);
    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static Pen Round(Brush brush, double width) => new(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    /// <summary>An arrow like one drawn by hand: it starts thin, swells towards the head, and bends a little.</summary>
    internal static Geometry? Arrow(Point from, Point to, double thick)
    {
        var way = to - from;
        var length = way.Length;
        if (length < thick * 2) return null;
        way.Normalize();
        var side = new Vector(-way.Y, way.X);
        var head = Math.Min(thick * 5.2, length * 0.55);
        var neck = to - way * head * 0.86;
        var bend = side * Math.Min(length * 0.07, thick * 5);
        var middle = from + (neck - from) * 0.5 + bend;
        double thin = thick * 0.22, wide = Math.Min(thick * 0.72, head * 0.3);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(from + side * thin, true, true);
            c.QuadraticBezierTo(middle + side * (thin + wide) / 2, neck + side * wide, true, true);
            c.LineTo(to - way * head + side * head * 0.5, true, true);
            c.LineTo(to, true, true);
            c.LineTo(to - way * head - side * head * 0.5, true, true);
            c.LineTo(neck - side * wide, true, true);
            c.QuadraticBezierTo(middle - side * (thin + wide) / 2, from - side * thin, true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>A soft line through the points a hand gave.</summary>
    internal static Geometry Smooth(IReadOnlyList<Point> points)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(points[0], false, false);
            for (var i = 1; i < points.Count - 1; i++) c.QuadraticBezierTo(points[i], points[i] + (points[i + 1] - points[i]) / 2, true, true);
            // A single tap still leaves a dot.
            c.LineTo(points.Count == 1 ? points[0] + new Vector(0.1, 0) : points[^1], true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>The whole pixels a drag covers, inside the picture.</summary>
    internal static Int32Rect Pixels(Rect area, int width, int height)
    {
        int x = Math.Clamp((int)Math.Floor(area.X), 0, width), y = Math.Clamp((int)Math.Floor(area.Y), 0, height);
        int r = Math.Clamp((int)Math.Ceiling(area.Right), x, width), b = Math.Clamp((int)Math.Ceiling(area.Bottom), y, height);
        return new Int32Rect(x, y, r - x, b - y);
    }

    /// <summary>
    /// Frosted glass that replaces an area. A blur, or a few averaged colours, can be worked out again when the letters
    /// are large and the font is known. So the glass takes one thing from the picture, the colour of the paper, roughly;
    /// its clouds are drawn by chance.
    /// </summary>
    internal static BitmapSource Frost(BitmapSource picture, Int32Rect area, Random? random = null)
    {
        random ??= Random.Shared;
        BitmapSource part = new CroppedBitmap(picture, area);
        if (part.Format != PixelFormats.Bgr32) part = new FormatConvertedBitmap(part, PixelFormats.Bgr32, null, 0);
        int w = area.Width, h = area.Height;
        var px = new byte[w * h * 4];
        part.CopyPixels(px, w * 4, 0);

        // The most common of 512 rough colours, moved towards grey so that it looks covered and not empty.
        var seen = new int[512];
        for (var p = 0; p < px.Length; p += 4) seen[px[p] >> 5 | px[p + 1] >> 5 << 3 | px[p + 2] >> 5 << 6]++;
        var most = Array.IndexOf(seen, seen.Max());
        Span<double> paper = stackalloc double[3];
        for (var k = 0; k < 3; k++) paper[k] = ((most >> 3 * k & 7) * 32 + 16) * 0.74 + 128 * 0.26;

        var cell = Math.Clamp(Math.Min(w, h) * 0.8, 16, 90);
        int cols = (int)Math.Clamp(w / cell, 2, 64), rows = (int)Math.Clamp(h / cell, 2, 64);
        var clouds = new double[cols * rows];
        for (var c = 0; c < clouds.Length; c++) clouds[c] = (random.NextDouble() - 0.5) * 34;

        // Every pixel is written here, opaque, so nothing of the picture can shine through at the edges.
        for (var y = 0; y < h; y++)
        {
            double fy = Math.Clamp((y + 0.5) * rows / h - 0.5, 0, rows - 1);
            int y0 = (int)fy, y1 = Math.Min(rows - 1, y0 + 1);
            fy = Soft(fy - y0);
            for (var x = 0; x < w; x++)
            {
                double fx = Math.Clamp((x + 0.5) * cols / w - 0.5, 0, cols - 1);
                int x0 = (int)fx, x1 = Math.Min(cols - 1, x0 + 1);
                fx = Soft(fx - x0);
                var cloud = (clouds[y0 * cols + x0] * (1 - fx) + clouds[y0 * cols + x1] * fx) * (1 - fy) + (clouds[y1 * cols + x0] * (1 - fx) + clouds[y1 * cols + x1] * fx) * fy;
                var p = (y * w + x) * 4;
                for (var k = 0; k < 3; k++) px[p + k] = (byte)Math.Clamp(paper[k] + cloud, 0, 255);
                px[p + 3] = 255;
            }
        }
        var frost = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        frost.Freeze();
        return frost;

        static double Soft(double t) => t * t * (3 - 2 * t);
    }
}
