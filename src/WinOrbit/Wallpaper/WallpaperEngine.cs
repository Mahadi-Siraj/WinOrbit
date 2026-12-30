using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;
using WinOrbit.Services;
using Microsoft.Win32;

namespace WinOrbit.Wallpaper;

/// <summary>
/// Wallpaper integration: finds the current wallpaper (per display), extracts a palette from it and
/// builds a small pre-blurred "backdrop" image for every display. Glass surfaces sample that backdrop
/// at their own screen position, which gives physically plausible frosted glass over the desktop with
/// perfectly anti-aliased corners and no per-frame GPU cost. Everything happens locally, off the UI thread.
/// </summary>
public sealed class WallpaperEngine
{
    /// <summary>Backdrops are this many times smaller than the screen: blur hides the difference.</summary>
    public const int Downscale = 4;
    /// <summary>Nearly clear looks (little blur) need a sharper backdrop: half the screen's size.</summary>
    public const int SharpDownscale = 2;
    /// <summary>Below this blur (px at full size) the backdrop is built at <see cref="SharpDownscale"/>.</summary>
    internal const double SharpBelowBlur = 20;

    public string CurrentPath { get; private set; } = "";
    public WallpaperFit Fit { get; private set; } = WallpaperFit.Fill;
    public Color BackgroundColor { get; private set; } = Colors.Black;
    public Palette Palette { get; private set; } = Palette.Default;
    /// <summary>Live-wallpaper app currently drawing the desktop (Wallpaper Engine, Lively), if any.</summary>
    public string? LiveApp { get; private set; }
    /// <summary>True when glass is sampling a snapshot of a live wallpaper rather than the Windows wallpaper file.</summary>
    public bool UsingLiveCapture { get; private set; }
    public DateTime LastCapture { get; private set; }
    /// <summary>Set by the app: whether live-wallpaper snapshots are allowed.</summary>
    public Func<bool> LiveCaptureAllowed { get; set; } = () => true;
    /// <summary>Set by the app: skip periodic re-capture while e.g. a fullscreen game runs.</summary>
    public Func<bool> PauseLiveRefresh { get; set; } = () => false;
    private DispatcherTimer? _liveTimer;
    private DispatcherTimer? _presenceTimer;

    /// <summary>The wallpaper file or its colours changed.</summary>
    public event Action? PaletteChanged;
    /// <summary>New blurred backdrops are ready.</summary>
    public event Action? BackdropsChanged;
    /// <summary>New backdrops were made from the wallpaper (not just a nudge to look again): a burst of large pictures is now garbage.</summary>
    public event Action? Rebuilt;

    private readonly Dispatcher _ui;
    private readonly Dictionary<string, WallpaperFrame> _frames = new(StringComparer.OrdinalIgnoreCase);   // by image path
    private readonly Dictionary<string, string> _monitorPath = new(StringComparer.OrdinalIgnoreCase);       // device → image path
    private Dictionary<string, BitmapSource> _blurred = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, BitmapSource> _sharp = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _debounce;
    private FileSystemWatcher? _watcher;
    private string _signature = "";
    private double _blur = 40, _saturation = 1.3;
    private int _generation;

