using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// Screenshots with live glass on. The glass would see itself in the screen it copies, so its windows are left out of
/// every capture, and with that out of the user's screenshots. While a screenshot may be about to be taken, the glass
/// holds its last picture and its windows are let into captures; a moment later they are kept out again and it goes on.
///
/// The keys come before the picture (Win + Shift + S, Win + Print Screen, Print Screen). Three keys are looked at some
/// thirty times a second, only while a screen is being copied: Windows, Shift and Print Screen. No keyboard hook: that
/// would be handed everything that is typed.
/// </summary>
public sealed partial class LiveGlass
{
    /// <summary>How long the windows stay in captures after the keys of a screenshot: the Snipping Tool may first have to start.</summary>
    internal const int ShotMs = 2500;
    /// <summary>The same after the Windows key alone was held, which may have been for anything.</summary>
    internal const int KeyMs = 300;
    /// <summary>The Windows key held this long is no tap for the Start menu: Print Screen may follow.</summary>
    internal const int HeldMs = 120;
    private const int LookMs = 30;

    /// <summary>For how many more milliseconds the windows belong in captures, given what is held down now; 0: these keys say nothing.</summary>
    internal static int ShotFor(bool win, bool shift, bool print, long winHeldMs) =>
        print || win && shift ? ShotMs : win && winHeldMs >= HeldMs ? KeyMs : 0;

    /// <summary>Windows' own screenshot tool: while it is in front it may take another picture at any time.</summary>
    internal static bool IsSnipper(string process) =>
        process.Equals("SnippingTool", StringComparison.OrdinalIgnoreCase) || process.Equals("ScreenClippingHost", StringComparison.OrdinalIgnoreCase);

    private System.Threading.Timer? _keys;
    private int _looking;
    private long _winSince = -1, _askedUntil;
    private DispatcherTimer? _hide;
    private bool _inCaptures;
    private long _until;

    /// <summary>Look at the keys only while some screen is being copied.</summary>
    private void WatchKeys(bool on)
    {
        if (on == _keys is not null) return;
        _keys?.Dispose();
        if (on) _ = Native.GetAsyncKeyState(Native.VK_SNAPSHOT);   // forget a press from before
        _keys = on ? new System.Threading.Timer(_ => LookAtKeys(), null, LookMs, LookMs) : null;
        _winSince = -1;
    }

    // On a thread of its own, so that a busy window doesn't make it late.
    private void LookAtKeys()
    {
        if (Interlocked.Exchange(ref _looking, 1) == 1) return;
        try
        {
            static bool Down(int key) => Native.GetAsyncKeyState(key) < 0;
            var now = PreciseDelay.Now;
            var win = Down(Native.VK_LWIN) || Down(Native.VK_RWIN);
            // Print Screen can be down and up between two looks; the low bit says it was pressed since the last one.
            var print = Native.GetAsyncKeyState(Native.VK_SNAPSHOT) != 0;
            _winSince = !win ? -1 : _winSince < 0 ? now : _winSince;
            var ms = ShotFor(win, win && Down(Native.VK_SHIFT), print, win ? now - _winSince : 0);
            // Keys that stay down ask again only when the time runs out.
            if (ms == 0 || now + ms - _askedUntil < KeyMs / 2) return;
            _askedUntil = now + ms;
            _ui.BeginInvoke(DispatcherPriority.Send, () => LetIntoCaptures(ms));
        }
        finally { Volatile.Write(ref _looking, 0); }
    }

    /// <summary>
    /// Hold the glass as it is and let its windows into captures for <paramref name="ms"/>. False when they are in them
    /// anyway (live glass is off, or is copying nothing), or must stay out: WinOrbit is recording the screen, and they
    /// would pop up in the film.
    /// </summary>
    private bool LetIntoCaptures(int ms)
    {
        if (!_on || _kept.Count == 0 || _feeds.Count == 0 && !_inCaptures || Capture.ScreenCapture.Recording) return false;
        _until = Math.Max(_until, PreciseDelay.Now + ms);
        if (!_inCaptures)
        {
            _inCaptures = true;
            foreach (var feed in _feeds.Values) feed.Pause();   // first, or the glass would see itself
            foreach (var hwnd in _kept.Keys) Native.SetWindowDisplayAffinity(hwnd, Native.WDA_NONE);
        }
        _hide ??= new DispatcherTimer(DispatcherPriority.Background, _ui);
        _hide.Tick -= OnHide; _hide.Tick += OnHide;
        _hide.Stop();
        _hide.Interval = TimeSpan.FromMilliseconds(Math.Max(1, _until - PreciseDelay.Now));
        _hide.Start();
        return true;
    }

    private void OnHide(object? sender, EventArgs e)
    {
        _hide!.Stop();
        _until = 0;
        if (IsSnipper(Hub.Foreground.ProcessName) && Hub.Power.IsScreenShowing && LetIntoCaptures(KeyMs)) return;
        KeepOutAgain();
    }

