using System.Threading.Tasks;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Skylight;

/// <summary>Paints the sky into pixels: the air's colours for the sun's height, the light around the sun, the moon as it is lit, planets, stars and the Milky Way.</summary>
internal static class SkyPaint
{
    /// <summary>The sun's height, then the air at the horizon, a hand above it, half way up and overhead.</summary>
    private static readonly (double Sun, uint Low, uint Hand, uint Half, uint Top)[] Air =
    [
        (-18, 0x101630, 0x0B1025, 0x070A19, 0x04050F),
        (-12, 0x222A50, 0x161D40, 0x0C1230, 0x070A1C),
        (-7, 0x5B5277, 0x37407A, 0x1D2A5C, 0x0E1536),
        (-3, 0xA48299, 0x7274A6, 0x3D558F, 0x1A2B60),
        (1, 0xD3AFA4, 0xA3A7C6, 0x6488BF, 0x2F5095),
        (7, 0xDDD2C6, 0xB3CADF, 0x74A3D8, 0x386AB4),
        (25, 0xD4E4EF, 0xABCFEC, 0x6BA7E1, 0x2D6CBF),
        (65, 0xCCE2F2, 0x9FCAEE, 0x5D9FE0, 0x2463B8),
    ];
    private static readonly double[] Steps = [0, 10, 34, 90];

    /// <summary>The colour of the clear air at a height (degrees), away from the sun.</summary>
    internal static (double R, double G, double B) Clear(double sun, double height)
    {
        var i = 1;
        while (i < Air.Length - 1 && Air[i].Sun < sun) i++;
        var (a, b) = (Air[i - 1], Air[i]);
        var t = Math.Clamp((sun - a.Sun) / (b.Sun - a.Sun), 0, 1);
        var j = height < Steps[1] ? 0 : height < Steps[2] ? 1 : 2;
        var u = Math.Clamp((height - Steps[j]) / (Steps[j + 1] - Steps[j]), 0, 1);
        uint[] from = [a.Low, a.Hand, a.Half, a.Top], to = [b.Low, b.Hand, b.Half, b.Top];
        double Part(int shift) => Between(Between(from[j] >> shift & 255, to[j] >> shift & 255, t), Between(from[j + 1] >> shift & 255, to[j + 1] >> shift & 255, t), u);
        return (Part(16), Part(8), Part(0));
    }

    private static double Between(double a, double b, double t) => a + (b - a) * t;
    private static double Smooth(double a, double b, double v) => SkyView.Smooth(a, b, v);

    /// <summary>The low sun's own colour: white by day, gold in the evening, red at the end.</summary>
    internal static (double R, double G, double B) SunLight(double height)
    {
        double gold = 1 - Smooth(4, 26, height), red = 1 - Smooth(-5, 5, height);
        return (255, 250 - 48 * gold - 78 * red, 236 - 100 * gold - 62 * red);
    }

    /// <summary>The colour at a direction, sun's light included, without disc, moon or stars. Slow but exact: for the hills and the writing.</summary>
    internal static Color At(SkyMath sky, Aim a)
    {
        var (r, g, b) = Clear(sky.Sun.Height, Math.Max(0, a.Height));
        var glow = new Glow(sky);
        glow.Add(a.X, a.Y, a.Z, ref r, ref g, ref b);
        return Color.FromRgb(Byte(r), Byte(g), Byte(b));
    }

    private static byte Byte(double v) => (byte)Math.Clamp(v + 0.5, 0, 255);

