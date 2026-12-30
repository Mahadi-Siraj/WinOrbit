using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>The three shapes a control comes in: a dot, a pill, a block. The two sliders are three lengths instead.</summary>
internal enum ControlSize { Small, Medium, Large }

/// <summary>One control on the grid: its top left unit and how big it is.</summary>
internal readonly record struct Placed(string Id, ControlSize Size, int Row, int Column)
{
    internal bool IsSlider => Id is "brightness" or "volume";
    internal int Wide => (IsSlider, Size) switch { (true, ControlSize.Small) => 2, (true, ControlSize.Medium) => 3, (true, _) => 6, (_, ControlSize.Small) => 1, _ => 2 };
    internal int Tall => !IsSlider && Size == ControlSize.Large ? 2 : 1;
    internal int Units => Wide * Tall;

    internal bool Hits(Placed other) =>
        Row < other.Row + other.Tall && other.Row < Row + Tall && Column < other.Column + other.Wide && other.Column < Column + Wide;

    internal int Away(Placed from) => (Row - from.Row) * (Row - from.Row) + (Column - from.Column) * (Column - from.Column);
}

/// <summary>
/// What the Control Centre holds and where. Every change is worked out here, on the numbers alone: whatever is moved or
/// resized stands exactly where it was put, one of the same shape that it covers takes the place it left, anything else it
/// covers goes to the nearest place that is free, and nothing more stirs. A change there is no room for gives null, and everything stays as it was.
/// </summary>
internal static class ControlLayout
{
    internal const int Columns = 6, Rows = 4;

    /// <summary>Everything there is to pick from.</summary>
    internal static readonly (string Id, string Glyph, string Name)[] All =
    [
        ("wifi", LineIcons.WiFi, Lang.T("Wi-Fi")), ("bt", LineIcons.Bluetooth, Lang.T("Bluetooth")), ("airplane", LineIcons.Airplane, Lang.T("Airplane")), ("dnd", LineIcons.Moon, Lang.T("Don't disturb")),
        ("media", Glyph.Music, Lang.T("Media")), ("brightness", Glyph.Brightness, Lang.T("Brightness")), ("volume", Glyph.Volume, Lang.T("Volume")),
        ("night", LineIcons.Sunset, Lang.T("Night light")), ("dark", LineIcons.Contrast, Lang.T("Dark mode")), ("saver", LineIcons.Leaf, Lang.T("Energy saver")), ("power", LineIcons.Bolt, Lang.T("Power mode")),
        ("mic", LineIcons.Mic, Lang.T("Microphone")), ("awake", LineIcons.Cup, Lang.T("Keep awake")), ("focus", LineIcons.Target, Lang.T("Focus")), ("widgets", LineIcons.Grid, Lang.T("Widgets")),
        ("timer", LineIcons.Clock, Lang.T("Timer")), ("photo", LineIcons.Frame, Lang.T("Screenshot")), ("lock", LineIcons.Lock, Lang.T("Lock")), ("screenoff", LineIcons.Screen, Lang.T("Screen off")),
        ("music", LineIcons.Note, Lang.T("Music Mode")), ("skylight", LineIcons.Star, Lang.T("Skylight")), ("dashboard", LineIcons.Grid, Lang.T("Dashboard")), ("profile", LineIcons.Layers, Lang.T("Profile")),
    ];

    /// <summary>What was always there; the switches after these are the ones you could choose before 3.2.</summary>
    private const int Fixed = 7;

    internal static (string Id, string Glyph, string Name) Of(string id) => All.First(c => c.Id == id);

    /// <summary>
    /// The saved layout. Anything this version doesn't know is left out, and anything that no longer fits where it was
    /// (a file edited by hand) goes to the nearest free place, smaller if need be. Nothing saved means the usual layout.
    /// </summary>
    internal static List<Placed> Read(IEnumerable<ControlPlace?>? saved, IEnumerable<string?>? chosenBefore = null)
    {
        List<Placed> all = [];
        foreach (var p in saved ?? [])
        {
            if (p is null || all.Any(a => a.Id == p.Id) || All.All(c => c.Id != p.Id)) continue;
            var size = Enum.TryParse<ControlSize>(p.Size, true, out var s) && Enum.IsDefined(s) ? s : ControlSize.Small;
            for (; size >= ControlSize.Small; size--)
                if (Nearest(all, Inside(new(p.Id, size, p.Row, p.Column))) is { } place) { all.Add(place); break; }
        }
        return all.Count > 0 ? all : Usual(chosenBefore);
    }

    internal static List<ControlPlace> Save(IEnumerable<Placed> layout) =>
        [.. layout.Select(p => new ControlPlace { Id = p.Id, Size = p.Size.ToString(), Row = p.Row, Column = p.Column })];

