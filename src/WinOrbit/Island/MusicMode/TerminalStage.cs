using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Wallpaper;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Terminal: the song types itself into a log, letter by letter, each line with the moment it was sung. The last lines
/// stay above it, and a long pause shows a progress bar made of signs.
/// </summary>
internal sealed class TerminalStage : SceneStage
{
    private const double Size = 44, Row = 1.62, Scroll = 0.16;
    private const int Bar = 24;
    private static readonly double[] Dimmed = [1, 0.8, 0.64, 0.52, 0.42, 0];
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");

    private readonly DrawingVisual _cursor = new(), _bar = new();
    private readonly TranslateTransform _cursorAt = new();
    private int _bars = -1;

    protected override int Behind => 4;
    protected override double Over(int line) => line + Behind + 1 < Maps.Count ? Opens(line + Behind + 1) + Scroll : double.PositiveInfinity;
    protected override bool Counts => false;
    protected override Scene Make(int line) => new Entry(this, line);

    /// <summary>When a line's row opens at the bottom: a pause shows its progress bar there first.</summary>
    private double Opens(int line) => line > 0 && LyricTiming.Pause(Maps, line - 1) is { } pause ? pause.From : Comes(line);

    private const double Wide = 0.5859;   // Cascadia Mono's letters are all this wide
    /// <summary>The size of the letters: smaller in a narrow window, so that most lines keep it.</summary>
    private double Type => Math.Min(Size * Unit, ActualWidth * 0.84 / (7 + 34) / Wide);
    private double Letter => Type * Wide;
    private double Edge => ActualWidth * 0.08;
    private double Live => ActualHeight * 0.66;

    internal override void Relayout()
    {
        base.Relayout();
        _bars = -1;
        _cursor.Transform = _cursorAt;
        var size = Type;
        using (var dc = _cursor.RenderOpen()) dc.DrawRectangle(Paint(Ink(Accent), 0.9), null, new Rect(0, -size * 0.52, Math.Max(0, Letter * 0.9), size * 1.04));
        _bar.RenderOpen().Close();
        Visuals.Add(_bar);
        Visuals.Add(_cursor);
    }

    protected override void Draw(double at)
    {
        base.Draw(at);
        var now = LyricTiming.LineAt(Maps, at);
        if (now + 1 < Maps.Count && at >= Comes(now + 1)) now++;
        if (now < 0) { _cursor.Opacity = _bar.Opacity = 0; return; }
        var pause = LyricTiming.Pause(Maps, now);
        double x;
        var typing = false;
        if (pause is { } p && at >= p.From)
        {
            var step = (p.Next - p.From) / Bar;
            var done = Math.Clamp((int)((at - p.From) / step), 0, Bar);
            Phase(at, p.From + (done + 1) * step, 0);
            if (_bars != done)
            {
                _bars = done;
                using var dc = _bar.RenderOpen();
                Text(dc, new StageWord($"[{new string('#', done)}{new string('-', Bar - done)}]", Mono, FontWeights.Normal, Type, Dpi, 0), Edge, Live, Paint(Ink(Accent), 0.85));
            }
            _bar.Opacity = 1;
            x = Edge + (Bar + 3) * Letter;
        }
        else
        {
            _bar.Opacity = 0;
            (x, typing) = Shown.TryGetValue(now, out var scene) ? ((Entry)scene).Cursor(at) : (Edge, false);
        }
        _cursorAt.X = x;
        _cursorAt.Y = Live;
        // It blinks once a second while nothing is typed.
        var beat = Math.Floor(at * 2);
        if (!Still && !typing) Phase(at, (beat + 1) / 2, 0);
        _cursor.Opacity = Still || typing || beat % 2 == 0 ? 1 : 0;
    }

    /// <summary>How many of a word's letters are there: they come quickly, one after another.</summary>
    internal static int Typed(int letters, double since, double sung)
    {
        if (since < 0) return 0;
        var whole = Math.Clamp(sung * 0.6, 0.05, 0.4);
        return Math.Min(letters, 1 + (int)(since / whole * letters));
    }

    internal static string Stamp(double at) => $"{(int)at / 60:00}:{(int)at % 60:00}".ToString(CultureInfo.InvariantCulture);

    /// <summary>Draws a text from its left edge.</summary>
    private static void Text(DrawingContext dc, StageWord word, double x, double y, Brush ink)
    {
        dc.PushTransform(new TranslateTransform(x + word.Width / 2, y).Frozen());
        word.Draw(dc, ink);
        dc.Pop();
    }

