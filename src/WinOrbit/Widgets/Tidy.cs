namespace WinOrbit.Widgets;

/// <summary>
/// "Tidy up": the widgets down each side of a screen become neat columns. The outermost edges of the widgets on a
/// side are its borders; everything in the column is stretched to them, widgets next to each other share the width,
/// the gaps are even, and columns that nearly begin or end on one line do. Widgets in the middle keep their size.
/// </summary>
internal static class Tidy
{
    /// <summary>One widget, in the screen's own units (not pixels), measured from its top-left corner.</summary>
    internal readonly record struct Piece(string Id, double X, double Y, double W, double H, double MinW = 0, double MinH = 0)
    {
        internal double Right => X + W;
        internal double Bottom => Y + H;
        internal double Middle => X + W / 2;
    }

    /// <summary>The part of the screen that widgets may use, without the taskbar.</summary>
    internal readonly record struct Room(double Left, double Top, double Right, double Bottom);

    /// <summary>Kept clear at the edge of the screen, and the least there is between two widgets when it gets tight.</summary>
    internal const double Edge = 4, Tightest = 6;
    /// <summary>Column tops closer than this become one line; a column shorter by less than this share of its height is stretched to the longest.</summary>
    private const double SameTop = 48, SameBottom = 0.15;

    /// <summary>The widgets tidied up. No widget ends up over one it was clear of, and doing it again changes nothing more (unless some lie on top of each other).</summary>
    internal static List<Piece> Up(IReadOnlyList<Piece> pieces, Room room, double gap)
    {
        // One that is off this screen (its own was unplugged, or the resolution changed) counts from where it can be seen.
        List<Piece> now = [.. pieces.Select(p => p with { X = Math.Max(room.Left, Math.Min(p.X, room.Right - p.W)), Y = Math.Max(room.Top, Math.Min(p.Y, room.Bottom - p.H)) })];
        for (var i = 0; i < 6; i++)   // the second or third time round finds nothing more to do
        {
            var next = Once(now, room, gap);
            if (next.SequenceEqual(now)) break;
            now = next;
        }
        return now;
    }

    private static List<Piece> Once(List<Piece> pieces, Room room, double gap)
    {
        var third = (room.Right - room.Left) / 3;
        var middle = pieces.Where(p => p.Middle >= room.Left + third && p.Middle <= room.Right - third).ToList();
        var left = Groups(p => p.Middle < room.Left + third);
        var right = Groups(p => p.Middle > room.Right - third);

        // A widget nearer the middle that stands within a column's borders belongs to it, like the inner one of a pair.
        List<List<Piece>> Groups(Func<Piece, bool> here)
        {
            var mine = pieces.Where(here).ToList();
            while (true)
            {
                var groups = Together(mine, SideBySide);
                var inside = middle.Where(m => groups.Any(g => m.X >= g.Min(p => p.X) - Edge && m.Right <= g.Max(p => p.Right) + Edge)).ToList();
                if (inside.Count == 0) return groups;
                mine.AddRange(inside);
                middle.RemoveAll(inside.Contains);
            }
        }
        List<Column> Side(List<List<Piece>> groups, bool onTheRight)
        {
            var side = groups.Select(g => new Column(g, onTheRight, room, gap)).OrderBy(c => onTheRight ? -c.Right : c.Left).ToList();
            for (var i = 1; i < side.Count; i++) side[i].Follow(side[i - 1]);
            return side;
        }
        List<Column> columns = [.. Side(left, false), .. Side(right, true)];
        if (columns.Count > 0)
        {
            foreach (var c in columns) c.Fit(room);
            var top = columns.Min(c => c.Top);
            foreach (var c in columns.Where(c => c.Top - top < SameTop)) c.Top = top;
            var bottom = columns.Max(c => c.Bottom);
            foreach (var c in columns.Where(c => bottom - c.Bottom < SameBottom * (c.Bottom - c.Top))) c.ReachDown(bottom);
        }

        // In the middle only the line down the centre is put right.
        var centre = (room.Left + room.Right) / 2;
        var centred = middle.Select(p => Math.Abs(p.Middle - centre) <= 24 ? p with { X = Math.Round(centre - p.W / 2) } : p).ToList();

        // Whatever would push a widget over one it was clear of stays as it was.
        List<(List<Piece> Was, List<Piece> Now)> parts = [.. columns.Select(c => (c.Pieces, c.Place(centred).ToList())), (middle, centred)];
        while (true)
        {
            var all = parts.SelectMany((p, i) => p.Now.Select(piece => (Piece: piece, Was: p.Was.Find(o => o.Id == piece.Id), Part: i))).ToList();
            var clash = all.SelectMany((x, i) => all.Skip(i + 1).Where(y => Covers(x.Piece, y.Piece) && !Covers(x.Was, y.Was)).SelectMany(y => new[] { x.Part, y.Part }))
                .Where(i => !ReferenceEquals(parts[i].Now, parts[i].Was)).ToHashSet();
            if (clash.Count == 0) break;
            foreach (var i in clash) parts[i] = (parts[i].Was, parts[i].Was);
        }
        var placed = parts.SelectMany(p => p.Now).ToList();
        return [.. pieces.Select(p => placed.Find(o => o.Id == p.Id))];
    }

