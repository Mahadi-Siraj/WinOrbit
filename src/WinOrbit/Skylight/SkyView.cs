namespace WinOrbit.Skylight;

/// <summary>
/// The window onto the sky: which way it looks, and where things land on it. It turns with the sun, so a sunrise, a noon
/// and a sunset are all in view, and at midnight it looks to where the full moon and the winter's or summer's stars stand.
/// </summary>
internal sealed class SkyView
{
    /// <summary>The horizon, from the top.</summary>
    internal const double Horizon = 0.79;
    private const double Tallest = 74;      // degrees from the horizon to the top edge
    private const double Swing = 80, Side = 45, Dusk = -6;

    internal double Width { get; }
    internal double Height { get; }
    /// <summary>The way it looks, in degrees from north; may run past 360.</summary>
    internal double Bearing { get; }
    /// <summary>How far it has turned from its middle, to the right.</summary>
    internal double Turned { get; }
    private readonly double _focus, _sin, _cos;

    internal SkyView(SkyMath sky, double width, double height)
    {
        (Width, Height) = (width, height);
        var face = sky.South ? 180 : 0;
        Bearing = Look(sky);
        Turned = Bearing - face;
        (_sin, _cos) = (Math.Sin(Bearing * Aim.Rad), Math.Cos(Bearing * Aim.Rad));
        // Near the equator the noon sun would leave at the top, and so would a winter's full moon: step back a little.
        var top = Math.Tan(Math.Max(Tallest, sky.Moon.Height + 6) / 2 * Aim.Rad);
        var sun = 1 + Math.Max(0, sky.Sun.X * _sin + sky.Sun.Y * _cos);
        _focus = height * Horizon / (2 * Math.Max(top, sky.Sun.Z / sun * 1.09));
    }

    internal static double Look(SkyMath sky)
    {
        double face = sky.South ? 180 : 0, turn = Swing * Math.Sin(sky.Hour * Aim.Rad) * (sky.South ? 1 : -1);
        // Where the sun is out of view that way (long summer days), turn further, as much as it counts.
        var off = SkyMath.Wrap(sky.Sun.Bearing - face - turn);
        var counts = Smooth(-14, Dusk, sky.Sun.Height) * (1 - Smooth(55, 85, sky.Sun.Height));
        // Where the nights stay light it goes all the way round with the sun; elsewhere it is back in the middle by midnight.
        var late = Math.Abs(sky.Hour);
        if (sky.Lowest < Dusk) counts *= 1 - Smooth(140, 179, late);
        return face + turn + Math.Sign(off) * Math.Max(0, Math.Abs(off) - Side * Math.Cos(late / 2 * Aim.Rad)) * counts;
    }

    /// <summary>Where a direction lands. Null when it is behind.</summary>
    internal (double X, double Y)? Place(Aim a)
    {
        double ahead = a.X * _sin + a.Y * _cos, right = a.X * _cos - a.Y * _sin;
        if (ahead < -0.6) return null;
        var k = _focus * 2 / (1 + ahead);
        return (Width / 2 + k * right, Height * Horizon - k * a.Z);
    }

    /// <summary>The direction behind a point of the picture.</summary>
    internal Aim Through(double x, double y)
    {
        double u = (x - Width / 2) / _focus, v = (Height * Horizon - y) / _focus, r = (u * u + v * v) / 4;
        double ahead = (1 - r) / (1 + r), right = u / (1 + r);
        return new(ahead * _sin + right * _cos, ahead * _cos - right * _sin, v / (1 + r));
    }

    /// <summary>How many pixels a degree takes in the middle.</summary>
    internal double Degree => _focus * Aim.Rad;

    internal static double Smooth(double from, double to, double v) { v = Math.Clamp((v - from) / (to - from), 0, 1); return v * v * (3 - 2 * v); }
}
