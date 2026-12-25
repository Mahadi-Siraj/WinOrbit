using WinOrbit.Services;

namespace WinOrbit.Skylight;

/// <summary>A direction: x to the east, y to the north, z straight up (or, among the stars, along the sky's own axes).</summary>
internal readonly record struct Aim(double X, double Y, double Z)
{
    internal const double Rad = Math.PI / 180;

    /// <summary>Degrees above the horizon.</summary>
    internal double Height => Math.Asin(Math.Clamp(Z, -1, 1)) / Rad;
    /// <summary>Degrees from north, turning east.</summary>
    internal double Bearing => (Math.Atan2(X, Y) / Rad + 360) % 360;
    internal double Dot(Aim o) => X * o.X + Y * o.Y + Z * o.Z;
    /// <summary>Degrees between two directions.</summary>
    internal double From(Aim o) => Math.Acos(Math.Clamp(Dot(o), -1, 1)) / Rad;

    internal static Aim At(double bearing, double height) =>
        new(Math.Sin(bearing * Rad) * Math.Cos(height * Rad), Math.Cos(bearing * Rad) * Math.Cos(height * Rad), Math.Sin(height * Rad));

    /// <summary>A place among the stars, from its right ascension and declination in degrees.</summary>
    internal static Aim Star(double ra, double dec) => new(Math.Cos(ra * Rad) * Math.Cos(dec * Rad), Math.Sin(ra * Rad) * Math.Cos(dec * Rad), Math.Sin(dec * Rad));

    /// <summary>From the ecliptic, where the sun and the planets travel, to the sky's axes.</summary>
    internal static Aim Ecliptic(double x, double y, double z)
    {
        const double tilt = 23.4392911 * Rad;
        var r = Math.Sqrt(x * x + y * y + z * z);
        return new(x / r, (y * Math.Cos(tilt) - z * Math.Sin(tilt)) / r, (y * Math.Sin(tilt) + z * Math.Cos(tilt)) / r);
    }
}

internal enum Wanderer { Venus, Mars, Jupiter, Saturn }

/// <summary>
/// The whole sky over a place at a moment, worked out on this PC. The planets follow the mean orbits NASA's JPL publishes
/// for 1800 to 2050, good to a small part of a degree: far finer than a picture shows.
/// </summary>
internal sealed class SkyMath
{
    private const double Rad = Aim.Rad;
    private readonly double _sin, _cos, _slat, _clat;

    internal Aim Sun { get; }
    internal Aim Moon { get; }
    /// <summary>How far the moon is ahead of the sun, see <see cref="MoonMath.Ahead"/>.</summary>
    internal double Ahead { get; }
    /// <summary>The sun's hour angle in degrees: 0 when it is highest, -180 to 180.</summary>
    internal double Hour { get; }
    /// <summary>At noon the sun stands in the south here (else in the north).</summary>
    internal bool South { get; }

    /// <summary>The sun's height at midnight, its lowest.</summary>
    internal double Lowest { get; }

    internal SkyMath(DateTime utc, double lat, double lon)
    {
        var turned = 280.46061837 + 360.98564736629 * (utc - J2000).TotalDays + lon;
        (_sin, _cos, _slat, _clat) = (Math.Sin(turned * Rad), Math.Cos(turned * Rad), Math.Sin(lat * Rad), Math.Cos(lat * Rad));
        var (dec, equation) = SunMath.At(utc);
        Hour = Wrap((utc.TimeOfDay.TotalMinutes + equation + 4 * lon) / 4 - 180);
        South = lat >= dec;
        Lowest = Math.Abs(lat + dec) - 90;
        Sun = Up(Hour, dec);
        var (_, moon, above) = MoonMath.Longitudes(utc);
        var at = Over(Aim.Ecliptic(Math.Cos(moon * Rad) * Math.Cos(above * Rad), Math.Sin(moon * Rad) * Math.Cos(above * Rad), Math.Sin(above * Rad)));
        // The moon is so near that from the ground it stands up to a degree lower than from the earth's middle.
        Moon = Aim.At(at.Bearing, at.Height - 0.95 * Math.Cos(at.Height * Rad));
        Ahead = MoonMath.Ahead(utc);
    }

