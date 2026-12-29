using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Lines: the lyrics as a column that follows the song, words lighting up as they are sung. Click a line to jump
/// there, or scroll to read ahead. Lyrics without times are shown the same way and only scroll by hand.
/// </summary>
internal sealed class LinesStage : LyricStage
{
    private const double Size = 56, Rest = 0.72, Ahead = 0.52, Behind = 0.44, Middle = 0.56, Slide = 0.4, Early = 0.2;

    private sealed class Row
    {
        internal required string Text;
        internal string? Also;
        internal SungLine? Line;
        internal double Centre, Height, Width;
        internal ContainerVisual? Visual;
        internal ScaleTransform Scale = new(1, 1);
        internal TranslateTransform At = new();
        /// <summary>One brush for each word, whose opacity lights it.</summary>
        internal SolidColorBrush[]? Ink;
        /// <summary>The words sung again, with the moment each begins.</summary>
        internal readonly List<(double At, EchoRings Rings)> Echoes = new();
    }

    private List<Row> _rows = new();
    private IReadOnlyList<SungLine> _lines = [];
    private bool _timed, _laidOut;
    private int _hover = -1;
    private double _at;

    /// <summary>How far the user has scrolled from where the song is.</summary>
    private static readonly DependencyProperty ScrolledProperty = DependencyProperty.Register("Scrolled", typeof(double), typeof(LinesStage),
        new PropertyMetadata(0.0, (d, _) => ((LinesStage)d).Ask()));
    private readonly System.Windows.Threading.DispatcherTimer _back = new() { Interval = TimeSpan.FromSeconds(4.2) };

    /// <summary>A line was clicked: the moment it starts.</summary>
    internal event Action<double>? Picked;

    internal LinesStage()
    {
        _back.Tick += (_, _) => Return();
        Unloaded += (_, _) => _back.Stop();
    }

    protected override void Load()
    {
        _lines = Lines;
        _plain = null;
        _timed = true;
        _rows = Lines.Select(l => new Row { Text = l.Text, Also = l.Also, Line = l }).ToList();
        Reset();
    }

    private string? _plain;

    internal void ShowPlain(string text)
    {
        if (text == _plain) { Relayout(); return; }   // another look or setting: the reader keeps their place
        Show([]);
        _plain = text;
        _lines = [];
        _timed = false;
        _rows = text.Split('\n').Select(l => new Row { Text = l.Trim() }).ToList();
        Reset();
    }

    private void Reset() { _pressed = -1; Return(true); Relayout(); }

    internal override void Relayout()
    {
        Visuals.Clear();
        foreach (var r in _rows) { r.Visual = null; r.Ink = null; r.Echoes.Clear(); }
        _laidOut = false;
        _hover = -1;
        Cursor = null;
    }

    private double Letters => _timed ? Size * Unit : 30 * Unit;

