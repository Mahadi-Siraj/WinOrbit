using System.Threading.Tasks;
using System.Windows.Media;
using WinOrbit.Wallpaper;

namespace WinOrbit.Skylight;

/// <summary>
/// The hills in front of the sky, all the way round: they pass by as the view turns. The far ones take the colour of the
/// air; the nearest is dark enough for white writing at any hour.
/// </summary>
internal static class SkyGround
{
    /// <summary>The ridges from the far one to the near one: how high (degrees), how rough, how much of the air's colour is left, and the woods on top.</summary>
    private static readonly (double Base, double Rise, double Air, double Trees)[] Ridges = [(2.0, 2.3, 0.66, 0), (0.2, 1.9, 0.4, 0), (-1.9, 1.5, 0.19, 0.55), (-5.2, 2.2, 0, 1.15)];

    /// <summary>A ridge's height (degrees) at a bearing, without its woods. The same after a full turn.</summary>
    internal static double Bare(int which, double bearing)
    {
        var (low, rise, _, _) = Ridges[which];
        double a = bearing * Aim.Rad, seed = which * 1.7, h = 0, much = 1, all = 0;
        foreach (var n in (ReadOnlySpan<int>)[5, 9, 16, 31, 58, 113])
        {
            h += much * Math.Sin((n + 2 * which) * a + seed * n + 1.3 * Math.Sin(3 * a + seed));
            all += much;
            much *= 0.55;
        }
        return low + rise * h / all;
    }

    /// <summary>Firs in groups, with gaps between: 0 to 1.</summary>
    private static double Wood(double bearing, int which)
    {
        var step = which == 3 ? 0.62 : 0.34;
        var slots = (int)Math.Round(360 / step);
        var at = (bearing % 360 + 360) % 360 / 360 * slots;
        var most = 0.0;
        for (var k = (int)at - 1; k <= (int)at + 1; k++)
        {
            var id = (k + slots) % slots;
            var grove = Math.Sin(id * (which == 3 ? 23 : 31) * Math.Tau / slots + which) + 0.6 * Math.Sin(id * (which == 3 ? 61 : 83) * Math.Tau / slots);
            if (grove < 0.25) continue;
            var tall = (0.55 + 0.45 * Dice(id, which)) * Math.Min(1, (grove - 0.25) * 2.2 + 0.35);
            var aside = Math.Abs(at - (k + 0.5 + 0.35 * (Dice(id, which + 9) - 0.5))) / (0.34 + 0.4 * tall);
            most = Math.Max(most, tall * (1 - aside) * (0.9 + 0.1 * Math.Cos(aside * 26)));
        }
        return most;
    }

    private static double Dice(int n, int salt)
    {
        unchecked { var v = (uint)(n * 374761393 + salt * 668265263); v = (v ^ v >> 13) * 1274126177u; return (v >> 8) / (double)0xFFFFFF; }
    }

    private static (double R, double G, double B) Mix((double R, double G, double B) a, (double R, double G, double B) b, double t) => (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    /// <summary>The ground itself in this light, before the air in between.</summary>
    internal static Color Soil(double sun)
    {
        Color night = Color.FromRgb(0x05, 0x07, 0x10), dusk = Color.FromRgb(0x1C, 0x1A, 0x2E), day = Color.FromRgb(0x1E, 0x40, 0x42);
        return sun < -3 ? ColorMath.Lerp(night, dusk, SkyView.Smooth(-15, -3, sun)) : ColorMath.Lerp(dusk, day, SkyView.Smooth(-3, 12, sun));
    }

    /// <summary>The first row the hills can reach, for a picture this high.</summary>
    internal static int From(int h) => (int)(h * (SkyView.Horizon - 0.1));

    /// <param name="px">Premultiplied, <paramref name="w"/> by <paramref name="h"/> less <see cref="From"/> rows.</param>
    internal static void Paint(int[] px, int w, int h, SkyMath sky, SkyView view)
    {
        var top = From(h);
        int many = Ridges.Length;
        var soil = Soil(sky.Sun.Height);
        var ridge = new (double Top, double Bare, double R, double G, double B)[w * many];
        var haze = new (double R, double G, double B)[w];
        Parallel.For(0, w, x =>
        {
            var bearing = view.Through(x + 0.5, h * SkyView.Horizon).Bearing;
            var seen = SkyPaint.At(sky, Aim.At(bearing, 1.5));
            var air = haze[x] = (seen.R, seen.G, seen.B);
            double Row(double height) => (view.Place(Aim.At(bearing, height))?.Y ?? h) - top;
            for (var i = 0; i < many; i++)
            {
                var bare = Bare(i, bearing);
                var c = Mix((soil.R, soil.G, soil.B), air, Ridges[i].Air);
                ridge[x * many + i] = (Row(bare + Ridges[i].Trees * (Ridges[i].Trees > 0 ? Wood(bearing, i) : 0)), Row(bare), c.R, c.G, c.B);
            }
        });
        var mist = view.Degree * 5;
        Parallel.For(0, h - top, y =>
        {
            for (var x = 0; x < w; x++)
            {
                double r = 0, g = 0, b = 0, a = 0;
                // From the nearest down: what it hides needs no painting.
                var from = many - 1;
                while (from > 0 && y < ridge[x * many + from].Top) from--;
                for (var i = Math.Max(0, from - 1); i < many; i++)
                {
                    ref readonly var hill = ref ridge[x * many + i];
                    var cover = Math.Clamp(y + 1 - hill.Top, 0, 1);
                    if (cover <= 0) continue;
                    var c = (hill.R, hill.G, hill.B);
                    // Mist lies in the valleys between them.
                    if (i < many - 1) c = Mix(c, haze[x], 0.45 * Math.Clamp((y - hill.Bare) / mist, 0, 1));
                    r += (c.R - r) * cover; g += (c.G - g) * cover; b += (c.B - b) * cover; a += (255 - a) * cover;
                }
                px[y * w + x] = (int)a << 24 | (int)r << 16 | (int)g << 8 | (int)b;
            }
        });
    }
}
