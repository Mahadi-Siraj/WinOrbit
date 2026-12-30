using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// What is behind the words: "aura" (the cover melted into drifting light), "cover" (the cover, blurred), "spill" (its
/// colours running out of the middle in long streaks), "picture" (one of
/// your own) or "black".
/// However bright the cover, the result is dark enough for white words to stand out at 7:1.
/// </summary>
internal sealed class MusicBackdrop : Grid
{
    /// <summary>The brightest any point may be: white on it is 1.05 / (0.075 + 0.05) = 8.4 to 1, which leaves room for the grain.</summary>
    internal const double Brightest = 0.075;
    private static ImageBrush? _grain;

    private readonly Grid _pictures = new();
    /// <summary>One slow movement. Its clock is paused and resumed, so the light stops and goes on where it is.</summary>
    private sealed class Drifting(IAnimatable target, DependencyProperty property, Func<DoubleAnimation> make, double start = 0)
    {
        private AnimationClock? _clock;
        /// <summary>A sway starts in its middle, and its reach follows the size of the window.</summary>
        internal bool Sways => start > 0;

        internal void Run(bool on)
        {
            if (!on) { _clock?.Controller?.Pause(); return; }
            if (_clock is not null) { _clock.Controller?.Resume(); return; }
            var animation = make();
            _clock = animation.CreateClock();
            target.ApplyAnimationClock(property, _clock);
            if (start > 0) _clock.Controller?.Seek(TimeSpan.FromSeconds(start), TimeSeekOrigin.BeginTime);
        }

        internal void End()
        {
            _clock?.Controller?.Remove();
            _clock = null;
            target.ApplyAnimationClock(property, null);
        }
    }

    private readonly List<Drifting> _drift = new(), _leaving = new();   // _leaving: of pictures still fading out
    private int _version;
    private bool _moving;

