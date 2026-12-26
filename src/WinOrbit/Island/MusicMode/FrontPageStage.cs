using System.Windows;
using System.Windows.Media;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// Front Page: every line is set like the cover of a magazine, big capitals with little italics between them, and a
/// marker in the cover's colour goes over the word that is held longest. A chorus is laid out the same every time.
/// </summary>
internal sealed class FrontPageStage : SceneStage
{
    private const double Big = 104, Little = 50;
    private static readonly FontFamily Serif = new("Sitka Display, Constantia, Georgia");

    protected override Scene Make(int line) => new Page(this, line);

    /// <summary>How many rows a line of this many words makes.</summary>
    internal static int RowsFor(int words) => Math.Clamp((words + 2) / 3, 1, 4);

    internal override IEnumerable<(ContainerVisual Word, double Width, double Height)> Loose() => Shown.Values.OfType<Page>().SelectMany(p => p.Loose);

    private sealed class Page : Scene
    {
        internal readonly List<(ContainerVisual, double, double)> Loose = [];
        private readonly record struct Word(double At, double End, ContainerVisual Visual, ScaleTransform Scale, TranslateTransform Move, double Y, RectangleGeometry? Marker, Rect Mark, bool Loud);

        private readonly FrontPageStage _stage;
        private readonly Word[] _words;
        private readonly ScaleTransform _scale = new();
        private readonly double _turn, _unit, _fit;

        internal Page(FrontPageStage stage, int index)
        {
            _stage = stage;
            var line = stage.Maps[index];
            _turn = stage.Turn(index);
            _unit = stage.Unit;
            var seed = Hash(line.Text);
            double dpi = stage.Dpi, gap = 26 * _unit;
            var large = SceneTiming.Large(line.Words);
            var held = SceneTiming.Held(line.Words, large, true);
            var set = new StageWord[line.Words.Count];
            var widths = new double[set.Length];
            for (var i = 0; i < set.Length; i++)
            {
                var text = line.Words[i].Text;
                set[i] = large[i]
                    ? new StageWord(text.ToUpperInvariant(), stage.Family, FontWeights.ExtraBold, (i == held ? Big * 1.12 : Big) * _unit, dpi, -0.045)
                    : new StageWord(text.ToLowerInvariant(), Serif, FontWeights.Normal, Little * _unit, dpi, 0, FontStyles.Italic);
                widths[i] = set[i].Width + (i == held ? set[i].Size * 0.36 : 0);
            }
            int[] rows = [];
            double[] wide = [], tall = [];
            // More rows when that lets the words be clearly larger: long words, or a tall window.
            for (var most = RowsFor(set.Length); most <= Math.Min(set.Length, 5); most++)
            {
                var tried = SceneTiming.Rows(widths, gap, most);
                double[] w = new double[tried[^1] + 1], t = new double[w.Length];
                for (var i = 0; i < set.Length; i++)
                {
                    w[tried[i]] += widths[i] + (w[tried[i]] > 0 ? gap : 0);
                    t[tried[i]] = Math.Max(t[tried[i]], set[i].Size * (i == held ? 1.16 : 0.94));
                }
                var fit = Math.Min(1.35, Math.Min(stage.ActualWidth * 0.84 / w.Max(), stage.ActualHeight * 0.56 / t.Sum()));
                if (rows.Length == 0 || fit > _fit * 1.15) (rows, wide, tall, _fit) = (tried, w, t, fit);
            }
            var height = tall.Sum();

            var accent = stage.Accent with { A = 255 };
            if (ColorMath.IsColourless(accent)) accent = Colors.White;
            else for (var k = 0; k < 12 && ColorMath.Contrast(accent, Colors.Black) < 5; k++) accent = ColorMath.Lerp(accent, Colors.White, 0.1);
            var rtl = RightToLeft(line.Text);
            _words = new Word[set.Length];
            double x = 0, top = -height / 2;
            for (var i = 0; i < set.Length; i++)
            {
                var row = rows[i];
                if (i == 0 || row != rows[i - 1])
                {
                    if (i > 0) top += tall[row - 1];
                    // Rows step a little to one side or the other, the way a designer would hang them.
                    var slack = Math.Min(70 * _unit, (wide.Max() - wide[row]) / 2);
                    x = -wide[row] / 2 + slack * ((seed >> (row * 4)) % 3 - 1.0);
                }
                var visual = new ContainerVisual { Opacity = 0 };
                RectangleGeometry? marker = null;
                Rect mark = default;
                var ink = Colors.White;
                if (i == held)
                {
                    var size = set[i].Size;
                    mark = new Rect(-widths[i] / 2, -size * 0.52, widths[i], size * 1.02);
                    marker = new RectangleGeometry();
                    var pen = new DrawingVisual { Clip = marker };
                    using (var dc = pen.RenderOpen()) dc.DrawRoundedRectangle(Paint(accent), null, mark, size * 0.16, size * 0.16);
                    visual.Children.Add(pen);
                    ink = SurfaceTokens.OnAccent(accent);
                }
                var letters = new DrawingVisual();
                using (var dc = letters.RenderOpen()) set[i].Draw(dc, Paint(ink));
                visual.Children.Add(letters);
                // Words of one row stand on one line, whatever their size.
                var y = top + tall[row] * 0.5 + (set.Where((_, k) => rows[k] == row).Max(w => w.Size) - set[i].Size) * 0.35;
                var scale = new ScaleTransform();
                var move = new TranslateTransform((x + widths[i] / 2) * (rtl ? -1 : 1), y);
                visual.Transform = new TransformGroup { Children = { scale, move } };
                x += widths[i] + gap;
                Root.Children.Add(visual);
                Loose.Add((visual, widths[i], i == held ? mark.Height : Tall(set[i])));
                _words[i] = new Word(line.Words[i].At, line.Words[i].End, visual, scale, move, y, marker, mark, i == held);
            }
            Root.Transform = new TransformGroup { Children = { _scale, new TranslateTransform(stage.ActualWidth / 2, stage.ActualHeight * 0.52).Frozen() } };
        }

        internal override void Set(double at)
        {
            var gone = _stage.Phase(at, _turn, 0.28);
            Root.Opacity = 1 - gone;
            _scale.ScaleX = _scale.ScaleY = _fit * Mix(1, 0.96, Out(gone));
            foreach (var w in _words)
            {
                var come = _stage.Phase(at, w.At, 0.24);
                var ink = _stage.Phase(at, w.At, 0.1);
                w.Visual.Opacity = ink * (w.Loud ? 1 : Mix(1, 0.8, _stage.Phase(at, w.End, 0.4)));
                w.Scale.ScaleX = w.Scale.ScaleY = Mix(1.1, 1, Out(come));
                w.Move.Y = w.Y + 16 * _unit * (1 - Out(come));
                if (w.Marker is { } marker) marker.Rect = w.Mark with { Width = w.Mark.Width * Out(_stage.Phase(at, w.At, 0.22)) };
            }
        }
    }
}
