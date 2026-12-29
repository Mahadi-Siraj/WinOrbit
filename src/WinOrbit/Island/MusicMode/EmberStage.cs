using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Wallpaper;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Ember: the whole line stands there cold. As a word is sung it heats up from one side to the other, white where the
/// voice is, and then cools into the cover's colour while sparks rise off it. The next line waits below.
/// </summary>
internal sealed class EmberStage : SceneStage
{
    private const double Size = 88, Waiting = 0.42, Below = 200, Cool = 0.9, Life = 0.85;
    private const int Sparks = 9;

    // The next line is already there to read while this one is sung.
    protected override double Comes(int line) => line == 0 || LyricTiming.Pause(Maps, line - 1) is not null ? base.Comes(line) : Maps[line - 1].At;
    protected override Scene Make(int line) => new Line(this, line);

    private sealed class Line : Scene
    {
        private readonly record struct Word(SungWord Sung, Rect Box, Point At, RectangleGeometry Uncovered, DrawingVisual Hot);

        private readonly EmberStage _stage;
        private readonly Word[] _words;
        private readonly (DrawingVisual Dot, TranslateTransform At)[] _sparks = [];
        private readonly ScaleTransform _scale = new();
        private readonly TranslateTransform _at = new();
        private readonly double _unit, _middle, _seen, _rise, _turn, _fit;
        private readonly bool _rtl;

        internal Line(EmberStage stage, int index)
        {
            _stage = stage;
            var line = stage.Maps[index];
            _unit = stage.Unit;
            _middle = stage.ActualHeight * 0.5;
            (_seen, _rise, _turn) = (stage.Comes(index), SceneTiming.Comes(stage.Maps, index), stage.Turn(index));
            _rtl = RightToLeft(line.Text);
            double size = Size * _unit, gap = size * 0.26, dpi = stage.Dpi, room = stage.ActualWidth * 0.84;
            var set = line.Words.Select(w => new StageWord(w.Text, stage.Family, FontWeights.Bold, size, dpi)).ToArray();
            var widths = set.Select(w => w.Width).ToArray();
            var rows = SceneTiming.Rows(widths, gap, widths.Sum() + gap * (widths.Length - 1) <= room ? 1 : 2);
            var count = rows[^1] + 1;
            var wide = new double[count];
            for (var i = 0; i < set.Length; i++) wide[rows[i]] += widths[i] + (wide[rows[i]] > 0 ? gap : 0);
            _fit = Math.Min(1, room / wide.Max());

            var ink = Readable(stage.Accent);
            var cold = Paint(ColorMath.Lerp(Colors.White, ink, 0.2), 0.5);
            var warm = new LinearGradientBrush(ColorMath.Lerp(ink, Colors.White, 0.45), ink, new Point(0, -size * 0.7), new Point(0, size * 0.36)) { MappingMode = BrushMappingMode.Absolute }.Frozen();
            _words = new Word[set.Length];
            var x = 0.0;
            for (var i = 0; i < set.Length; i++)
            {
                if (i == 0 || rows[i] != rows[i - 1]) x = -wide[rows[i]] / 2;
                var place = new Point((x + widths[i] / 2) * (_rtl ? -1 : 1), (rows[i] - (count - 1) / 2.0) * size * 1.16);
                x += widths[i] + gap;
                var word = new ContainerVisual { Transform = new TranslateTransform(place.X, place.Y).Frozen() };
                var under = new DrawingVisual();
                using (var dc = under.RenderOpen()) set[i].Draw(dc, cold);
                var clip = new RectangleGeometry();
                var lit = new ContainerVisual { Clip = clip };
                if (!stage.Lite) lit.Children.Add(Halo(set[i], ink, size * 0.3, 0.55, dpi));
                var colour = new DrawingVisual();
                using (var dc = colour.RenderOpen()) set[i].Draw(dc, warm);
                var hot = new DrawingVisual();
                using (var dc = hot.RenderOpen()) set[i].Draw(dc);
                foreach (var v in new Visual[] { colour, hot }) lit.Children.Add(v);
                word.Children.Add(under);
                word.Children.Add(lit);
                Root.Children.Add(word);
                _words[i] = new Word(line.Words[i], Box(set[i]), place, clip, hot);
            }
            if (!stage.Lite && !stage.Still)
            {
                _sparks = new (DrawingVisual, TranslateTransform)[Sparks];
                var spark = Paint(ColorMath.Lerp(ink, Colors.White, 0.5));
                for (var k = 0; k < Sparks; k++)
                {
                    var to = new TranslateTransform();
                    var dot = new DrawingVisual { Transform = to, Opacity = 0 };
                    var r = _unit * (1.7 + k % 3 * 1.0);
                    using (var dc = dot.RenderOpen()) dc.DrawEllipse(spark, null, default, r, r);
                    _sparks[k] = (dot, to);
                    Root.Children.Add(dot);
                }
            }
            _at.X = stage.ActualWidth / 2;
            Root.Transform = new TransformGroup { Children = { _scale, _at } };
        }

        internal override void Set(double at)
        {
            double seen = _stage.Phase(at, _seen, 0.35), rise = Out(_stage.Phase(at, _rise, 0.42)), gone = Out(_stage.Phase(at, _turn, 0.36));
            Root.Opacity = seen * Mix(0.85, 1, rise) * (1 - gone);
            _scale.ScaleX = _scale.ScaleY = _fit * Mix(Waiting, 1, rise);
            _at.Y = _middle + _unit * (Below * (1 - rise) - 56 * gone);
            foreach (var w in _words)
            {
                var k = _stage.Phase(at, w.Sung.At, Math.Max(0.1, w.Sung.End - w.Sung.At));
                w.Uncovered.Rect = SceneStage.Uncovered(w.Box, k, _rtl);
                w.Hot.Opacity = 1 - 0.92 * _stage.Phase(at, w.Sung.End, Cool);
            }
            for (var i = 0; i < _sparks.Length; i++) Spark(i, at);
        }

        /// <summary>Each spark leaves the edge of the voice, drifts up and goes out, then starts again from where the voice is by then.</summary>
        private void Spark(int i, double at)
        {
            var turn = at / Life + i * 0.618;
            var age = turn - Math.Floor(turn);
            var born = at - age * Life;
            var (dot, to) = _sparks[i];
            foreach (var w in _words)
            {
                if (born < w.Sung.At || born >= w.Sung.End) continue;
                var k = Math.Min(1, (born - w.Sung.At) / Math.Max(0.1, w.Sung.End - w.Sung.At));
                var mix = unchecked((uint)((int)Math.Floor(turn) * 73856093 ^ (i + 1) * 19349663) * 2654435761u);
                var luck = (mix >> 8) % 1000 / 1000.0;
                to.X = w.At.X + (_rtl ? w.Box.Right - w.Box.Width * k : w.Box.X + w.Box.Width * k) + _unit * (Math.Sin(age * 5 + i) * 10 + (luck - 0.5) * 46 * age);
                to.Y = w.At.Y + _unit * (Size * (0.25 - luck * 0.7) - (40 + luck * 62) * Out(age));
                dot.Opacity = Math.Min(1, age * 8) * (1 - age);
                _stage.Moving();
                return;
            }
            dot.Opacity = 0;
        }
    }
}