    private FormattedText Format(string text, double size, Brush brush) => new(text, CultureInfo.CurrentUICulture,
        RightToLeft(text) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, new Typeface(Family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Math.Max(1, size), brush, Dpi)
    { MaxTextWidth = Math.Max(1, ActualWidth * 0.8), TextAlignment = TextAlignment.Center };

    /// <summary>Where to draw a text so that it is centred. WPF measures right-to-left texts from another edge, so those are looked at.</summary>
    private static double Left(FormattedText text)
    {
        if (text.FlowDirection == FlowDirection.LeftToRight) return -text.MaxTextWidth / 2;
        var ink = text.BuildGeometry(new Point())?.Bounds ?? Rect.Empty;
        return ink.IsEmpty ? 0 : -(ink.Left + ink.Width / 2);
    }

    private void Lay()
    {
        _laidOut = true;
        var y = 0.0;
        foreach (var r in _rows)
        {
            if (r.Text.Length == 0) { r.Height = Letters * 0.6; r.Width = 0; }
            else
            {
                var text = Format(r.Text, Letters, White);
                (r.Height, r.Width) = (text.Height, text.Width);
                if (r.Also is not null) { var also = Format(r.Also, Letters * 0.5, White); r.Height += also.Height; r.Width = Math.Max(r.Width, also.Width); }
            }
            var room = r.Height * (_timed ? 0.82 : 1);
            r.Centre = y + room / 2;
            y += room + (_timed ? 24 : 4) * Unit;
        }
    }

    private void Build(Row r)
    {
        var words = r.Line?.Words;
        var root = r.Visual = new DrawingVisual();
        root.Transform = new TransformGroup { Children = { r.Scale, r.At } };
        r.Ink = words?.Select(_ => new SolidColorBrush(Colors.White)).ToArray();
        var again = words is null || Lite || Still ? null : Island.Echoes.Count([.. words.Select(w => w.Text)]);
        using (var dc = ((DrawingVisual)root).RenderOpen())
        {
            var text = Format(r.Text, Letters, White);
            var corner = new Point(Left(text), -r.Height / 2);
            for (int i = 0, from = 0; words is not null && i < words.Count; i++)
            {
                var start = r.Text.IndexOf(words[i].Text, from, StringComparison.Ordinal);
                if (start < 0) continue;
                text.SetForegroundBrush(r.Ink![i], start, words[i].Text.Length);
                if (again is not null && again[i] > 0 && text.BuildHighlightGeometry(corner, start, words[i].Text.Length)?.Bounds is { IsEmpty: false } box)
                    Ring(r, root, words[i], box, again[i]);
                from = start + words[i].Text.Length;
            }
            dc.DrawText(text, corner);
            if (r.Also is not null)
            {
                var also = Format(r.Also, Letters * 0.5, White);
                dc.PushOpacity(0.7);
                dc.DrawText(also, new Point(Left(also), -r.Height / 2 + text.Height));
            }
        }
        Visuals.Add(root);
    }

    private void Ring(Row r, ContainerVisual root, SungWord word, Rect box, int count)
    {
        var set = Format(word.Text, Letters, White);
        var shape = set.BuildGeometry(new Point());
        if (shape is null || shape.Bounds.IsEmpty) return;
        // The letters' own height stays where the line has it; across, the word is centred in its place.
        double x = shape.Bounds.Left + shape.Bounds.Width / 2, y = set.Height / 2;
        shape.Transform = new TranslateTransform(-x, -y);
        var rings = new EchoRings(shape.Frozen(), box.Width, Letters, count, White, up: true);
        rings.Root.Transform = new TranslateTransform(box.Left + box.Width / 2, box.Top + box.Height / 2).Frozen();
        root.Children.Add(rings.Root);
        r.Echoes.Add((word.At, rings));
    }

    protected override void Draw(double at)
    {
        if (_rows.Count == 0) return;
        if (!_laidOut) Lay();
        _at = at;
        // A line starts sliding up just before it is sung.
        var now = _timed ? LyricTiming.LineAt(_lines, at + Early) : -1;
        var slide = now < 0 ? 1 : Out(Phase(at, _rows[now].Line!.At - Early, Slide));
        if (now + 1 < _lines.Count) Phase(at, _lines[now + 1].At - Early, 0);
        var top = Top(now, slide);
        for (var i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            var y = r.Centre + top;
            var near = Math.Min(y - ActualHeight * 0.26, ActualHeight * 0.86 - y) / (70 * Unit);   // fades out at both ends
            if (near <= -0.5 || r.Text.Length == 0)
            {
                if (r.Visual is not null) { Visuals.Remove(r.Visual); r.Visual = null; r.Ink = null; r.Echoes.Clear(); }
                continue;
            }
            if (r.Visual is null) Build(r);
            var lit = !_timed ? 1 : i == now ? slide : i == now - 1 ? 1 - slide : 0;
            var resting = !_timed ? 0.88 : i < now ? Behind : Ahead;
            if (i == _hover && _timed) resting = Math.Max(resting, 0.7);
            var ink = Mix(resting, 1, lit);
            r.Visual!.Opacity = ink * Math.Clamp(near, 0, 1);
            r.Scale.ScaleX = r.Scale.ScaleY = _timed ? Mix(Rest, 1, Still ? (lit >= 1 ? 1 : 0) : lit) : 1;
            r.At.X = ActualWidth / 2;
            r.At.Y = y;
            foreach (var (start, rings) in r.Echoes) Echo(rings, at, start);
            if (r.Ink is null) continue;
            var words = r.Line!.Words;
            for (var w = 0; w < words.Count; w++)
                r.Ink[w].Opacity = i == now ? Mix(Ahead / ink, 1, Phase(at, words[w].At, 0.16)) : 1;
        }
    }

    /// <summary>Where the column's top goes so the line being sung is at eye height.</summary>
    private double Top(int now, double slide)
    {
        var scrolled = (double)GetValue(ScrolledProperty);
        if (!_timed) return ActualHeight * 0.32 + scrolled;
        var from = _rows[Math.Max(0, now - 1)].Centre;
        return ActualHeight * Middle - Mix(from, _rows[Math.Max(0, now)].Centre, slide) + scrolled;
    }

    /// <summary>The line at a point. Beside its words is not on it, so there the window can still be dragged.</summary>
    private int RowAt(Point p)
    {
        if (!_timed || !_laidOut) return -1;
        var now = LyricTiming.LineAt(_lines, _at + Early);
        var top = Top(now, 1);
        return _rows.FindIndex(r => r.Visual is not null && Math.Abs(p.Y - top - r.Centre) < r.Height * 0.45 && Math.Abs(p.X - ActualWidth / 2) < r.Width / 2 + 24 * Unit);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Hover(RowAt(e.GetPosition(this)));
    }

    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Hover(-1); }

    private void Hover(int row)
    {
        if (row == _hover) return;
        _hover = row;
        Cursor = row >= 0 ? Cursors.Hand : null;
        Ask();
    }

    private int _pressed = -1;
    private Point _pressedAt;
    /// <summary>The button went down on a line, so this is a click on it and not a drag of the window.</summary>
    internal bool Pressing => _pressed >= 0;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _pressed = RowAt(_pressedAt = e.GetPosition(this));
        if (_pressed >= 0) CaptureMouse();   // so that letting go anywhere ends it
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _pressed = -1;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        var row = _pressed;
        _pressed = -1;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (row < 0 || row >= _lines.Count || (e.GetPosition(this) - _pressedAt).Length > 12) return;
        e.Handled = true;
        Return();
        Picked?.Invoke(_lines[row].At);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_rows.Count == 0 || !_laidOut) return;
        e.Handled = true;
        var scrolled = (Springs.TargetOf(this, ScrolledProperty) ?? (double)GetValue(ScrolledProperty)) + e.Delta * 0.6 * Unit;
        var centre = _timed ? _rows[Math.Max(0, LyricTiming.LineAt(_lines, _at + Early))].Centre : 0;
        Springs.To(this, ScrolledProperty, Math.Clamp(scrolled, centre - _rows[^1].Centre, centre), Math.Abs(e.Delta) < 120 ? 0.14 : 0.34, Springs.Smooth);
        _back.Stop();
        if (_timed) _back.Start();   // back to the song after a few quiet seconds
    }

    private void Return(bool now = false)
    {
        _back.Stop();
        if (now || Motion.Still) { Springs.Stop(this, ScrolledProperty); SetValue(ScrolledProperty, 0.0); }
        else Springs.To(this, ScrolledProperty, 0, 0.6, Springs.Smooth);
    }
}
