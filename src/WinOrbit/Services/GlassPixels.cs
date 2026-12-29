using System.Windows;
using WinOrbit.Wallpaper;

namespace WinOrbit.Services;

/// <summary>Sums on the small pictures that live glass is drawn from: their size, the part a glass reads, and what changed.</summary>
internal static class GlassPixels
{
    /// <summary>Mipmap level brought back to the CPU: 3 = an eighth of the screen's width and height.</summary>
    internal const int Level = 3;
    /// <summary>The level for nearly clear looks: 2 = a quarter of the screen's width and height.</summary>
    internal const int SharpLevel = 2;

    /// <summary>Which mipmap level to bring back for the theme's blur: sharper for nearly clear looks.</summary>
    internal static int LevelFor(double themeBlur) => themeBlur < WallpaperEngine.SharpBelowBlur ? SharpLevel : Level;

    /// <summary>Blur radius at the captured size (mipmap <paramref name="level"/>) that matches the wallpaper backdrop's blur.</summary>
    internal static int BlurRadius(double themeBlur, int level = Level) => Math.Max(1, (int)Math.Round(themeBlur / (1 << level) / 1.6));

    /// <summary>A picture is shown when some 8 × 8 patch of it changed by at least this much on average (0–255 per colour).</summary>
    internal const double ChangeThreshold = 3;
    /// <summary>The same when the glass follows the screen at its own rate: looks come so close together that each differs only a little.</summary>
    internal const double SmoothThreshold = 0.75;

    /// <summary>
    /// Whether some 8 × 8 patch changed by at least <paramref name="threshold"/> on average; it stops looking at the first such patch.
    /// A whole-picture average would hide a window moving behind a small island.
    /// </summary>
    internal static bool Changed(byte[] a, byte[] b, int w, int h, double threshold, int block = 8) => Changed(a, b, w, h, new Int32Rect(0, 0, w, h), threshold, block);

    /// <summary>The same, looking only at the patches inside <paramref name="r"/>.</summary>
    internal static bool Changed(byte[] a, byte[] b, int w, int h, Int32Rect r, double threshold, int block = 8)
    {
        if (None(r)) return false;
        if (threshold <= 0) return true;
        if (a.Length != b.Length || a.Length < w * h * 4) return 255 >= threshold;
        int right = Math.Min(w, r.X + r.Width), bottom = Math.Min(h, r.Y + r.Height);
        for (var by = r.Y; by < bottom; by += block)
            for (var bx = r.X; bx < right; bx += block)
            {
                long sum = 0; var n = 0;
                for (var y = by; y < Math.Min(by + block, bottom); y++)
                    for (int x = bx, i = (y * w + bx) * 4; x < Math.Min(bx + block, right); x++, i += 4)
                    {
                        sum += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]);
                        n += 3;
                    }
                if (n > 0 && (double)sum / n >= threshold) return true;
            }
        return false;
    }

    /// <summary>The size of mipmap <paramref name="level"/> for a screen of this size.</summary>
    internal static (int Width, int Height) Shrunk(int width, int height, int level = Level) => (Math.Max(1, width >> level), Math.Max(1, height >> level));

    /// <summary>Pixels round what a glass shows that smooth scaling also reads (bilinear needs 1; the rest is to spare).</summary>
    internal const int Margin = 3;

    /// <summary>
    /// The pixels of a <paramref name="width"/> × <paramref name="height"/> picture that a brush showing
    /// <paramref name="view"/> (fractions of the picture) can read, with <paramref name="margin"/> more on every side,
    /// within the picture. An unusable view counts as the whole picture.
    /// </summary>
    internal static Int32Rect Area(Rect view, int width, int height, int margin = Margin)
    {
        if (width < 1 || height < 1) return default;
        if (view.IsEmpty || !double.IsFinite(view.X) || !double.IsFinite(view.Y) || !double.IsFinite(view.Width) || !double.IsFinite(view.Height))
            return new Int32Rect(0, 0, width, height);
        var left = (int)Math.Clamp(Math.Floor(view.X * width) - margin, 0, width);
        var top = (int)Math.Clamp(Math.Floor(view.Y * height) - margin, 0, height);
        var right = (int)Math.Clamp(Math.Ceiling(view.Right * width) + margin, 0, width);
        var bottom = (int)Math.Clamp(Math.Ceiling(view.Bottom * height) + margin, 0, height);
        return right > left && bottom > top ? new Int32Rect(left, top, right - left, bottom - top) : default;
    }

    internal static bool None(Int32Rect r) => r.Width <= 0 || r.Height <= 0;

    /// <summary>Whether <paramref name="inner"/> lies inside <paramref name="outer"/> (nothing lies inside anything).</summary>
    internal static bool Contains(Int32Rect outer, Int32Rect inner) =>
        None(inner) || (!None(outer) && inner.X >= outer.X && inner.Y >= outer.Y && inner.X + inner.Width <= outer.X + outer.Width && inner.Y + inner.Height <= outer.Y + outer.Height);

    /// <summary>The smallest rectangle round both.</summary>
    internal static Int32Rect Union(Int32Rect a, Int32Rect b)
    {
        if (None(a)) return None(b) ? default : b;
        if (None(b)) return a;
        int left = Math.Min(a.X, b.X), top = Math.Min(a.Y, b.Y);
        return new Int32Rect(left, top, Math.Max(a.X + a.Width, b.X + b.Width) - left, Math.Max(a.Y + a.Height, b.Y + b.Height) - top);
    }

    /// <summary>Whether two pictures <paramref name="width"/> pixels wide have the same bytes inside <paramref name="r"/>.</summary>
    internal static bool Same(byte[] a, byte[] b, int width, Int32Rect r)
    {
        if (None(r)) return true;
        int stride = width * 4, run = r.Width * 4;
        for (var y = r.Y; y < r.Y + r.Height; y++)
        {
            var at = y * stride + r.X * 4;
            if (!a.AsSpan(at, run).SequenceEqual(b.AsSpan(at, run))) return false;
        }
        return true;
    }
}
