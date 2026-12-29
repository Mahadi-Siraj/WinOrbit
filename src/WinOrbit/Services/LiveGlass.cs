using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Security.Authorization.AppCapabilityAccess;
using WinOrbit.Core;
using WinOrbit.Interop;
using WinOrbit.Wallpaper;

namespace WinOrbit.Services;

/// <summary>
/// Live window glass (opt-in, off by default): instead of the wallpaper, glass shows a blurred picture of whatever is
/// on the screen behind it — the windows you have open.
///
/// How: Windows' screen-capture API (Windows.Graphics.Capture) hands over a frame only when something on that screen
/// changed. The frame stays on the graphics card, which shrinks it to an eighth of its size (mipmaps); only that small
/// picture — 240 × 135 for a 1080p screen — comes back to the CPU, where it gets the theme's blur and saturation. Glass at
/// rest is then drawn by the graphics card in a sheet of its own under the window (<see cref="GlassPlates"/>), so WPF has
/// nothing to redraw. Glass that moves inside its window, and all glass where that doesn't work, is drawn by WPF: each such
/// window keeps its own copy of the picture, and a new one is written only into the part that window's glass reads, and
/// only if that part changed, because every write makes WPF redraw the whole window. At most 20 updates a second (10 when saving power); nothing at all while the screen is still, and
/// 10 a second while only something away from all glass moves, or behind glass that a window covers. Nearly clear
/// looks (little blur, such as Liquid Clear) take a quarter-size picture instead (480 × 270) up to 30 times a second (20 when saving power),
/// so what moves behind the glass stays sharp. A strong PC gets every picture its screen shows, up to 60 a second, with any look. Nothing is saved or sent anywhere.
///
/// WinOrbit's own glass windows are kept out of captures (<c>WDA_EXCLUDEFROMCAPTURE</c>), or the glass would see
/// itself. That also leaves them out of screenshots, recordings and screen sharing while this is on — the setting says
/// so. Capture runs only for screens where WinOrbit glass is showing, never during a fullscreen app on that screen or
/// while the screen is off. Needs Windows 11 (earlier versions draw a yellow frame round a captured screen).
/// </summary>
public sealed partial class LiveGlass
{
    /// <summary>Mipmap level brought back to the CPU: 3 = an eighth of the screen's width and height.</summary>
    internal const int Level = 3;
    /// <summary>The level for nearly clear looks: 2 = a quarter of the screen's width and height.</summary>
    internal const int SharpLevel = 2;
    /// <summary>Shortest time between two updates of one screen's picture (20 a second; 10 on battery).</summary>
    internal const int MinGapMs = 50, BatteryGapMs = 100;
    /// <summary>The same for nearly clear looks (30 a second; 20 on battery), where movement behind the glass is plain to see.</summary>
    internal const int SharpGapMs = 33, SharpBatteryGapMs = 50;

    /// <summary>Which mipmap level to bring back for the theme's blur: sharper for nearly clear looks.</summary>
    internal static int LevelFor(double themeBlur) => themeBlur < WallpaperEngine.SharpBelowBlur ? SharpLevel : Level;
    /// <summary>Shortest time between two updates for the theme's blur.</summary>
    internal static int GapFor(double themeBlur, bool battery = false) => themeBlur < WallpaperEngine.SharpBelowBlur
        ? battery ? SharpBatteryGapMs : SharpGapMs
        : battery ? BatteryGapMs : MinGapMs;
    /// <summary>
    /// On a strong PC that isn't saving power: a little under a sixtieth of a second, so that no picture of a 60 Hz screen
    /// is let go for having come a moment early.
    /// </summary>
    internal const int SmoothGapMs = 14;
    private static int Gap => PcFit.Saving ? GapFor(Hub.Wallpaper.Blur, true) : PcFit.Level == Effort.Full ? SmoothGapMs : GapFor(Hub.Wallpaper.Blur);

    private readonly Dispatcher _ui;
    private readonly Dictionary<string, Feed> _feeds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Frame> _latest = new(StringComparer.OrdinalIgnoreCase);   // each screen's newest picture
    private readonly Dictionary<(IntPtr Window, string Device), Picture> _pictures = new();         // each window's copy of it
    private readonly List<Sample> _samples = new();                                                  // what each glass reads from its copy
    private readonly Dictionary<IntPtr, Window> _kept = new();      // windows kept out of captures
    private readonly HashSet<IntPtr> _refused = new();              // windows Windows wouldn't keep out: they use the wallpaper
    private Gpu? _gpu;
    private GlassPlates? _plates;   // the sheets that glass at rest is drawn on
    private bool _noPlates;         // they didn't work here: WPF draws all live glass
    private bool _on;

    /// <summary>The WinOrbit windows that show live glass (Windows leaves them out of captures).</summary>
    public IReadOnlyCollection<Window> GlassWindows => _kept.Values.ToList();

    public LiveGlass(Dispatcher ui)
    {
        _ui = ui;
        Hub.Foreground.FullscreenChanged += QueueReconcile;
        Island.MusicMode.CoveredChanged += QueueReconcile;
        Hub.Power.ScreenChanged += () => _ui.BeginInvoke(OnScreen);
        Hub.Foreground.ForegroundChanged += OnForeground;
        Hub.Power.Resumed += Wake;
        Hub.Shell.DisplayChanged += () => _ui.BeginInvoke(() => { StopFeeds(); QueueReconcile(); });
    }

    private bool _reconcileQueued;

    /// <summary>
    /// Reconcile a moment later, on its own turn of the message loop. Starting a capture is a COM call, and Windows
    /// refuses those while WinOrbit is answering an input-synchronous message (a window being moved or shown), which
    /// used to switch live glass off until it was turned off and on again.
    /// </summary>
    private void QueueReconcile()
    {
        if (_reconcileQueued) return;
        _reconcileQueued = true;
        _ui.BeginInvoke(DispatcherPriority.Background, () => { _reconcileQueued = false; Reconcile(); });
    }

