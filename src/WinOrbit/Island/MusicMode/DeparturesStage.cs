using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>One flap of the board: where it is, what it shows and when. A letter takes one column; a word whose letters join up stays whole.</summary>
internal readonly record struct Flap(int Row, int Column, int Span, string Text, double At, double End);

/// <summary>Sets lines on a station board. Pure functions, unit tested.</summary>
internal static class DepartureBoard
{
    internal const int Columns = 22, FewestRows = 2, MostRows = 6;

    /// <summary>Whether the letters of a text can stand apart. Arabic, Hindi, Thai and the like can't.</summary>
    internal static bool Apart(string text)
    {
        foreach (var c in text) if (c is >= '\u0590' and < '\u1100' or >= '\u1780' and < '\u1800' or >= '\uFB1D' and <= '\uFEFC') return false;
        return true;
    }

    /// <summary>A line on as many rows as it needs, each centred. A word that is wider than the board goes on in the next row.</summary>
    internal static (List<Flap> Flaps, int Rows) Set(IReadOnlyList<SungWord> words)
    {
        var rows = new List<List<(string Text, int Span, double At, double End, bool Space)>> { new() };
        var used = 0;
        var line = LyricTiming.Join(words.Select(w => w.Text));
        var joined = !Apart(line);
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i];
            var parts = joined ? [w.Text] : Letters(w.Text.ToUpperInvariant());
            var width = joined ? Math.Clamp((int)Math.Ceiling(w.Text.Length * 0.8) + 1, 2, Columns) : parts.Count;
            // Chinese and Japanese have no spaces between words.
            var space = used > 0 && LyricTiming.Join([words[i - 1].Text, w.Text]).Length > words[i - 1].Text.Length + w.Text.Length;
            if (used > 0 && used + (space ? 1 : 0) + Math.Min(width, Columns) > Columns) { rows.Add(new()); used = 0; space = false; }
            if (space) { rows[^1].Add(("", 1, w.At, w.End, true)); used++; }
            for (var k = 0; k < parts.Count; k++)
            {
                var span = joined ? width : 1;
                if (used + span > Columns) { rows.Add(new()); used = 0; }
                rows[^1].Add((parts[k], span, w.At + Math.Min(k * 0.02, (w.End - w.At) * 0.5), w.End, string.IsNullOrWhiteSpace(parts[k])));
                used += span;
            }
        }
        var rtl = LyricStage.RightToLeft(line);
        var flaps = new List<Flap>();
        for (var r = 0; r < rows.Count; r++)
        {
            var width = rows[r].Sum(c => c.Span);
            var column = (Columns - width) / 2;
            foreach (var c in rows[r])
            {
                if (!c.Space) flaps.Add(new(r, rtl ? Columns - column - c.Span : column, c.Span, c.Text, c.At, c.End));
                column += c.Span;
            }
        }
        return (flaps, rows.Count);
    }

    private static List<string> Letters(string text)
    {
        var letters = new List<string>();
        for (var e = StringInfo.GetTextElementEnumerator(text); e.MoveNext();) letters.Add(e.GetTextElement());
        return letters;
    }

    /// <summary>What is on the board and from when. A long pause clears it.</summary>
    internal static (List<(double From, List<Flap> Flaps)> Pages, int Rows) Pages(IReadOnlyList<SungLine> lines)
    {
        var set = lines.Select(l => Set(l.Words)).ToList();
        var rows = Math.Clamp(set.Count == 0 ? 0 : set.Max(s => s.Rows), FewestRows, MostRows);
        var pages = new List<(double, List<Flap>)>();
        for (var i = 0; i < lines.Count; i++)
        {
            var down = Math.Max(0, (rows - set[i].Rows) / 2);
            pages.Add((SceneTiming.Comes(lines, i), set[i].Flaps.Where(f => f.Row + down < rows).Select(f => f with { Row = f.Row + down }).ToList()));
            if (i + 1 == lines.Count || LyricTiming.Pause(lines, i) is not null) pages.Add((SceneTiming.Turn(lines, i), []));
        }
        return (pages, rows);
    }
}

/// <summary>
/// Departures: a station board. The letters of a word rattle through a few others and fall into place as it is sung, and
/// the word being sung is lit in the cover's colour.
/// </summary>
internal sealed class DeparturesStage : LyricStage
{
    private const double Flip = 0.07, Clear = 0.13;
    private const int Rattles = 2;
    private const string Alphabet = "ABCDEFGHIJKLMNOPRSTUVWY";
    private static readonly FontFamily Face = new("Bahnschrift, Segoe UI");

