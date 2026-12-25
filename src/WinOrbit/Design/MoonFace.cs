using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinOrbit.Design;

/// <summary>
/// Draws the moon: its seas where they really are, craters and rays, and sunlight falling on it from the side the phase says,
/// so the hills throw shadows along the edge of the night. The ground is made once (about a tenth of a second, off the
/// screen's thread) and kept; lighting it for another phase takes a few milliseconds.
/// </summary>
internal static class MoonFace
{
    internal const int Side = 320;
    private const double Radius = Side / 2.0 - 1;

    /// <summary>The dark seas: latitude, longitude (east positive), size in degrees, how dark.</summary>
    private static readonly (double Lat, double Lon, double Size, double Dark)[] Seas =
    [
        (33, -16, 17, 1), (27, 18, 10, 1), (9, 30, 12, 1), (2, 37, 7, 0.8), (17, 59, 7, 1), (-5, 51, 9, 0.9), (-13, 50, 5, 0.6), (-15, 35, 5.5, 0.9), (-21, -15, 10, 0.85),
        (-24, -39, 6.5, 0.95), (22, -56, 15, 0.9), (6, -52, 14, 0.9), (38, -55, 10, 0.7), (-9, -45, 9, 0.75), (57, -25, 5, 0.6), (58, -8, 5, 0.65), (57, 8, 5, 0.65), (55, 24, 5, 0.6),
        (13, 4, 4.5, 0.8), (-10, -23, 7, 0.9), (7, -30, 9, 0.75), (2, 1, 4, 0.5), (45, -32, 6, 0.8), (38, 28, 5, 0.5), (51.6, -9.4, 1.7, 1), (-5.5, -68, 3, 1), (-3, 86, 5, 0.7), (13, 86, 5, 0.6)
    ];

    /// <summary>Bright young craters: latitude, longitude, size of the bright spot, how far their rays reach (degrees).</summary>
    private static readonly (double Lat, double Lon, double Size, double Rays)[] Bright =
    [
        (-43, -11, 2.6, 60), (10, -20, 2.2, 16), (8, -38, 1.4, 12), (24, -47, 1.5, 8), (16, 47, 1.2, 9), (-9, 61, 2.2, 6), (-11, -61, 1, 8), (32, 1, 1, 4)
    ];

    private sealed record Ground(float[] Shade, float[] East);
    private static Task<Ground>? _ground;

    /// <summary>Whether the ground is made. Until then <paramref name="then"/> is kept and called (on another thread) when it is.</summary>
    internal static bool Ready(Action? then)
    {
        _ground ??= Task.Run(Make);
        if (_ground.IsCompletedSuccessfully) return true;
        if (then is not null) _ground.ContinueWith(_ => then(), TaskContinuationOptions.OnlyOnRanToCompletion);
        return false;
    }

    /// <summary>Lights the moon for a phase into <paramref name="into"/> (premultiplied, <see cref="Side"/> squared).</summary>
    /// <param name="ahead">Degrees the moon is ahead of the sun, see <c>MoonMath.Ahead</c>.</param>
    /// <param name="south">Seen from the south: turned half around.</param>
    internal static void Light(int[] into, double ahead, bool south)
    {
        var ground = (_ground ??= Task.Run(Make)).GetAwaiter().GetResult();
        double sunX = Math.Sin(ahead * Math.PI / 180), sunZ = -Math.Cos(ahead * Math.PI / 180);
        // The side turned from the sun is lit a little by the earth, most when the moon is a thin crescent.
        var earth = 0.05 + 0.09 * (1 + Math.Cos(ahead * Math.PI / 180)) / 2;
        for (var py = 0; py < Side; py++)
            for (var px = 0; px < Side; px++)
            {
                var to = south ? (Side - 1 - py) * Side + Side - 1 - px : py * Side + px;
                double x = (px + 0.5 - Side / 2.0) / Radius, y = (Side / 2.0 - py - 0.5) / Radius, r2 = x * x + y * y;
                var cover = Math.Clamp((1 - Math.Sqrt(r2)) * Radius + 0.5, 0, 1);
                if (cover <= 0) { into[to] = 0; continue; }
                var z = Math.Sqrt(Math.Max(0, 1 - r2));
                var i = py * Side + px;
                // Slopes only matter where the light comes in low: at full moon there are no shadows.
                var sun = x * sunX + z * sunZ;
                var low = 1 - Math.Clamp(Math.Abs(sun) * 1.6, 0, 1);
                var lit = Smooth(-0.03, 0.2, sun + ground.East[i] * sunX * (0.15 + 0.85 * low));
                var shade = ground.Shade[i];
                var day = shade * (0.62 + 0.38 * Math.Sqrt(Math.Max(0, sun))) * lit;
                var night = shade * earth;
                double bright = Math.Min(1, day + night * (1 - lit)), alpha = cover * (0.66 + 0.34 * lit);
                into[to] = Pack(alpha, bright * (0.98 + 0.02 * lit), bright * 0.975, bright * (0.93 + 0.12 * (1 - lit)));
            }
    }