    internal MusicBackdrop()
    {
        Background = Brushes.Black;
        ClipToBounds = true;
        IsHitTestVisible = false;
        Children.Add(_pictures);
        SizeChanged += (_, _) => { foreach (var d in _drift) if (d.Sways) { d.End(); if (_moving) d.Run(true); } };
        // Darker at the edges, and at the bottom where the song and the buttons are.
        var shade = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x50, 0, 0, 0), 0));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, 0, 0, 0), 0.4));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x90, 0, 0, 0), 1));
        shade.Freeze();
        Children.Add(new Rectangle { Fill = shade });
        Children.Add(new Rectangle { Fill = Grain() });   // hides the steps between very dark colours
    }

    internal static string PictureFilter => Lang.T("Pictures") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic;*.jfif";
    /// <summary>Whether a file is a picture that can go behind the words, by its name.</summary>
    internal static bool IsPicture(string file) => System.IO.Path.GetExtension(file) is { Length: > 1 } end && PictureFilter.Contains("*" + end.ToLowerInvariant() + ";", StringComparison.Ordinal) || file.EndsWith(".jfif", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lets the user choose a picture, or null when they change their mind.</summary>
    internal static string? Choose(Window? owner)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Lang.T("Choose a picture for Music Mode"), Filter = PictureFilter };
        if (dialog.ShowDialog(owner) != true) return null;
        Chosen++;
        return dialog.FileName;
    }

    /// <summary>Counts the pictures chosen: the same file chosen again may have changed, and is read again.</summary>
    internal static int Chosen;
    private (string Kind, object? What) _showing;

    /// <summary>Your own picture can't be shown.</summary>
    internal bool Failed { get; private set; }
    /// <summary>That has just turned out, for a picture that wasn't tried before.</summary>
    internal event Action? Missed;
    private string? _missed;

    /// <summary>Fade to another cover or kind of background.</summary>
    /// <param name="file">The picture to show when the kind is "picture". Aura takes its place when it can't be read.</param>
    internal async void Show(BitmapSource? cover, string kind, bool still, string file = "")
    {
        // The next song doesn't change a picture of your own.
        (string, object?) wanted = (kind, kind == "picture" ? $"{Chosen} {file}" : kind == "black" ? null : cover);
        if (_showing.Equals(wanted) && _version > 0) return;
        _showing = wanted;
        var version = ++_version;
        BitmapSource? picture = null, swirl = null;
        if (kind == "picture")
        {
            if (_missed != (string)wanted.Item2!) Failed = false;   // another choice: not known to be broken yet
            var dpi = VisualTreeHelper.GetDpi(this);
            int wide = (int)(Math.Max(SystemParameters.PrimaryScreenWidth, ActualWidth) * dpi.DpiScaleX), high = (int)(Math.Max(SystemParameters.PrimaryScreenHeight, ActualHeight) * dpi.DpiScaleY);
            try { picture = await Task.Run(() => Own(file, wide, high)); }
            catch (Exception ex) { Log.WarnOnce("Music background picture", ex); }
            if (version != _version) return;
            if (picture is null)
            {
                (kind, _showing, Failed) = ("aura", default, true);   // tried again when anything changes
                if (_missed != (string)wanted.Item2!) { _missed = (string)wanted.Item2!; Missed?.Invoke(); }
            }
            else (Failed, _missed) = (false, null);
        }
        if (kind is not ("black" or "picture"))
        {
            try
            {
                var (px, w, h) = Pixels(cover, kind == "aura" ? 96 : 320);
                await Task.Run(() => Treat(px, w, h, kind switch { "cover" => 5, "spill" => 1, _ => 9 }, kind == "cover" ? 1.15 : 1.6, kind == "spill", kind == "spill" ? 40 : 0));
                if (version != _version) return;
                if (kind == "spill") (px, w) = (Loop(px, w, h), w * 3);
                picture = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
                picture.Freeze();
                if (kind == "aura") swirl = Soft(px, w, h);
            }
            catch (Exception ex) { Log.WarnOnce("Music background", ex); }
            if (version != _version) return;
        }
        var layer = new Grid { Background = kind == "black" ? Brushes.Black : null };
        _leaving.AddRange(_drift);
        _drift.Clear();
        if (picture is not null)
        {
            if (kind == "spill") Spill(layer, picture);
            else layer.Children.Add(Picture(picture, kind switch { "cover" => 1, "picture" => 1.1, _ => 1.3 }));
            if (swirl is not null) layer.Children.Add(Swirl(swirl));
        }
        var old = _pictures.Children.Cast<UIElement>().ToList();
        _pictures.Children.Add(layer);
        var leaving = _leaving.ToList();
        void Clear()
        {
            foreach (var o in old) _pictures.Children.Remove(o);
            foreach (var d in leaving) { d.End(); _leaving.Remove(d); }
        }
        if (still || old.Count == 0) Clear();
        else { layer.Opacity = 0; Motion.To(layer, OpacityProperty, 1, 900, Motion.EaseInOut, Clear); }
        if (_moving) foreach (var d in _drift) d.Run(true);
    }

    /// <summary>How much of the cover's width each half of the screen shows.</summary>
    private const double Band = 0.5;

    /// <summary>The cover, its mirror image and the cover again: after two of the three it starts over without a seam.</summary>
    internal static byte[] Loop(byte[] px, int width, int height)
    {
        var loop = new byte[px.Length * 3];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width * 3; x++)
                px.AsSpan((y * width + (x / width == 1 ? width - 1 - x % width : x % width)) * 4, 4).CopyTo(loop.AsSpan((y * width * 3 + x) * 4, 4));
        return loop;
    }

    /// <summary>The cover's colours run out of the middle to both sides.</summary>
    private void Spill(Grid layer, BitmapSource loop)
    {
        for (var side = 0; side < 2; side++)
        {
            layer.ColumnDefinitions.Add(new ColumnDefinition());
            var at = new TranslateTransform();
            var bands = new Image { Source = loop, Stretch = Stretch.Fill, RenderTransform = new TransformGroup { Children = { new ScaleTransform(3 / Band, 1), at } } };
            _drift.Add(new(at, TranslateTransform.XProperty, () => new DoubleAnimation(-2 / Band * ActualWidth / 2, 0, TimeSpan.FromSeconds(200)) { RepeatBehavior = RepeatBehavior.Forever }, 20));
            // A pixel wider than its half, so that no line shows between the two.
            var half = new Grid { ClipToBounds = true, Margin = new Thickness(0, 0, -1, 0), Children = { bands } };
            if (side == 0) (half.RenderTransformOrigin, half.RenderTransform, half.Margin) = (new(0.5, 0.5), new ScaleTransform(-1, 1), default);
            SetColumn(half, side);
            layer.Children.Add(half);
        }
    }

    private Image Picture(BitmapSource picture, double scale)
    {
        var at = new TranslateTransform();
        var image = new Image { Source = picture, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new TransformGroup { Children = { new ScaleTransform(scale, scale), at } } };
        if (scale > 1)
        {
            Sway(at, TranslateTransform.XProperty, () => ActualWidth * 0.2 * (scale - 1), 35);
            Sway(at, TranslateTransform.YProperty, () => ActualHeight * 0.16 * (scale - 1), 45);
        }
        return image;
    }

    /// <summary>The same light again, larger and slowly turning, so the two never line up the same way.</summary>
    private Image Swirl(BitmapSource picture)
    {
        var turn = new RotateTransform(24);
        var image = new Image { Source = picture, Stretch = Stretch.Fill,   // filling exactly, so layout never cuts the soft edge off
            RenderTransformOrigin = new(0.36, 0.3), RenderTransform = new TransformGroup { Children = { new ScaleTransform(2.4, 2.4), turn } } };
        _drift.Add(new(turn, RotateTransform.AngleProperty, () => new DoubleAnimation(24, 384, TimeSpan.FromSeconds(210)) { RepeatBehavior = RepeatBehavior.Forever }));
        return image;
    }

    /// <summary>The picture as a round patch of light with no edge to see as it turns.</summary>
    private static BitmapSource Soft(byte[] px, int width, int height)
    {
        var soft = (byte[])px.Clone();
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                double dx = (x + 0.5) / width * 2 - 1, dy = (y + 0.5) / height * 2 - 1, k = Math.Clamp(1 - Math.Sqrt(dx * dx + dy * dy), 0, 1);
                k = k * k * (3 - 2 * k) * 0.7;   // see-through in the pixels: an Opacity would need a screen-sized surface of its own
                var i = (y * width + x) * 4;
                for (var c = 0; c < 4; c++) soft[i + c] = (byte)(soft[i + c] * k);
            }
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, soft, width * 4);
        picture.Freeze();
        return picture;
    }

    private static readonly IEasingFunction Sine = Make();
    private static SineEase Make() { var e = new SineEase { EasingMode = EasingMode.EaseInOut }; e.Freeze(); return e; }

    private void Sway(IAnimatable target, DependencyProperty property, Func<double> far, double seconds) =>
        _drift.Add(new(target, property, () => new DoubleAnimation(-far(), far(), TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Sine }, seconds / 2));

    /// <summary>Let the light drift, or hold it where it is. Called often, so nothing happens when it already is.</summary>
    internal void Move(bool on)
    {
        if (on == _moving) return;
        _moving = on;
        foreach (var d in _drift) d.Run(on);
    }

    /// <summary>The window closed: no movement is left running.</summary>
    internal void End()
    {
        ++_version;
        _moving = false;
        foreach (var d in _drift.Concat(_leaving)) d.End();
        _drift.Clear();
        _leaving.Clear();
    }

    /// <summary>How much smaller a picture can be read and still fill the screen sharply.</summary>
    internal static double Shrunk(double width, double height, double wide, double high)
    {
        const double most = 12_000_000;   // pixels, for enormous screens and very long panoramas
        return Math.Min(Math.Min(1, 1.1 * Math.Max(wide / width, high / height)), Math.Sqrt(most / (width * height)));
    }

    /// <summary>A picture from a file, no larger than a screen needs, the right way up and dark enough for white words.</summary>
    internal static BitmapSource Own(string file, int wide = 1920, int high = 1080)
    {
        var turn = 0;
        int width, height;
        using (var stream = System.IO.File.OpenRead(file))
        {
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            (width, height) = (frame.PixelWidth, frame.PixelHeight);
            // Phones save pictures lying down and only note which way is up.
            try { if (frame.Metadata is BitmapMetadata about && about.GetQuery("System.Photo.Orientation") is ushort way) turn = way switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 }; }
            catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or System.IO.IOException) { }   // a kind of file without such notes
        }
        using var again = System.IO.File.OpenRead(file);
        var small = new BitmapImage();
        small.BeginInit();
        small.CacheOption = BitmapCacheOption.OnLoad;
        small.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        small.StreamSource = again;
        var part = turn is 90 or 270 ? Shrunk(width, height, high, wide) : Shrunk(width, height, wide, high);
        if (part < 1) small.DecodePixelWidth = Math.Max(1, (int)Math.Round(width * part));
        small.EndInit();
        BitmapSource upright = turn == 0 ? small : new TransformedBitmap(small, new RotateTransform(turn));
        // A see-through picture lies on black.
        var flat = new FormatConvertedBitmap(upright, PixelFormats.Pbgra32, null, 0);
        var px = new byte[flat.PixelWidth * flat.PixelHeight * 4];
        flat.CopyPixels(px, flat.PixelWidth * 4, 0);
        Treat(px, flat.PixelWidth, flat.PixelHeight, 0, 1.1, soft: true);
        var made = BitmapSource.Create(flat.PixelWidth, flat.PixelHeight, 96, 96, PixelFormats.Bgr32, null, px, flat.PixelWidth * 4);
        made.Freeze();
        return made;
    }

    /// <summary>The cover at a small size, or soft colours of its own when the song has none.</summary>
    private static (byte[] Pixels, int Width, int Height) Pixels(BitmapSource? cover, int size)
    {
        if (cover is null)
        {
            var own = new byte[size * size * 4];
            (Color C, double X, double Y)[] lights = [(Color.FromRgb(0x5B, 0x6C, 0xFF), 0.2, 0.25), (Color.FromRgb(0xB0, 0x5B, 0xFF), 0.8, 0.35), (Color.FromRgb(0x2E, 0xC4, 0xB6), 0.45, 0.9)];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var c = Colors.Black;
                    foreach (var l in lights) c = ColorMath.Lerp(c, l.C, Math.Clamp(1 - Math.Sqrt(Math.Pow(x / (double)size - l.X, 2) + Math.Pow(y / (double)size - l.Y, 2)) / 0.6, 0, 1));
                    var i = (y * size + x) * 4;
                    (own[i], own[i + 1], own[i + 2], own[i + 3]) = (c.B, c.G, c.R, 255);
                }
            return (own, size, size);
        }
        var scale = size / (double)Math.Max(cover.PixelWidth, cover.PixelHeight);
        BitmapSource small = new FormatConvertedBitmap(scale < 1 ? new TransformedBitmap(cover, new ScaleTransform(scale, scale)) : cover, PixelFormats.Bgra32, null, 0);
        var px = new byte[small.PixelWidth * small.PixelHeight * 4];
        small.CopyPixels(px, small.PixelWidth * 4, 0);
        return (px, small.PixelWidth, small.PixelHeight);
    }

    /// <summary>Blur, enrich and darken a picture in place. No pixel ends up brighter than <see cref="Brightest"/>.</summary>
    /// <param name="sideways">Blurs this much more to the sides, which pulls the picture into streaks.</param>
    /// <param name="soft">Keeps the steps between light and dark, for a picture meant to be recognised.</param>
    internal static void Treat(byte[] px, int width, int height, int blur, double colour, bool soft = false, int sideways = 0)
    {
        var line = new byte[Math.Max(width, height) * 4];
        for (var pass = 0; pass < 3 && blur > 0; pass++)   // three box blurs are as good as a Gaussian
        {
            for (var y = 0; y < height; y++) Box(px, line, y * width * 4, 4, width, blur + sideways);
            for (var x = 0; x < width; x++) Box(px, line, x * 4, width * 4, height, blur);
        }
        for (var i = 0; i < px.Length; i += 4)
        {
            double b = px[i], g = px[i + 1], r = px[i + 2], grey = 0.114 * b + 0.587 * g + 0.299 * r;
            b = Math.Clamp(grey + (b - grey) * colour, 0, 255); g = Math.Clamp(grey + (g - grey) * colour, 0, 255); r = Math.Clamp(grey + (r - grey) * colour, 0, 255);
            // Yellow made dark turns olive; leaning it towards orange keeps it golden.
            g *= 1 - (sideways > 0 ? 0.6 : 0.34) * Math.Max(0, Math.Min(r, g) - b) / 255;
            var light = ColorMath.Luminance(Color.FromRgb((byte)r, (byte)g, (byte)b));
            // Bends bright parts down towards the limit and leaves dark ones nearly as they are.
            var k = light <= 0.0001 ? 1 : Math.Pow((soft ? Brightest * 1.25 / (light + 0.25) : Brightest * (1 - Math.Exp(-light / Brightest)) / light), 1 / 2.4);
            (px[i], px[i + 1], px[i + 2], px[i + 3]) = ((byte)(b * k), (byte)(g * k), (byte)(r * k), 255);
        }
    }

    private static void Box(byte[] px, byte[] line, int start, int step, int count, int radius)
    {
        for (var c = 0; c < 3; c++)
        {
            int sum = 0, n = radius * 2 + 1;
            for (var i = 0; i < count; i++) line[i] = px[start + i * step + c];
            for (var i = -radius; i <= radius; i++) sum += line[Math.Clamp(i, 0, count - 1)];
            for (var i = 0; i < count; i++)
            {
                px[start + i * step + c] = (byte)((sum + radius) / n);
                sum += line[Math.Min(i + radius + 1, count - 1)] - line[Math.Max(i - radius, 0)];
            }
        }
    }

    private static ImageBrush Grain()
    {
        if (_grain is not null) return _grain;
        const int size = 128;
        var px = new byte[size * size];
        new Random(4).NextBytes(px);
        var noise = BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, px, size);
        noise.Freeze();
        _grain = new ImageBrush(noise) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, size, size), ViewportUnits = BrushMappingMode.Absolute, Opacity = 0.05 };
        _grain.Freeze();
        return _grain;
    }
}