    private static bool Covers(Piece a, Piece b) => Shared(a.X, a.Right, b.X, b.Right) > 0.5 && Shared(a.Y, a.Bottom, b.Y, b.Bottom) > 0.5;

    /// <summary>Whether two widgets stand in one column: more than a quarter of the narrower one is above or below the other.</summary>
    private static bool SideBySide(Piece a, Piece b) => Shared(a.X, a.Right, b.X, b.Right) > 0.25 * Math.Min(a.W, b.W);
    /// <summary>Whether two widgets stand in one row: next to each other, and more than half as high as the lower one.</summary>
    private static bool InARow(Piece a, Piece b) => !SideBySide(a, b) && Shared(a.Y, a.Bottom, b.Y, b.Bottom) > 0.5 * Math.Min(a.H, b.H);
    private static double Shared(double a1, double a2, double b1, double b2) => Math.Min(a2, b2) - Math.Max(a1, b1);

    /// <summary>Splits the widgets into groups in which each is linked with another one.</summary>
    private static List<List<Piece>> Together(IEnumerable<Piece> pieces, Func<Piece, Piece, bool> linked)
    {
        var groups = new List<List<Piece>>();
        foreach (var p in pieces)
        {
            var mine = groups.Where(g => g.Any(o => linked(o, p))).ToList();
            groups.RemoveAll(mine.Contains);
            groups.Add([.. mine.SelectMany(g => g), p]);
        }
        return groups;
    }

    /// <summary>Shares out <paramref name="total"/> by <paramref name="wanted"/>, in whole units, with nobody below their least.</summary>
    internal static double[] Share(double total, IReadOnlyList<double> wanted, IReadOnlyList<double> least)
    {
        var n = wanted.Count;
        var got = new double[n];
        var held = new bool[n];
        while (true)
        {
            var free = total - Enumerable.Range(0, n).Where(i => held[i]).Sum(i => least[i]);
            var sum = Enumerable.Range(0, n).Where(i => !held[i]).Sum(i => wanted[i]);
            var again = false;
            for (var i = 0; i < n; i++)
            {
                got[i] = held[i] ? least[i] : free * wanted[i] / Math.Max(1, sum);
                if (held[i] || got[i] >= least[i]) continue;
                held[i] = again = true;
            }
            if (!again) break;
        }
        // Whole units, and the last one takes what rounding left over, so the far edge is exact.
        for (var i = 0; i < n; i++) got[i] = Math.Round(got[i]);
        if (n > 0 && !held[n - 1]) got[n - 1] += total - got.Sum();
        return got;
    }

    private sealed class Column
    {
        /// <summary>The rows from the top; each is a set of lanes next to each other, and a lane is widgets below each other.</summary>
        private readonly List<List<List<Piece>>> _rows;
        private readonly double[] _heights, _least;
        internal readonly List<Piece> Pieces;
        private readonly bool _onTheRight;
        private readonly double _needs;
        private double _gap;

        internal double Left, Right;
        internal double Top;
        internal double Bottom => Top + _heights.Sum() + _gap * (_heights.Length - 1);

