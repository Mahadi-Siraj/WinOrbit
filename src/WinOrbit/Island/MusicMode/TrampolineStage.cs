using System.Windows;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>Trampoline: a rope is stretched across the screen. Each word drops onto it as it is sung, the rope gives and throws the others about, and the line is flung off at its end.</summary>
internal sealed class TrampolineStage : WordStage
{
    private const double Size = 104, Fall = 0.24, Give = 1.1;
    protected override Scene Make(int line) => new Rope(this, line);

    private sealed class Rope : Scene
    {
        private readonly TrampolineStage _stage;
        private readonly Word[] _words;
        private readonly double[] _along, _down, _pull;
        private readonly QuadraticBezierSegment[] _bends;
        private readonly DrawingVisual _rope;
        private readonly double _left, _wide, _y, _comes, _turn, _unit;

        internal Rope(TrampolineStage stage, int index)
        {
            _stage = stage;
            _unit = stage.Unit;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            (_left, _wide, _y) = (stage.ActualWidth * 0.06, stage.ActualWidth * 0.88, stage.ActualHeight * 0.6);
            var ink = Ink(stage.Accent);
            _words = stage.Lay(stage.Maps[index].Words, Size * _unit, FontWeights.Bold, 1, stage.ActualWidth * 0.8);
            foreach (var w in _words) w.Paint(White);
            // In order along the rope, which for right-to-left lines is not the order they are sung in.
            Array.Sort(_words, (a, b) => a.Home.X.CompareTo(b.Home.X));
            _along = [.. _words.Select(w => (stage.Middle.X + w.Home.X - _left) / _wide)];
            _down = new double[_words.Length];
            _pull = new double[_words.Length];

            _bends = [.. _words.Select(_ => new QuadraticBezierSegment()), new QuadraticBezierSegment()];
            var figure = new PathFigure { StartPoint = new Point(_left, _y) };
            foreach (var b in _bends) figure.Segments.Add(b);
            var pen = new Pen(Paint(ink), 3.2 * _unit) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }.Frozen();
            _rope = Drawn(dc =>
            {
                dc.DrawGeometry(null, pen, new PathGeometry { Figures = { figure } });
                foreach (var x in new[] { _left, _left + _wide }) dc.DrawEllipse(pen.Brush, null, new Point(x, _y), 7 * _unit, 7 * _unit);
            });
            Root.Children.Add(_rope);
            foreach (var w in _words) Root.Children.Add(w.Root);
        }

        internal override void Set(double at)
        {
            var gone = _stage.Phase(at, _turn, 0.4);
            _rope.Opacity = 0.9 * _stage.Phase(at, _comes, 0.25) * (1 - gone);
            for (var i = 0; i < _words.Length; i++)
            {
                _down[i] = 0;
                for (var j = 0; j < _words.Length; j++)
                    _down[i] += Swing.Shake(_stage.Phase(at, _words[j].Sung.At, Give), 2.6) * Swing.Rope(_along[i], _along[j]) * 92 * _unit;
                // The rope snaps up to throw the line off.
                _down[i] -= Math.Sin(Math.PI * Math.Min(1, gone * 2)) * 34 * _unit * Math.Sin(Math.PI * _along[i]);
            }
            for (var i = 0; i < _words.Length; i++)
            {
                var w = _words[i];
                double fall = _stage.Phase(at, w.Sung.At - Fall, Fall), squash = Swing.Shake(_stage.Phase(at, w.Sung.At, 0.55), 1.8) * 0.42;
                var flung = gone * gone;
                w.Put(_stage.Middle.X + w.Home.X * (1 + 0.5 * flung),
                    _y - w.Set.Size * 0.4 * (1 - squash) + _down[i] - (1 - fall * fall) * _stage.ActualHeight * 0.5 - flung * _stage.ActualHeight * 0.55,
                    1 + squash * 0.6, 1 - squash, (_along[i] - 0.5) * 70 * flung, Math.Min(1, fall * 3) * (1 - flung));
            }
            // A curve doesn't reach the points that pull it, so they are moved until it goes right under each word.
            for (var again = 0; again < 6; again++)
                for (var i = 0; i < _pull.Length; i++)
                {
                    double from = i == 0 ? 0 : (_pull[i - 1] + _pull[i]) / 2, to = (_pull[i] + (i + 1 < _pull.Length ? _pull[i + 1] : 0)) / 2;
                    _pull[i] += (_down[i] - (from + 2 * _pull[i] + to) / 4) / 0.7;
                }
            for (var i = 0; i < _bends.Length; i++)
            {
                var last = i == _words.Length;
                Point here = last ? new(_left + _wide, _y) : new(_left + _along[i] * _wide, _y + _pull[i]);
                Point next = i + 1 < _words.Length ? new(_left + _along[i + 1] * _wide, _y + _pull[i + 1]) : new(_left + _wide, _y);
                _bends[i].Point1 = here;
                _bends[i].Point2 = last ? here : new((here.X + next.X) / 2, (here.Y + next.Y) / 2);
            }
        }
    }
}