    /// <summary>The sun's light in the air: a warm band along the horizon on its side, and a halo around it.</summary>
    private readonly struct Glow
    {
        private readonly Aim _sun;
        private readonly double _sunX, _sunY, _band, _halo, _r, _g, _b, _moon;
        private readonly Aim _moonAt;

        internal Glow(SkyMath sky)
        {
            _sun = sky.Sun;
            var h = _sun.Height;
            var flat = Math.Max(1e-6, Math.Sqrt(_sun.X * _sun.X + _sun.Y * _sun.Y));
            (_sunX, _sunY) = (_sun.X / flat, _sun.Y / flat);
            _band = Smooth(-15, -4, h) * (1 - Smooth(3, 22, h)) * 0.92;
            _halo = Smooth(-9, 1, h) * (0.62 + 0.2 * Smooth(6, 30, h));
            (_r, _g, _b) = SunLight(h);
            _moonAt = sky.Moon;
            _moon = Smooth(-2, 8, _moonAt.Height) * MoonLit(sky.Ahead) * (1 - Smooth(-10, -2, h));
        }

        internal void Add(double x, double y, double z, ref double r, ref double g, ref double b)
        {
            if (_band > 0)
            {
                var flat = Math.Max(1e-6, Math.Sqrt(x * x + y * y));
                var aside = 1 - (x * _sunX + y * _sunY) / flat;
                var near = _band * Math.Exp(-Math.Max(0, z) * 7.5) / (1 + aside * aside * 5 + aside * 1.4);
                r += (_r - r) * near; g += (_g * 0.8 - g) * near; b += (_b * 0.62 - b) * near;
            }
            if (_halo > 0)
            {
                var away = 1 - (x * _sun.X + y * _sun.Y + z * _sun.Z);
                var ring = _halo * (0.34 / (1 + away * 22) + 0.66 / (1 + away * away * 90000 + away * 260));
                r += (255 - r) * ring; g += (_g - g) * ring; b += (_b - b) * ring;
            }
            if (_moon > 0)
            {
                var away = 1 - (x * _moonAt.X + y * _moonAt.Y + z * _moonAt.Z);
                var ring = _moon * (0.07 + 0.2 / (1 + away * 30) + 0.35 / (1 + away * 500));
                r += (150 - r) * ring; g += (168 - g) * ring; b += (214 - b) * ring;
            }
        }
    }

    private static double MoonLit(double ahead) => (1 - Math.Cos(ahead * Aim.Rad)) / 2;

    /// <summary>How well stars show at this height of the sun: not at all by day, all of them in the dark.</summary>
    internal static double Dark(double sun) => 1 - Smooth(-15, -4, sun);

    /// <summary>How wide the moon is drawn, in degrees. Really it is half a degree; nobody remembers it that small.</summary>
    internal const double MoonWide = 5.2, SunWide = 3.4;