    // ----- getting back up after a failure -----
    private readonly List<DateTime> _failures = new();
    private DispatcherTimer? _retry;

    /// <summary>
    /// How long to wait before starting again after a failure, or null to stay off. Failures in the last ten minutes
    /// count: 3, 6, 12 then 24 seconds, and after four of them it stays off (shown in Settings) so a broken driver
    /// can't keep it cycling.
    /// </summary>
    internal static TimeSpan? RetryAfter(IReadOnlyList<DateTime> failures, DateTime now)
    {
        var recent = failures.Count(f => now - f < TimeSpan.FromMinutes(10) && f <= now);
        return recent >= 4 ? null : TimeSpan.FromSeconds(3 * Math.Pow(2, recent));
    }

    /// <summary>Stop after a failure and, unless it keeps failing, start again by itself a few seconds later.</summary>
    private void Recover(string problem)
    {
        var now = DateTime.Now;
        var wait = RetryAfter(_failures, now);
        _failures.Add(now);
        _failures.RemoveAll(f => now - f >= TimeSpan.FromMinutes(10));
        Stop(wait is null ? Lang.F($"{problem} It failed several times, so it stays off until you turn it off and on.") : problem);
        if (wait is not { } w) return;
        _retry?.Stop();
        _retry = new DispatcherTimer(w, DispatcherPriority.Background, (_, _) =>
        {
            _retry?.Stop(); _retry = null;
            if (_on || !Hub.Settings.General.LiveGlass) return;
            Log.Info("Live glass: trying again");
            Apply();
        }, _ui);
        _retry.Start();
    }

    /// <summary>Windows 11, with screen capture available.</summary>
    public static bool Supported
    {
        get
        {
            try { return Environment.OSVersion.Version.Build >= 22000 && GraphicsCaptureSession.IsSupported(); }
            catch { return false; }
        }
    }

    /// <summary>Whether it is taking pictures of this screen now: it is on, and glass that shows them is there.</summary>
    internal bool Capturing(string device) => _on && _feeds.ContainsKey(device);
    /// <summary>Why it is off although the setting is on (shown in Settings), or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>Follow the setting. Call after it changes and once at start-up.</summary>
    public void Apply()
    {
        var want = Hub.Settings.General.LiveGlass && Supported;
        if (!want) _asked = false;   // turning it off and on lets the Store version ask Windows again
        if (want == _on) { if (_on) Reconcile(); return; }
        if (want) Start(); else Stop(null);
    }

    // ----- the Microsoft Store version: Windows' permission to capture -----
    private const string Programmatic = "graphicsCaptureProgrammatic", Borderless = "graphicsCaptureWithoutBorder";
    internal static readonly string NoCapturePermission = Lang.T("Windows hasn't allowed WinOrbit to capture the screen without a border. Allow it in Windows Settings › Privacy & security (Screenshot borders, and Screenshots and apps), then turn live glass off and on.");
    private bool _asking, _asked;

    public enum CaptureStep { Go, Ask, Refused }

    /// <summary>
    /// Whether this copy may start capturing. Only a packaged copy (the Microsoft Store version) needs Windows' permission
    /// to capture without the picker and without a coloured frame round the screen; it asks once, when live glass is
    /// turned on, and stays off if the answer is no (a frame round the screen would be worse than the wallpaper).
    /// </summary>
    internal static CaptureStep CaptureDecision(bool packaged, AppCapabilityAccessStatus programmatic, AppCapabilityAccessStatus borderless, bool askedAlready)
    {
        if (!packaged || (programmatic == AppCapabilityAccessStatus.Allowed && borderless == AppCapabilityAccessStatus.Allowed)) return CaptureStep.Go;
        var undecided = programmatic is AppCapabilityAccessStatus.Allowed or AppCapabilityAccessStatus.UserPromptRequired
                     && borderless is AppCapabilityAccessStatus.Allowed or AppCapabilityAccessStatus.UserPromptRequired;
        return undecided && !askedAlready ? CaptureStep.Ask : CaptureStep.Refused;
    }

    private static AppCapabilityAccessStatus Access(string capability)
    {
        try { return AppCapability.Create(capability).CheckAccess(); }
        catch (Exception ex) { Log.Warn($"Live glass: {capability}: {ex.Message}"); return AppCapabilityAccessStatus.DeniedBySystem; }
    }

    /// <summary>Windows shows its own prompts (once each); live glass then starts if both are allowed.</summary>
    private async void AskForCapture()
    {
        _asking = true;
        try
        {
            foreach (var capability in new[] { Programmatic, Borderless })
            {
                var cap = AppCapability.Create(capability);
                if (cap.CheckAccess() == AppCapabilityAccessStatus.UserPromptRequired)
                    Log.Info($"Live glass: asked Windows for {capability}: {await cap.RequestAccessAsync()}");
            }
        }
        catch (Exception ex) { Log.Warn("Live glass: asking Windows for capture permission failed: " + ex.Message); }
        finally { _asking = false; _asked = true; }
        Apply();
    }

    private void Start()
    {
        if (AppPackage.Packaged)
        {
            switch (CaptureDecision(true, Access(Programmatic), Access(Borderless), _asked))
            {
                case CaptureStep.Ask:
                    if (!_asking) AskForCapture();
                    return;
                case CaptureStep.Refused:
                    if (Problem != NoCapturePermission) Log.Info("Live glass: no capture permission from Windows");
                    Problem = NoCapturePermission;
                    return;
            }
        }
        // The graphics device itself is made by Reconcile, only while some screen needs capturing.
        _on = true;
        Problem = null;
        Log.Info("Live glass on");
        Hub.Wallpaper.NotifyBackdrops();   // surfaces ask again: their windows are kept out of captures and feeds start
        Reconcile();
    }