    private static int Pack(double a, double r, double g, double b) =>
        (int)(a * 255 + 0.5) << 24 | (int)(Math.Min(1, r) * a * 255 + 0.5) << 16 | (int)(Math.Min(1, g) * a * 255 + 0.5) << 8 | (int)(Math.Min(1, b) * a * 255 + 0.5);

    private static double Smooth(double from, double to, double v) { v = Math.Clamp((v - from) / (to - from), 0, 1); return v * v * (3 - 2 * v); }

    private static (double X, double Y, double Z) Spot(double lat, double lon)
    {
        double a = lat * Math.PI / 180, o = lon * Math.PI / 180;
        return (Math.Cos(a) * Math.Sin(o), Math.Sin(a), Math.Cos(a) * Math.Cos(o));
    }

    private static Ground Make()
    {
        float[] shade = new float[Side * Side], high = new float[Side * Side], east = new float[Side * Side];
        var seas = Seas.Select(s => (At: Spot(s.Lat, s.Lon), Size: s.Size * Math.PI / 180, s.Dark)).ToArray();
        var bright = Bright.Select(s => (At: Spot(s.Lat, s.Lon), Size: s.Size * Math.PI / 180, Rays: s.Rays * Math.PI / 180)).ToArray();
        var craters = Craters();
        for (var py = 0; py < Side; py++)
            for (var px = 0; px < Side; px++)
            {
                double x = (px + 0.5 - Side / 2.0) / Radius, y = (Side / 2.0 - py - 0.5) / Radius, r2 = x * x + y * y;
                if (r2 > 1.03) continue;
                if (r2 > 0.9995) { var s = Math.Sqrt(0.9995 / r2); (x, y, r2) = (x * s, y * s, 0.9995); }
                var z = Math.Sqrt(1 - r2);
                double rough = Noise(x * 5, y * 5, z * 5, 4), fine = Noise(x * 17 + 9, y * 17, z * 17, 3);
                // Seas: pools that run into each other where they lie close, with ragged shores.
                double pool = 0, depth = 0;
                foreach (var s in seas)
                {
                    var away = Math.Acos(Math.Clamp(x * s.At.X + y * s.At.Y + z * s.At.Z, -1, 1)) / s.Size;
                    if (away > 2.4) continue;
                    var here = Math.Exp(-away * away * 1.1);
                    pool += here;
                    depth += here * s.Dark;
                }
                var shore = Noise(x * 11 + 30, y * 11, z * 11, 4) - 0.5;
                var sea = pool <= 0 ? 0 : Smooth(0.2, 0.52, pool + shore * 0.5 + (rough - 0.5) * 0.35) * (0.35 + 0.65 * depth / pool);
                var tone = 0.8 + (rough - 0.5) * 0.24 + (fine - 0.5) * 0.22 + shore * 0.1;
                tone += (0.43 + (rough - 0.5) * 0.2 + shore * 0.16 - tone) * sea;
                foreach (var b in bright)
                {
                    var away = Math.Acos(Math.Clamp(x * b.At.X + y * b.At.Y + z * b.At.Z, -1, 1));
                    if (away > b.Rays) continue;
                    // Rays: thin streaks fanning out, fading with distance.
                    var turn = Math.Atan2(y - b.At.Y, x - b.At.X);
                    var streak = Math.Pow(Noise(Math.Cos(turn) * 5 + 40, Math.Sin(turn) * 5, b.At.X * 9, 3), 2.2) * 1.5;
                    tone += (1 - Smooth(0, b.Rays, away)) * streak * 0.24 + (1 - Smooth(b.Size * 0.6, b.Size * 1.5, away)) * 0.22;
                }
                var height = (rough * 0.5 + fine * 0.32) * (1 - 0.75 * sea);
                foreach (var c in craters)
                {
                    double dx = x - c.X, dy = y - c.Y, dz = z - c.Z, d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 > c.R * c.R * 1.9) continue;
                    var d = Math.Sqrt(d2) / c.R;      // a bowl with a raised rim
                    height += (d < 1 ? -0.75 + 1.25 * d * d * d : 0.5 * (1 - Smooth(1, 1.38, d))) * c.R * 7 * (1 - 0.7 * sea);
                }
                shade[py * Side + px] = (float)Math.Clamp(tone, 0.2, 1);
                high[py * Side + px] = (float)height;
            }
        for (var py = 1; py < Side - 1; py++)
            for (var px = 1; px < Side - 1; px++)
            {
                var i = py * Side + px;
                if (shade[i] <= 0 || shade[i - 1] <= 0 || shade[i + 1] <= 0) continue;
                east[i] = Math.Clamp((high[i - 1] - high[i + 1]) * 3.2f, -0.6f, 0.6f);
            }
        return new Ground(shade, east);
    }

    /// <summary>A few hundred craters, the same ones every time; many small, few large, more in the rough south.</summary>
    private static (double X, double Y, double Z, double R)[] Craters()
    {
        var dice = new Random(1969);
        var all = new (double, double, double, double)[420];
        for (var i = 0; i < all.Length; i++)
        {
            double y = dice.NextDouble() * 1.9 - 0.95, x;
            if (y > 0.1 && dice.NextDouble() < 0.45) y = -y;
            var across = Math.Sqrt(1 - y * y);
            x = (dice.NextDouble() * 1.94 - 0.97) * across;
            all[i] = (x, y, Math.Sqrt(Math.Max(0, 1 - x * x - y * y)), 0.013 + 0.06 * Math.Pow(dice.NextDouble(), 4));
        }
        return all;
    }

    internal static double Noise(double x, double y, double z, int octaves)
    {
        double sum = 0, size = 0.5, all = 0;
        for (var o = 0; o < octaves; o++)
        {
            sum += Value(x, y, z) * size;
            all += size;
            (x, y, z, size) = (x * 2.03 + 11, y * 2.03 + 5, z * 2.03 + 3, size * 0.5);
        }
        return sum / all;
    }

    private static double Value(double x, double y, double z)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y), iz = (int)Math.Floor(z);
        double fx = x - ix, fy = y - iy, fz = z - iz;
        (fx, fy, fz) = (fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy), fz * fz * (3 - 2 * fz));
        double a = Mix(Mix(Hash(ix, iy, iz), Hash(ix + 1, iy, iz), fx), Mix(Hash(ix, iy + 1, iz), Hash(ix + 1, iy + 1, iz), fx), fy);
        double b = Mix(Mix(Hash(ix, iy, iz + 1), Hash(ix + 1, iy, iz + 1), fx), Mix(Hash(ix, iy + 1, iz + 1), Hash(ix + 1, iy + 1, iz + 1), fx), fy);
        return Mix(a, b, fz);
    }

    private static double Mix(double a, double b, double t) => a + (b - a) * t;

    private static double Hash(int x, int y, int z)
    {
        unchecked
        {
            var h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)z * 2147483647u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (double)0xFFFFFF;
        }
    }
}
