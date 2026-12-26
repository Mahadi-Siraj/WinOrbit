namespace WinOrbit.Design;

/// <summary>
/// The maths behind how things feel under the pointer: rubber-band edges, squash and stretch, press depth and
/// where a flicked switch lands. Pure functions, so every one is unit-tested; <see cref="Touch"/> and the island
/// apply them to real controls, and <see cref="Springs"/> does the moving.
/// </summary>
internal static class Physics
{
    /// <summary>The soft S-curve from 0 to 1; <paramref name="t"/> is not clamped.</summary>
    internal static double Smooth(double t) => t * t * (3 - 2 * t);

    /// <summary>0 up to <paramref name="from"/>, 1 from <paramref name="to"/> on, the soft S-curve between.</summary>
    internal static double Smooth(double from, double to, double v) => Smooth(Math.Clamp((v - from) / (to - from), 0, 1));

    /// <summary>Quick away, gently into place (a cubic).</summary>
    internal static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);

    /// <summary>
    /// Rubber-band resistance: how far something follows when pulled <paramref name="overshoot"/> past its end.
    /// It follows almost one-to-one at first, then harder and harder, and can never pass <paramref name="limit"/>
    /// (the same curve scroll views use when you pull past their edge). The sign follows the pull.
    /// </summary>
    internal static double RubberBand(double overshoot, double limit, double stiffness = 0.55)
    {
        if (limit <= 0 || overshoot == 0 || double.IsNaN(overshoot)) return 0;
        var a = Math.Abs(overshoot);
        return Math.Sign(overshoot) * (1 - 1 / (a * stiffness / limit + 1)) * limit;
    }

    /// <summary>
    /// A value that moves freely between <paramref name="min"/> and <paramref name="max"/> and stretches past
    /// either end with rubber-band resistance (at most <paramref name="limit"/> beyond it).
    /// </summary>
    internal static double Resist(double value, double min, double max, double limit)
    {
        if (value < min) return min + RubberBand(value - min, limit);
        if (value > max) return max + RubberBand(value - max, limit);
        return value;
    }

    /// <summary>
    /// Squash and stretch from speed (pixels per second): a fast-moving droplet gets longer along its path and
    /// a little thinner across it, keeping roughly the same area. Capped at <paramref name="max"/> stretch.
    /// </summary>
    internal static (double Along, double Across) Stretch(double speed, double max = 0.28)
    {
        if (double.IsNaN(speed)) return (1, 1);
        var s = Math.Min(max, Math.Abs(speed) / 4000.0);
        return (1 + s, 1 / (1 + s * 0.6));
    }

    /// <summary>
    /// How far a control shrinks when pressed: its edges sink by about <paramref name="depth"/> pixels whatever
    /// its size, so a big tile barely moves and a small button visibly dips (kept between 0.86 and 0.975).
    /// </summary>
    internal static double PressScale(double size, double depth = 4)
        => Math.Clamp(1 - 2 * depth / Math.Max(size, 1), 0.86, 0.975);

    /// <summary>
    /// Where a dragged switch knob lands when let go: a clear flick decides by its direction, otherwise it goes
    /// to whichever side its centre is nearer. <paramref name="fraction"/> is 0 (off) to 1 (on); velocity is px/s.
    /// </summary>
    internal static bool SwitchLands(double fraction, double velocity)
        => Math.Abs(velocity) >= 260 ? velocity > 0 : fraction >= 0.5;

    /// <summary>
    /// Pointer speed from two samples, smoothed so one jittery mouse report can't fling something across the
    /// screen: the newest sample counts for <paramref name="weight"/>, the running speed for the rest.
    /// </summary>
    internal static double Velocity(double previous, double distance, double seconds, double weight = 0.6)
    {
        if (seconds <= 0.0005) return previous;
        var now = distance / Math.Min(seconds, 0.1);
        return previous * (1 - weight) + now * weight;
    }

    /// <summary>
    /// How much longer a drop gets the way it moves, as a share of its length and with the direction's sign: hardly at a
    /// walking pace, towards <paramref name="most"/> when flung.
    /// </summary>
    internal static double Flow(double speed, double most) =>
        double.IsNaN(speed) ? 0 : Math.CopySign(most * (1 - Math.Exp(-Math.Abs(speed) / 1400)), speed);

    /// <summary>
    /// One step of something hanging from a moving hand: it trails behind <paramref name="speed"/> (px/s, to the right)
    /// and swings a few times when the hand stops. Angles in degrees, clockwise; never past 24.
    /// </summary>
    internal static (double Angle, double Turning) Swing(double angle, double turning, double speed, double seconds)
    {
        const double most = 24, stiffness = 110, drag = 6.5;
        var trail = double.IsNaN(speed) ? 0 : most * 0.8 * Math.Tanh(speed / 1500);
        for (var left = Math.Clamp(seconds, 0, 0.1); left > 0; left -= 0.004)
        {
            var dt = Math.Min(left, 0.004);
            turning += (stiffness * (trail - angle) - drag * turning) * dt;
            angle += turning * dt;
        }
        return Math.Abs(angle) > most ? (Math.CopySign(most, angle), 0) : (angle, turning);
    }

    /// <summary>Where the hand must be for <see cref="Magnet"/> to give <paramref name="value"/>, so that picking something up near the magnet doesn't move it.</summary>
    internal static double Unmagnet(double value, double hold, double reach)
    {
        var a = Math.Abs(value);
        if (a == 0 || a >= reach || double.IsNaN(a)) return value;
        double low = hold, high = reach;
        for (var i = 0; i < 24; i++)
        {
            var middle = (low + high) / 2;
            if (Magnet(middle, hold, reach) < a) low = middle; else high = middle;
        }
        return Math.CopySign(high, value);
    }

    /// <summary>
    /// A magnet at 0. Closer than <paramref name="hold"/> it holds on; from there out to <paramref name="reach"/> it
    /// draws things in, the nearer the harder, without a jump anywhere; further away the value is left as it is.
    /// </summary>
    internal static double Magnet(double value, double hold, double reach)
    {
        var a = Math.Abs(value);
        if (a <= hold) return 0;
        if (a >= reach || double.IsNaN(a)) return value;
        // A cubic from (hold, 0) to (reach, reach) that leaves the middle gently and joins the hand at its own speed.
        double t = (a - hold) / (reach - hold), leave = 0.5, join = (reach - hold) / reach;
        var pulled = reach * ((t * t * t - 2 * t * t + t) * leave + (3 - 2 * t) * t * t + (t * t * t - t * t) * join);
        return Math.CopySign(pulled, value);
    }

    /// <summary>
    /// Where something let go at <paramref name="speed"/> (px/s) comes to rest: where it is, unless it was clearly thrown.
    /// A throw never leaves the range, and one that would end near the middle stops exactly there when
    /// <paramref name="catches"/> is above 0.
    /// </summary>
    internal static double Throw(double at, double speed, double min, double max, double catches)
    {
        var to = Math.Clamp(Math.Abs(speed) < 350 || double.IsNaN(speed) ? at : at + speed * 0.16, Math.Min(min, max), max);
        return Math.Abs(to) <= catches ? 0 : to;
    }
}
