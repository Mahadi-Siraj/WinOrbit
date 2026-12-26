using System.Windows;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>Tide: a dark, still sea. Each word comes up out of the water as it is sung, rings run out from it and its reflection trembles; at the end the line sinks again.</summary>
internal sealed class TideStage : WordStage
{
    private const double Size = 112, Rise = 0.55, Rings = 1.5;
    protected override Scene Make(int line) => new Water(this, line);

    private sealed class Water : Scene
    {
        private readonly TideStage _stage;
        private readonly Word[] _above, _below;
        private readonly (DrawingVisual Ring, ScaleTransform Size, double At)[] _rings;
        private readonly DrawingVisual _shore;
        private readonly double _level, _comes, _turn, _tall;

        internal Water(TideStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn, _level) = (stage.Comes(index), stage.Turn(index), Math.Round(stage.ActualHeight * 0.57));
            var words = stage.Maps[index].Words;
            var ink = Ink(stage.Accent);
            double wide = stage.ActualWidth, high = stage.ActualHeight, room = wide * 0.84;
            _above = [.. stage.Lay(words, Size * stage.Unit, FontWeights.Bold, 1, room).Select(w => w.Paint(White))];
            _below = [.. stage.Lay(words, Size * stage.Unit, FontWeights.Bold, 1, room).Select(w => w.Paint(Paint(ink)))];
            _tall = _above[0].Set.Size;

            var line = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            foreach (var (at, a) in new (double, byte)[] { (0, 0), (0.25, 150), (0.75, 150), (1, 0) }) line.GradientStops.Add(new GradientStop(Color.FromArgb(a, ink.R, ink.G, ink.B), at));
            _shore = Drawn(dc => dc.DrawRectangle(line.Frozen(), null, new Rect(0, _level, wide, 1.4 * stage.Unit)));

            var air = new ContainerVisual { Clip = new RectangleGeometry(new Rect(0, 0, wide, _level)).Frozen() };
            var fade = new LinearGradientBrush(Color.FromArgb(110, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), new Point(0, _level), new Point(0, _level + _tall * 1.1)) { MappingMode = BrushMappingMode.Absolute };
            var sea = new ContainerVisual { Clip = new RectangleGeometry(new Rect(0, _level, wide, Math.Max(1, high - _level))).Frozen(), OpacityMask = fade.Frozen() };
            foreach (var w in _below) sea.Children.Add(w.Root);
            foreach (var w in _above) air.Children.Add(w.Root);
            Root.Children.Add(sea);
            Root.Children.Add(_shore);

            _rings = stage.Lite || stage.Still ? [] : [.. _above.SelectMany(w => new[] { 0, 0.22 }.Select(late => Ring(w, late, ink)))];
            foreach (var r in _rings) Root.Children.Add(r.Ring);
            Root.Children.Add(air);
        }

        private (DrawingVisual, ScaleTransform, double) Ring(Word w, double late, Color ink)
        {
            var size = new ScaleTransform();
            var pen = new Pen(Paint(ink), 0.014).Frozen();
            var ring = Drawn(dc => dc.DrawEllipse(null, pen, default, 1, 1));
            ring.Transform = new TransformGroup { Children = { size, new TranslateTransform(_stage.Middle.X + w.Home.X, _level + 2 * _stage.Unit).Frozen() } };
            return (ring, size, w.Sung.At + late);
        }

        internal override void Set(double at)
        {
            double seen = _stage.Phase(at, _comes, 0.4), gone = _stage.Phase(at, _turn, 0.45);
            _shore.Opacity = seen * (1 - gone);
            for (var i = 0; i < _above.Length; i++)
            {
                Word up = _above[i], down = _below[i];
                var k = _stage.Phase(at, up.Sung.At - 0.1, Rise);
                // It bobs once it is out, less and less.
                var rise = Swing.Settle(k, 0.9) - gone * gone * 1.5 + 0.09 * Swing.Shake(_stage.Phase(at, up.Sung.At + 0.4, 1.6), 1.5);
                var x = _stage.Middle.X + up.Home.X;
                var deep = _tall * (0.95 * (1 - rise) - 0.6);
                up.Put(x, _level + deep, 1, 1, 0, k <= 0 ? 0 : 1);
                var tremble = Swing.Shake(_stage.Phase(at, up.Sung.At, 1.4), 4);
                down.Put(x + tremble * 9 * _stage.Unit, _level - deep, 1 + 0.05 * tremble, -(0.9 + 0.12 * tremble), 0, k <= 0 ? 0 : 1 - gone);
            }
            foreach (var (ring, size, start) in _rings)
            {
                var k = _stage.Phase(at, start, Rings);
                size.ScaleX = Math.Max(0.001, Out(k) * 300 * _stage.Unit);
                size.ScaleY = size.ScaleX * 0.2;
                ring.Opacity = k <= 0 ? 0 : 0.6 * (1 - k) * (1 - k) * (1 - gone);
            }
        }
    }
}