    private List<(double From, List<Flap> Flaps)> _pages = [];
    private int _rows = DepartureBoard.FewestRows, _page = -2;
    private readonly DrawingVisual _back = new();
    private readonly ContainerVisual _flaps = new();
    private readonly Dictionary<(int Row, int Column, int Span), Tile> _tiles = new();
    private readonly Dictionary<(string, int), StageWord> _letters = new();
    private double _wide, _tall, _left, _top, _gap;
    private Brush _lit = White, _rest = White, _upper = White, _lower = White, _seam = White;

    protected override void Load() => (_pages, _rows) = DepartureBoard.Pages(LyricTiming.Maps(Lines));

    internal override void Relayout()
    {
        Visuals.Clear();
        _tiles.Clear();
        _letters.Clear();
        _flaps.Children.Clear();
        _page = -2;
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var pitch = Math.Min(ActualWidth * 0.86 / DepartureBoard.Columns, ActualHeight * 0.56 / _rows / 1.5);
        _gap = pitch * 0.09;
        (_wide, _tall) = (pitch - _gap, pitch * 1.42);
        _left = (ActualWidth - pitch * DepartureBoard.Columns + _gap) / 2;
        _top = ActualHeight * 0.52 - (_rows * (_tall + _gap) - _gap) / 2;
        _lit = new SolidColorBrush(SceneStage.Ink(Accent)).Frozen();
        _rest = new SolidColorBrush(Color.FromRgb(0xCF, 0xCF, 0xD6)).Frozen();
        _upper = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2B)).Frozen();
        _lower = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x21)).Frozen();
        _seam = new SolidColorBrush(Color.FromRgb(0x0A, 0x0A, 0x0C)).Frozen();
        using (var dc = _back.RenderOpen())
        {
            var frame = new Rect(_left, _top, pitch * DepartureBoard.Columns - _gap, _rows * (_tall + _gap) - _gap);
            frame.Inflate(pitch * 0.42, pitch * 0.42);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xD8, 0x0C, 0x0C, 0x0E)).Frozen(), new Pen(new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)).Frozen(), 1).Frozen(), frame, pitch * 0.45, pitch * 0.45);
            for (var r = 0; r < _rows; r++)
                for (var c = 0; c < DepartureBoard.Columns; c++) { Half(dc, "", 1, true, false, Place(r, c, 1)); Half(dc, "", 1, false, false, Place(r, c, 1)); }
        }
        Visuals.Add(_back);
        Visuals.Add(_flaps);
    }

    private Rect Place(int row, int column, int span) => new(_left + column * (_wide + _gap), _top + row * (_tall + _gap), span * (_wide + _gap) - _gap, _tall);

    /// <summary>Draws the upper or lower half of a flap.</summary>
    private void Half(DrawingContext dc, string text, int span, bool upper, bool lit, Rect box)
    {
        var half = new Rect(box.X, upper ? box.Y : box.Y + box.Height / 2, box.Width, box.Height / 2);
        dc.PushClip(new RectangleGeometry(half).Frozen());
        dc.DrawRoundedRectangle(upper ? _upper : _lower, null, box, _wide * 0.12, _wide * 0.12);
        if (text.Length > 0)
        {
            if (!_letters.TryGetValue((text, span), out var word))
            {
                var size = _tall * 0.9;
                word = new StageWord(text, Face, FontWeights.SemiBold, size, Dpi, 0);
                var room = box.Width * (span == 1 ? 0.92 : 0.9);
                if (word.Width > room) word = new StageWord(text, Face, FontWeights.SemiBold, BigWordStage.Fit(word.Width, size, room), Dpi, 0);
                _letters[(text, span)] = word;
            }
            dc.PushTransform(new TranslateTransform(box.X + box.Width / 2, box.Y + box.Height / 2).Frozen());
            word.Draw(dc, lit ? _lit : _rest);
            dc.Pop();
        }
        dc.DrawRectangle(_seam, null, new Rect(box.X, box.Y + box.Height / 2 - _tall * 0.012, box.Width, _tall * 0.024));
        dc.Pop();
    }

    protected override void Draw(double at)
    {
        var page = -1;
        for (var i = Math.Max(0, _page); i < _pages.Count && _pages[i].From <= at; i++) page = i;
        if (page < 0) for (var i = 0; i < _pages.Count && _pages[i].From <= at; i++) page = i;   // jumped back
        if (page != _page)
        {
            _page = page;
            foreach (var t in _tiles.Values) (t.Was, t.Next) = (null, null);
            if (page > 0) foreach (var f in _pages[page - 1].Flaps) At(f).Was = f;
            if (page >= 0) foreach (var f in _pages[page].Flaps) At(f).Next = f;
            List<(int, int, int)>? idle = null;
            foreach (var (key, t) in _tiles) if (t.Was is null && t.Next is null) (idle ??= new()).Add(key);
            if (idle is not null) foreach (var key in idle) { _flaps.Children.Remove(_tiles[key].Root); _tiles.Remove(key); }
        }
        if (page + 1 < _pages.Count) Phase(at, _pages[page + 1].From, 0);
        if (page < 0) return;
        var from = _pages[page].From;
        foreach (var t in _tiles.Values)
        {
            var was = t.Was?.Text ?? "";
            var cleared = Phase(at, from + t.Column * 0.008 + t.Row * 0.02, Clear);
            // Empty now: the board behind it shows. In joined scripts it may lie over a wider tile that has a word again.
            t.Root.Opacity = t.Next is null && cleared >= 1 ? 0 : 1;
            if (t.Next is { } next && Phase(at, next.At, 0) >= 1)
            {
                var rattles = next.Span == 1 && next.Text.Length == 1 && char.IsAsciiLetterOrDigit(next.Text[0]) ? Rattles : 0;
                var fall = Phase(at, next.At, (rattles + 1) * Flip) * (rattles + 1);
                var lit = Phase(at, next.End, 0) < 1;
                if (fall >= rattles + 1) { t.Show(this, "", next.Text, 1, lit); continue; }
                var step = (int)fall;
                t.Show(this, step == 0 ? cleared < 1 ? was : "" : Rattle(t, step), step == rattles ? next.Text : Rattle(t, step + 1), fall - step, lit);
            }
            else t.Show(this, was, "", cleared, false);
        }
    }

    private static string Rattle(Tile t, int step) => Alphabet[(t.Row * 7 + t.Column * 5 + step * 11) % Alphabet.Length].ToString();

    private Tile At(Flap f)
    {
        var key = (f.Row, f.Column, f.Span);
        if (_tiles.TryGetValue(key, out var tile)) return tile;
        _tiles[key] = tile = new Tile(Place(f.Row, f.Column, f.Span), f.Row, f.Column, f.Span);
        _flaps.Children.Add(tile.Root);
        return tile;
    }

    /// <summary>
    /// One flap turning from a text to the next: the old upper half falls, showing the new one behind it, and lands as the
    /// new lower half.
    /// </summary>
    private sealed class Tile
    {
        internal readonly ContainerVisual Root = new();
        internal readonly int Row, Column;
        internal Flap? Was, Next;
        private readonly int _span;
        private readonly Rect _box;
        private readonly DrawingVisual _behind = new(), _falling = new(), _landing = new();
        private readonly ScaleTransform _fall, _land;
        private (string From, string To, bool Lit)? _drawn;

        internal Tile(Rect box, int row, int column, int span)
        {
            (_box, Row, Column, _span) = (box, row, column, span);
            var hinge = box.Y + box.Height / 2;
            _falling.Transform = _fall = new ScaleTransform(1, 1, 0, hinge);
            _landing.Transform = _land = new ScaleTransform(1, 0, 0, hinge);
            foreach (var v in new[] { _behind, _falling, _landing }) Root.Children.Add(v);
        }

        internal void Show(DeparturesStage stage, string from, string to, double k, bool lit)
        {
            if (from == to) k = 1;
            if (k >= 1) from = to;
            if (_drawn != (from, to, lit))
            {
                _drawn = (from, to, lit);
                using (var dc = _behind.RenderOpen()) { stage.Half(dc, to, _span, true, lit, _box); stage.Half(dc, from, _span, false, lit, _box); }
                using (var dc = _falling.RenderOpen()) stage.Half(dc, from, _span, true, lit, _box);
                using (var dc = _landing.RenderOpen()) stage.Half(dc, to, _span, false, lit, _box);
            }
            _fall.ScaleY = Math.Max(0, 1 - 2 * k);
            _land.ScaleY = Math.Clamp(2 * k - 1, 0, 1);
        }
    }
}