    /// <summary>
    /// The layout to begin with: Wi-Fi and Bluetooth as pills, the song a block, each slider half the width, and eight
    /// switches (or the ones chosen in an older version). Where there are fewer than fit, the first of them are pills,
    /// so no row has a hole.
    /// </summary>
    internal static List<Placed> Usual(IEnumerable<string?>? chosenBefore = null)
    {
        var tiles = (chosenBefore ?? []).Where(id => All.Skip(Fixed).Any(c => c.Id == id)).Select(id => id!).Distinct().Take(8).ToList();
        if (tiles.Count == 0) tiles = [.. All.Skip(Fixed).Take(8).Select(c => c.Id)];
        var beside = tiles.Count switch { <= 2 => tiles.Count, 3 => 0, 4 => 1, _ => 2 };
        List<Placed> all =
        [
            new("wifi", ControlSize.Medium, 0, 0), new("bt", ControlSize.Medium, 1, 0), new("media", ControlSize.Large, 0, 2),
            new("brightness", ControlSize.Medium, 2, 0), new("volume", ControlSize.Medium, 2, 3),
        ];
        Fill(["dnd", "airplane", .. tiles.Take(beside)], row: 0, column: 4, across: 2, units: 4);
        Fill([.. tiles.Skip(beside)], row: 3, column: 0, across: Columns, units: Columns);
        return all;

        void Fill(List<string> ids, int row, int column, int across, int units)
        {
            var at = 0;
            for (var i = 0; i < ids.Count; i++)
            {
                var pill = i < units - ids.Count;
                all.Add(new(ids[i], pill ? ControlSize.Medium : ControlSize.Small, row + at / across, column + at % across));
                at += pill ? 2 : 1;
            }
        }
    }

    /// <summary>How many rows to draw: an empty last row gives its room to the others.</summary>
    internal static int RowsUsed(IEnumerable<Placed> layout) => Math.Max(3, layout.Max(p => p.Row + p.Tall));

    internal static List<Placed>? Move(IReadOnlyList<Placed> layout, string id, int row, int column) =>
        Settle(layout, Inside(layout.First(p => p.Id == id) with { Row = row, Column = column }));

    /// <summary>It grows or shrinks from its top left corner; at the edge, or with something as big in the way, from the nearest place that works.</summary>
    internal static List<Placed>? Resize(IReadOnlyList<Placed> layout, string id, ControlSize size)
    {
        var now = layout.First(p => p.Id == id);
        var asked = Inside(now with { Size = size });
        return Room(layout, id) < asked.Units ? null : Everywhere(asked).Select(p => Settle(layout, p)).FirstOrDefault(l => l is not null);
    }

    /// <summary>The last one stays: an empty layout would bring the usual one back.</summary>
    internal static List<Placed>? Remove(IReadOnlyList<Placed> layout, string id) => layout.Count <= 1 ? null : [.. layout.Where(p => p.Id != id)];

    /// <summary>The one to go on from when this one was taken out: the next in reading order, or else the last.</summary>
    internal static string Next(IReadOnlyList<Placed> layout, Placed gone)
    {
        var read = layout.OrderBy(p => p.Row).ThenBy(p => p.Column).ToList();
        return (read.Find(p => (p.Row, p.Column).CompareTo((gone.Row, gone.Column)) > 0) is { Id: not null } after ? after : read[^1]).Id;
    }

    /// <summary>Puts a new one in the first free place, or in <paramref name="at"/>. When only loose units are left, the fewest others move together for it.</summary>
    internal static List<Placed>? Add(IReadOnlyList<Placed> layout, string id, (int Row, int Column)? at = null)
    {
        var (row, column) = at ?? (0, 0);
        var usual = new Placed(id, ControlSize.Small, 0, 0) is { IsSlider: true } || id == "media" ? ControlSize.Medium : ControlSize.Small;
        for (var size = usual; size >= ControlSize.Small; size--)
        {
            var place = new Placed(id, size, row, column);
            if (Room(layout, id) < place.Units) continue;
            if (at is null)
            {
                var free = Everywhere(place).Where(p => !layout.Any(p.Hits)).OrderBy(p => p.Row).ThenBy(p => p.Column).ToList();
                if (free.Count > 0) return [.. layout, free[0]];
            }
            else if (Nearest(layout, Inside(place)) is { } near) return [.. layout, near];
            var made = Everywhere(place).Select(p => Settle(layout, p)).Where(l => l is not null).MinBy(l => l!.Except(layout).Count());
            if (made is not null) return made;
        }
        return null;
    }