    public WallpaperEngine(Dispatcher ui)
    {
        _ui = ui;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); _ = RefreshAsync(false); };
    }

    public BitmapSource? Backdrop(string device) => _blurred.TryGetValue(device, out var b) ? b : _blurred.Values.FirstOrDefault();
    /// <summary>The theme's blur (pixels at full size) and saturation, which live window glass applies too.</summary>
    public double Blur => _blur;
    public double Saturation => _saturation;
    /// <summary>Tell every glass surface to look again for its backdrop (live window glass started, stopped or got its first picture).</summary>
    public void NotifyBackdrops() => BackdropsChanged?.Invoke();
    public BitmapSource? Preview(string device) => _sharp.TryGetValue(device, out var b) ? b : _sharp.Values.FirstOrDefault();

    /// <summary>Start watching. Windows broadcasts a setting change and rewrites TranscodedWallpaper when the wallpaper changes.</summary>
    public void Watch(ShellHost shell)
    {
        shell.SettingChanged += _ => Schedule();
        shell.DisplayChanged += Schedule;
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes");
            if (Directory.Exists(dir))
            {
                _watcher = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size, EnableRaisingEvents = true };
                FileSystemEventHandler h = (_, _) => _ui.BeginInvoke(Schedule);
                _watcher.Changed += h; _watcher.Created += h;
                _watcher.Renamed += (_, _) => _ui.BeginInvoke(Schedule);
            }
        }
        catch (Exception ex) { Log.Warn("Wallpaper watcher unavailable: " + ex.Message); }

        // Live-wallpaper apps start and quit without any Windows notification. A once-a-minute process-name
        // check (about a millisecond) notices either, so the glass switches between the live snapshot and the
        // Windows wallpaper. A just-started app needs a few seconds before it draws, hence the delay.
        _presenceTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        _presenceTimer.Tick += (_, _) =>
        {
            if (!LiveCaptureAllowed()) return;
            var app = LiveWallpaper.DetectApp();
            if (app == LiveApp) return;
            Log.Info(app is null ? $"{LiveApp} closed; using the Windows wallpaper" : $"{app} started; matching the live wallpaper");
            var later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(app is null ? 0.5 : 6) };
            later.Tick += (_, _) => { later.Stop(); _ = RefreshAsync(false); };
            later.Start();
        };
        _presenceTimer.Start();
    }

    public void Schedule() { _debounce.Stop(); _debounce.Start(); }

    /// <summary>Change how strongly backdrops are blurred/saturated (driven by the active theme).</summary>
    public void SetGlass(double blur, double saturation)
    {
        if (Math.Abs(blur - _blur) < 0.5 && Math.Abs(saturation - _saturation) < 0.01) return;
        var sharper = DownscaleFor(blur) != DownscaleFor(_blur);
        _blur = blur; _saturation = saturation;
        // A switch between sharp and soft backdrops needs the wallpaper decoded at another size first.
        _ = sharper ? RefreshAsync(true) : RebuildBackdropsAsync();
    }

    /// <summary>How many times smaller than the screen the backdrops are for this much blur.</summary>
    internal static int DownscaleFor(double blur) => blur < SharpBelowBlur ? SharpDownscale : Downscale;

    /// <summary>
    /// How wide to decode the wallpaper: 720 px is plenty under a deep blur; a sharp backdrop gets one image pixel per
    /// backdrop pixel on the widest screen (at most 1920, to keep memory small).
    /// </summary>
    internal static int DecodeWidthFor(int widestScreen, int downscale) =>
        downscale >= Downscale ? 720 : Math.Clamp(widestScreen / Math.Max(1, downscale), 720, 1920);

    public async Task RefreshAsync(bool force)
    {
        try
        {
            // Kept here and applied together with the frames, so a rebuild meanwhile still has pictures that match.
            var screens = Detect();
            var shown = screens.Paths;
            LiveApp = LiveWallpaper.DetectApp();
            var live = LiveApp is not null && LiveCaptureAllowed();
            var signature = BuildSignature(screens) + (live ? "|live" : "");
            if (!force && !live && signature == _signature) return;   // also when that one is still being read: it goes on
            var mine = ++_refresh;   // a later refresh that finishes first is the one that counts
            _signature = signature;

            Dictionary<string, WallpaperFrame> frames;
            WallpaperFrame? liveFrame = live ? await Task.Run(() => LiveWallpaper.Capture()) : null;
            if (mine != _refresh) return;
            UsingLiveCapture = liveFrame is not null;
            if (liveFrame is not null)
            {
                LastCapture = DateTime.Now;
                frames = new(StringComparer.OrdinalIgnoreCase) { [liveFrame.Path] = liveFrame };
                foreach (var m in Monitors.All()) shown[m.Device] = liveFrame.Path;
            }
            else
            {
                var files = shown.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var down = DownscaleFor(_blur);
                var width = DecodeWidthFor(Monitors.All().Select(m => m.Bounds.Width).DefaultIfEmpty(1920).Max(), down);
                frames = await Task.Run(() => files.Select(f => Decode(f, width)).Where(f => f is not null).ToDictionary(f => f!.Path, f => f!, StringComparer.OrdinalIgnoreCase));
                if (mine != _refresh) return;
                if (DownscaleFor(_blur) != down) return;   // the look changed meanwhile; SetGlass started a fresh decode at the new size
                // A picture whose file has gone (Windows still shows its own copy) keeps the frame read earlier.
                foreach (var f in files)
                    if (!frames.ContainsKey(f) && _frames.TryGetValue(f, out var kept)) frames[f] = kept;
            }
            ArmLiveTimer(live);
            var paths = shown.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            _frames.Clear();
            foreach (var kv in frames) _frames[kv.Key] = kv.Value;
            _monitorPath.Clear();
            foreach (var kv in shown) _monitorPath[kv.Key] = kv.Value;
            Fit = screens.Fit;
            BackgroundColor = screens.Background;

            var primaryPath = _monitorPath.TryGetValue(Monitors.Primary.Device, out var pp) ? pp : paths.FirstOrDefault() ?? "";
            CurrentPath = primaryPath;
            var palette = _frames.TryGetValue(primaryPath, out var pf)
                ? await Task.Run(() => Palette.FromPixels(pf.Pixels, pf.Width, pf.Height))
                : SolidPalette(BackgroundColor);
            if (mine != _refresh) return;
            var paletteChanged = ColorMath.Hex(palette.Accent) != ColorMath.Hex(Palette.Accent) || ColorMath.Hex(palette.Dominant) != ColorMath.Hex(Palette.Dominant)
                                 || Math.Abs(palette.AverageLuminance - Palette.AverageLuminance) > 0.02;
            Palette = palette;
            if (paletteChanged || force) PaletteChanged?.Invoke();
            await RebuildBackdropsAsync();
        }
        catch (Exception ex) { Log.Error("Wallpaper refresh", ex); }
    }

    /// <summary>Live wallpapers change without telling Windows, so re-snapshot every few minutes (never during fullscreen apps).</summary>
    private void ArmLiveTimer(bool live)
    {
        if (!live) { _liveTimer?.Stop(); return; }
        if (_liveTimer is null)
        {
            _liveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(3) };
            _liveTimer.Tick += (_, _) => { if (!PauseLiveRefresh()) _ = RefreshAsync(false); };
        }
        if (!_liveTimer.IsEnabled) _liveTimer.Start();
    }

    private int _refresh;

    private static Palette SolidPalette(Color c)
    {
        var px = new byte[4 * 16];
        for (var i = 0; i < 16; i++) { px[i * 4] = c.B; px[i * 4 + 1] = c.G; px[i * 4 + 2] = c.R; px[i * 4 + 3] = 255; }
        return Palette.FromPixels(px, 4, 4);
    }

    private static string BuildSignature(Screens screens)
    {
        var parts = new List<string> { screens.Fit.ToString(), screens.Background.ToString() };
        foreach (var m in Monitors.All())
        {
            screens.Paths.TryGetValue(m.Device, out var p);
            long stamp = 0;
            try { if (!string.IsNullOrEmpty(p) && File.Exists(p)) stamp = File.GetLastWriteTimeUtc(p).Ticks; } catch { /* not ours to read: its path has to do */ }
            parts.Add($"{m.Device}|{m.Bounds.Width}x{m.Bounds.Height}|{p}|{stamp}");
        }
        return string.Join(";", parts);
    }

    // ----- detection -----
    /// <summary>What Windows says each screen shows now.</summary>
    private sealed record Screens(Dictionary<string, string> Paths, WallpaperFit Fit, Color Background);

    /// <summary>
    /// The path to show for one screen. A picture file that has gone is kept while it is the one already shown: Windows
    /// goes on showing it from its own copy. No path at all means a plain colour.
    /// </summary>
    internal static string? ScreenPath(string reported, bool exists, string? shown) =>
        reported.Length > 0 && (exists || string.Equals(reported, shown, StringComparison.OrdinalIgnoreCase)) ? reported : null;

    private Screens Detect()
    {
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var monitors = Monitors.All();
        var fit = WallpaperFit.Fill;
        var bg = Colors.Black;
        var gotCom = false;
        try
        {
            var dw = (IDesktopWallpaper)new DesktopWallpaperCom();
            if (dw.GetPosition(out var pos) == 0) fit = (WallpaperFit)pos;
            if (dw.GetBackgroundColor(out var cr) == 0) bg = Color.FromRgb((byte)(cr & 0xFF), (byte)((cr >> 8) & 0xFF), (byte)((cr >> 16) & 0xFF));
            if (dw.GetMonitorDevicePathCount(out var n) == 0)
            {
                for (uint i = 0; i < n; i++)
                {
                    if (dw.GetMonitorDevicePathAt(i, out var id) != 0 || string.IsNullOrEmpty(id)) continue;
                    if (dw.GetMonitorRECT(id, out var rect) != 0) continue;     // detached display
                    if (dw.GetWallpaper(id, out var path) != 0) continue;
                    var mon = monitors.FirstOrDefault(m => m.Bounds.Left == rect.Left && m.Bounds.Top == rect.Top);
                    if (mon is null || string.IsNullOrEmpty(path)) continue;
                    // With one screen Windows' own copy, read below, is sure to be this picture, and can be read at any size.
                    var before = monitors.Count > 1 && _monitorPath.TryGetValue(mon.Device, out var was) && _frames.ContainsKey(was) ? was : null;
                    if (ScreenPath(path, File.Exists(path), before) is { } use) { paths[mon.Device] = use; gotCom = true; }
                }
            }
        }
        catch (Exception ex) { Log.Warn("IDesktopWallpaper unavailable, using registry: " + ex.Message); }

        if (!gotCom)
        {
            // Registry fallback (also covers Windows 10 edge cases).
            var path = "";
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
                path = key?.GetValue("WallPaper") as string ?? "";
                var style = key?.GetValue("WallpaperStyle") as string ?? "10";
                var tile = key?.GetValue("TileWallpaper") as string ?? "0";
                fit = tile == "1" ? WallpaperFit.Tile : style switch { "0" => WallpaperFit.Center, "2" => WallpaperFit.Stretch, "6" => WallpaperFit.Fit, "22" => WallpaperFit.Span, _ => WallpaperFit.Fill };
            }
            catch (Exception ex) { Log.WarnOnce("Reading the wallpaper from the registry", ex); }
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                var transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
                path = File.Exists(transcoded) ? transcoded : "";
            }
            if (!string.IsNullOrEmpty(path)) foreach (var m in monitors) paths[m.Device] = path;
        }
        return new Screens(paths, fit, bg);
    }

    private static WallpaperFrame? Decode(string path, int maxWidth)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            int sw = frame.PixelWidth, sh = frame.PixelHeight;
            if (sw < 2 || sh < 2) return null;
            var scale = Math.Min(1.0, (double)maxWidth / sw);
            BitmapSource src = frame;
            if (scale < 1) src = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            var px = new byte[w * h * 4];
            conv.CopyPixels(px, w * 4, 0);
            return new WallpaperFrame { Path = path, Pixels = px, Width = w, Height = h, SourceWidth = sw, SourceHeight = sh };
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not decode wallpaper '{Path.GetFileName(path)}': {ex.Message}");
            return null;
        }
    }

    // ----- backdrops -----
    private async Task RebuildBackdropsAsync()
    {
        var gen = ++_generation;
        var monitors = Monitors.All();
        var jobs = monitors.Select(m => (Monitor: m, Frame: _monitorPath.TryGetValue(m.Device, out var p) && _frames.TryGetValue(p, out var f) ? f : null)).ToList();
        var fit = Fit; var bg = BackgroundColor; var blur = _blur; var sat = _saturation;
        var virtualBounds = new Native.RECT
        {
            Left = monitors.Min(m => m.Bounds.Left), Top = monitors.Min(m => m.Bounds.Top),
            Right = monitors.Max(m => m.Bounds.Right), Bottom = monitors.Max(m => m.Bounds.Bottom)
        };

        var result = await Task.Run(() =>
        {
            var blurred = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
            var sharp = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
            var down = DownscaleFor(blur);
            foreach (var (mon, frame) in jobs)
            {
                var tw = Math.Max(32, mon.Bounds.Width / down);
                var th = Math.Max(32, mon.Bounds.Height / down);
                var px = Compose(frame, mon, virtualBounds, fit, bg, tw, th);
                sharp[mon.Device] = ToBitmap((byte[])px.Clone(), tw, th);
                Adjust(px, sat);
                BoxBlur(px, tw, th, (int)Math.Round(blur / down / 1.6));
                blurred[mon.Device] = ToBitmap(px, tw, th);
            }
            return (blurred, sharp);
        });

        if (gen != _generation) return;     // a newer rebuild superseded this one
        _blurred = result.blurred;
        _sharp = result.sharp;
        BackdropsChanged?.Invoke();
        Rebuilt?.Invoke();
    }

    private static BitmapSource ToBitmap(byte[] px, int w, int h)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Render the wallpaper as Windows would place it on one monitor, at reduced resolution.</summary>
    internal static byte[] Compose(WallpaperFrame? frame, MonitorInfo mon, Native.RECT virtualBounds, WallpaperFit fit, Color bg, int tw, int th)
    {
        var dst = new byte[tw * th * 4];
        for (var i = 0; i < dst.Length; i += 4) { dst[i] = bg.B; dst[i + 1] = bg.G; dst[i + 2] = bg.R; dst[i + 3] = 255; }
        if (frame is null) return dst;

        // Work in monitor pixels: find the rectangle (ox, oy, dw, dh) the full image occupies, then sample.
        double mw = mon.Bounds.Width, mh = mon.Bounds.Height;
        double iw = frame.SourceWidth, ih = frame.SourceHeight;
        double ox, oy, dw, dh;
        var tile = false;
        if (frame.IsLive) fit = (WallpaperFit)(-1);   // a live capture maps 1:1 onto the virtual screen
        switch (fit)
        {
            case (WallpaperFit)(-1): dw = frame.SourceWidth; dh = frame.SourceHeight; ox = frame.Left - mon.Bounds.Left; oy = frame.Top - mon.Bounds.Top; break;
            case WallpaperFit.Stretch: ox = 0; oy = 0; dw = mw; dh = mh; break;
            case WallpaperFit.Fit: { var s = Math.Min(mw / iw, mh / ih); dw = iw * s; dh = ih * s; ox = (mw - dw) / 2; oy = (mh - dh) / 2; break; }
            case WallpaperFit.Center: dw = iw; dh = ih; ox = (mw - dw) / 2; oy = (mh - dh) / 2; break;
            case WallpaperFit.Tile: dw = iw; dh = ih; ox = -(mon.Bounds.Left - virtualBounds.Left); oy = -(mon.Bounds.Top - virtualBounds.Top); tile = true; break;
            case WallpaperFit.Span:
            {
                double vw = virtualBounds.Width, vh = virtualBounds.Height;
                var s = Math.Max(vw / iw, vh / ih);
                dw = iw * s; dh = ih * s;
                ox = (vw - dw) / 2 - (mon.Bounds.Left - virtualBounds.Left);
                oy = (vh - dh) / 2 - (mon.Bounds.Top - virtualBounds.Top);
                break;
            }
            default: { var s = Math.Max(mw / iw, mh / ih); dw = iw * s; dh = ih * s; ox = (mw - dw) / 2; oy = (mh - dh) / 2; break; }   // Fill
        }

        double sxScale = mw / tw, syScale = mh / th;
        var src = frame.Pixels; int fw = frame.Width, fh = frame.Height;
        for (var y = 0; y < th; y++)
        {
            var my = (y + 0.5) * syScale;
            var v = (my - oy) / dh;
            if (tile) v -= Math.Floor(v);
            if (v < 0 || v >= 1) continue;
            var fy = v * fh - 0.5;
            var y0 = Math.Clamp((int)Math.Floor(fy), 0, fh - 1); var y1 = Math.Min(y0 + 1, fh - 1); var wy = Math.Clamp(fy - y0, 0, 1);
            for (var x = 0; x < tw; x++)
            {
                var mx = (x + 0.5) * sxScale;
                var u = (mx - ox) / dw;
                if (tile) u -= Math.Floor(u);
                if (u < 0 || u >= 1) continue;
                var fx = u * fw - 0.5;
                var x0 = Math.Clamp((int)Math.Floor(fx), 0, fw - 1); var x1 = Math.Min(x0 + 1, fw - 1); var wx = Math.Clamp(fx - x0, 0, 1);
                int a = (y0 * fw + x0) * 4, b = (y0 * fw + x1) * 4, c = (y1 * fw + x0) * 4, d = (y1 * fw + x1) * 4, o = (y * tw + x) * 4;
                for (var ch = 0; ch < 3; ch++)
                {
                    var top = src[a + ch] + (src[b + ch] - src[a + ch]) * wx;
                    var bottom = src[c + ch] + (src[d + ch] - src[c + ch]) * wx;
                    dst[o + ch] = (byte)(top + (bottom - top) * wy);
                }
            }
        }
        return dst;
    }

    /// <summary>
    /// Saturation. Where the processor has AVX, four pixels at a time: the same operations in the same order as one at a
    /// time (no fused multiply-add, the same rounding), so the bytes are exactly the same.
    /// </summary>
    internal static void Adjust(byte[] px, double saturation) => Adjust(px, saturation, Avx.IsSupported);

    internal static void Adjust(byte[] px, double saturation, bool vectors)
    {
        if (Math.Abs(saturation - 1) < 0.01) return;
        var i = 0;
        if (vectors)
        {
            var span = px.AsSpan();
            var s = Vector256.Create(saturation);
            Vector256<double> kr = Vector256.Create(0.2126), kg = Vector256.Create(0.7152), kb = Vector256.Create(0.0722);
            Vector256<double> zero = Vector256<double>.Zero, top = Vector256.Create(255.0);
            Vector128<uint> low = Vector128.Create(0xFFu), alpha = Vector128.Create(0xFF000000u);
            for (; i + 16 <= px.Length; i += 16)
            {
                var v = MemoryMarshal.Read<Vector128<uint>>(span[i..]);
                var b = Avx.ConvertToVector256Double((v & low).AsInt32());
                var g = Avx.ConvertToVector256Double(((v >> 8) & low).AsInt32());
                var r = Avx.ConvertToVector256Double(((v >> 16) & low).AsInt32());
                var grey = kr * r + kg * g + kb * b;
                var ob = Avx.ConvertToVector128Int32WithTruncation(Vector256.Min(Vector256.Max(grey + (b - grey) * s, zero), top)).AsUInt32();
                var og = Avx.ConvertToVector128Int32WithTruncation(Vector256.Min(Vector256.Max(grey + (g - grey) * s, zero), top)).AsUInt32();
                var or = Avx.ConvertToVector128Int32WithTruncation(Vector256.Min(Vector256.Max(grey + (r - grey) * s, zero), top)).AsUInt32();
                var result = (v & alpha) | ob | (og << 8) | (or << 16);
                MemoryMarshal.Write(span[i..], in result);
            }
        }
        for (; i + 2 < px.Length; i += 4)
        {
            double b = px[i], g = px[i + 1], r = px[i + 2];
            var grey = 0.2126 * r + 0.7152 * g + 0.0722 * b;
            px[i] = (byte)Math.Clamp(grey + (b - grey) * saturation, 0, 255);
            px[i + 1] = (byte)Math.Clamp(grey + (g - grey) * saturation, 0, 255);
            px[i + 2] = (byte)Math.Clamp(grey + (r - grey) * saturation, 0, 255);
        }
    }

    /// <summary>Three box-blur passes approximate a Gaussian; O(pixels) regardless of radius.</summary>
    internal static void BoxBlur(byte[] px, int w, int h, int radius) => BoxBlur(px, w, h, radius, null);

    /// <summary>
    /// The same, working in <paramref name="scratch"/> (when it is at least as long as <paramref name="px"/>) instead of
    /// a new buffer, for pictures blurred many times a second. Every byte of the scratch is written before it is read.
    /// </summary>
    internal static void BoxBlur(byte[] px, int w, int h, int radius, byte[]? scratch) =>
        BoxBlur(px, w, h, radius, scratch, Vector128.IsHardwareAccelerated && Vector256.IsHardwareAccelerated);

    /// <summary>
    /// <paramref name="vectors"/> adds up a pixel's colours side by side along rows, and many columns at once down them,
    /// and divides by an exact multiply-and-shift. The sums and quotients are the same as one at a time, so the bytes are.
    /// </summary>
    internal static void BoxBlur(byte[] px, int w, int h, int radius, byte[]? scratch, bool vectors)
    {
        if (radius < 1) return;
        radius = Math.Min(radius, Math.Min(w, h) / 2 - 1);
        if (radius < 1) return;
        var tmp = scratch is not null && scratch.Length >= px.Length ? scratch : new byte[px.Length];
        var divide = DividerFor(radius * 2 + 1);
        if (!vectors || divide.Multiplier == 0)
        {
            for (var pass = 0; pass < 3; pass++)
            {
                BlurLine(px, tmp, w, h, radius, true, divide.Quotients);
                BlurLine(tmp, px, w, h, radius, false, divide.Quotients);
            }
            return;
        }
        var sums = ArrayPool<int>.Shared.Rent(w * 4);
        try
        {
            for (var pass = 0; pass < 3; pass++)
            {
                BlurRows(px, tmp, w, h, radius, divide);
                BlurColumns(tmp, px, w, h, radius, divide, sums);
            }
        }
        finally { ArrayPool<int>.Shared.Return(sums); }
    }

    /// <summary>
    /// Dividing one window's sum (at most 255 per pixel) by the window's size: every possible answer in a table, and a
    /// multiplier m with (sum × m) >> <see cref="Shift"/> = sum ÷ size for every possible sum, checked, or 0 if none is.
    /// </summary>
    internal sealed class Divider(byte[] quotients, int multiplier)
    {
        public readonly byte[] Quotients = quotients;
        public readonly int Multiplier = multiplier;
    }

    internal const int Shift = 22;
    private static readonly Divider?[] Dividers = new Divider?[64];

    internal static Divider DividerFor(int window)
    {
        if (window < Dividers.Length && Volatile.Read(ref Dividers[window]) is { } known) return known;
        var table = new byte[255 * window + 1];
        for (var s = 0; s < table.Length; s++) table[s] = (byte)(s / window);
        var m = (int)(((1L << Shift) + window - 1) / window);
        for (long s = 0; s < table.Length && m != 0; s++)
            if (s * m > int.MaxValue || (s * m) >> Shift != table[s]) m = 0;
        var made = new Divider(table, m);
        if (window < Dividers.Length) Volatile.Write(ref Dividers[window], made);   // two threads at once only store equal ones
        return made;
    }

    private static void BlurLine(byte[] src, byte[] dst, int w, int h, int r, bool horizontal, byte[] quotient)
    {
        int outer = horizontal ? h : w, inner = horizontal ? w : h;
        int stepInner = horizontal ? 4 : w * 4, stepOuter = horizontal ? w * 4 : 4;
        for (var o = 0; o < outer; o++)
        {
            var line = o * stepOuter;
            int sb = 0, sg = 0, sr = 0;
            for (var i = -r; i <= r; i++)
            {
                var idx = line + Math.Clamp(i, 0, inner - 1) * stepInner;
                sb += src[idx]; sg += src[idx + 1]; sr += src[idx + 2];
            }
            for (var i = 0; i < inner; i++)
            {
                var d = line + i * stepInner;
                dst[d] = quotient[sb]; dst[d + 1] = quotient[sg]; dst[d + 2] = quotient[sr]; dst[d + 3] = 255;
                var add = line + Math.Min(i + r + 1, inner - 1) * stepInner;
                var rem = line + Math.Max(i - r, 0) * stepInner;
                sb += src[add] - src[rem]; sg += src[add + 1] - src[rem + 1]; sr += src[add + 2] - src[rem + 2];
            }
        }
    }

    // Along each row: a pixel's four colour sums side by side (the fourth, alpha, is summed and then replaced by 255).
    private static void BlurRows(byte[] src, byte[] dst, int w, int h, int r, Divider divide)
    {
        var stride = w * 4;
        var m = Vector128.Create(divide.Multiplier);
        for (var y = 0; y < h; y++)
        {
            ReadOnlySpan<byte> s = src.AsSpan(y * stride, stride);
            var d = dst.AsSpan(y * stride, stride);
            var sum = Vector128<int>.Zero;
            for (var i = -r; i <= r; i++) sum += Colours(s, Math.Clamp(i, 0, w - 1) * 4);
            for (var i = 0; i < w; i++)
            {
                var q = (sum * m) >>> Shift;
                var shorts = Vector128.Narrow(q, q);
                var pixel = Vector128.Narrow(shorts, shorts).AsUInt32().ToScalar() | 0xFF000000u;
                MemoryMarshal.Write(d[(i * 4)..], in pixel);
                sum += Colours(s, Math.Min(i + r + 1, w - 1) * 4) - Colours(s, Math.Max(i - r, 0) * 4);
            }
        }
    }

    private static Vector128<int> Colours(ReadOnlySpan<byte> row, int at) =>
        Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(MemoryMarshal.Read<uint>(row[at..])).AsByte())).AsInt32();

    // Down every column at once, a row at a time: the same sums as walking each column, in memory order, 8 pixels at a go.
    private static void BlurColumns(byte[] src, byte[] dst, int w, int h, int r, Divider divide, int[] sums)
    {
        var stride = w * 4;
        var sum = sums.AsSpan(0, stride);
        sum.Clear();
        for (var i = -r; i <= r; i++)
        {
            var row = src.AsSpan(Math.Clamp(i, 0, h - 1) * stride, stride);
            for (var x = 0; x < row.Length; x++) sum[x] += row[x];
        }
        var m = Vector256.Create(divide.Multiplier);
        var opaque = Vector256.Create(0xFF000000u).AsByte();
        var quotient = divide.Quotients;
        for (var y = 0; y < h; y++)
        {
            var d = dst.AsSpan(y * stride, stride);
            ReadOnlySpan<byte> add = src.AsSpan(Math.Min(y + r + 1, h - 1) * stride, stride);
            ReadOnlySpan<byte> rem = src.AsSpan(Math.Max(y - r, 0) * stride, stride);
            var x = 0;
            for (; x + 32 <= stride; x += 32)
            {
                var s0 = Vector256.Create<int>(sum.Slice(x, 8)); var s1 = Vector256.Create<int>(sum.Slice(x + 8, 8));
                var s2 = Vector256.Create<int>(sum.Slice(x + 16, 8)); var s3 = Vector256.Create<int>(sum.Slice(x + 24, 8));
                var bytes = Vector256.Narrow(Vector256.Narrow((s0 * m) >>> Shift, (s1 * m) >>> Shift), Vector256.Narrow((s2 * m) >>> Shift, (s3 * m) >>> Shift));
                (bytes.AsUInt32().AsByte() | opaque).CopyTo(d.Slice(x, 32));
                var (aLow, aHigh) = Vector256.Widen(Vector256.Create(add.Slice(x, 32)));
                var (rLow, rHigh) = Vector256.Widen(Vector256.Create(rem.Slice(x, 32)));
                var (a0, a1) = Vector256.Widen(aLow); var (a2, a3) = Vector256.Widen(aHigh);
                var (r0, r1) = Vector256.Widen(rLow); var (r2, r3) = Vector256.Widen(rHigh);
                (s0 + a0.AsInt32() - r0.AsInt32()).CopyTo(sum.Slice(x, 8));
                (s1 + a1.AsInt32() - r1.AsInt32()).CopyTo(sum.Slice(x + 8, 8));
                (s2 + a2.AsInt32() - r2.AsInt32()).CopyTo(sum.Slice(x + 16, 8));
                (s3 + a3.AsInt32() - r3.AsInt32()).CopyTo(sum.Slice(x + 24, 8));
            }
            for (; x < stride; x += 4)
            {
                d[x] = quotient[sum[x]]; d[x + 1] = quotient[sum[x + 1]]; d[x + 2] = quotient[sum[x + 2]]; d[x + 3] = 255;
                for (var c = 0; c < 4; c++) sum[x + c] += add[x + c] - rem[x + c];
            }
        }
    }
}