    private sealed class Entry : Scene
    {
        private readonly TerminalStage _stage;
        private readonly int _index;
        private readonly SungLine _line;
        /// <summary>Where each word starts and ends along the line.</summary>
        private readonly (double From, double To, int Letters)[] _words;
        private readonly RectangleGeometry _typed = new();
        private readonly TranslateTransform _at = new();
        private readonly Visual? _glow;
        private readonly double _start, _width, _size;
        private readonly bool _rtl;

        internal Entry(TerminalStage stage, int index)
        {
            (_stage, _index, _line) = (stage, index, stage.Maps[index]);
            double dpi = stage.Dpi, size = stage.Type, letter = stage.Letter;
            _rtl = RightToLeft(_line.Text);
            StageWord Set(string text, double at) => new(text, Mono, FontWeights.Normal, at, dpi, 0);
            _start = stage.Edge + letter * 7;
            var room = stage.ActualWidth - stage.Edge - _start;
            var text = _line.Text;
            var whole = Set(text, size);
            if (whole.Width > room) { size *= room / whole.Width; whole = Set(text, size); }
            (_width, _size) = (whole.Width, size);

            _words = new (double, double, int)[_line.Words.Count];
            double from = 0;
            for (var i = 0; i < _words.Length; i++)
            {
                var to = i == _words.Length - 1 ? _width : Math.Min(_width, Set(LyricTiming.Join(_line.Words.Take(i + 1).Select(w => w.Text)), size).Width);
                _words[i] = (from, to, _line.Words[i].Text.Length + (i > 0 ? 1 : 0));
                from = to;
            }

            var ink = Ink(stage.Accent);
            var time = new DrawingVisual();
            using (var dc = time.RenderOpen()) Text(dc, Set(Stamp(_line.At), stage.Type), stage.Edge, 0, Paint(Colors.White, 0.6));
            var typed = new ContainerVisual { Clip = _typed, Transform = new TranslateTransform(_start + _width / 2, 0).Frozen() };
            if (!stage.Lite) typed.Children.Add(_glow = Halo(whole, ink, size * 0.5, 0.6, dpi));
            var letters = new DrawingVisual();
            using (var dc = letters.RenderOpen()) whole.Draw(dc, Paint(ColorMath.Lerp(ink, Colors.White, 0.25)));
            typed.Children.Add(letters);
            Root.Children.Add(time);
            Root.Children.Add(typed);
            Root.Transform = _at;
        }

        /// <summary>How far the line is typed, and whether a word is being typed right now.</summary>
        private (double X, bool Typing) Reach(double at)
        {
            for (var i = _words.Length - 1; i >= 0; i--)
            {
                var sung = _line.Words[i];
                if (at < sung.At) continue;
                var (from, to, letters) = _words[i];
                var typed = _stage.Still ? letters : Typed(letters, at - sung.At, sung.End - sung.At);
                return (Mix(from, to, (double)typed / Math.Max(1, letters)), typed < letters);
            }
            return (0, false);
        }

        internal (double X, bool Typing) Cursor(double at)
        {
            var (x, typing) = Reach(at);
            return (_rtl ? _start + _width - x - _stage.Letter : _start + x + _stage.Letter * 0.15, typing);
        }

        internal override void Set(double at)
        {
            var (x, typing) = Reach(at);
            if (typing) _stage.Moving();
            foreach (var w in _line.Words) if (at < w.At) { _stage.Phase(at, w.At, 0); break; }
            var box = new Rect(-_width / 2, -_size, _width, _size * 2);
            _typed.Rect = Uncovered(box, _width > 0 ? x / _width : 0, _rtl);

            var up = 0.0;
            for (var j = _index + 1; j <= _index + _stage.Behind + 1 && j < _stage.Maps.Count; j++) up += Out(_stage.Phase(at, _stage.Opens(j), Scroll));
            _at.Y = _stage.Live - up * _stage.Type * Row;
            var k = Math.Min((int)up, Dimmed.Length - 2);
            Root.Opacity = Mix(Dimmed[k], Dimmed[k + 1], Math.Min(1, up - k)) * _stage.Phase(at, _stage.Comes(_index), 0.08);
            if (_glow is ContainerVisual glow) glow.Opacity = Math.Max(0, 1 - up);
        }
    }
}
