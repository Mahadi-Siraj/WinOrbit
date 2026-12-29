using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>Which window is in front and whether it fills the screen, from Windows' own events: nothing is polled for each frame.</summary>
public sealed class ForegroundWatcher : IDisposable
{
    public bool IsFullscreen { get; private set; }
    public bool DesktopForeground { get; private set; }
    public string ProcessName { get; private set; } = "";
    public string FullscreenDevice { get; private set; } = "";
    /// <summary>The monitor the foreground window is on.</summary>
    public string ForegroundDevice { get; private set; } = "";

    public event Action? FullscreenChanged;
    public event Action? ForegroundChanged;
    /// <summary>A window came to the front, moved or was resized, or the slow safety look went by.</summary>
    public event Action? Looked;

    private readonly Native.WinEventProc _proc, _moveProc;   // kept alive for the lifetime of the hooks
    private IntPtr _hook, _moveHook;
    private uint _movePid;
    private IntPtr _fg;
    private readonly DispatcherTimer _timer, _settle;
    private readonly uint _ownPid = (uint)Environment.ProcessId;

    public ForegroundWatcher()
    {
        _proc = (_, _, _, _, _, _, _) => Evaluate(true);
        // Out-of-context hook: the callback runs in OUR process. Nothing is injected anywhere.
        _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
        // A window can go fullscreen without a foreground change (F11, a video's fullscreen button). Windows reports
        // the foreground window moving or resizing, so that is checked straight away (coalesced to one check per
        // burst of moves); a slow timer stays as a safety net for anything that slips past.
        _moveProc = (_, _, hwnd, idObject, _, _, _) => { if (idObject == 0 && hwnd == _fg) { _settle!.Stop(); _settle.Start(); } };
        _settle = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
        _settle.Tick += (_, _) => { _settle.Stop(); Evaluate(false); };
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2.5) };
        _timer.Tick += (_, _) => Evaluate(false);
        _timer.Start();
    }

    /// <summary>Listen for moves and resizes of the foreground app's windows only (re-aimed when the foreground changes).</summary>
    private void WatchMoves(uint pid)
    {
        if (pid == _movePid) return;
        if (_moveHook != IntPtr.Zero) { Native.UnhookWinEvent(_moveHook); _moveHook = IntPtr.Zero; }
        _movePid = pid;
        if (pid != 0 && pid != _ownPid)
            _moveHook = Native.SetWinEventHook(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _moveProc, pid, 0, Native.WINEVENT_OUTOFCONTEXT);
    }

    private void Evaluate(bool foregroundEvent)
    {
        try
        {
            var fg = Native.GetForegroundWindow();
            _fg = fg;
            var cls = fg == IntPtr.Zero ? "" : Native.ClassNameOf(fg);
            var desktop = cls is "Progman" or "WorkerW";
            var shell = desktop || cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" or "TopLevelWindowForOverflowXamlIsland";
            Native.GetWindowThreadProcessId(fg, out var pid);
            WatchMoves(shell ? 0 : pid);

            var full = false;
            var device = "";
            if (fg != IntPtr.Zero) ForegroundDevice = Monitors.FromWindow(fg).Device;
            if (fg != IntPtr.Zero && !shell && pid != _ownPid && Native.GetWindowRect(fg, out var r))
            {
                var mon = Monitors.FromWindow(fg);
                var covers = r.Left <= mon.Bounds.Left && r.Top <= mon.Bounds.Top && r.Right >= mon.Bounds.Right && r.Bottom >= mon.Bounds.Bottom;
                if (covers)
                {
                    var style = Native.GetWindowLongPtr(fg, Native.GWL_STYLE).ToInt64();
                    var hasCaption = (style & 0x00C00000) == 0x00C00000;
                    Native.SHQueryUserNotificationState(out var quns);
                    full = !hasCaption || quns is 2 or 3 or 4;   // BUSY, D3D fullscreen, presentation mode
                    device = mon.Device;
                }
            }

            var fgChanged = false;
            if (foregroundEvent || desktop != DesktopForeground)
            {
                string name = ProcessName;
                if (pid != 0)
                {
                    try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); name = p.ProcessName; }
                    catch { name = ""; }
                }
                fgChanged = name != ProcessName || desktop != DesktopForeground;
                ProcessName = name;
                DesktopForeground = desktop;
            }

            if (full != IsFullscreen || device != FullscreenDevice)
            {
                IsFullscreen = full;
                FullscreenDevice = device;
                FullscreenChanged?.Invoke();
            }
            if (fgChanged || foregroundEvent) ForegroundChanged?.Invoke();
            Looked?.Invoke();
        }
        catch (Exception ex) { Log.Error("Foreground evaluation", ex); }
    }

    public void Dispose()
    {
        _timer.Stop();
        _settle.Stop();
        if (_hook != IntPtr.Zero) { Native.UnhookWinEvent(_hook); _hook = IntPtr.Zero; }
        WatchMoves(0);
    }
}
