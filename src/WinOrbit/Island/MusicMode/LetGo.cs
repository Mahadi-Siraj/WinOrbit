using System.Windows;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>A word on the screen: its middle, half its width and height, and how far it is turned.</summary>
internal readonly record struct LooseWord(double X, double Y, double HalfWidth, double HalfHeight, double Angle);

/// <summary>Where a word comes to rest, and how it gets there: a wait, a fall, one small bounce.</summary>
internal readonly record struct Landing(double X, double Y, double Angle, double Delay, double Fall, double Bounce, double Hop)
{
    internal double End => Delay + Fall + Hop;
}

/// <summary>
/// Pause the song and its words lose their hold: they fall and pile up on the line the song card stands on. Play lifts them
/// back. Where each one lands is worked out before the first one moves, so a pile never jitters and is always the same.
/// </summary>
internal static class LetGo
{
    internal const double Wait = 0.25, Rise = 0.35, MostLean = 12;
    internal const int Most = 40;
    private const double FullFall = 0.6, Spread = 0.16, Column = 4;

    /// <param name="floor">The line they land on, from the top.</param>
    internal static Landing[] Plan(IReadOnlyList<LooseWord> words, double width, double floor)
    {
        // The height of the pile so far, one column every few pixels.
        var pile = new double[Math.Max(1, (int)Math.Ceiling(width / Column) + 1)];
        Array.Fill(pile, floor);
        var pull = 2 * Math.Max(1, floor) / (FullFall * FullFall);
        var landings = new Landing[words.Count];
        var rank = 0;
        foreach (var i in Enumerable.Range(0, words.Count).OrderByDescending(i => words[i].Y + words[i].HalfHeight).ThenBy(i => i))
        {
            var (x, y, half, tall, _) = words[i];
            // A little to one side, so that words from one column don't make a tower.
            x += (i * 7 % 11 - 5) / 5.0 * Math.Min(half * 0.35, width * 0.02);
            x = half * 2 >= width ? width / 2 : Math.Clamp(x, half, width - half);
            int from = At(x - half), to = At(x + half), third = Math.Max(1, (to - from) / 3);
            // One end on something and the other not: it leans, as far as that may go.
            double left = Highest(from, Math.Min(from + third, to)), right = Highest(Math.Max(to - third, from), to);
            var lean = Math.Clamp(Math.Atan2(right - left, Math.Max(1, half * 1.4)) * 180 / Math.PI, -MostLean, MostLean);
            double slope = Math.Tan(lean * Math.PI / 180), thick = tall / Math.Cos(lean * Math.PI / 180);
            var rest = double.PositiveInfinity;
            for (var c = from; c <= to; c++) rest = Math.Min(rest, pile[c] - (c * Column - x) * slope);
            rest -= thick;
            // Posters stuck over each other were never a stack: such a word slides down in front, all the way.
            if (rest < y || Enumerable.Range(0, words.Count).Any(j => landings[j] != default && Over(words[i], words[j]))) (rest, lean, slope, thick) = (floor - tall, 0, 0, tall);
            // Already on the line or under it: it stays, and the others land on it.
            if (rest < y) (x, rest, lean) = (words[i].X, y, words[i].Angle);
            for (var c = At(x - half); c <= At(x + half); c++) pile[c] = Math.Min(pile[c], rest - thick + (c * Column - x) * slope);
            var drop = rest - y;
            var bounce = Math.Min(drop * 0.05, tall * 0.5);
            landings[i] = new Landing(x, rest, lean, Spread * rank++ / words.Count, Math.Sqrt(2 * drop / pull), bounce, 2 * Math.Sqrt(2 * bounce / pull));
        }
        return landings;

        static bool Over(LooseWord a, LooseWord b) =>
            a.HalfWidth + b.HalfWidth - Math.Abs(a.X - b.X) > Math.Min(a.HalfWidth, b.HalfWidth) / 2 && a.HalfHeight + b.HalfHeight - Math.Abs(a.Y - b.Y) > Math.Min(a.HalfHeight, b.HalfHeight) / 2;
        int At(double x) => Math.Clamp((int)Math.Round(x / Column), 0, pile.Length - 1);
        double Highest(int a, int b) { var top = pile[a]; for (var c = a; c <= b; c++) top = Math.Min(top, pile[c]); return top; }
    }

    /// <summary>How far a word is from its place, <paramref name="t"/> seconds after they let go.</summary>
    internal static (double X, double Y, double Turn) Pose(LooseWord word, Landing to, double t)
    {
        t -= to.Delay;
        if (t <= 0) return default;
        double dx = to.X - word.X, dy = to.Y - word.Y, turn = to.Angle - word.Angle;
        if (t < to.Fall)
        {
            var f = t / to.Fall;
            return (dx * f, dy * f * f, turn * f * f + 5 * Math.Sin(Math.PI * f) * (turn < 0 || turn == 0 && dx < 0 ? -1 : 1));
        }
        var hop = to.Hop <= 0 ? 1 : Math.Min(1, (t - to.Fall) / to.Hop);
        return (dx, dy - 4 * to.Bounce * hop * (1 - hop), turn);
    }

