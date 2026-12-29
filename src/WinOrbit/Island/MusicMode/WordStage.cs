using System.Windows;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>Movements that swing and come to rest. They run from 0 to 1 and depend on nothing else, so a jump in the song lands right. Unit tested.</summary>
internal static class Swing
{
    /// <summary>From 0 to 1 like something on a spring: past the end, back, and still.</summary>
    internal static double Settle(double x, double swings) =>
        x <= 0 ? 0 : x >= 1 ? 1 : 1 - Math.Exp(-5 * x) * Math.Cos(2 * Math.PI * swings * x) * (1 - x * x * x);

    /// <summary>A push that dies away: 0 at both ends, first towards 1.</summary>
    internal static double Shake(double x, double swings) =>
        x is <= 0 or >= 1 ? 0 : Math.Exp(-4 * x) * Math.Sin(2 * Math.PI * swings * x) * (1 - x);

    /// <summary>How far a taut rope gives at <paramref name="x"/> when it is pressed at <paramref name="at"/>; both from 0 to 1 along it.</summary>
    internal static double Rope(double x, double at)
    {
        at = Math.Clamp(at, 0.001, 0.999);
        return Math.Clamp(x <= at ? x / at : (1 - x) / (1 - at), 0, 1);
    }

    /// <summary>Which word an orbit has turned to, with the step to the next one made just before that is sung.</summary>
    internal static double Turned(IReadOnlyList<SungWord> words, double at, double step)
    {
        var turned = 0.0;
        for (var i = 1; i < words.Count; i++)
        {
            if (step <= 0) { if (at >= words[i].At) turned++; continue; }
            var from = Math.Max(words[i - 1].At, words[i].At - step);
            var x = Math.Clamp((at - from) / Math.Max(0.01, words[i].At - from), 0, 1);
            turned += x * x * (3 - 2 * x);
        }
        return turned;
    }
}

/// <summary>A look whose words each move on their own.</summary>
internal abstract class WordStage : SceneStage
{
    protected sealed class Word
    {
        internal readonly StageWord Set;
        internal readonly SungWord Sung;
        /// <summary>Where it belongs, measured from the middle of the line.</summary>
        internal readonly Point Home;
        internal readonly ContainerVisual Root = new();
        private readonly ScaleTransform _scale = new();
        private readonly RotateTransform _turn = new();
        private readonly TranslateTransform _move = new();

        internal Word(StageWord set, SungWord sung, Point home)
        {
            (Set, Sung, Home) = (set, sung, home);
            Root.Transform = new TransformGroup { Children = { _scale, _turn, _move } };
        }

        internal Word Paint(Brush ink)
        {
            var drawn = new DrawingVisual();
            using (var dc = drawn.RenderOpen()) Set.Draw(dc, ink);
            Root.Children.Add(drawn);
            return this;
        }

        internal void Put(double x, double y, double wide, double tall, double angle, double opacity)
        {
            // Most words rest most of the time; setting the same again would still cost.
            var put = (x, y, wide, tall, angle, opacity);
            if (put == _put) return;
            _put = put;
            (_move.X, _move.Y, _scale.ScaleX, _scale.ScaleY, _turn.Angle) = (x, y, wide, tall, angle);
            Root.Opacity = Math.Clamp(opacity, 0, 1);
        }
        private (double, double, double, double, double, double) _put = (double.NaN, 0, 0, 0, 0, 0);
    }

    protected Point Middle => new(ActualWidth / 2, ActualHeight / 2);

    /// <summary>The line set in at most <paramref name="rows"/> rows, small enough to fit <paramref name="room"/>.</summary>
    /// <param name="rtl">Which way the whole line runs, when these are only some of its words.</param>
    protected Word[] Lay(IReadOnlyList<SungWord> words, double size, FontWeight weight, int rows, double room, FontStyle style = default, FontFamily? family = null, bool? rtl = null)
    {
        for (var again = false; ; again = true)
        {
            var gap = size * 0.26;
            var set = words.Select(w => new StageWord(w.Text, family ?? Family, weight, size, Dpi, style: style)).ToArray();
            var widths = set.Select(w => w.Width).ToArray();
            var row = SceneTiming.Rows(widths, gap, widths.Sum() + gap * (widths.Length - 1) <= room ? 1 : rows);
            var wide = new double[row[^1] + 1];
            for (var i = 0; i < set.Length; i++) wide[row[i]] += widths[i] + (wide[row[i]] > 0 ? gap : 0);
            if (!again && wide.Max() > room) { size *= room / wide.Max(); continue; }
            var mirror = rtl ?? RightToLeft(LyricTiming.Join(words.Select(w => w.Text))) ? -1 : 1;
            var laid = new Word[set.Length];
            var x = 0.0;
            for (var i = 0; i < set.Length; i++)
            {
                if (i == 0 || row[i] != row[i - 1]) x = -wide[row[i]] / 2;
                laid[i] = new Word(set[i], words[i], new Point((x + widths[i] / 2) * mirror, (row[i] - (wide.Length - 1) / 2.0) * size * 1.16));
                x += widths[i] + gap;
            }
            return laid;
        }
    }

    /// <summary>The words as large as they go in a box, in up to <paramref name="most"/> rows.</summary>
    protected Word[] Fill(IReadOnlyList<SungWord> words, Size room, double size, FontWeight weight, FontFamily family, int most = 3, FontStyle style = default, bool? rtl = null)
    {
        Word[]? best = null;
        for (var rows = 1; rows <= Math.Min(most, words.Count); rows++)
        {
            var laid = Lay(words, Math.Min(size, room.Height / (rows * 1.16)), weight, rows, room.Width, style, family, rtl);
            if (best is null || laid[0].Set.Size > best[0].Set.Size * 1.02) best = laid;
        }
        return best!;
    }

    internal static Geometry Heart(double r)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, r), true, true);
            c.BezierTo(new Point(-r * 1.9, -r * 0.2), new Point(-r * 0.9, -r * 1.5), new Point(0, -r * 0.45), true, true);
            c.BezierTo(new Point(r * 0.9, -r * 1.5), new Point(r * 1.9, -r * 0.2), new Point(0, r), true, true);
        }
        return g.Frozen();
    }

    protected static DrawingVisual Drawn(Action<DrawingContext> draw)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) draw(dc);
        return v;
    }
}
