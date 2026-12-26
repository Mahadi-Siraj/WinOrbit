using System.Windows;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>Orbit: the cover is a planet and the line circles it. The ring turns so that each word swings round to the front as it is sung, and the line is thrown out into space at its end.</summary>
internal sealed class OrbitStage : WordStage
{
    private const double Size = 92, Planet = 132, Tilt = -7;
    private ScaleTransform? _pulse;
    private DrawingVisual? _planet;

    internal override void Relayout() { base.Relayout(); _pulse = null; }
    protected override Scene Make(int line) => new Ring(this, line);

    protected override void Draw(double at)
    {
        if (_pulse is null)
        {
            _pulse = new ScaleTransform();
            Visuals.Insert(0, _planet = Cover());
        }
        // Until the first line comes, the song’s own card is in its place.
        _planet!.Opacity = Maps.Count == 0 ? 0 : Phase(at, Comes(0), 0.6);
        base.Draw(at);
        var i = Core.LyricTiming.LineAt(Maps, at);
        var beat = 0.0;
        if (i >= 0) foreach (var w in Maps[i].Words) beat += Swing.Shake(Phase(at, w.At, 0.5), 1.5);
        _pulse.ScaleX = _pulse.ScaleY = 1 + 0.09 * beat;
    }

    private DrawingVisual Cover()
    {
        double r = Planet * Unit, rx = ActualWidth * 0.36, ry = ActualHeight * 0.17;
        var ink = Ink(Accent);
        var ring = new Pen(Paint(ink, 0.3), 1.6 * Unit).Frozen();
        var planet = Drawn(dc =>
        {
            dc.PushTransform(new RotateTransform(Tilt).Frozen());
            dc.DrawEllipse(null, ring, default, rx, ry);
            dc.Pop();
            var fill = Art is null ? (Brush)Paint(ink) : new ImageBrush(Art) { Stretch = Stretch.UniformToFill }.Frozen();
            dc.DrawEllipse(fill, null, default, r, r);
            // Lit from the top left, dark on the far side.
            var shade = new RadialGradientBrush { GradientOrigin = new Point(0.3, 0.25), Center = new Point(0.38, 0.34), RadiusX = 0.75, RadiusY = 0.75 };
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(70, 255, 255, 255), 0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.4));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(210, 0, 0, 0), 1));
            dc.DrawEllipse(shade.Frozen(), null, default, r, r);
        });
        planet.Transform = new TransformGroup { Children = { _pulse, new TranslateTransform(ActualWidth / 2, ActualHeight * 0.43) } };
        return planet;
    }

    private sealed class Ring : Scene
    {
        private readonly OrbitStage _stage;
        private readonly Word[] _words;
        private readonly DrawingVisual[] _lit;
        private readonly IReadOnlyList<Core.SungWord> _sung;
        private readonly double _comes, _turn, _step, _fit;
        private readonly int _way;

        internal Ring(OrbitStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            var line = stage.Maps[index];
            _way = RightToLeft(line.Text) ? -1 : 1;
            // A whole turn holds the line, and short lines keep their words within sight of each other.
            _step = Math.Min(56, 330.0 / line.Words.Count) * Math.PI / 180;
            _sung = line.Words;
            _words = [.. line.Words.Select(w => new Word(new StageWord(w.Text, stage.Family, FontWeights.Bold, Size * stage.Unit, stage.Dpi), w, default))];
            _fit = Math.Min(1, stage.ActualWidth * 0.4 / _words.Max(w => w.Set.Width));
            // Long neighbours never touch when one of them is at the front.
            var apart = Math.Sin(Math.Min(_step, Math.PI / 2)) * stage.ActualWidth * 0.36 - 24 * stage.Unit;
            for (var i = 1; i < _words.Length; i++) _fit = Math.Min(_fit, Math.Max(0.4, apart / ((_words[i - 1].Set.Width + _words[i].Set.Width) * 0.52)));
            _lit = new DrawingVisual[_words.Length];
            var ink = Paint(Ink(stage.Accent));
            for (var i = 0; i < _words.Length; i++)
            {
                _words[i].Paint(White);
                var set = _words[i].Set;
                _words[i].Root.Children.Add(_lit[i] = Drawn(dc => set.Draw(dc, ink)));
                Root.Children.Add(_words[i].Root);
            }
        }

        internal override void Set(double at)
        {
            double open = Swing.Settle(_stage.Phase(at, _comes, 0.8), 0.8), gone = _stage.Phase(at, _turn, 0.42);
            var seen = _stage.Phase(at, _comes, 0.3) * (1 - gone);
            var turned = Swing.Turned(_sung, at, _stage.Still ? 0 : 0.34);
            foreach (var w in _words) _stage.Phase(at, w.Sung.At - 0.34, 0.34);
            double far = open * (1 + 1.5 * gone * gone), tilt = Tilt * Math.PI / 180, planet = Planet * _stage.Unit;
            double rx = _stage.ActualWidth * 0.36 * far, ry = _stage.ActualHeight * 0.17 * far;
            for (var i = 0; i < _words.Length; i++)
            {
                var a = Math.PI / 2 - _way * (i - turned) * _step + gone * 0.5;
                double x = Math.Cos(a) * rx, depth = Math.Sin(a), y = depth * ry;
                var near = (depth + 1) / 2;
                var size = _fit * Mix(0.34, 1.12, near * near);
                // Behind the planet: hidden, and it comes out at the side.
                var behind = depth >= 0 ? 1 : Math.Clamp((Math.Abs(x) - planet) / (planet * 0.6), 0, 1);
                _lit[i].Opacity = 1 - _stage.Phase(at, _words[i].Sung.End, 0.4);
                if (at < _words[i].Sung.At) _lit[i].Opacity = 0;
                _words[i].Put(_stage.Middle.X + x * Math.Cos(tilt) - y * Math.Sin(tilt), _stage.ActualHeight * 0.43 + x * Math.Sin(tilt) + y * Math.Cos(tilt) + (depth > 0 ? depth * planet * 0.55 : 0),
                    size, size, 0, seen * behind * Mix(0.22, 1, near));
            }
        }
    }
}