    private void Stop(string? problem)
    {
        if (!_on) return;
        _on = _inCaptures = false;
        _until = 0;
        _hide?.Stop();
        Problem = problem;
        StopFeeds();
        LetGo();
        foreach (var (hwnd, w) in _kept)
        {
            Native.SetWindowDisplayAffinity(hwnd, Native.WDA_NONE);
            w.IsVisibleChanged -= OnWindowChanged; w.LocationChanged -= OnWindowMoved;
        }
        _covered.Clear(); _reads.Clear();
        _kept.Clear(); _open.Clear(); _refused.Clear(); _latest.Clear(); _pictures.Clear(); _samples.Clear();
        Log.Info(problem is null ? "Live glass off" : "Live glass stopped: " + problem);
        Hub.Wallpaper.NotifyBackdrops();
    }

    private void StopFeeds()
    {
        foreach (var f in _feeds.Values) f.Dispose();
        _feeds.Clear();
        WatchKeys(false);
    }

    /// <summary>
    /// The live picture for glass inside <paramref name="visual"/> on <paramref name="mon"/>, or null to use the
    /// wallpaper (live glass off, the settings window, a window Windows wouldn't keep out of captures, or no picture yet).
    /// </summary>
    public BitmapSource? ImageFor(Visual visual, MonitorInfo mon)
    {
        // The settings window keeps the wallpaper: leaving it out of screenshots would surprise people.
        // (Not Application.MainWindow: WPF gives that title to the first window opened, usually the island.)
        if (!_on || Window.GetWindow(visual) is not { } w || w is Shell.MainWindow) return null;
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero || _refused.Contains(hwnd)) return null;
        if (!_kept.ContainsKey(hwnd))
        {
            if (!Native.SetWindowDisplayAffinity(hwnd, Native.WDA_EXCLUDEFROMCAPTURE))
            {
                Log.Warn($"Live glass: '{w.Title}' can't be kept out of captures (error {Marshal.GetLastWin32Error()}); it keeps the wallpaper");
                _refused.Add(hwnd);
                return null;
            }
            _kept[hwnd] = w;
            if (_inCaptures) Native.SetWindowDisplayAffinity(hwnd, Native.WDA_NONE);
            w.IsVisibleChanged += OnWindowChanged;
            w.LocationChanged += OnWindowMoved;
            w.Closed -= OnWindowClosed;   // once per window, however often live glass is turned on
            w.Closed += OnWindowClosed;
            QueueReconcile();
        }
        if (!_latest.TryGetValue(mon.Device, out var frame)) return null;
        if (!_pictures.TryGetValue((hwnd, mon.Device), out var pic))
        {
            // The window's own copy starts as the newest picture.
            pic = new Picture(new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null), frame.Width, frame.Height);
            pic.Bitmap.WritePixels(pic.All, frame.Pixels, frame.Width * 4, 0);
            pic.Current = pic.All;
            _pictures[(hwnd, mon.Device)] = pic;
        }
        return pic.Bitmap;
    }

    /// <summary>
    /// A glass inside <paramref name="visual"/> now shows <paramref name="view"/> (fractions of the picture) of
    /// <paramref name="image"/>. Called by <see cref="Design.GlassSurface.Slice"/> before the glass draws with it. A window's
    /// copy of the picture is only kept up to date where its glass reads it, so if this glass now reads further, the copy
    /// catches up first: what it draws is always the newest picture.
    /// </summary>
    public void Sampled(Visual visual, ImageSource image, Rect view)
    {
        foreach (var (key, pic) in _pictures)
        {
            if (!ReferenceEquals(pic.Bitmap, image)) continue;
            var area = Area(view, pic.Width, pic.Height);
            var sample = _samples.Find(s => s.Visual.TryGetTarget(out var v) && ReferenceEquals(v, visual));
            if (sample is null) _samples.Add(sample = new Sample(new WeakReference<Visual>(visual)));
            var moved = sample.Window != key.Window || sample.Device != key.Device || !sample.Area.Equals(area);
            sample.Window = key.Window; sample.Device = key.Device; sample.Area = area;
            if (moved) Publish(key.Device);
            if (!Contains(pic.Current, area) && _latest.TryGetValue(key.Device, out var frame) && frame.Width == pic.Width && frame.Height == pic.Height)
            {
                pic.Bitmap.WritePixels(pic.All, frame.Pixels, frame.Width * 4, 0);
                pic.Current = pic.All;
            }
            return;
        }
    }

    // ----- glass at rest, drawn on a sheet under its window (GlassPlates) -----

    /// <summary>Whether glass can be drawn on sheets now.</summary>
    internal bool HasSheets => _plates is not null;

    /// <summary>Draw <paramref name="glass"/>, in the window <paramref name="hwnd"/>, on its sheet. False: WPF has to draw it.</summary>
    internal bool Rest(Design.GlassSurface glass, IntPtr hwnd, string device, in PlateLook look, bool liquid, bool now)
    {
        if (_plates is null || !_kept.ContainsKey(hwnd) || !_latest.ContainsKey(device)) return false;
        try { return _plates.Set(glass, hwnd, device, look, liquid, _inCaptures || _open.Contains(hwnd), now); }
        catch (Exception ex) { NoPlates(ex); return false; }
    }

    /// <summary>WPF draws it again: off its sheet.</summary>
    internal void Unrest(Design.GlassSurface glass) => _plates?.Remove(glass);

    /// <summary>WPF doesn't draw this glass for now, so the window's copy of the picture needn't be kept up for it.</summary>
    internal void NotRead(Visual visual) => _samples.RemoveAll(s => s.Visual.TryGetTarget(out var v) && ReferenceEquals(v, visual));

    /// <summary>The window something has to go under to be behind the glass of <paramref name="hwnd"/>.</summary>
    internal IntPtr LowestOf(IntPtr hwnd) => _plates?.LowestOf(hwnd) ?? hwnd;

    // Live glass itself goes on without them, as it was before there were any.
    private void NoPlates(Exception ex)
    {
        _noPlates = true;
        Log.Warn("Live glass: the graphics card can't draw it under the windows, so WPF does: " + ex.Message);
        _ui.BeginInvoke(() => LetGo(false));
    }

    /// <summary>
    /// Let the sheets go, and with <paramref name="gpu"/> the graphics device: a moment after WPF was told to draw all
    /// glass itself, so that no glass is empty in between.
    /// </summary>
    private void LetGo(bool gpu = true)
    {
        var (plates, device) = (_plates, gpu ? _gpu : null);
        _plates = null;
        if (gpu) { _gpu = null; _noPlates = false; }   // a new device may well be able to
        if (plates is null) { device?.Dispose(); return; }
        Design.GlassSurface.LeaveSheets();
        var later = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromMilliseconds(120) };
        later.Tick += (_, _) => { later.Stop(); plates.Dispose(); device?.Dispose(); };
        later.Start();
    }

    /// <summary>In or out of captures: the window, and the sheet under it with it. False when Windows refuses the window.</summary>
    private bool InCaptures(IntPtr hwnd, bool shown)
    {
        if (_plates is { } plates && !plates.InCaptures(hwnd, shown)) NoPlates(new InvalidOperationException("a sheet can't be kept out of captures"));
        return Native.SetWindowDisplayAffinity(hwnd, shown ? Native.WDA_NONE : Native.WDA_EXCLUDEFROMCAPTURE);
    }

    private void OnWindowChanged(object? sender, DependencyPropertyChangedEventArgs e) => QueueReconcile();
    private void OnWindowMoved(object? sender, EventArgs e) => QueueReconcile();

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        // The handle is gone by now, so find the window's entry by the window itself.
        foreach (var hwnd in _kept.Where(k => ReferenceEquals(k.Value, sender)).Select(k => k.Key).ToList())
            Forget(hwnd);
        QueueReconcile();
    }

    private void Forget(IntPtr hwnd)
    {
        _kept.Remove(hwnd);
        _covered.Remove(hwnd);
        _open.Remove(hwnd);
        _plates?.Forget(hwnd);
        foreach (var key in _pictures.Keys.Where(k => k.Window == hwnd).ToList()) _pictures.Remove(key);
        _samples.RemoveAll(s => s.Window == hwnd);
    }

    /// <summary>
    /// Capture exactly the screens where WinOrbit glass is showing; none while the screen is off. With nothing to
    /// capture (a fullscreen game, the screen off, no glass showing) the graphics device is let go too: it and the
    /// graphics driver's working memory for it are some 50 MB.
    /// </summary>
    private void Reconcile()
    {
        if (!_on || _inCaptures) return;   // a screenshot: KeepOutAgain comes back here
        var monitors = Monitors.All();
        var showing = _kept.Where(k => k.Value.IsVisible && k.Value.WindowState != WindowState.Minimized)
            .Select(k => Native.MonitorFromWindow(k.Key, 2)).ToList();
        var want = Wanted(monitors, showing, Hub.Power.IsScreenShowing, Hub.Foreground.IsFullscreen ? Hub.Foreground.FullscreenDevice : null, Island.MusicMode.CoveredDevice);
        foreach (var device in _feeds.Keys.Where(d => !want.Contains(d)).ToList()) { _feeds[device].Dispose(); _feeds.Remove(device); }
        WatchKeys(want.Count > 0);
        if (want.Count == 0)
        {
            LetIn();
            if (_gpu is not null) { LetGo(); Log.Info("Live glass: nothing to capture, graphics device released"); }
            return;
        }
        if (!AllOut()) return;
        if (_gpu is null)
        {
            try { _gpu = Gpu.Create(); }
            catch (Exception ex) { Log.Warn("Live glass: " + ex.Message); Recover(Lang.T("The graphics card could not be used for it.")); return; }
        }
        if (_plates is null && !_noPlates)
        {
            try { _plates = new GlassPlates(_gpu, NoPlates); Design.GlassSurface.LookForRestAgain(); }
            catch (Exception ex) { NoPlates(ex); }
        }
        foreach (var mon in monitors.Where(m => want.Contains(m.Device) && !_feeds.ContainsKey(m.Device)))
        {
            try { _feeds[mon.Device] = new Feed(this, _gpu, mon); }
            catch (Exception ex)
            {
                Log.Warn("Live glass: " + ex.Message);
                if (ex is NotSupportedException) Stop(ex.Message);
                else Recover(Lang.T("Windows didn't allow the screen to be captured."));
                return;
            }
        }
    }

    /// <summary>A busy graphics card (a game loading, a video export) may take this long before live glass takes it for a failure.</summary>
    private const int GiveUpMs = 1600;

    /// <summary>Which screens to capture: those showing a WinOrbit glass window, unless the screen is off or something (a fullscreen app, Music Mode) covers it.</summary>
    internal static HashSet<string> Wanted(IReadOnlyList<MonitorInfo> monitors, IEnumerable<IntPtr> showingOn, bool screenOn, params string?[] covered)
    {
        var want = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!screenOn) return want;
        foreach (var handle in showingOn)
            if (monitors.FirstOrDefault(m => m.Handle == handle) is { } mon && !covered.Contains(mon.Device, StringComparer.OrdinalIgnoreCase))
                want.Add(mon.Device);
        return want;
    }

    /// <summary>Blur radius at the captured size (mipmap <paramref name="level"/>) that matches the wallpaper backdrop's blur.</summary>
    internal static int BlurRadius(double themeBlur, int level = Level) => Math.Max(1, (int)Math.Round(themeBlur / (1 << level) / 1.6));

