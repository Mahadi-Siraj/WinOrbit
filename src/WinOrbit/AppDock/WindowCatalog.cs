using System.Windows.Threading;
using WinOrbit.Interop;

namespace WinOrbit.AppDock;

/// <summary>
/// The open windows that belong in a dock, kept up to date by what Windows reports (no polling, nothing injected). It reads
/// their titles and which app they are; nothing is stored or sent. It listens only between <see cref="Start"/> and <see cref="Dispose"/>.
/// </summary>
internal sealed class WindowCatalog : IDisposable
{
    private readonly Native.WinEventProc _proc;   // kept alive as long as the hooks
    private readonly List<IntPtr> _hooks = [];
    private readonly DispatcherTimer _settle;
    private readonly Dictionary<IntPtr, (uint Pid, string Key, string Exe)> _known = [];

    public IReadOnlyList<DockWindowInfo> Windows { get; private set; } = [];
    /// <summary>The window in front. The dock itself never is: it takes no focus.</summary>
    public IntPtr Front { get; private set; }

    /// <summary>A window opened, closed or changed its title.</summary>
    public event Action? Changed;
    public event Action? FrontChanged;

    public WindowCatalog()
    {
        _proc = OnEvent;
        _settle = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _settle.Tick += (_, _) => { _settle.Stop(); Look(); };
    }

    public void Start()
    {
        if (_hooks.Count > 0) return;
        foreach (var (from, to) in new (uint, uint)[] { (0x0003, 0x0003), (0x0016, 0x0017), (0x8001, 0x8003), (0x800C, 0x800C), (0x8017, 0x8018) })
            _hooks.Add(Native.SetWinEventHook(from, to, IntPtr.Zero, _proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT));
        Front = Native.GetForegroundWindow();
        Look();
    }

    public void Dispose()
    {
        _settle.Stop();
        foreach (var hook in _hooks) if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook);
        _hooks.Clear();
        _known.Clear();
        Windows = [];
    }

    private void OnEvent(IntPtr hook, uint what, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero || !DockRules.Interesting(what, idObject, idChild)) return;
        if (what == 0x0003)
        {
            if (Front == hwnd) return;
            Front = hwnd;
            FrontChanged?.Invoke();
        }
        // A window that is gone can't be asked what it was. The timer is not put off by more news, so a busy app can't hold it up.
        var ours = what == 0x8001 ? _known.ContainsKey(hwnd) : Native.GetAncestor(hwnd, 2) == hwnd;
        if (ours && !_settle.IsEnabled) _settle.Start();
    }

    private void Look()
    {
        var now = new List<DockWindowInfo>();
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;
            var cloaked = Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out var c, 4) == 0 && c != 0;
            var style = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
            if (!DockRules.Belongs(true, cloaked, style, Native.GetWindow(h, 4) != IntPtr.Zero, Native.GetWindowTextLength(h) > 0)) return true;
            if (Native.ClassNameOf(h) is "Progman" or "WorkerW") return true;   // the desktop
            var (key, exe) = AppOf(h);
            if (key.Length > 0) now.Add(new DockWindowInfo(h, key, exe, Native.WindowText(h)));
            return true;
        }, IntPtr.Zero);
        foreach (var gone in _known.Keys.Except(now.Select(w => w.Handle)).ToList()) _known.Remove(gone);
        // Windows lists them front to back. A steady order here means that a click elsewhere is no change.
        now.Sort((a, b) => a.Handle.CompareTo(b.Handle));
        if (now.SequenceEqual(Windows)) return;
        Windows = now;
        Changed?.Invoke();
    }

    private (string Key, string Exe) AppOf(IntPtr hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (_known.TryGetValue(hwnd, out var known) && known.Pid == pid) return (known.Key, known.Exe);
        var exe = Native.ProcessImagePath(pid) ?? "";
        var id = Native.WindowAppId(hwnd);
        if (exe.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            // Store apps share this frame; the app itself is a window inside, which can come a moment later.
            var inside = Native.FindWindowEx(hwnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            if (inside != IntPtr.Zero) { Native.GetWindowThreadProcessId(inside, out pid); exe = Native.ProcessImagePath(pid) ?? ""; }
            else if (id is null) return ("", "");
            else exe = "";
            Native.GetWindowThreadProcessId(hwnd, out var frame);
            var store = DockRules.GroupKey(id, Native.ProcessAppId(pid), exe);
            _known[hwnd] = (frame, store, exe);
            return (store, exe);
        }
        var key = DockRules.GroupKey(id, Native.ProcessAppId(pid), exe);
        _known[hwnd] = (pid, key, exe);
        return (key, exe);
    }
}
