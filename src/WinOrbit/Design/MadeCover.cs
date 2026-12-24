using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinOrbit.Design;

/// <summary>
/// A cover for a song that has none, drawn from its name: every letter is one arc, from the middle outwards. The same
/// song always looks the same, and songs by one artist share their colours.
/// </summary>
internal static class MadeCover
{
    internal readonly record struct Arc(double Radius, double From, double Sweep, int Tone);

    /// <summary>Paper (dark, light) and two inks.</summary>
    private static readonly (uint Deep, uint Paper, uint Ink, uint Second)[] Inks =
    [
        (0x1B1036, 0x4B2A86, 0xFF9E6D, 0xF4D9FF), (0x06262E, 0x0F6470, 0xFFD36E, 0xB9F3E4), (0x33101C, 0x8E2A44, 0xFFC2A1, 0xFF6F61), (0x0C1B3D, 0x2450A8, 0x8FE3FF, 0xFFE3B0),
        (0x14260F, 0x3E7235, 0xF3F0A6, 0xFF9C5B), (0x2A1608, 0xA5541B, 0xFFE2AE, 0x7FD6C8), (0x2B0F33, 0xA02D7E, 0xFFB3D9, 0x8FA8FF), (0x101A22, 0x3D5A6C, 0xF2A65A, 0xE8EEF2)
    ];
    private const int Most = 13;

    /// <summary>The same number on every PC and every day, unlike string.GetHashCode.</summary>
    internal static uint Number(string text)
    {
        var h = 2166136261u;
        foreach (var c in text.Trim().ToLowerInvariant()) h = unchecked((h ^ c) * 16777619u);
        return h ^ h >> 15;   // the last bits alone are poorly mixed
    }

    internal static List<Arc> Arcs(string title)
    {
        try { title = title.Normalize(); } catch (ArgumentException) { }   // half an emoji, from a player that cuts titles off
        var letters = title.ToLower(CultureInfo.InvariantCulture).Where(char.IsLetterOrDigit).Take(Most).ToList();
        if (letters.Count == 0) letters.Add('o');
        var arcs = new List<Arc>();
        var turn = Number(title) % 360 * 1.0;
        for (var i = 0; i < letters.Count; i++)
        {
            var c = (uint)letters[i];
            var sweep = 70 + c * 47 % 230;
            arcs.Add(new((i + 1.0) / (letters.Count + 0.4), turn, sweep, c % 3 == 0 ? 1 : 0));
            turn = (turn + sweep + 25 + c * 13 % 60) % 360;   // the next one starts a little behind where this one ends
        }
        return arcs;
    }

    internal static BitmapSource Draw(string title, string artist, int size)
    {
        var (deep, paper, ink, second) = Inks[Number(artist.Length > 0 ? artist : title) % Inks.Length];
        var n = Number(title);
        // In the middle for some; for others the rings come in from a side.
        var centre = new Point(size * (0.5 + ((int)(n >> 8) % 3 - 1) * 0.2), size * (0.5 + ((int)(n >> 12) % 3 - 1) * 0.2));
        var reach = size * 0.62;
        var arcs = Arcs(title);
        var thick = reach / (arcs.Count + 0.4) * 0.52;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, size, size)));
            dc.DrawRectangle(new RadialGradientBrush(Rgb(paper), Rgb(deep)) { Center = Share(centre), GradientOrigin = Share(centre), RadiusX = 0.95, RadiusY = 0.95 }, null, new Rect(0, 0, size, size));
            foreach (var arc in arcs)
            {
                var r = arc.Radius * reach;
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255)), thick), centre, r, r);
                var pen = new Pen(new SolidColorBrush(Rgb(arc.Tone == 1 ? second : ink)), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var path = new StreamGeometry();
                using (var g = path.Open())
                {
                    g.BeginFigure(At(r, arc.From), false, false);
                    g.ArcTo(At(r, arc.From + arc.Sweep), new Size(r, r), 0, arc.Sweep > 180, SweepDirection.Clockwise, true, false);
                }
                dc.DrawGeometry(null, pen, path);
            }
        }
        var picture = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;

        Point Share(Point p) => new(p.X / size, p.Y / size);
        Point At(double r, double degrees) => new(centre.X + r * Math.Cos(degrees * Math.PI / 180), centre.Y + r * Math.Sin(degrees * Math.PI / 180));
        static Color Rgb(uint c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
    }
}