/// <summary>Shortest time between looks while the screen behind only changes a little (about 3 a second).</summary>
    internal const int CalmGapMs = 300;
    /// <summary>A picture is shown when some 8 × 8 patch of it changed by at least this much on average (0–255 per colour).</summary>
    internal const double ChangeThreshold = 3;
    /// <summary>The same when the glass follows the screen at its own rate: looks come so close together that each differs only a little.</summary>
    internal const double SmoothThreshold = 0.75;
    /// <summary>How long the screen has to stay as good as still before the looks come further apart.</summary>
    internal const int StillAfterMs = 1500;

    /// <summary>
    /// Whether to look less often: only once nothing worth showing has come for a while. One look that differs little says
    /// nothing, since a wallpaper that drifts slowly gives many of those in a row, and the glass would follow it in steps.
    /// </summary>
    internal static bool IsCalm(long lastShown, long now) => now - lastShown >= StillAfterMs;

    /// <summary>
    /// Shortest time between looks while the screen changes, but nowhere near glass that can be seen: a video in a window,
    /// a blinking cursor. Short enough that a window dragged behind the glass is followed as soon as it gets there.
    /// </summary>
    internal const int ElsewhereGapMs = 100;

    /// <summary>How long until the next frame may be taken. A calm screen has a longer wait of its own (0: not calm).</summary>
    internal static long Due(long lastTaken, long now, int calm, int gap = MinGapMs) => Math.Max(0, Math.Max(calm, gap) - (now - lastTaken));

    /// <summary>How long the looks rest: not at all while glass has something to show, or had a moment ago.</summary>
    internal static int Rest(bool changed, long lastShown, long now) => !IsCalm(lastShown, now) ? 0 : changed ? ElsewhereGapMs : CalmGapMs;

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

    // ----- each window's copy of the picture -----
    // WPF redraws every window whose picture changes, and redrawing a see-through window is what costs. So each window
    // gets its own copy, updated only where its glass reads it and only when something there changed: a window whose
    // part of the screen stayed the same isn't redrawn, and what every glass draws is still the newest picture.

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

    private static bool None(Int32Rect r) => r.Width <= 0 || r.Height <= 0;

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

    /// <summary>A screen's newest picture.</summary>
    private sealed class Frame(byte[] pixels, int width, int height)
    {
        public readonly byte[] Pixels = pixels;
        public readonly int Width = width, Height = height;
    }

    /// <summary>One window's copy of a screen's picture.</summary>
    private sealed class Picture(WriteableBitmap bitmap, int width, int height)
    {
        public readonly WriteableBitmap Bitmap = bitmap;
        public readonly int Width = width, Height = height;
        public Int32Rect All => new(0, 0, Width, Height);
        /// <summary>Where this copy is known to hold the newest picture.</summary>
        public Int32Rect Current;
    }

    /// <summary>The part of a window's copy one glass reads (its brush's viewbox, with <see cref="Margin"/>).</summary>
    private sealed class Sample(WeakReference<Visual> visual)
    {
        public readonly WeakReference<Visual> Visual = visual;
        public IntPtr Window;
        public string Device = "";
        public Int32Rect Area;
    }

    // A new picture for one screen, on the UI thread.
    private void Show(string device, byte[] px, int w, int h, Action done)
    {
        try
        {
            if (!_on || !_feeds.ContainsKey(device)) return;
            if (!_latest.TryGetValue(device, out var frame) || frame.Width != w || frame.Height != h)
            {
                // The first picture of this screen, or a new size: every window starts a fresh copy of it.
                _latest[device] = new Frame(px.AsSpan(0, w * h * 4).ToArray(), w, h);
                foreach (var key in _pictures.Keys.Where(k => string.Equals(k.Device, device, StringComparison.OrdinalIgnoreCase)).ToList()) _pictures.Remove(key);
                _samples.RemoveAll(s => string.Equals(s.Device, device, StringComparison.OrdinalIgnoreCase));
                Hub.Wallpaper.NotifyBackdrops();   // glass switches from the wallpaper to this picture
                return;
            }
            _samples.RemoveAll(s => !s.Visual.TryGetTarget(out _));
            LookForCovered();
            foreach (var (key, pic) in _pictures)
            {
                if (!string.Equals(key.Device, device, StringComparison.OrdinalIgnoreCase)) continue;
                if (_covered.Contains(key.Window)) { pic.Current = default; continue; }   // nobody sees it: Uncover brings it up to date
                // Everything this window's glass reads. Sampled keeps it inside Current, where the copy matches the last
                // picture, so comparing with the last picture there tells whether the window would draw anything new.
                var read = default(Int32Rect);
                foreach (var s in _samples)
                    if (s.Window == key.Window && string.Equals(s.Device, device, StringComparison.OrdinalIgnoreCase)) read = Union(read, s.Area);
                if (!Same(px, frame.Pixels, w, read))
                    pic.Bitmap.WritePixels(read, px, w * 4, read.X, read.Y);
                pic.Current = read;
            }
            Buffer.BlockCopy(px, 0, frame.Pixels, 0, w * h * 4);
            Publish(device);
        }
        finally { done(); }
    }

    // ----- glass that a window covers -----
    private readonly HashSet<IntPtr> _covered = new();
    private long _lookedForCovered;
    // Per screen: the parts of the picture that glass drawn by WPF reads and somebody can see. Written by the UI thread as a whole.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Int32Rect[]> _reads = new(StringComparer.OrdinalIgnoreCase);

    private void Publish(string device) =>
        _reads[device] = [.. _samples.Where(s => string.Equals(s.Device, device, StringComparison.OrdinalIgnoreCase) && !_covered.Contains(s.Window)).Select(s => s.Area)];

    /// <summary>Which glass windows lie entirely behind other apps' windows. Looked at with new pictures only: nothing gets covered without one.</summary>
    private void LookForCovered()
    {
        var now = Environment.TickCount64;
        if (_lookedForCovered + (long)ElsewhereGapMs - 10 - now is > 0 and var wait)
        {
            // This may have been the last picture for long, and the one on which a window went away.
            if (_covered.Count > 0) LookAgain(wait);
            return;
        }
        _lookedForCovered = now;
        foreach (var hwnd in _kept.Keys)
        {
            var covered = IsCovered(hwnd);
            if (covered ? !_covered.Add(hwnd) : !_covered.Remove(hwnd)) continue;
            _plates?.Cover(hwnd, covered);
            if (!covered) Uncover(hwnd);
        }
    }

    private DispatcherTimer? _again;

    private void LookAgain(long ms)
    {
        if (_again is null)
        {
            _again = new DispatcherTimer(DispatcherPriority.Background, _ui);
            _again.Tick += (_, _) => { _again.Stop(); LookForCovered(); };
        }
        if (_again.IsEnabled) return;
        _again.Interval = TimeSpan.FromMilliseconds(ms);
        _again.Start();
    }

    private void Uncover(IntPtr hwnd)
    {
        foreach (var (key, pic) in _pictures)
            if (key.Window == hwnd && _latest.TryGetValue(key.Device, out var frame) && frame.Width == pic.Width && frame.Height == pic.Height)
            {
                pic.Bitmap.WritePixels(pic.All, frame.Pixels, frame.Width * 4, 0);
                pic.Current = pic.All;
            }
    }

    private static bool IsCovered(IntPtr hwnd)
    {
        if (!Native.IsWindowVisible(hwnd) || !Native.GetWindowRect(hwnd, out var r)) return false;
        var screen = Monitors.FromWindow(hwnd).Bounds;   // a widget may hang over the edge, where no window can cover it
        int left = Math.Max(r.Left, screen.Left), top0 = Math.Max(r.Top, screen.Top);
        foreach (var (x, y) in Points(left, top0, Math.Min(r.Right, screen.Right) - left, Math.Min(r.Bottom, screen.Bottom) - top0))
        {
            var top = Native.GetAncestor(Native.WindowFromPoint(new Native.POINT { X = x, Y = y }), 2);   // GA_ROOT
            if (top == IntPtr.Zero) return false;
            Native.GetWindowThreadProcessId(top, out var pid);
            if (!Hides(pid == (uint)Environment.ProcessId, Native.ClassNameOf(top), Native.GetWindowLongPtr(top, Native.GWL_EXSTYLE).ToInt64())) return false;
        }
        return true;
    }

    /// <summary>Nine places spread over a window, a little in from its edges.</summary>
    internal static IEnumerable<(int X, int Y)> Points(int left, int top, int width, int height)
    {
        if (width < 1 || height < 1) yield break;
        int dx = Math.Min(4, (width - 1) / 2), dy = Math.Min(4, (height - 1) / 2);
        foreach (var y in new[] { top + dy, top + height / 2, top + height - 1 - dy })
            foreach (var x in new[] { left + dx, left + width / 2, left + width - 1 - dx })
                yield return (x, y);
    }

    /// <summary>Whether a window at that place hides what is under it for sure: another app's, not the desktop, and not one that may be see-through.</summary>
    internal static bool Hides(bool own, string windowClass, long exStyle) =>
        !own && windowClass is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") && (exStyle & (Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT)) == 0;

    /// <summary>Whether two pictures of a screen differ where glass that can be seen reads them. Any thread, under the gate.</summary>
    private bool ChangedBehindGlass(string device, byte[] a, byte[] b, int w, int h, double threshold)
    {
        if (!_reads.TryGetValue(device, out var reads)) return true;   // not known yet
        foreach (var r in reads) if (Changed(a, b, w, h, r, threshold)) return true;
        return _plates?.Reads(device, w, h, r => Changed(a, b, w, h, r, threshold)) ?? false;
    }

    private void Fail(Exception ex)
    {
        Log.Error("Live glass", ex);
        _ui.BeginInvoke(() => { if (_on) Recover(Lang.T("It stopped after a graphics error.")); });
    }

    // ------------------------------------------------------------------ one screen

    private sealed class Feed : IDisposable
    {
        private readonly LiveGlass _owner;
        private readonly Gpu _gpu;
        private readonly string _device;
        private readonly GraphicsCaptureItem _item;
        private readonly Direct3D11CaptureFramePool _pool;
        private readonly GraphicsCaptureSession _session;
        private IntPtr _mips, _view, _staging;
        private int _w, _h, _sw, _sh, _level = Level;
        private const int Buffers = 1;   // one waiting frame at most: Windows holds the next until it is taken
        private bool _scheduled, _reading, _closed, _paused, _first = true;
        private int _calm;   // the looks rest this long (see Rest)
        private long _frames;
        /// <summary>How many times Windows said that the screen changed.</summary>
        public long Frames => Interlocked.Read(ref _frames);
        private byte[] _shown = Array.Empty<byte>();
        private long _lastTaken, _lastShown;   // shown: where glass reads it
        private readonly byte[][] _buffers = new byte[2][];
        private readonly byte[][] _scratch = new byte[2][];   // the blur's working space, one per buffer, kept between pictures
        private readonly bool[] _busy = new bool[2];
        // The last picture read back, before blurring, and the look it was blurred with (see Repeats).
        private byte[] _raw = Array.Empty<byte>();
        private bool _rawValid;
        private double _rawSaturation;
        private int _rawRadius, _deciding;

        public Feed(LiveGlass owner, Gpu gpu, MonitorInfo mon)
        {
            _owner = owner; _gpu = gpu; _device = mon.Device;
            _item = GpuCapture.ForMonitor(mon.Handle);
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(gpu.WinRt, DirectXPixelFormat.B8G8R8A8UIntNormalized, Buffers, _item.Size);
            _session = _pool.CreateCaptureSession(_item);
            try
            {
                _session.IsCursorCaptureEnabled = false;
                GpuCapture.NoBorder(_session);
                lock (_gpu.Gate) Allocate(_item.Size.Width, _item.Size.Height, LevelFor(Hub.Wallpaper.Blur));
                _pool.FrameArrived += OnFrame;
                _item.Closed += OnItemClosed;
                _session.StartCapture();
            }
            catch { Dispose(); throw; }
        }

        // Called under the GPU gate. The mip chain always reaches the softest level, so either level can be read from it.
        private void Allocate(int w, int h, int level)
        {
            Release();
            _w = w; _h = h; _level = level;
            (_sw, _sh) = Shrunk(w, h, level);
            var desc = new Native.D3D11_TEXTURE2D_DESC
            {
                Width = (uint)w, Height = (uint)h, MipLevels = Level + 1, ArraySize = 1, Format = Native.DXGI_FORMAT_B8G8R8A8_UNORM, SampleCount = 1,
                Usage = Native.D3D11_USAGE_DEFAULT, BindFlags = Native.D3D11_BIND_SHADER_RESOURCE | Native.D3D11_BIND_RENDER_TARGET, MiscFlags = Native.D3D11_RESOURCE_MISC_GENERATE_MIPS
            };
            Marshal.ThrowExceptionForHR(_gpu.CreateTexture2D(_gpu.Device, ref desc, IntPtr.Zero, out _mips));
            Marshal.ThrowExceptionForHR(_gpu.CreateView(_gpu.Device, _mips, IntPtr.Zero, out _view));
            var staging = new Native.D3D11_TEXTURE2D_DESC
            {
                Width = (uint)_sw, Height = (uint)_sh, MipLevels = 1, ArraySize = 1, Format = Native.DXGI_FORMAT_B8G8R8A8_UNORM, SampleCount = 1,
                Usage = Native.D3D11_USAGE_STAGING, CPUAccessFlags = Native.D3D11_CPU_ACCESS_READ
            };
            Marshal.ThrowExceptionForHR(_gpu.CreateTexture2D(_gpu.Device, ref staging, IntPtr.Zero, out _staging));
            _buffers[0] = new byte[_sw * _sh * 4];
            _buffers[1] = new byte[_sw * _sh * 4];
            _scratch[0] = new byte[_sw * _sh * 4];
            _scratch[1] = new byte[_sw * _sh * 4];
            _shown = new byte[_sw * _sh * 4];
            _raw = new byte[_sw * _sh * 4];
            _rawValid = false;
            _first = true;
        }

        // Called under the GPU gate right after a picture is read back. A picture with the same bytes as the one read
        // before, blurred the same way, comes out of blurring exactly as that one did: the glass already shows it, or it
        // differed too little from what is shown to be shown. So it is treated as a still screen without blurring it
        // again. Only while no other picture is half-way through, so the order of decisions is the same as before.
        private bool Repeats(byte[] px, double saturation, int radius)
        {
            if (px.Length != _raw.Length) { _rawValid = false; return false; }
            if (_rawValid && _deciding == 0 && saturation == _rawSaturation && radius == _rawRadius && px.AsSpan().SequenceEqual(_raw))
            {
                _calm = Rest(false, _lastShown, PreciseDelay.Now);
                return true;
            }
            Buffer.BlockCopy(px, 0, _raw, 0, px.Length);
            _rawValid = true; _rawSaturation = saturation; _rawRadius = radius;
            return false;
        }

        private void Release()
        {
            if (_staging != IntPtr.Zero) { Marshal.Release(_staging); _staging = IntPtr.Zero; }
            if (_view != IntPtr.Zero) { Marshal.Release(_view); _view = IntPtr.Zero; }
            if (_mips != IntPtr.Zero) { Marshal.Release(_mips); _mips = IntPtr.Zero; }
        }

        // Windows has a changed frame waiting (any thread). It is left in the pool until it is due: with a one-frame
        // pool, Windows captures nothing more until it's taken, so a screen that changes 60 times a second (a video,
        // an animated wallpaper) costs no more than MinGapMs allows.
        private void OnFrame(Direct3D11CaptureFramePool pool, object _)
        {
            Interlocked.Increment(ref _frames);
            long wait;
            lock (_gpu.Gate)
            {
                if (_closed || _scheduled || _paused) return;
                _scheduled = true;
                wait = Due(_lastTaken, PreciseDelay.Now, _calm, Gap);
            }
            if (wait > 0) _ = PreciseDelay.Wait((int)wait).ContinueWith(_ => Take(), TaskScheduler.Default);
            else _ = Task.Run(Take);
        }

        // The monitor went away (switched off, unplugged, a driver starting again): look again which screens there are.
        private void OnItemClosed(GraphicsCaptureItem item, object _) => _owner._ui.BeginInvoke(() =>
        {
            if (_closed) return;
            _owner._feeds.Remove(_device);
            Dispose();
            _owner.QueueReconcile();
        });

        /// <summary>The glass's own windows are about to be in captures: leave every frame alone.</summary>
        public void Pause() { lock (_gpu.Gate) _paused = true; }

        /// <summary>They are out again. The frame that waited still shows them, so it is let go.</summary>
        public void Resume()
        {
            lock (_gpu.Gate)
            {
                if (_closed || !_paused) return;
                _paused = false;
                while (_pool.TryGetNextFrame() is { } frame) frame.Dispose();
            }
        }

        private void Retry()
        {
            lock (_gpu.Gate) { if (_closed || _scheduled) return; _scheduled = true; }
            _ = PreciseDelay.Wait(Gap).ContinueWith(_ => Take(), TaskScheduler.Default);
        }

        // Take the waiting frame: shrink it on the card, read the small picture back, blur it, hand it to the UI thread.
        private async Task Take()
        {
            var slot = -1;
            bool deciding = false, mineToRead = false;
            try
            {
                int w, h, level;
                lock (_gpu.Gate)
                {
                    _scheduled = false;
                    if (_closed || _paused) return;
                    slot = _reading ? -1 : _busy[0] ? (_busy[1] ? -1 : 1) : 0;
                    if (slot < 0) { Retry(); return; }   // still busy with the last picture; the frame waits in the pool
                    using var frame = _pool.TryGetNextFrame();
                    if (frame is null) { slot = -1; return; }
                    _lastTaken = PreciseDelay.Now;
                    var size = frame.ContentSize;
                    if (size.Width != _w || size.Height != _h)
                    {
                        // The screen's resolution changed: resize everything and wait for the next frame.
                        _pool.Recreate(_gpu.WinRt, DirectXPixelFormat.B8G8R8A8UIntNormalized, Buffers, size);
                        Allocate(size.Width, size.Height, LevelFor(Hub.Wallpaper.Blur));
                        slot = -1;
                        return;
                    }
                    // The look switched between nearly clear and frosted: take this frame at the new picture size.
                    var want = LevelFor(Hub.Wallpaper.Blur);
                    if (want != _level) Allocate(_w, _h, want);
                    _busy[slot] = true;
                    _reading = mineToRead = true;
                    var texture = GpuCapture.TextureOf(frame.Surface);
                    try
                    {
                        var full = new Native.D3D11_BOX { Right = (uint)_w, Bottom = (uint)_h, Back = 1 };
                        _gpu.Copy(_gpu.Context, _mips, 0, 0, 0, 0, texture, 0, ref full);
                    }
                    finally { Marshal.Release(texture); }
                    _gpu.GenerateMips(_gpu.Context, _view);
                    var small = new Native.D3D11_BOX { Right = (uint)_sw, Bottom = (uint)_sh, Back = 1 };
                    _gpu.Copy(_gpu.Context, _staging, 0, 0, 0, 0, _mips, (uint)_level, ref small);
                    w = _sw; h = _sh; level = _level;
                }   // the frame goes back to Windows here, ready for the next change

                // Read back once the card has finished, instead of spinning in Map while it works.
                var px = _buffers[slot];
                var scratch = _scratch[slot];
                double saturation = 0;
                int radius = 0;
                var asked = PreciseDelay.Now;
                while (true)
                {
                    int hr;
                    lock (_gpu.Gate)
                    {
                        if (_closed) return;
                        hr = _gpu.Map(_gpu.Context, _staging, 0, Native.D3D11_MAP_READ, Native.D3D11_MAP_FLAG_DO_NOT_WAIT, out var mapped);
                        if (hr == 0)
                        {
                            try
                            {
                                for (var y = 0; y < h; y++)
                                    Marshal.Copy(mapped.pData + y * (int)mapped.RowPitch, px, y * w * 4, w * 4);
                            }
                            finally { _gpu.Unmap(_gpu.Context, _staging, 0); _reading = mineToRead = false; }
                            saturation = Hub.Wallpaper.Saturation;
                            radius = BlurRadius(Hub.Wallpaper.Blur, level);
                            if (Repeats(px, saturation, radius)) return;   // finally hands the buffer back
                            _deciding++; deciding = true;
                        }
                    }
                    if (hr == 0) break;
                    if (hr != Native.DXGI_ERROR_WAS_STILL_DRAWING || PreciseDelay.Now - asked > GiveUpMs) Marshal.ThrowExceptionForHR(hr);
                    await PreciseDelay.Wait(2).ConfigureAwait(false);
                }
                WallpaperEngine.Adjust(px, saturation);
                WallpaperEngine.BoxBlur(px, w, h, radius, scratch);
                // Skip pictures that barely differ from what the glass already shows (a gently animated wallpaper):
                // no redraw, and the next look comes later. A real change anywhere — a window moving behind — shows.
                lock (_gpu.Gate)
                {
                    _deciding--; deciding = false;
                    if (w != _sw || h != _sh) return;   // the look changed meanwhile and the pictures are another size now
                    var enough = Gap == SmoothGapMs ? SmoothThreshold : ChangeThreshold;
                    var show = _first || Changed(px, _shown, w, h, enough);
                    var now = PreciseDelay.Now;
                    if (show && (_first || _owner.ChangedBehindGlass(_device, px, _shown, w, h, enough))) _lastShown = now;
                    _calm = Rest(show, _lastShown, now);
                    if (!show) return;   // finally hands the buffer back
                    Buffer.BlockCopy(px, 0, _shown, 0, px.Length);
                    _first = false;
                }
                _owner._plates?.Show(_device, px, w, h);
                var mine = slot;
                slot = -1;   // the UI thread hands it back
                _ = _owner._ui.BeginInvoke(() => _owner.Show(_device, px, w, h, () => { lock (_gpu.Gate) _busy[mine] = false; }));
            }
            catch (Exception ex) { _owner.Fail(ex); }
            finally
            {
                if (slot >= 0 || deciding) lock (_gpu.Gate)
                {
                    if (slot >= 0) { _busy[slot] = false; if (mineToRead) _reading = false; }
                    if (deciding) _deciding--;
                }
            }
        }

        public void Dispose()
        {
            // Mark closed under the gate (Take checks it before touching the pool), but close the capture outside it:
            // a frame callback may be waiting for the gate, and closing the session can wait for that callback.
            lock (_gpu.Gate)
            {
                if (_closed) return;
                _closed = true;
            }
            _pool.FrameArrived -= OnFrame;
            _item.Closed -= OnItemClosed;
            _session.Dispose();
            _pool.Dispose();
            lock (_gpu.Gate) Release();
        }
    }
}