        internal Column(List<Piece> pieces, bool onTheRight, Room room, double gap)
        {
            Pieces = pieces;
            _gap = gap;
            _onTheRight = onTheRight;
            _rows = Together(pieces, InARow).OrderBy(r => r.Min(p => p.Y))
                .Select(r => Together(r, SideBySide).OrderBy(l => l.Min(p => p.X)).Select(l => l.OrderBy(p => p.Y).ToList()).ToList()).ToList();
            _heights = new double[_rows.Count];
            _least = new double[_rows.Count];
            Measure();
            Top = Math.Round(pieces.Min(p => p.Y));

            Left = Math.Round(Math.Max(room.Left + Edge, pieces.Min(p => p.X)));
            Right = Math.Round(Math.Min(room.Right - Edge, pieces.Max(p => p.Right)));
            _needs = _rows.Max(Needs);
            Widen();
        }

        private double Needs(List<List<Piece>> row) => row.Sum(l => l.Max(p => p.MinW)) + _gap * (row.Count - 1);

        /// <summary>How high every row is with the gap there is now, which also lies between widgets below each other in one row.</summary>
        private void Measure()
        {
            double High(List<Piece> lane, Func<Piece, double> of) => lane.Sum(of) + _gap * (lane.Count - 1);
            for (var i = 0; i < _rows.Count; i++)
                (_heights[i], _least[i]) = (Math.Round(_rows[i].Max(l => High(l, p => p.H))), _rows[i].Max(l => High(l, p => p.MinH)));
        }

        /// <summary>Widgets next to each other may need more than the column has: it then grows away from the edge of the screen.</summary>
        private void Widen()
        {
            if (_onTheRight) Left = Math.Min(Left, Right - _needs); else Right = Math.Max(Right, Left + _needs);
        }

        /// <summary>Stands next to the column nearer the edge of the screen: with the usual gap if they were close, and never over it.</summary>
        internal void Follow(Column outer)
        {
            if ((_onTheRight ? outer.Left - Right : Left - outer.Right) > 3 * _gap) return;
            if (_onTheRight) Right = outer.Left - _gap; else Left = outer.Right + _gap;
            Widen();
        }

        /// <summary>Keeps the column on the screen: up a little, then closer together, then lower widgets.</summary>
        internal void Fit(Room room)
        {
            double top = room.Top + Edge, bottom = room.Bottom - Edge;
            Top = Math.Max(Top, top);
            if (Bottom <= bottom) return;
            Top = Math.Max(top, Top - (Bottom - bottom));
            if (Bottom <= bottom) return;
            if (_heights.Length > 1) _gap = Math.Max(Math.Min(_gap, Tightest), Math.Floor(_gap - (Bottom - bottom) / (_heights.Length - 1)));
            Measure();
            if (Bottom <= bottom) return;
            Share(Math.Max(_least.Sum(), _heights.Sum() - (Bottom - bottom)), _heights, _least).CopyTo(_heights, 0);
        }

        internal void ReachDown(double bottom) => Share(_heights.Sum() + bottom - Bottom, _heights, _least).CopyTo(_heights, 0);

        /// <summary>Where everything goes. A row stops short of a widget in the middle of the screen that stands beside it.</summary>
        internal IEnumerable<Piece> Place(List<Piece> middle)
        {
            var y = Top;
            for (var i = 0; i < _rows.Count; i++)
            {
                var lanes = _rows[i];
                var wide = lanes.Select(l => l.Max(p => p.W)).ToArray();
                if (wide.Max() <= wide.Min() * 1.25) Array.Fill(wide, 1);   // nearly the same: the same
                double from = Left, to = Right;
                foreach (var m in middle.Where(m => Shared(m.Y, m.Bottom, y, y + _heights[i]) > 0.5))
                {
                    if (_onTheRight && to - m.Right - _gap >= Needs(lanes)) from = Math.Max(from, m.Right + _gap);
                    if (!_onTheRight && m.X - _gap - from >= Needs(lanes)) to = Math.Min(to, m.X - _gap);
                }
                var widths = Share(to - from - _gap * (lanes.Count - 1), wide, lanes.Select(l => l.Max(p => p.MinW)).ToArray());
                var x = from;
                for (var j = 0; j < lanes.Count; j++)
                {
                    var lane = lanes[j];
                    var heights = Share(_heights[i] - _gap * (lane.Count - 1), lane.Select(p => p.H).ToArray(), lane.Select(p => p.MinH).ToArray());
                    var at = y;
                    for (var k = 0; k < lane.Count; k++)
                    {
                        yield return lane[k] with { X = x, Y = at, W = widths[j], H = heights[k] };
                        at += heights[k] + _gap;
                    }
                    x += widths[j] + _gap;
                }
                y += _heights[i] + _gap;
            }
        }
    }
}