    private void OnScreen()
    {
        if (_inCaptures && !Hub.Power.IsScreenShowing) { _hide?.Stop(); KeepOutAgain(); }
        else QueueReconcile();
    }

    private void KeepOut(IEnumerable<IntPtr> windows)
    {
        foreach (var hwnd in windows.Where(_kept.ContainsKey).ToList())
            if (!Native.SetWindowDisplayAffinity(hwnd, Native.WDA_EXCLUDEFROMCAPTURE))
            {
                Log.Warn($"Live glass: '{_kept[hwnd].Title}' couldn't be kept out of captures again; it keeps the wallpaper");
                Forget(hwnd);
                _refused.Add(hwnd);
            }
    }

    // While nothing is copied (a fullscreen app covers the screen) the glass can't see itself: its windows are in
    // captures like any other, and no keys need watching.
    private readonly HashSet<IntPtr> _open = new();

    private void LetIn()
    {
        foreach (var hwnd in _kept.Keys) if (_open.Add(hwnd)) Native.SetWindowDisplayAffinity(hwnd, Native.WDA_NONE);
    }

    /// <summary>False when windows first had to be taken out of captures; it asks again once the screen is drawn without them.</summary>
    private bool AllOut()
    {
        if (_open.Count == 0) return true;
        KeepOut(_open);
        _open.Clear();
        Again();
        return false;
        async void Again() { await Drawn(); QueueReconcile(); }
    }

    private void OnForeground()
    {
        if (IsSnipper(Hub.Foreground.ProcessName)) LetIntoCaptures(ShotMs);
        else ExpectChange();
    }

    /// <summary>Out of captures again; the glass goes on as soon as the screen has been drawn without them.</summary>
    private async void KeepOutAgain()
    {
        if (!_inCaptures) return;
        KeepOut(_kept.Keys);
        _until = 0;
        _inCaptures = false;
        await Drawn();
        if (_inCaptures || !_on) return;   // the next screenshot already
        foreach (var feed in _feeds.Values) feed.Resume();
        Reconcile();
    }

    /// <summary>Two rounds of Windows putting the screen together: what was changed before is on it, and in captures.</summary>
    private static Task Drawn() => Task.Run(() => { for (var i = 0; i < 2; i++) if (Native.DwmFlush() != 0) Thread.Sleep(17); });

    /// <summary>For WinOrbit's own screenshots: returns once its glass windows are in captures.</summary>
    internal async Task ReadyForShot()
    {
        if (LetIntoCaptures(KeyMs)) await Drawn();
    }

    // ----- getting going again -----

    /// <summary>
    /// The PC woke up or was unlocked. The graphics device and the captures may be dead without having said so, and
    /// failures from before say nothing about now: start afresh.
    /// </summary>
    private void Wake()
    {
        _failures.Clear();
        if (!_on) { if (Problem != NoCapturePermission) Apply(); return; }
        Restart("the PC woke up");
    }

    private void Restart(string why)
    {
        Log.Info("Live glass: starting again, " + why);
        StopFeeds();
        _gpu?.Dispose(); _gpu = null;
        QueueReconcile();
    }

    /// <summary>How long after another window came to the front its picture must have arrived.</summary>
    private const int SilentMs = 2500;
    private DispatcherTimer? _expect;
    private long _lastRestart = -1;
    private int _quiet;

    /// <summary>Whether to take a capture for dead: twice in a row the screen should have changed and nothing came. Not more than once a minute.</summary>
    internal static bool Silent(int quiet, long sinceRestartMs) => quiet >= 2 && sinceRestartMs >= 60_000;

    // A capture can stop without a word (a graphics driver starting again). A still screen looks the same, so it is only
    // checked when the screen is known to have changed: another window came to the front.
    private void ExpectChange()
    {
        if (_feeds.Count == 0 || _inCaptures || _expect is not null) return;
        if (!_feeds.TryGetValue(Hub.Foreground.ForegroundDevice, out var feed)) return;
        var device = Hub.Foreground.ForegroundDevice;
        // A window that came to the front without a visible change (it was in full view) is no proof; two in a row are.
        var before = feed.Frames;
        _expect = new DispatcherTimer(TimeSpan.FromMilliseconds(SilentMs), DispatcherPriority.Background, (_, _) =>
        {
            _expect!.Stop(); _expect = null;
            if (_inCaptures || !_feeds.TryGetValue(device, out var now) || !ReferenceEquals(now, feed)) { _quiet = 0; return; }
            _quiet = now.Frames == before ? _quiet + 1 : 0;
            if (!Silent(_quiet, _lastRestart < 0 ? long.MaxValue : PreciseDelay.Now - _lastRestart)) return;
            _quiet = 0;
            _lastRestart = PreciseDelay.Now;
            Restart("the screen changed and no picture came");
        }, _ui);
        _expect.Start();
    }
}
