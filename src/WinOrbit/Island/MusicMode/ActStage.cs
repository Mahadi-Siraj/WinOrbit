using System.Windows;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>Acted Out: things you use every day play the line. A cursor selects it, reels spin until each word stops in its window, or a Dynamic Island stretches to take each word in.</summary>
internal sealed class ActStage : WordStage
{
    private static readonly Color Dark = Color.FromRgb(0x0B, 0x0C, 0x10);

    // The acts take turns, so two lines in a row are never played by the same one.
    protected override Scene Make(int line) => (line % 3) switch
    {
        0 => new Selected(this, line),
        1 => new Reels(this, line),
        _ => new Pill(this, line),
    };

    /// <summary>The voice drags a selection over the words, and the line is cut out at its end.</summary>
    private sealed class Selected : Scene
    {
        private readonly ActStage _stage;
        private readonly Word[] _words;
        private readonly RectangleGeometry[] _taken;
        private readonly Rect[] _boxes;
        private readonly DrawingVisual _cursor;
        private readonly TranslateTransform _at = new();
        private readonly ScaleTransform _cut = new();
        private readonly double _comes, _turn;
        private readonly bool _rtl;

        internal Selected(ActStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            var line = stage.Maps[index];
            _rtl = RightToLeft(line.Text);
            var ink = Paint(Ink(stage.Accent));
            _words = stage.Lay(line.Words, 124 * stage.Unit, FontWeights.SemiBold, 2, stage.ActualWidth * 0.82);
            _taken = new RectangleGeometry[_words.Length];
            _boxes = new Rect[_words.Length];
            var size = _words[0].Set.Size;
            for (var i = 0; i < _words.Length; i++)
            {
                var w = _words[i];
                w.Paint(Paint(Colors.White, 0.45));
                // Boxes in a row touch, like a real selection.
                _boxes[i] = new Rect(-w.Set.Width / 2 - size * 0.135, -size * 0.58, w.Set.Width + size * 0.27, size * 1.16);
                var chosen = new ContainerVisual { Clip = _taken[i] = new RectangleGeometry() };
                var box = _boxes[i];
                chosen.Children.Add(Drawn(dc => { dc.DrawRectangle(ink, null, box); w.Set.Draw(dc, Paint(Dark)); }));
                w.Root.Children.Add(chosen);
                Root.Children.Add(w.Root);
            }
            _cursor = Drawn(dc => dc.DrawRectangle(White, null, new Rect(-2 * stage.Unit, -size * 0.68, 4 * stage.Unit, size * 1.36)));
            _cursor.Transform = _at;
            Root.Children.Add(_cursor);
            Root.Transform = new TransformGroup { Children = { _cut, new TranslateTransform(stage.Middle.X, stage.Middle.Y).Frozen() } };
        }

        internal override void Set(double at)
        {
            double seen = _stage.Phase(at, _comes, 0.3), gone = _stage.Phase(at, _turn, 0.3);
            Root.Opacity = seen * (1 - gone * gone);
            _cut.ScaleX = Math.Max(0.001, 1 - Out(gone));
            var now = 0;
            for (var i = 0; i < _words.Length; i++)
            {
                var w = _words[i];
                var k = Out(_stage.Phase(at, w.Sung.At, Math.Clamp(w.Sung.End - w.Sung.At, 0.12, 0.36)));
                _taken[i].Rect = Uncovered(_boxes[i], k, _rtl);
                w.Put(w.Home.X, w.Home.Y - 10 * _stage.Unit * Swing.Shake(_stage.Phase(at, w.Sung.At, 0.5), 1.4), 1, 1, 0, 1);
                if (at >= w.Sung.At) now = i;
            }
            var edge = _taken[now].Rect;
            _at.X = _words[now].Home.X + (at < _words[now].Sung.At ? _rtl ? _boxes[now].Right : _boxes[now].Left : _rtl ? edge.Left : edge.Right);
            _at.Y = _words[now].Home.Y;
        }
    }

    /// <summary>Every word has a window with a reel behind it; it spins until the word is sung and stops a little too far, then back.</summary>
    private sealed class Reels : Scene
    {
        private const int Turns = 5;
        private readonly ActStage _stage;
        private readonly Word[] _words;
        private readonly TranslateTransform[] _strips;
        private readonly double _comes, _turn, _pitch;

