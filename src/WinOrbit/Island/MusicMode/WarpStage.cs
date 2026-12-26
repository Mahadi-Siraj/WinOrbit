using System.Windows;
using System.Windows.Media;
using WinOrbit.Wallpaper;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>Warp: you are flying. Every word starts as a point in the middle of the screen and rushes up to you, the weighty ones with a ring of light, and at the end you fly through the line.</summary>
internal sealed class WarpStage : WordStage
{
    private const double Size = 118, Rush = 0.3;
    private const int Stars = 34;
    private readonly List<(DrawingVisual Dot, ScaleTransform Long, TranslateTransform At, double Way, double Luck)> _stars = new();

    internal override void Relayout() { base.Relayout(); _stars.Clear(); }
    protected override Scene Make(int line) => new Flight(this, line);

    protected override void Draw(double at)
    {
        if (_stars.Count == 0 && !Still && !Lite) Sky();
        base.Draw(at);
        if (_stars.Count == 0 || Maps.Count == 0) return;
        var sky = Phase(at, Comes(0) - 1, 1) * (1 - Phase(at, Over(Maps.Count - 1), 1.5));
        double far = Math.Sqrt(ActualWidth * ActualWidth + ActualHeight * ActualHeight) / 2;
        foreach (var (dot, stretch, to, way, luck) in _stars)
        {
            if (sky <= 0) { dot.Opacity = 0; continue; }
            var age = at * (0.16 + luck * 0.14) + luck * 7;
            age -= Math.Floor(age);
            var r = far * (0.05 + 0.95 * age * age * age);
            (to.X, to.Y, stretch.ScaleX) = (ActualWidth / 2 + Math.Cos(way) * r, ActualHeight / 2 + Math.Sin(way) * r, 0.4 + 9 * age * age);
            dot.Opacity = Math.Min(1, age * 3) * 0.6 * Math.Min(1, (1 - age) * 6) * sky;
        }
        if (sky > 0) Moving();
    }

    private void Sky()
    {
        var ink = Paint(ColorMath.Lerp(Ink(Accent), Colors.White, 0.5));
        for (var i = 0; i < Stars; i++)
        {
            double luck = Hash($"star{i}") % 1000 / 1000.0, way = (i + luck) * 2 * Math.PI / Stars, r = Unit * (1.2 + luck);
            var stretch = new ScaleTransform();
            var to = new TranslateTransform();
            var dot = Drawn(dc => dc.DrawRoundedRectangle(ink, null, new Rect(-r * 2, -r, r * 4, r * 2), r, r));
            dot.Transform = new TransformGroup { Children = { stretch, new RotateTransform(way * 180 / Math.PI).Frozen(), to } };
            _stars.Add((dot, stretch, to, way, luck));
            Visuals.Insert(0, dot);
        }
    }

    private sealed class Flight : Scene
    {
        private readonly WarpStage _stage;
        private readonly Word[] _words;
        private readonly List<(DrawingVisual Ring, ScaleTransform Size, double At)> _rings = new();
        private readonly double _turn;

        internal Flight(WarpStage stage, int index)
        {
            _stage = stage;
            _turn = stage.Turn(index);
            var words = stage.Maps[index].Words;
            var large = SceneTiming.Large(words);
            Brush ink = Paint(Ink(stage.Accent));
            _words = stage.Lay(words, Size * stage.Unit, FontWeights.Black, 3, stage.ActualWidth * 0.78);
            var last = double.NegativeInfinity;
            var key = SceneTiming.Held(words, large, true);
            for (var i = 0; i < _words.Length; i++)
            {
                // Never more than two rings a second.
                if (!stage.Lite && !stage.Still && large[i] && words[i].At - last >= 0.5)
                {
                    last = words[i].At;
                    var size = new ScaleTransform();
                    var pen = new Pen(ink, 0.012).Frozen();
                    var ring = Drawn(dc => dc.DrawEllipse(null, pen, default, 1, 1));
                    ring.Transform = new TransformGroup { Children = { size, new TranslateTransform(stage.Middle.X, stage.Middle.Y).Frozen() } };
                    _rings.Add((ring, size, last));
                    Root.Children.Add(ring);
                }
                Root.Children.Add(_words[i].Paint(i == key ? ink : White).Root);
            }
        }

        internal override void Set(double at)
        {
            var gone = _stage.Phase(at, _turn, 0.42);
            var through = 1 + 2.4 * gone * gone;
            foreach (var (ring, size, start) in _rings)
            {
                var k = _stage.Phase(at, start - 0.1, 1.1);
                size.ScaleX = size.ScaleY = Math.Max(0.001, Out(k) * _stage.ActualWidth * 0.62);
                ring.Opacity = k <= 0 ? 0 : 0.55 * (1 - k) * (1 - k);
            }
            foreach (var w in _words)
            {
                double k = _stage.Phase(at, w.Sung.At - Rush, Rush + 0.35), near = Swing.Settle(k, 0.75);
                var size = Math.Max(0.02, near) * through;
                w.Put(_stage.Middle.X + w.Home.X * near * through, _stage.Middle.Y + w.Home.Y * near * through, size, size, 0, Math.Min(1, k * 5) * (1 - gone));
            }
        }
    }
}
