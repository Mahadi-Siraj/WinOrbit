using System.Windows;
using System.Windows.Media;
using WinOrbit.Wallpaper;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Room Light: the edges of the screen shine in the song's colours, enough to colour the wall behind it, and drift to
/// another shade with every line. The word that carries the line stands huge, and splits open to hold the little ones.
/// </summary>
internal sealed class RoomStage : WordStage
{
    private const double Size = 330, Wash = 0.9;
    protected override Scene Make(int line) => new Glowing(this, line);
    // The light of a line stays until the next one's has covered it.
    protected override double Over(int line) => Turn(line) + Wash + 0.4;

    /// <summary>The light of a line: the cover's colour turned a little, the same for the same words.</summary>
    internal static Color Shade(Color accent, string words)
    {
        var turn = (Hash(words) % 5) * 0.11 - 0.22;
        var to = turn < 0 ? Color.FromRgb(0x5B, 0x2B, 0xFF) : Color.FromRgb(0xFF, 0x4D, 0x7A);
        return ColorMath.Lerp(accent with { A = 255 }, to, Math.Abs(turn) * 1.8);
    }

    /// <summary>The light at the very edge, never so bright that the song's card and the buttons on it can't be read.</summary>
    internal static Color Edge(Color light)
    {
        for (var k = 0; k < 40 && ColorMath.Contrast(Colors.White, ColorMath.Lerp(light, Colors.Black, 0.43)) < 6; k++) light = ColorMath.Lerp(light, Colors.Black, 0.05);
        return light;
    }

    private sealed class Glowing : Scene
    {
        private readonly RoomStage _stage;
        private readonly DrawingVisual _light;
        private readonly ContainerVisual _words = new();
        private readonly TranslateTransform _top = new(), _bottom = new();
        private readonly ScaleTransform _grow = new();
        private readonly DrawingVisual[] _lit = new DrawingVisual[2];
        private readonly Word[] _small;
        private readonly Core.SungWord _key;
        private readonly double _comes, _turn, _gap;
        private readonly bool _ends;   // no other light comes to cover this one

        internal Glowing(RoomStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            var line = stage.Maps[index];
            double wide = stage.ActualWidth, high = stage.ActualHeight;
            _ends = index + 1 >= stage.Maps.Count || stage.Comes(index + 1) > _turn + 0.4;
            Color colour = Shade(stage.Accent, line.Text), edge = Edge(colour);
            var wash = new RadialGradientBrush { RadiusX = 0.78, RadiusY = 0.82 };
            foreach (var (at, k) in new[] { (0.0, 0.93), (0.45, 0.86), (0.8, 0.3), (1.0, 0.0) }) wash.GradientStops.Add(new GradientStop(ColorMath.Lerp(edge, Colors.Black, k), at));
            _light = Drawn(dc => dc.DrawRectangle(wash.Frozen(), null, new Rect(0, 0, wide, high)));
            Root.Children.Add(_light);

            var key = SceneTiming.Held(line.Words, SceneTiming.Large(line.Words), true);
            _key = line.Words[key];
            var probe = new StageWord(_key.Text, stage.Family, FontWeights.Black, 100, stage.Dpi, -0.045);
            var size = Math.Min(Size * stage.Unit, wide * 0.8 / Math.Max(1, probe.Width) * 100);
            var big = new StageWord(_key.Text, stage.Family, FontWeights.Black, size, stage.Dpi, -0.045);
            var rest = line.Words.Where((_, i) => i != key).ToArray();
            _small = rest.Length == 0 ? [] : stage.Lay(rest, 58 * stage.Unit, FontWeights.Normal, 1, wide * 0.8, FontStyles.Italic, new FontFamily("Georgia"), RightToLeft(line.Text));
            _gap = _small.Length == 0 ? 0 : _small[0].Set.Size * 0.95;

            var bright = Paint(ColorMath.Lerp(Readable(colour), Colors.White, 0.35));
            for (var half = 0; half < 2; half++)
            {
                var area = half == 0 ? new Rect(-wide, -size, wide * 2, size) : new Rect(-wide, 0, wide * 2, size);
                var part = new ContainerVisual { Clip = new RectangleGeometry(area).Frozen(), Transform = half == 0 ? _top : _bottom };
                var dim = Drawn(dc => big.Draw(dc, White));
                dim.Opacity = 0.34;
                part.Children.Add(dim);
                part.Children.Add(_lit[half] = Drawn(dc => big.Draw(dc, bright)));
                // The clip has to move with the half, so it hangs inside a visual that moves.
                _words.Children.Add(part);
            }
            foreach (var w in _small) _words.Children.Add(w.Paint(White).Root);
            _words.Transform = new TransformGroup { Children = { _grow, new TranslateTransform(stage.Middle.X, stage.Middle.Y).Frozen() } };
            Root.Children.Add(_words);
        }

        internal override void Set(double at)
        {
            _light.Opacity = _stage.Phase(at, _comes, Wash) * (_ends ? 1 - _stage.Phase(at, _turn + 0.2, Wash) : 1);
            double seen = _stage.Phase(at, _comes, 0.3), gone = _stage.Phase(at, _turn, 0.34), sung = _stage.Phase(at, _key.At, 0.6);
            // Opens for the little words, and shuts when the line is over.
            var open = Swing.Settle(_stage.Phase(at, _comes + 0.1, 0.7), 0.9) * (1 - Out(gone));
            (_top.Y, _bottom.Y) = (-open * _gap, open * _gap);
            var size = Mix(0.82, 1, Out(seen)) * (1 + 0.1 * Swing.Shake(sung, 1.3)) * Mix(1, 1.12, gone);
            (_grow.ScaleX, _grow.ScaleY) = (size, size);
            foreach (var lit in _lit) lit.Opacity = Math.Min(1, sung * 4);
            foreach (var w in _small)
            {
                var k = _stage.Phase(at, w.Sung.At - 0.05, 0.35);
                w.Put(w.Home.X, w.Home.Y + (1 - Out(k)) * 14 * _stage.Unit, 1, 1, 0, Mix(0.25, 1, k) * seen * (1 - Math.Min(1, gone * 3)));
            }
            _words.Opacity = seen * (1 - gone);
        }
    }
}