        internal Reels(ActStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            var line = stage.Maps[index];
            var ink = Paint(Ink(stage.Accent));
            _words = stage.Lay(line.Words, 108 * stage.Unit, FontWeights.Bold, 2, stage.ActualWidth * 0.76);
            _strips = new TranslateTransform[_words.Length];
            var size = _words[0].Set.Size;
            _pitch = size * 1.5;
            var glass = Paint(Colors.White, 0.1);
            var rim = new Pen(Paint(Colors.White, 0.22), 1.4 * stage.Unit).Frozen();
            for (var i = 0; i < _words.Length; i++)
            {
                var w = _words[i];
                var window = new Rect(-w.Set.Width / 2 - size * 0.105, -size * 0.55, w.Set.Width + size * 0.21, size * 1.1);
                w.Root.Children.Add(Drawn(dc => dc.DrawRoundedRectangle(glass, rim, window, size * 0.2, size * 0.2)));
                var strip = new ContainerVisual { Transform = _strips[i] = new TranslateTransform() };
                for (var k = 0; k <= Turns; k++)
                {
                    // The reel carries the line's other words, shrunk to the window.
                    var other = k == 0 ? w.Set : _words[(i + k) % _words.Length].Set;
                    var fit = Math.Min(1, w.Set.Width / other.Width);
                    var face = Drawn(dc => other.Draw(dc, k == 0 ? White : ink));
                    if (k > 0) face.Opacity = 0.55;
                    face.Transform = new MatrixTransform(fit, 0, 0, fit, 0, -k * _pitch).Frozen();
                    strip.Children.Add(face);
                }
                var hole = new ContainerVisual { Clip = new RectangleGeometry(window, size * 0.2, size * 0.2).Frozen() };
                hole.Children.Add(strip);
                w.Root.Children.Add(hole);
                Root.Children.Add(w.Root);
            }
        }

        internal override void Set(double at)
        {
            var gone = _stage.Phase(at, _turn, 0.36);
            for (var i = 0; i < _words.Length; i++)
            {
                var w = _words[i];
                var open = _stage.Phase(at, _comes + i * 0.03, 0.4);
                var spin = Swing.Settle(_stage.Phase(at, w.Sung.At - 0.4, 0.75), 0.75);
                _strips[i].Y = (1 - spin) * Turns * _pitch;
                var land = Swing.Shake(_stage.Phase(at, w.Sung.At, 0.5), 1.5);
                var size = Back(open) * (1 + 0.1 * land) * (1 - 0.25 * gone);
                w.Put(_stage.Middle.X + w.Home.X, _stage.Middle.Y + w.Home.Y * 1.12 + gone * gone * 160 * _stage.Unit * (1 + i % 3 * 0.4), size, size, 0, Math.Min(1, open * 2) * (1 - gone));
            }
        }
    }

    /// <summary>A Dynamic Island in the middle of the screen, stretching for each word it takes in.</summary>
    private sealed class Pill : Scene
    {
        private readonly ActStage _stage;
        private readonly Word[] _words;
        private readonly RectangleGeometry _shape = new(), _inside = new();
        private readonly ContainerVisual _body = new();
        private readonly double _comes, _turn, _size;

        internal Pill(ActStage stage, int index)
        {
            _stage = stage;
            (_comes, _turn) = (stage.Comes(index), stage.Turn(index));
            _words = stage.Lay(stage.Maps[index].Words, 116 * stage.Unit, FontWeights.SemiBold, 1, stage.ActualWidth * 0.76);
            _size = _words[0].Set.Size;
            var rim = new Pen(Paint(Ink(stage.Accent), 0.7), 2.4 * stage.Unit).Frozen();
            _body.Children.Add(Drawn(dc => dc.DrawGeometry(Brushes.Black, rim, _shape)));
            var held = new ContainerVisual { Clip = _inside };
            foreach (var w in _words) held.Children.Add(w.Paint(White).Root);
            _body.Children.Add(held);
            _body.Transform = new TranslateTransform(stage.Middle.X, stage.Middle.Y).Frozen();
            Root.Children.Add(_body);
        }

        internal override void Set(double at)
        {
            double open = Swing.Settle(_stage.Phase(at, _comes, 0.6), 0.8), gone = Out(_stage.Phase(at, _turn, 0.4));
            // The width of the words so far, each word's share arriving on a spring.
            double taken = 0, before = 0;
            for (var i = 0; i < _words.Length; i++)
            {
                var share = _words[i].Set.Width + (i > 0 ? _size * 0.26 : 0);
                taken += share * Swing.Settle(_stage.Phase(at, _words[i].Sung.At - 0.12, 0.7), 1.1);
            }
            var way = _words.Length > 1 && _words[0].Home.X > _words[^1].Home.X ? -1 : 1;
            for (var i = 0; i < _words.Length; i++)
            {
                var w = _words[i];
                var k = _stage.Phase(at, w.Sung.At - 0.05, 0.38);
                if (i > 0) before += _size * 0.26;
                w.Put(way * (-taken / 2 + before + w.Set.Width / 2), (1 - Out(k)) * _size * 0.7, 1, 1, 0, k * (1 - gone));
                before += w.Set.Width;
            }
            double high = Math.Max(1, _size * Mix(0.42, 1.7, Math.Clamp(taken / (_size * 1.5), 0, 1)) * Math.Max(0, open) * (1 - 0.7 * gone));
            var wide = Math.Max(high, (taken + _size * 1.5) * Math.Max(0, open) * (1 - gone) + high * gone);
            _shape.Rect = _inside.Rect = new Rect(-wide / 2, -high / 2, wide, high);
            _shape.RadiusX = _shape.RadiusY = _inside.RadiusX = _inside.RadiusY = high / 2;
            Root.Opacity = Math.Min(1, _stage.Phase(at, _comes, 0.15)) * (1 - _stage.Phase(at, _turn + 0.28, 0.14));
        }
    }
}