    /// <param name="px">Bgr32, <paramref name="w"/> by <paramref name="h"/>.</param>
    /// <param name="moon">The lit moon, see <see cref="MoonFace.Light"/>; null until it is made.</param>
    internal static void Paint(int[] px, int w, int h, SkyMath sky, SkyView view, IEnumerable<(Aim At, double Mag, double Warm)> planets, int[]? moon)
    {
        var sun = sky.Sun.Height;
        var rows = Math.Min(h, (int)(h * SkyView.Horizon) + 2);
        var table = new (double R, double G, double B)[1025];
        for (var i = 0; i < table.Length; i++) table[i] = Clear(sun, Math.Asin(i / 1024.0) / Aim.Rad);
        var glow = new Glow(sky);
        var dark = Dark(sun);
        var lit = Smooth(-4, 6, sky.Moon.Height) * MoonLit(sky.Ahead);
        var stars = new float[dark > 0 ? w * rows : 0];
        var hue = new float[stars.Length];
        if (dark > 0) Sow(stars, hue, w, rows, sky, view, planets, dark, lit);
        var milk = dark > 0 ? Milk(sky, view, w, rows, dark * (1 - 0.75 * lit)) : null;

        var (sunAt, moonAt) = (view.Place(sky.Sun), view.Place(sky.Moon));
        double sunR = view.Degree * SunWide / 2 * (1 + 0.35 * (1 - Smooth(0, 20, sun))), moonR = view.Degree * MoonWide / 2;
        var side = MoonFace.Side;
        if (moon is not null) (moon, side) = Pool(moon, side, (int)(side / (2 * moonR)));
        var (sr, sg, sb) = SunLight(sun);
        var (tx, ty) = moonAt is { } mp ? Toward(sky, view, mp) : (1, 0);
        var waxing = sky.Ahead < 180 ? 1 : -1;      // the lit side of the drawn moon: right, then left
        var moonShows = 1 - 0.45 * Smooth(-8, 2, sun);

        Parallel.For(0, rows, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var a = view.Through(x + 0.5, y + 0.5);
                var up = Math.Clamp(a.Z, 0, 1) * 1024;
                var i = Math.Min(1023, (int)up);
                var t = up - i;
                var (c, d) = (table[i], table[i + 1]);
                double r = c.R + (d.R - c.R) * t, g = c.G + (d.G - c.G) * t, b = c.B + (d.B - c.B) * t;
                glow.Add(a.X, a.Y, a.Z, ref r, ref g, ref b);
                var cover = 0.0;
                if (moonAt is { } m && Math.Abs(x + 0.5 - m.X) < moonR + 1 && Math.Abs(y + 0.5 - m.Y) < moonR + 1)
                {
                    double dx = (x + 0.5 - m.X) / moonR, dy = (y + 0.5 - m.Y) / moonR, far = Math.Sqrt(dx * dx + dy * dy);
                    cover = Math.Clamp((1 - far) * moonR + 0.5, 0, 1);
                    if (cover > 0 && moon is not null)
                    {
                        // Turned so that its lit side faces the sun, as in the real sky.
                        double along = (dx * tx + dy * ty) * waxing, across = (-dx * ty + dy * tx) * waxing;
                        var (mr, mg, mb) = Pick(moon, side, along, across);
                        // By day the moon's dark part is just sky: light is added, never taken.
                        r = 255 - (255 - r) * (1 - mr * moonShows * cover); g = 255 - (255 - g) * (1 - mg * moonShows * cover); b = 255 - (255 - b) * (1 - mb * moonShows * cover);
                    }
                }
                if (stars.Length > 0)
                {
                    var s = stars[y * w + x] * (1 - cover);
                    if (milk is not null) { var v = milk.At(x, y) * (1 - cover); r += v * 0.9; g += v * 0.93; b += v * 1.1; }
                    if (s > 0) { var warm = hue[y * w + x] / Math.Max(1e-4f, stars[y * w + x]); r += s * (235 + 20 * warm); g += s * (235 - 14 * Math.Abs(warm)); b += s * (240 - 60 * Math.Max(0, warm) + 15 * Math.Max(0, -warm)); }
                }
                if (sunAt is { } q && sun > -4)
                {
                    double dx = x + 0.5 - q.X, dy = y + 0.5 - q.Y;
                    var disc = Math.Clamp((sunR - Math.Sqrt(dx * dx + dy * dy)) * 0.7 + 0.5, 0, 1);
                    if (disc > 0) { r += (255 - r) * disc; g += (Math.Min(255, sg + 22) - g) * disc; b += (Math.Min(255, sb + 26) - b) * disc; }
                }
                // A grain finer than one step of colour: without it an even sky falls into bands.
                var grain = Grain(x, y);
                px[y * w + x] = Byte(r + grain) << 16 | Byte(g + grain) << 8 | Byte(b + grain);
            }
        });
        var low = Clear(sun, 0);
        Array.Fill(px, Byte(low.R) << 16 | Byte(low.G) << 8 | Byte(low.B), rows * w, (h - rows) * w);
    }

    private static double Grain(int x, int y)
    {
        unchecked
        {
            var n = (uint)x * 1597334677u ^ (uint)y * 3812015801u;
            n = (n ^ n >> 15) * 2246822519u;
            return (n >> 8) / (double)0xFFFFFF * 1.5 - 0.75;
        }
    }

    /// <summary>On the picture, the way from the moon to the sun along the sky.</summary>
    private static (double, double) Toward(SkyMath sky, SkyView view, (double X, double Y) moon)
    {
        Aim m = sky.Moon, s = sky.Sun;
        double x = m.X + s.X * 0.02, y = m.Y + s.Y * 0.02, z = m.Z + s.Z * 0.02, n = Math.Sqrt(x * x + y * y + z * z);
        if (view.Place(new(x / n, y / n, z / n)) is not { } p) return (1, 0);
        double dx = p.X - moon.X, dy = p.Y - moon.Y, r = Math.Sqrt(dx * dx + dy * dy);
        return r < 1e-6 ? (1, 0) : (dx / r, dy / r);
    }

    /// <summary>The moon's picture made smaller by averaging, so that its craters don't turn into grain.</summary>
    internal static (int[] Picture, int Side) Pool(int[] from, int side, int by)
    {
        if (by < 2) return (from, side);
        var small = side / by;
        var to = new int[small * small];
        for (var y = 0; y < small; y++)
            for (var x = 0; x < small; x++)
            {
                int r = 0, g = 0, b = 0;
                for (var j = y * by; j < (y + 1) * by; j++)
                    for (var i = x * by; i < (x + 1) * by; i++) { var c = from[j * side + i]; r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
                var n = by * by;
                to[y * small + x] = r / n << 16 | g / n << 8 | b / n;
            }
        return (to, small);
    }

    private static (double, double, double) Pick(int[] moon, int side, double x, double y)
    {
        double u = Math.Clamp((x + 1) / 2 * side - 0.5, 0, side - 1.001), v = Math.Clamp((y + 1) / 2 * side - 0.5, 0, side - 1.001);
        int i = (int)u, j = (int)v;
        double fu = u - i, fv = v - j;
        double Part(int shift) => Between(Between(moon[j * side + i] >> shift & 255, moon[j * side + i + 1] >> shift & 255, fu), Between(moon[(j + 1) * side + i] >> shift & 255, moon[(j + 1) * side + i + 1] >> shift & 255, fu), fv) / 255;
        return (Part(16), Part(8), Part(0));
    }

    private static void Sow(float[] into, float[] hue, int w, int rows, SkyMath sky, SkyView view, IEnumerable<(Aim At, double Mag, double Warm)> planets, double dark, double moon)
    {
        // The faintest that show: in dusk and in moonlight only the bright ones.
        var limit = -1.5 + 7.9 * dark - 1.6 * moon;
        var size = Math.Max(0.55, w / 1920.0);
        void Dot(Aim at, double mag, double warm)
        {
            if (at.Z < 0.004 || mag > limit || view.Place(at) is not { } p) return;
            var shine = Math.Clamp((limit - mag) / 2.2, 0, 1) * Math.Clamp(1.5 - 0.18 * mag, 0.3, 2.2) * Math.Min(1, at.Z * 9);
            var r = size * Math.Clamp(2.1 - 0.29 * mag, 0.7, 2.9);
            var reach = (int)Math.Ceiling(r * 3.2);
            for (var y = Math.Max(0, (int)p.Y - reach); y <= Math.Min(rows - 1, (int)p.Y + reach); y++)
                for (var x = Math.Max(0, (int)p.X - reach); x <= Math.Min(w - 1, (int)p.X + reach); x++)
                {
                    double dx = (x + 0.5 - p.X) / r, dy = (y + 0.5 - p.Y) / r, d = dx * dx + dy * dy;
                    var v = (float)(shine * (Math.Exp(-d * 1.5) + (mag < 1.5 ? 0.12 * Math.Exp(-d * 0.35) : 0)));
                    if (v < 0.004f) continue;
                    into[y * w + x] += v;
                    hue[y * w + x] += v * (float)warm;
                }
        }
        foreach (var (at, mag, warm) in Stars.Faint) Dot(sky.Over(at), mag, warm);
        foreach (var s in Stars.Bright) Dot(sky.Over(s.At), s.Mag, s.Warm);
        foreach (var (at, mag, warm) in planets) Dot(at, mag, warm);
    }

    /// <summary>The Milky Way, worked out on a coarse net: it has no sharp edges.</summary>
    private sealed class Net(int step, int across, float[] v)
    {
        internal double At(int x, int y)
        {
            int i = x / step, j = y / step;
            double fx = x / (double)step - i, fy = y / (double)step - j;
            return Between(Between(v[j * across + i], v[j * across + i + 1], fx), Between(v[(j + 1) * across + i], v[(j + 1) * across + i + 1], fx), fy);
        }
    }

    private static Net Milk(SkyMath sky, SkyView view, int w, int rows, double strength)
    {
        var step = Math.Max(2, w / 240);
        int across = w / step + 2, down = rows / step + 2;
        var v = new float[across * down];
        Parallel.For(0, down, j =>
        {
            for (var i = 0; i < across; i++)
            {
                var a = view.Through(i * step, j * step);
                var s = sky.Behind(a);
                double off = s.Dot(Stars.GalaxyPole), heart = (1 + s.Dot(Stars.GalaxyHeart)) / 2;
                if (Math.Abs(off) > 0.55) continue;
                var cloud = Haze(s.X * 6 + 20, s.Y * 6 + 20, s.Z * 6 + 20);
                var fine = Haze(s.X * 17 + 50, s.Y * 17 + 50, s.Z * 17 + 50);
                var wide = 0.1 + 0.09 * heart * heart;
                var band = Math.Exp(-off * off / (2 * wide * wide)) * (0.45 + 0.85 * cloud) * (0.4 + 0.75 * heart * heart);
                // The dark lane of dust down its middle.
                var dust = Math.Exp(-Math.Pow((off - 0.02 + (cloud - 0.5) * 0.12) / 0.035, 2)) * heart * (0.35 + fine * 0.8);
                v[j * across + i] = (float)(Math.Max(0, band * (0.75 + 0.5 * fine) * (1 - 0.7 * Math.Min(1, dust))) * 44 * strength * Math.Min(1, Math.Max(0, a.Z) * 4));
            }
        });
        return new Net(step, across, v);
    }

    private static double Haze(double x, double y, double z) => MoonFace.Noise(x, y, z, 4);
}