    /// <summary>The next size there is room for, after the largest the smallest again.</summary>
    internal static List<Placed>? NextSize(IReadOnlyList<Placed> layout, string id)
    {
        var size = (int)layout.First(p => p.Id == id).Size;
        return Resize(layout, id, (ControlSize)((size + 1) % 3)) ?? Resize(layout, id, (ControlSize)((size + 2) % 3));
    }

    internal static IEnumerable<(int Row, int Column)> Free(IReadOnlyList<Placed> layout) =>
        from row in Enumerable.Range(0, Rows) from column in Enumerable.Range(0, Columns)
        let unit = new Placed("", ControlSize.Small, row, column)
        where !layout.Any(unit.Hits) select (row, column);

    /// <summary>The size whose outline comes closest to one being pulled to this width and height.</summary>
    internal static ControlSize Pulled(string id, double width, double height, double unitWidth, double unitHeight) =>
        Enum.GetValues<ControlSize>().MinBy(s =>
        {
            var p = new Placed(id, s, 0, 0);
            return Math.Abs(ControlGrid.Span(p.Wide, unitWidth) - width) + Math.Abs(ControlGrid.Span(p.Tall, unitHeight) - height);
        });

    // Units free for this one: what is empty, and what it stands on itself.
    private static int Room(IReadOnlyList<Placed> layout, string id) => Rows * Columns - layout.Where(p => p.Id != id).Sum(p => p.Units);

    private static Placed Inside(Placed p) => p with { Row = Math.Clamp(p.Row, 0, Rows - p.Tall), Column = Math.Clamp(p.Column, 0, Columns - p.Wide) };

    /// <summary>Every place on the grid for something this big, the nearest to where it is first.</summary>
    private static IEnumerable<Placed> Everywhere(Placed p) =>
        (from row in Enumerable.Range(0, Rows - p.Tall + 1) from column in Enumerable.Range(0, Columns - p.Wide + 1)
         select p with { Row = row, Column = column }).OrderBy(there => there.Away(p));

    private static Placed? Nearest(IReadOnlyList<Placed> taken, Placed p) =>
        Everywhere(p).Where(there => !taken.Any(there.Hits)).Select(there => (Placed?)there).FirstOrDefault();

    /// <summary>
    /// <paramref name="put"/> stands where it is; whatever it covers finds a new place, the biggest first. One that
    /// finds no gap its size takes the place of smaller ones, which fit into the gaps that are left.
    /// </summary>
    private static List<Placed>? Settle(IReadOnlyList<Placed> layout, Placed put)
    {
        List<Placed> settled = [put], homeless = [];
        foreach (var p in layout)
            if (p.Id != put.Id) (p.Hits(put) ? homeless : settled).Add(p);
        // Two of the same shape change places.
        if (layout.Where(p => p.Id == put.Id).Select(p => (Placed?)p).FirstOrDefault() is { } left && !left.Hits(put)
            && homeless is [var one] && (one.Wide, one.Tall) == (left.Wide, left.Tall) && (one.Row, one.Column) == (put.Row, put.Column))
        {
            settled.Add(one with { Row = left.Row, Column = left.Column });
            homeless.Clear();
        }
        while (homeless.Count > 0)
        {
            var next = homeless.MaxBy(p => p.Units);
            homeless.Remove(next);
            (Placed Place, int Cost)? best = null;
            foreach (var there in Everywhere(next).Where(t => !t.Hits(put)))
            {
                var inTheWay = settled.Where(there.Hits).ToList();
                if (inTheWay.Any(p => p.Units >= next.Units)) continue;
                var cost = inTheWay.Sum(p => p.Units) * 100 + there.Away(next);
                if (best is null || cost < best.Value.Cost) best = (there, cost);
            }
            if (best is not { Place: var place }) return Pack(layout, put);
            homeless.AddRange(settled.Where(place.Hits));
            settled.RemoveAll(place.Hits);
            settled.Add(place);
        }
        return InOrder(layout, settled);
    }

    /// <summary>The last resort: everything else is laid out afresh round it, the biggest first.</summary>
    private static List<Placed>? Pack(IReadOnlyList<Placed> layout, Placed put)
    {
        List<Placed> packed = [put];
        foreach (var p in layout.Where(p => p.Id != put.Id).OrderByDescending(p => p.Units))
        {
            if (Nearest(packed, p) is not { } place) return null;
            packed.Add(place);
        }
        return InOrder(layout, packed);
    }

    // The list keeps its order, so two layouts are the same when nothing moved.
    private static List<Placed> InOrder(IReadOnlyList<Placed> before, List<Placed> after)
    {
        var order = before.Select((p, i) => (p.Id, i)).ToDictionary(p => p.Id, p => p.i);
        return [.. after.OrderBy(p => order.GetValueOrDefault(p.Id, int.MaxValue))];
    }
}