    /// <summary>What is left of the way when they are lifted back, <paramref name="t"/> seconds into it.</summary>
    internal static double Lifted(double t) => t >= Rise ? 0 : Math.Pow(1 - Math.Max(0, t) / Rise, 3);
}

/// <summary>Moves the words of a look down and back up, on its own clock: the song's stands still meanwhile.</summary>
internal sealed class WordFall
{
    private enum State { Home, Waiting, Falling, Down, Rising }

    private sealed record Piece(ContainerVisual Visual, Transform? Own, MatrixTransform Moved, Matrix Out, Matrix Back, LooseWord Word, Landing To);

    private readonly FrameLoop _loop;
    private Piece[] _pieces = [];
    private State _state;
    private double _t, _from;
    private bool _again;
    private LyricStage? _stage;
    private double _floor;

    internal WordFall() => _loop = new FrameLoop(Step, full: true);

    internal bool Away => _state is not State.Home;

    /// <summary>The song was paused.</summary>
    internal void Release(LyricStage stage, double floor)
    {
        (_stage, _floor) = (stage, floor);
        if (_state == State.Rising) { _again = true; return; }
        if (_state != State.Home) return;
        (_state, _t) = (State.Waiting, 0);
        _loop.Run(true);
    }

    /// <summary>It plays again.</summary>
    internal void Lift()
    {
        _again = false;
        if (_state == State.Waiting) Snap();
        if (_state is not (State.Falling or State.Down)) return;
        (_state, _from, _t) = (State.Rising, _t, 0);
        _loop.Run(true);
    }

    /// <summary>Home at once: another place in the song, another look or size.</summary>
    internal void Snap()
    {
        foreach (var p in _pieces) if (ReferenceEquals(p.Visual.Transform, Wrapped(p))) p.Visual.Transform = p.Own;
        _pieces = [];
        (_state, _again, _t) = (State.Home, false, 0);
        _loop.Run(false);
    }

    private static Transform? Wrapped(Piece p) => p.Visual.Transform is TransformGroup { Children: [.., var last] } g && ReferenceEquals(last, p.Moved) ? g : null;

    private void Step(double dt)
    {
        _t += dt;
        switch (_state)
        {
            case State.Waiting:
                if (_t < LetGo.Wait) return;
                if (!Take()) { Snap(); return; }
                (_state, _t) = (State.Falling, 0);
                break;
            case State.Falling:
                Pose(_t, 1);
                if (_t < _pieces.Max(p => p.To.End)) return;
                _state = State.Down;
                _loop.Run(false);
                break;
            case State.Rising:
                if (_t < LetGo.Rise) { Pose(_from, LetGo.Lifted(_t)); return; }
                var again = _again;
                Snap();
                if (again) Release(_stage!, _floor);
                break;
        }
    }

    private void Pose(double t, double left)
    {
        foreach (var p in _pieces)
        {
            var (x, y, turn) = LetGo.Pose(p.Word, p.To, t);
            var move = Matrix.Identity;
            move.RotateAt(turn * left, p.Word.X, p.Word.Y);
            move.Translate(x * left, y * left);
            // The move is worked out on the whole stage; the word may sit in something that is itself moved or scaled.
            p.Moved.Matrix = p.Out * move * p.Back;
        }
    }

    /// <summary>Picks up the words that can be seen now, and works out where they go.</summary>
    private bool Take()
    {
        var stage = _stage!;
        var found = new List<(ContainerVisual Visual, Matrix Out, Matrix Back, LooseWord Word)>();
        foreach (var (visual, width, height) in stage.Loose())
        {
            if (Seen(visual, stage) < 0.12 || VisualTreeHelper.GetParent(visual) is not Visual parent) continue;
            if (visual.TransformToAncestor(stage) is not Transform all) continue;
            var up = ReferenceEquals(parent, stage) ? Matrix.Identity : (parent.TransformToAncestor(stage) as Transform)?.Value ?? Matrix.Identity;
            if (!up.HasInverse) continue;
            var m = all.Value;
            var middle = m.Transform(new Point());
            double wide = Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12), high = Math.Sqrt(m.M21 * m.M21 + m.M22 * m.M22);
            var back = up;
            back.Invert();
            found.Add((visual, up, back, new LooseWord(middle.X, middle.Y, width / 2 * wide, height / 2 * high, Math.Atan2(m.M12, m.M11) * 180 / Math.PI)));
            if (found.Count == LetGo.Most) break;
        }
        if (found.Count == 0) return false;
        var landings = LetGo.Plan(found.ConvertAll(f => f.Word), stage.ActualWidth, Math.Min(_floor, stage.ActualHeight));
        _pieces = found.Select((f, i) => new Piece(f.Visual, f.Visual.Transform, new MatrixTransform(), f.Out, f.Back, f.Word, landings[i])).ToArray();
        foreach (var p in _pieces)
        {
            var group = new TransformGroup();
            if (p.Own is not null) group.Children.Add(p.Own);
            group.Children.Add(p.Moved);
            p.Visual.Transform = group;
        }
        return true;
    }

    private static double Seen(Visual visual, Visual stage)
    {
        var seen = 1.0;
        for (DependencyObject? v = visual; v is not null && !ReferenceEquals(v, stage); v = VisualTreeHelper.GetParent(v))
            if (v is ContainerVisual c) seen *= c.Opacity;
        return seen;
    }
}
