using System.Windows;
using System.Windows.Media;
using WinOrbit.Day;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The rim that tells the time of day (Rim › Day): a fine line round the island fills from six in the morning to
/// midnight, with a bead where the day is now. While a timer runs it tells that instead, in the timer's colour. It runs clockwise from the top, like a clock. A notch has no free edge
/// where it meets the screen, so there it runs along the other three sides, in reading order.
/// </summary>
internal sealed class DayRing : FrameworkElement
{
    internal const double Bead = 1.5;   // the bead's radius for each pixel of the line's width

    /// <summary>A straight side, or the quarter of a circle round a corner. Always clockwise.</summary>
    internal readonly record struct Piece(Point From, Point To, double Radius)
    {
        internal double Length => Radius > 0 ? Radius * Math.PI / 2 : (To - From).Length;

        /// <summary>The point this far along it.</summary>
        internal Point At(double along)
        {
            var part = Length <= 0 ? 0 : Math.Clamp(along / Length, 0, 1);
            if (Radius <= 0) return From + (To - From) * part;
            // The corner's middle lies a radius to the right of the way you travel.
            var way = (To - From) / Math.Sqrt(2) / Radius;   // points half way through the turn
            var side = new Vector(way.X * Cos45 + way.Y * Cos45, way.Y * Cos45 - way.X * Cos45);   // the way at its start
            var middle = From + new Vector(-side.Y, side.X) * Radius;
            var (sin, cos) = Math.SinCos(part * Math.PI / 2);
            var spoke = From - middle;
            return middle + new Vector(spoke.X * cos - spoke.Y * sin, spoke.X * sin + spoke.Y * cos);
        }
    }

    private static readonly double Cos45 = Math.Sqrt(0.5);

    private CornerRadius _corners;
    private string _edge = "Top";
    private bool _flush;
    private double _wide = 1.6, _share, _drawn = -1;
    private Color _colour = Colors.White;
    private Pen? _gone, _left;
    private Brush? _bead;

    internal DayRing() => IsHitTestVisible = false;

    /// <summary>How much of the day is over: it begins at six and ends at midnight, like the day's line.</summary>
    internal static double Share(TimeSpan now) => DayLineMath.X(now, 6, 1);

    internal CornerRadius Corners { set { if (value == _corners) return; _corners = value; InvalidateVisual(); } }

    internal void Look(string edge, bool flush, double wide, Color colour)
    {
        if ((edge, flush, wide, colour) == (_edge, _flush, _wide, _colour) && _gone is not null) return;
        (_edge, _flush, _wide, _colour) = (edge, flush, wide, colour);
        _gone = Line(Color.FromArgb(0xFF, colour.R, colour.G, colour.B));
        _left = Line(Color.FromArgb(0x38, colour.R, colour.G, colour.B));
        _bead = _gone.Brush;
        InvalidateVisual();

        Pen Line(Color c)
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            var pen = new Pen(brush, wide) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            return pen;
        }
    }

    /// <summary>What the line tells: how far a focus block, break or countdown is, else how far the day is.</summary>
    internal static (double Share, bool Timer) Tells(TimeSpan now, TimerService timer) =>
        timer.IsActive && timer.Mode != TimerMode.Stopwatch ? (timer.Progress, true) : (Share(now), false);

    /// <summary>Called each minute, or each second of a timer. It only draws again once the bead has somewhere new to be.</summary>
    internal void Tell(double share)
    {
        _share = share;
        if (Math.Abs(_share - _drawn) * 2 * (ActualWidth + ActualHeight) >= 0.5) InvalidateVisual();
    }

    /// <summary>The way round, clockwise, and whether the day runs along it backwards (so that a notch reads from left to right).</summary>
    internal static (List<Piece> Way, bool Back) Path(Size size, double inset, CornerRadius corners, string edge, bool flush)
    {
        double l = inset, t = inset, r = size.Width - inset, b = size.Height - inset;
        if (r <= l || b <= t) return ([], false);
        var most = Math.Min(r - l, b - t) / 2;
        // A corner drawn further in is that much tighter.
        double Turn(double radius) => Math.Clamp(radius - inset, 0, most);
        double tl = Turn(corners.TopLeft), tr = Turn(corners.TopRight), br = Turn(corners.BottomRight), bl = Turn(corners.BottomLeft);
        Piece[] round =
        [
            new(new(l + tl, t), new(r - tr, t), 0), new(new(r - tr, t), new(r, t + tr), tr),
            new(new(r, t + tr), new(r, b - br), 0), new(new(r, b - br), new(r - br, b), br),
            new(new(r - br, b), new(l + bl, b), 0), new(new(l + bl, b), new(l, b - bl), bl),
            new(new(l, b - bl), new(l, t + tl), 0), new(new(l, t + tl), new(l + tl, t), tl),
        ];
        List<Piece> way;
        if (flush)
        {
            // Everything but the side on the screen's edge, and right up to that edge.
            var side = edge switch { "Right" => 2, "Bottom" => 4, "Left" => 6, _ => 0 };
            way = [.. Enumerable.Range(side + 1, 7).Select(i => round[i % 8])];
            var off = edge switch { "Right" => new Vector(inset, 0), "Bottom" => new Vector(0, inset), "Left" => new Vector(-inset, 0), _ => new Vector(0, -inset) };
            if (way[0].Length <= 0) way[0] = new(way[0].From + off, way[0].To, 0);
            if (way[^1].Length <= 0) way[^1] = new(way[^1].From, way[^1].To + off, 0);
        }
        else
        {
            var middle = new Point(Math.Clamp(size.Width / 2, l + tl, r - tr), t);
            way = [new(middle, round[0].To, 0), .. round[1..], new(round[0].From, middle, 0)];
        }
        way.RemoveAll(p => p.Length < 0.01);
        return (way, flush && edge is not ("Bottom" or "Left"));
    }

    internal static double Length(List<Piece> way) => way.Sum(p => p.Length);

    /// <summary>The point this far along the whole way.</summary>
    internal static Point At(List<Piece> way, double along)
    {
        foreach (var p in way)
        {
            if (along <= p.Length) return p.At(along);
            along -= p.Length;
        }
        return way.Count > 0 ? way[^1].To : default;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_gone is null) return;
        var bead = _wide * Bead;
        var (way, back) = Path(RenderSize, bead + 0.5, _corners, _edge, _flush);
        if (way.Count == 0) return;
        _drawn = _share;
        double all = Length(way), at = back ? all * (1 - _share) : all * _share;
        dc.DrawGeometry(null, _left, Part(way, back ? 0 : at, back ? at : all));
        if (_share <= 0) return;
        dc.DrawGeometry(null, _gone, Part(way, back ? at : 0, back ? all : at));
        dc.DrawEllipse(_bead, null, At(way, at), bead, bead);
    }

    private static StreamGeometry Part(List<Piece> way, double from, double to)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(At(way, from), false, false);
            foreach (var p in way)
            {
                var length = p.Length;
                if (to <= 0) break;
                if (from < length)
                {
                    var end = p.At(to);
                    if (p.Radius > 0) c.ArcTo(end, new Size(p.Radius, p.Radius), 0, false, SweepDirection.Clockwise, true, true);
                    else c.LineTo(end, true, true);
                }
                (from, to) = (Math.Max(0, from - length), to - length);
            }
        }
        g.Freeze();
        return g;
    }
}