    private static readonly DateTime J2000 = new(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    internal static double Wrap(double degrees) => degrees - 360 * Math.Floor((degrees + 180) / 360);

    private Aim Up(double hour, double dec) => new(-Math.Cos(dec * Rad) * Math.Sin(hour * Rad),
        _clat * Math.Sin(dec * Rad) - _slat * Math.Cos(dec * Rad) * Math.Cos(hour * Rad), _slat * Math.Sin(dec * Rad) + _clat * Math.Cos(dec * Rad) * Math.Cos(hour * Rad));

    /// <summary>Where something among the stars stands over this place now.</summary>
    internal Aim Over(Aim star)
    {
        double toward = star.X * _cos + star.Y * _sin, east = star.Y * _cos - star.X * _sin;
        return new(east, _clat * star.Z - _slat * toward, _slat * star.Z + _clat * toward);
    }

    /// <summary>The other way: which place among the stars is in this direction.</summary>
    internal Aim Behind(Aim here)
    {
        double toward = _clat * here.Z - _slat * here.Y, z = _slat * here.Z + _clat * here.Y;
        return new(toward * _cos - here.X * _sin, toward * _sin + here.X * _cos, z);
    }

    /// <summary>Size of the orbit, roundness, tilt, mean longitude, nearest point and crossing point; then what each gains in a century.</summary>
    private static readonly double[][] Orbits =
    [
        [0.72333566, 0.00677672, 3.39467605, 181.97909950, 131.60246718, 76.67984255, 0.00000390, -0.00004107, -0.00078890, 58517.81538729, 0.00268329, -0.27769418],
        [1.52371034, 0.09339410, 1.84969142, -4.55343205, -23.94362959, 49.55953891, 0.00001847, 0.00007882, -0.00813131, 19140.30268499, 0.44441088, -0.29257343],
        [5.20288700, 0.04838624, 1.30439695, 34.39644051, 14.72847983, 100.47390909, -0.00011607, -0.00013253, -0.00183714, 3034.74612775, 0.21252668, 0.20469106],
        [9.53667594, 0.05386179, 2.48599187, 49.95424423, 92.59887831, 113.66242448, -0.00125060, -0.00050991, 0.00193609, 1222.49362201, -0.41897216, -0.28867794],
    ];
    private static readonly double[] Earth = [1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0, 0.00000562, -0.00004392, -0.01294668, 35999.37244981, 0.32327364, 0];

    /// <summary>Where a planet stands among the stars.</summary>
    internal static Aim Planet(Wanderer which, DateTime utc)
    {
        var t = (utc - J2000).TotalDays / 36525;
        var (x, y, z) = Round(Orbits[(int)which], t);
        var (ex, ey, ez) = Round(Earth, t);
        return Aim.Ecliptic(x - ex, y - ey, z - ez);
    }

    private static (double, double, double) Round(double[] o, double t)
    {
        double At(int i) => o[i] + o[i + 6] * t;
        double a = At(0), e = At(1), tilt = At(2) * Rad, peri = At(4) * Rad, node = At(5) * Rad, w = peri - node;
        var m = Wrap(At(3) - At(4)) * Rad;
        var far = m;
        for (var i = 0; i < 6; i++) far -= (far - e * Math.Sin(far) - m) / (1 - e * Math.Cos(far));
        double p = a * (Math.Cos(far) - e), q = a * Math.Sqrt(1 - e * e) * Math.Sin(far);
        double cw = Math.Cos(w), sw = Math.Sin(w), cn = Math.Cos(node), sn = Math.Sin(node), ci = Math.Cos(tilt), si = Math.Sin(tilt);
        return ((cw * cn - sw * sn * ci) * p + (-sw * cn - cw * sn * ci) * q, (cw * sn + sw * cn * ci) * p + (-sw * sn + cw * cn * ci) * q, sw * si * p + cw * si * q);
    }
}
