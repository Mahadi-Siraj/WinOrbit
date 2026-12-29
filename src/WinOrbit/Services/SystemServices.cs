using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

// ============================================================================================
// Displays
// ============================================================================================
public sealed record MonitorInfo(IntPtr Handle, string Device, Native.RECT Bounds, Native.RECT Work, bool Primary, double Scale)
{
    public string Label => $"{Device.Replace(@"\\.\", "")} · {Bounds.Width}×{Bounds.Height}{(Primary ? Lang.T(" · primary") : "")}";
}

public static class Monitors
{
    private static List<MonitorInfo>? _cache;

    public static void Invalidate() => _cache = null;

    public static List<MonitorInfo> All()
    {
        if (_cache is { Count: > 0 }) return _cache;
        var list = new List<MonitorInfo>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfo(h, ref mi))
            {
                double scale = 1;
                try { if (Native.GetDpiForMonitor(h, 0, out var dx, out _) == 0) scale = dx / 96.0; } catch { }   // falls back to 100% scaling
                list.Add(new MonitorInfo(h, mi.szDevice, mi.rcMonitor, mi.rcWork, (mi.dwFlags & 1) != 0, scale));
            }
            return true;
        }, IntPtr.Zero);
        if (list.Count == 0)
            list.Add(new MonitorInfo(IntPtr.Zero, "DISPLAY1", new Native.RECT { Right = 1920, Bottom = 1080 }, new Native.RECT { Right = 1920, Bottom = 1040 }, true, 1));
        return _cache = list.OrderByDescending(m => m.Primary).ThenBy(m => m.Bounds.Left).ToList();
    }

    public static MonitorInfo Primary => All().FirstOrDefault(m => m.Primary) ?? All()[0];

    /// <summary>Find a display by device name; a missing display falls back to the primary one.</summary>
    public static MonitorInfo Find(string? device)
        => All().FirstOrDefault(m => string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase)) ?? Primary;

    public static MonitorInfo FromWindow(IntPtr hwnd)
    {
        var h = Native.MonitorFromWindow(hwnd, 2);
        return All().FirstOrDefault(m => m.Handle == h) ?? Primary;
    }

    public static MonitorInfo FromPoint(int x, int y)
    {
        var h = Native.MonitorFromPoint(new Native.POINT { X = x, Y = y }, 2);
        return All().FirstOrDefault(m => m.Handle == h) ?? Primary;
    }
}

// ============================================================================================
// System monitor: one shared sampler that only runs while somebody is actually watching.
// ============================================================================================
public sealed class SystemSample
{
    public double Cpu, Ram, RamUsedGb, RamTotalGb, DiskActive, DiskBytes, NetDown, NetUp;
    public double? Gpu, GpuTemp;
    public int? Battery;
    public bool OnAc = true;
    public TimeSpan Uptime;
}

public sealed class SystemMonitor : IDisposable
{
    public const int HistoryLength = 60;
    public SystemSample Latest { get; private set; } = new();
    public double[] CpuHistory { get; } = new double[HistoryLength];
    public double[] RamHistory { get; } = new double[HistoryLength];
    public double[] GpuHistory { get; } = new double[HistoryLength];
    public double[] NetHistory { get; } = new double[HistoryLength];
    public bool GpuAvailable { get; private set; }
    public bool GpuTempAvailable { get; private set; }
    public string GpuSource { get; private set; } = "none";
    /// <summary>Whether the GPU has been looked for yet (it is, the first time anything samples).</summary>
    public bool GpuSourceKnown => _nvmlTried;

    /// <summary>Set while a fullscreen app runs (if the user allows) so sampling stops completely.</summary>
    public bool Paused { get => _paused; set { _paused = value; Reconfigure(); } }

    private readonly Dispatcher _ui;
    private readonly List<Action<SystemSample>> _subscribers = new();
    private Timer? _timer;
    private bool _paused, _pdhReady, _nvmlTried;
    private IntPtr _query, _cDisk, _cDiskIdle, _cNetIn, _cNetOut, _cGpu, _nvml;
    private ulong _lastIdle, _lastKernel, _lastUser;
    private readonly object _gate = new();

    private readonly MonitorLifetime _sampling;
    private bool _disposed, _nvmlStarted;

    public SystemMonitor(Dispatcher ui)
    {
        _ui = ui;
        _sampling = new MonitorLifetime(Sample, CloseCounters);
    }

    /// <summary>Subscribe to samples. Dispose the token when the view is hidden: with no subscribers the sampler is off.</summary>
    /// <param name="evenWhenPaused">Keep sampling during a fullscreen app too: the game bar, which is there for exactly that.</param>
    public IDisposable Subscribe(Action<SystemSample> handler, bool evenWhenPaused = false)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _subscribers.Add(handler);
            if (evenWhenPaused) _unpausable++;
        }
        Reconfigure();
        return new Token(() => { lock (_gate) { _subscribers.Remove(handler); if (evenWhenPaused) _unpausable--; } Reconfigure(); });
    }

    private int _unpausable;

    private void Reconfigure()
    {
        lock (_gate)
        {
            if (_disposed) return;
            var shouldRun = _subscribers.Count > 0 && (!_paused || _unpausable > 0);
            if (shouldRun && _timer is null) _timer = new Timer(_ => _sampling.Tick(), null, 0, 1500);
            else if (!shouldRun && _timer is not null) { _timer.Dispose(); _timer = null; }
        }
    }

    private void EnsureCounters()
    {
        if (_pdhReady) return;
        _pdhReady = true;
        try
        {
            if (Native.PdhOpenQuery(null, IntPtr.Zero, out var query) == 0)
            {
                _query = query;
                Native.PdhAddEnglishCounter(_query, @"\PhysicalDisk(_Total)\Disk Bytes/sec", IntPtr.Zero, out _cDisk);
                Native.PdhAddEnglishCounter(_query, @"\PhysicalDisk(_Total)\% Idle Time", IntPtr.Zero, out _cDiskIdle);
                Native.PdhAddEnglishCounter(_query, @"\Network Interface(*)\Bytes Received/sec", IntPtr.Zero, out _cNetIn);
                Native.PdhAddEnglishCounter(_query, @"\Network Interface(*)\Bytes Sent/sec", IntPtr.Zero, out _cNetOut);
                Native.PdhCollectQueryData(_query);
            }
        }
        catch (Exception ex) { Log.Warn("Performance counters unavailable: " + ex.Message); }

        // GPU: prefer the vendor's own library (NVML ships with the NVIDIA driver), else the OS counter.
        if (!_nvmlTried)
        {
            _nvmlTried = true;
            try
            {
                _nvmlStarted = Native.nvmlInit_v2() == 0;
                if (_nvmlStarted && Native.nvmlDeviceGetHandleByIndex_v2(0, out var device) == 0)
                {
                    _nvml = device;
                    GpuAvailable = GpuTempAvailable = true;
                    GpuSource = "NVIDIA NVML";
                }
            }
            catch { _nvml = IntPtr.Zero; }
            if (_nvml == IntPtr.Zero && _query != IntPtr.Zero)
            {
                try
                {
                    if (Native.PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _cGpu) == 0)
                    {
                        GpuAvailable = true;
                        GpuSource = Lang.T("Windows GPU Engine counter");
                    }
                }
                catch (Exception ex) { Log.WarnOnce("GPU counter setup", ex); }
            }
        }
    }

    private void Sample()
    {
        try
        {
            lock (_gate) if (_disposed || _timer is null) return;
            EnsureCounters();
            var s = new SystemSample();

            if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
            {
                var dIdle = idle.Value - _lastIdle;
                var dTotal = (kernel.Value - _lastKernel) + (user.Value - _lastUser);
                if (_lastKernel != 0 && dTotal > 0) s.Cpu = Math.Clamp(100.0 * (dTotal - dIdle) / dTotal, 0, 100);
                (_lastIdle, _lastKernel, _lastUser) = (idle.Value, kernel.Value, user.Value);
            }

            if (Native.Memory() is { } mem)
            {
                s.RamTotalGb = mem.ullTotalPhys / 1073741824.0;
                s.RamUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
                s.Ram = mem.dwMemoryLoad;
            }

            if (_query != IntPtr.Zero && Native.PdhCollectQueryData(_query) == 0)
            {
                s.DiskBytes = Single(_cDisk) ?? 0;
                s.DiskActive = DiskActivity(Single(_cDiskIdle));
                s.NetDown = SumArray(_cNetIn, true);
                s.NetUp = SumArray(_cNetOut, true);
                if (_cGpu != IntPtr.Zero) s.Gpu = Math.Clamp(SumArray(_cGpu, false), 0, 100);
            }

            if (_nvml != IntPtr.Zero)
            {
                try
                {
                    if (Native.nvmlDeviceGetUtilizationRates(_nvml, out var u) == 0) s.Gpu = u.Gpu;
                    if (Native.nvmlDeviceGetTemperature(_nvml, 0, out var t) == 0) s.GpuTemp = t;
                }
                catch (Exception ex) { Log.WarnOnce("NVIDIA GPU reading", ex); }
            }

            if (Native.GetSystemPowerStatus(out var p))
            {
                s.OnAc = p.ACLineStatus != 0;
                if ((p.BatteryFlag & 128) == 0 && p.BatteryLifePercent <= 100) s.Battery = p.BatteryLifePercent;
            }
            s.Uptime = TimeSpan.FromMilliseconds(Native.GetTickCount64());

            Push(CpuHistory, s.Cpu);
            Push(RamHistory, s.Ram);
            Push(GpuHistory, s.Gpu ?? 0);
            Push(NetHistory, s.NetDown + s.NetUp);
            Latest = s;

            _ui.BeginInvoke(DispatcherPriority.Background, () =>
            {
                Action<SystemSample>[] targets;
                lock (_gate)
                {
                    if (_disposed || _timer is null || !ReferenceEquals(Latest, s)) return;
                    targets = _subscribers.ToArray();
                }
                foreach (var callback in targets)
                {
                    try { callback(s); } catch (Exception ex) { Log.Error("Monitor subscriber", ex); }
                }
            });
        }
        catch (Exception ex) { Log.Error("Sampling failed", ex); }
    }

    private static void Push(double[] buffer, double value)
    {
        Array.Copy(buffer, 1, buffer, 0, buffer.Length - 1);
        buffer[^1] = value;
    }

    // Missing idle-time data is not evidence of a fully busy disk.
    internal static double DiskActivity(double? idle) =>
        idle is double value && double.IsFinite(value) ? Math.Clamp(100 - value, 0, 100) : 0;

    private static double? Single(IntPtr counter)
    {
        if (counter == IntPtr.Zero) return null;
        return Native.PdhGetFormattedCounterValue(counter, Native.PDH_FMT_DOUBLE, out _, out var v) == 0 && v.CStatus is 0 or 1 ? v.DoubleValue : null;
    }

    private static readonly string[] VirtualAdapters = { "loopback", "isatap", "teredo", "vethernet", "virtual", "filter", "qos", "wfp", "pseudo" };

    private static double SumArray(IntPtr counter, bool skipVirtual)
    {
        if (counter == IntPtr.Zero) return 0;
        uint size = 0;
        var rc = Native.PdhGetFormattedCounterArray(counter, Native.PDH_FMT_DOUBLE, ref size, out _, IntPtr.Zero);
        if (rc != Native.PDH_MORE_DATA || size == 0) return 0;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (Native.PdhGetFormattedCounterArray(counter, Native.PDH_FMT_DOUBLE, ref size, out var count, buffer) != 0) return 0;
            double sum = 0;
            for (var i = 0; i < count; i++)
            {
                var item = buffer + i * 24;                       // { LPWSTR name; PDH_FMT_COUNTERVALUE value }
                if (Marshal.ReadInt32(item, 8) is not (0 or 1)) continue;     // CStatus
                if (skipVirtual)
                {
                    var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item))?.ToLowerInvariant() ?? "";
                    if (VirtualAdapters.Any(name.Contains)) continue;
                }
                sum += BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
            }
            return sum;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            _subscribers.Clear();
        }
        _sampling.Dispose();
    }

    private void CloseCounters()
    {
        if (_query != IntPtr.Zero) { try { Native.PdhCloseQuery(_query); } catch { } _query = IntPtr.Zero; }   // shutting down: nothing useful to do if this fails
        if (_nvmlStarted) { try { Native.nvmlShutdown(); } catch { } _nvml = IntPtr.Zero; }   // shutting down: nothing useful to do if this fails
    }

    private sealed class Token(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;
        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}

// ============================================================================================
// Volume (Core Audio) and brightness (DDC/CI)
// ============================================================================================
public static class Audio
{
    private static IAudioEndpointVolume? Endpoint()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out var device) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            return device.Activate(ref iid, 23, IntPtr.Zero, out var obj) == 0 ? (IAudioEndpointVolume)obj : null;
        }
        catch (Exception ex) { Log.WarnOnce("Sound output", ex); return null; }
    }

    /// <summary>Master volume 0..1, or null when there is no output device.</summary>
    public static double? GetVolume()
    {
        var ep = Endpoint();
        return ep is not null && ep.GetMasterVolumeLevelScalar(out var v) == 0 ? v : null;
    }

    /// <summary>
    /// Event context WinOrbit passes with a volume change it already shows on screen (the music view's own slider).
    /// Windows hands it back in every volume notification, so <see cref="AudioWatcher"/> can tell the change was ours
    /// and keep the island's volume meter from popping up on top of the slider.
    /// </summary>
    internal static readonly Guid QuietContext = new("6f1d7a52-3c0e-4b8e-9a51-2d4f8c7e0b13");

    /// <param name="quiet">True when the caller shows the new level itself, so the island's volume meter stays hidden.</param>
    public static void SetVolume(double value, bool quiet = false)
    {
        var ctx = quiet ? QuietContext : Guid.Empty;
        if (Endpoint()?.SetMasterVolumeLevelScalar((float)Math.Clamp(value, 0, 1), ref ctx) is { } failed and < 0) Log.WarnOnce("Setting the volume", Marshal.GetExceptionForHR(failed)!);
    }

    /// <summary>The output with this id, or the default one for null, to fade and give back; null when it isn't there.</summary>
    internal static ISoundLevel? Output(string? id)
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice device;
            if ((id is null ? enumerator.GetDefaultAudioEndpoint(0, 1, out device) : enumerator.GetDevice(id, out device)) != 0) return null;
            return Volume(device) is { } ep ? new EndpointLevel(ep, AudioDevices.IdOf(device)) : null;
        }
        catch (Exception ex) { Log.WarnOnce("Sound output by its name", ex); return null; }
    }

    private static IAudioEndpointVolume? Volume(IMMDevice device)
    {
        var iid = typeof(IAudioEndpointVolume).GUID;
        return device.Activate(ref iid, 23, IntPtr.Zero, out var obj) == 0 ? (IAudioEndpointVolume)obj : null;
    }

    private sealed class EndpointLevel(IAudioEndpointVolume ep, string? id) : ISoundLevel
    {
        public string? Id => id;
        public double? Level => ep.GetMasterVolumeLevelScalar(out var v) == 0 ? v : null;
        public bool Set(double level) { var ctx = QuietContext; return ep.SetMasterVolumeLevelScalar((float)Math.Clamp(level, 0, 1), ref ctx) == 0; }
    }

    public static bool GetMute() => Endpoint() is { } ep && ep.GetMute(out var m) == 0 && m;

    /// <summary>
    /// The microphones apps use without being told which: Windows has one default for calls and one for everything else,
    /// and with a headset they are often different ones.
    /// </summary>
    internal static List<(string Id, IMMDevice Device, IAudioEndpointVolume Volume)> Microphones()
    {
        var list = new List<(string, IMMDevice, IAudioEndpointVolume)>();
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            foreach (var role in (int[])[0, 2])   // eConsole, eCommunications
                if (enumerator.GetDefaultAudioEndpoint(1, role, out var device) == 0 && AudioDevices.IdOf(device) is { } id && list.All(m => m.Item1 != id) && Volume(device) is { } volume)
                    list.Add((id, device, volume));
        }
        catch (Exception ex) { Log.WarnOnce("Looking up the microphones", ex); }
        return list;
    }

    /// <summary>True when every one of them is muted: while one is live, someone can still hear you. Null when there is none.</summary>
    public static bool? GetMicMute() => AllMuted(Microphones().Select(m => m.Volume.GetMute(out var off) == 0 ? off : (bool?)null));
    internal static bool? AllMuted(IEnumerable<bool?> each) => each.Where(m => m is not null).ToList() is { Count: > 0 } known ? known.All(m => m == true) : null;

    private static readonly HashSet<string> MutedHere = [];

    /// <summary>All of them off; or on again those that this turned off, and all when it was none. False when one refused.</summary>
    public static bool SetMicMute(bool mute)
    {
        var mics = Microphones().Select(m => (m.Id, m.Volume, Muted: m.Volume.GetMute(out var off) == 0 && off)).ToList();
        var ok = mics.Count > 0;
        foreach (var id in ToSwitch(mics.Select(m => (m.Id, m.Muted)), MutedHere, mute))
        {
            var ctx = Guid.Empty;
            ok &= mics.First(m => m.Id == id).Volume.SetMute(mute, ref ctx) == 0;
            if (mute) MutedHere.Add(id);
        }
        if (!mute) MutedHere.ExceptWith(mics.Select(m => m.Id));
        return ok;
    }

    /// <summary>
    /// Another microphone for everything. While you are muted the new one is muted first, so that changing it never lets
    /// anybody hear you; and one that was muted here comes back live when you are not. False when Windows refused.
    /// </summary>
    public static bool UseMicrophone(string id)
    {
        var quiet = GetMicMute() == true;
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.GetDevice(id, out var device) != 0 || Volume(device) is not { } mic || mic.GetMute(out var off) != 0) return false;
            var turn = TurnFor(quiet, off, MutedHere.Contains(id));
            var ctx = Guid.Empty;
            if (turn is { } to && mic.SetMute(to, ref ctx) != 0 && to) return false;
            if (!AudioDevices.SetDefault(id))
            {
                if (turn is not null) mic.SetMute(off, ref ctx);
                return false;
            }
            if (turn == true) MutedHere.Add(id); else if (turn == false) MutedHere.Remove(id);
            return true;
        }
        catch (Exception ex) { Log.Warn("Changing the microphone: " + ex.Message); return false; }
    }

    /// <summary>What to do to the mute of the microphone that is taken next; null: leave it.</summary>
    internal static bool? TurnFor(bool quiet, bool muted, bool mutedHere) => quiet ? (muted ? null : true) : muted && mutedHere ? false : null;

    /// <summary>A webcam's microphone that you keep muted stays muted when you come back to the call.</summary>
    internal static List<string> ToSwitch(IEnumerable<(string Id, bool Muted)> mics, IReadOnlySet<string> mutedHere, bool mute)
    {
        var others = mics.Where(m => m.Muted != mute).Select(m => m.Id).ToList();
        var ours = others.Where(mutedHere.Contains).ToList();
        return !mute && ours.Count > 0 ? ours : others;
    }

    public static void SetMute(bool mute)
    {
        var ctx = Guid.Empty;
        Endpoint()?.SetMute(mute, ref ctx);
    }
}

public static class Brightness
{
    // DDC/CI is a slow, lossy side channel: monitors often miss a request while they are busy (input switch,
    // OSD open, waking up). One failure must not disable the slider for the whole session, so reads retry,
    // and only a monitor that has failed several times in a row is treated as unsupported — for a few minutes.
    private static int _failures;
    private static DateTime _lastFailure;
    private static readonly object Gate = new();

    private static bool LooksUnsupported => _failures >= 3 && DateTime.UtcNow - _lastFailure < TimeSpan.FromMinutes(5);

    /// <summary>Brightness of the primary display 0..100 through DDC/CI, or null when the monitor does not answer.</summary>
    public static int? Get()
    {
        lock (Gate)
        {
            if (LooksUnsupported) return null;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                int? result = null;
                WithMonitor(h => { if (Native.GetMonitorBrightness(h, out var min, out var cur, out var max) && max > min) result = (int)Math.Round(100.0 * (cur - min) / (max - min)); });
                if (result is not null) { _failures = 0; return result; }
                Thread.Sleep(60);
            }
            _failures++;
            _lastFailure = DateTime.UtcNow;
            return null;
        }
    }

    public static void Set(int percent)
    {
        lock (Gate)
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var ok = false;
                WithMonitor(h =>
                {
                    if (Native.GetMonitorBrightness(h, out var min, out _, out var max) && max > min)
                        ok = Native.SetMonitorBrightness(h, (uint)Math.Round(min + (max - min) * Math.Clamp(percent, 0, 100) / 100.0));
                });
                if (ok) return;
                Thread.Sleep(60);
            }
        }
    }

    private static void WithMonitor(Action<IntPtr> action)
    {
        try
        {
            var hMon = Monitors.Primary.Handle;
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out var count) || count == 0) return;
            var arr = new Native.PHYSICAL_MONITOR[count];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(hMon, count, arr)) return;
            try { action(arr[0].hPhysicalMonitor); }
            finally { Native.DestroyPhysicalMonitors(count, arr); }
        }
        catch (Exception ex) { Log.WarnOnce("Monitor brightness (DDC/CI)", ex); }
    }
}

// ============================================================================================
// Foreground / fullscreen awareness (event driven, no per-frame polling)
// ============================================================================================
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

// ============================================================================================
// Focus timer / countdown / stopwatch shared by the island and the widgets
// ============================================================================================
public enum TimerMode { Focus, Break, Countdown, Stopwatch }

public sealed class TimerService
{
    public TimerMode Mode { get; private set; } = TimerMode.Focus;
    public bool Running { get; private set; }
    public TimeSpan Total { get; private set; } = TimeSpan.FromMinutes(25);
    public TimeSpan Elapsed => _banked + (Running ? DateTime.UtcNow - _startedAt : TimeSpan.Zero);
    public TimeSpan Remaining => Mode == TimerMode.Stopwatch ? Elapsed : (Total - Elapsed < TimeSpan.Zero ? TimeSpan.Zero : Total - Elapsed);
    public double Progress => Mode == TimerMode.Stopwatch || Total.TotalSeconds <= 0 ? 0 : Math.Clamp(Elapsed.TotalSeconds / Total.TotalSeconds, 0, 1);
    public bool IsActive => Running || _banked > TimeSpan.Zero;
    public int FocusMinutes { get; set; } = 25;
    public int BreakMinutes { get; set; } = 5;
    public int CompletedToday => _store.Data.Sessions.Count(s => s.Start.Date == DateTime.Today);
    public int MinutesToday => _store.Data.Sessions.Where(s => s.Start.Date == DateTime.Today).Sum(s => s.Minutes);

    /// <summary>Raised once a second while running, and on every state change.</summary>
    public event Action? Changed;
    /// <summary>Raised when a focus block, break or countdown reaches zero.</summary>
    public event Action<TimerMode>? Completed;

    private readonly Store _store;
    private readonly DispatcherTimer _tick;
    private TimeSpan _banked;
    private DateTime _startedAt;

    public TimerService(Store store)
    {
        _store = store;
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => OnTick();
    }

    /// <summary><paramref name="remember"/>: a focus length given here becomes the usual one.</summary>
    public void SetMode(TimerMode mode, int? minutes = null, bool remember = true)
    {
        Stop(false);
        Mode = mode;
        Label = null;
        _banked = TimeSpan.Zero;
        Total = mode switch
        {
            TimerMode.Focus => TimeSpan.FromMinutes(minutes ?? FocusMinutes),
            TimerMode.Break => TimeSpan.FromMinutes(minutes ?? BreakMinutes),
            TimerMode.Countdown => TimeSpan.FromMinutes(minutes ?? 10),
            _ => TimeSpan.Zero
        };
        if (remember && mode == TimerMode.Focus && minutes is { } m) FocusMinutes = m;
        Changed?.Invoke();
    }

    /// <summary>The − and + buttons. In "10 more" they change that one block, not your usual length.</summary>
    public void Adjust(int delta)
    {
        if (Mode == TimerMode.Stopwatch || Running) return;
        SetMode(Mode, Math.Clamp((int)Math.Round(Total.TotalMinutes) + delta, 5, 180), Total == TimeSpan.FromMinutes(FocusMinutes));
    }

    /// <summary>A countdown of any length from 1 second to 24 hours (the launcher's "timer 90s", "timer 1h 30m").</summary>
    /// <param name="label">What it is for ("Tea"): shown while it runs and on the card at the end.</param>
    public void SetCountdown(TimeSpan length, string? label = null)
    {
        Stop(false);
        Mode = TimerMode.Countdown;
        Label = label;
        _banked = TimeSpan.Zero;
        Total = length < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : length > TimeSpan.FromHours(24) ? TimeSpan.FromHours(24) : length;
        Changed?.Invoke();
    }

    public void Toggle() { if (Running) Stop(); else Start(); }

    public void Start()
    {
        if (Running) return;
        if (Mode != TimerMode.Stopwatch && Remaining <= TimeSpan.Zero) _banked = TimeSpan.Zero;
        _startedAt = DateTime.UtcNow;
        Running = true;
        _tick.Start();          // the 1 s tick exists only while a timer is running
        Changed?.Invoke();
    }

    /// <summary>Some more focus after a finished block. Your usual block length stays as it is.</summary>
    public void MoreFocus(int minutes)
    {
        if (IsActive) return;
        Mode = TimerMode.Focus;
        Total = TimeSpan.FromMinutes(minutes);
        Start();
    }

    /// <summary>For tests: as if it had been running for so much longer.</summary>
    internal void Ago(TimeSpan more) => _startedAt -= more;

    public void Stop(bool notify = true)
    {
        if (Running) { _banked += DateTime.UtcNow - _startedAt; Running = false; }
        _tick.Stop();
        if (notify) Changed?.Invoke();
    }

    public void Reset()
    {
        Stop(false);
        _banked = TimeSpan.Zero;
        if (Mode == TimerMode.Focus) Total = TimeSpan.FromMinutes(FocusMinutes);   // "10 more" was only for once
        Changed?.Invoke();
    }

    /// <summary>When the last one ran out, local time: earlier than its card when the PC slept.</summary>
    internal DateTime Ended { get; private set; }

    internal void OnTick()
    {
        if (Mode != TimerMode.Stopwatch && Elapsed >= Total)
        {
            var finished = Mode;
            var late = Elapsed - Total;   // it ran out while the PC slept
            Ended = DateTime.Now - late;
            Stop(false);
            _banked = TimeSpan.Zero;
            if (finished == TimerMode.Focus)
            {
                _store.Data.Sessions.Add(new FocusSession { Start = DateTime.Now - late - Total, Minutes = (int)Math.Round(Total.TotalMinutes) });
                if (_store.Data.Sessions.Count > 2000) _store.Data.Sessions.RemoveRange(0, 500);
                _store.SaveData();
                Mode = TimerMode.Break;
                Total = TimeSpan.FromMinutes(BreakMinutes);
            }
            else if (finished == TimerMode.Break)
            {
                Mode = TimerMode.Focus;
                Total = TimeSpan.FromMinutes(FocusMinutes);
            }
            try { System.Media.SystemSounds.Asterisk.Play(); } catch { }   // the chime is optional
            Completed?.Invoke(finished);
        }
        Changed?.Invoke();
    }

    public string Display
    {
        get
        {
            var t = Remaining;
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        }
    }

    public string ModeLabel => Mode switch { TimerMode.Focus => Lang.T("Focus"), TimerMode.Break => Lang.T("Break"), TimerMode.Countdown => Label ?? Lang.T("Countdown"), _ => Lang.T("Stopwatch") };

    /// <summary>What a countdown is for, or null.</summary>
    public string? Label { get; private set; }

    /// <summary>The running timer inside a sentence: "focus", "countdown", "“Tea” timer".</summary>
    internal string Spoken => Mode == TimerMode.Countdown && Label is { } l ? Lang.F($"“{l}” timer") : ModeLabel.ToLowerInvariant();
}

/// <summary>Formatting helpers shared by widgets and the island.</summary>
public static class Fmt
{
    public static string Rate(double bytesPerSecond)
    {
        if (bytesPerSecond >= 1048576) return $"{bytesPerSecond / 1048576:0.0} MB/s";
        if (bytesPerSecond >= 1024) return $"{bytesPerSecond / 1024:0} KB/s";
        return $"{bytesPerSecond:0} B/s";
    }

    public static string Size(long bytes)
    {
        if (bytes >= 1073741824) return $"{bytes / 1073741824.0:0.0} GB";
        if (bytes >= 1048576) return $"{bytes / 1048576.0:0.0} MB";
        if (bytes >= 1024) return $"{bytes / 1024.0:0} KB";
        return $"{bytes} B";
    }

    /// <summary>"0:05", "12:34", "1:02:03".</summary>
    public static string Clock(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>"20 min", "1 h", "1 h 30 min".</summary>
    public static string Length(int minutes) =>
        minutes < 60 ? Lang.F($"{minutes} min") : minutes % 60 == 0 ? $"{minutes / 60} h" : Lang.F($"{minutes / 60} h {minutes % 60} min");

    public static string Uptime(TimeSpan t) => t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" : $"{t.Hours}h {t.Minutes}m";

    public static string Time(DateTime t, bool h24) => t.ToString(h24 ? "HH:mm" : "h:mm");

    /// <summary>The time with its minutes, whatever they are: "15:00", "3:00 PM".</summary>
    internal static string Exact(DateTime t, bool h24) => t.ToString(h24 ? "HH:mm" : "h:mm tt", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>A date in the culture's words, with what the language puts between them: "25 December", "25 de diciembre", "25. Dezember".</summary>
    public static string On(DateTime d, string pattern) => d.ToString(Joined(pattern, System.Globalization.CultureInfo.CurrentCulture.TwoLetterISOLanguageName), System.Globalization.CultureInfo.CurrentCulture);

    internal static string Joined(string pattern, string language) => language switch
    {
        "es" or "pt" => pattern.Replace("d MMMM", "d 'de' MMMM").Replace("MMMM yyyy", "MMMM 'de' yyyy"),
        "de" or "cs" => pattern.Replace("d MMM", "d. MMM"),
        _ => pattern
    };

    /// <summary>A time that isn't now, where half a day matters: "15:30", "3:30 PM" or, on the hour, "6 PM".</summary>
    /// <summary>The time as a clock shows it, by the 24-hour switch: "15:05" or "3:05".</summary>
    internal static string Clock(DateTime t) => t.ToString(Hub.Settings.General.Use24Hour ? "HH:mm" : "h:mm", System.Globalization.CultureInfo.InvariantCulture);

    public static string Said(DateTime t, bool h24) => t.ToString(h24 ? "HH:mm" : t.Minute == 0 ? "h tt" : "h:mm tt", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>The first day of the week everywhere in WinOrbit: your own choice, else the region's.</summary>
    internal static DayOfWeek FirstDay => FirstDayOf(Hub.Store?.Settings.General.WeekStart, System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek);

    internal static DayOfWeek FirstDayOf(string? chosen, DayOfWeek region) => chosen switch
    {
        "sunday" => DayOfWeek.Sunday,
        "monday" => DayOfWeek.Monday,
        "saturday" => DayOfWeek.Saturday,
        _ => region
    };

    /// <summary>
    /// The culture WinOrbit runs in: English everywhere (day and month names, AM/PM, numbers), whatever language
    /// Windows uses, so a clock never mixes "quarta-feira" with "It's 2:31 at night". Only the first day of the week,
    /// and whether 3/4 is in March or April, come from the user's region: they are about the calendar, not the language.
    /// </summary>
    public static System.Globalization.CultureInfo English(System.Globalization.CultureInfo region)
    {
        var c = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.GetCultureInfo("en-US").Clone();
        c.DateTimeFormat.FirstDayOfWeek = region.DateTimeFormat.FirstDayOfWeek;
        var written = region.DateTimeFormat.ShortDatePattern;
        if (written.IndexOf('d') is >= 0 and var d && d < written.IndexOf('M')) c.DateTimeFormat.ShortDatePattern = "d/M/yyyy";
        return System.Globalization.CultureInfo.ReadOnly(c);
    }

    /// <summary>
    /// The same in the language WinOrbit is set to: its names for days and months and its capital letters. Numbers and
    /// times keep the English form, because sizes, speeds and typed sums are written that way all over the app.
    /// </summary>
    public static System.Globalization.CultureInfo Spoken(System.Globalization.CultureInfo region, string language)
    {
        var english = English(region);
        if (language == "en") return english;
        System.Globalization.CultureInfo c;
        try { c = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.CreateSpecificCulture(language).Clone(); }
        catch (System.Globalization.CultureNotFoundException) { return english; }
        c.NumberFormat = (System.Globalization.NumberFormatInfo)english.NumberFormat.Clone();
        var d = c.DateTimeFormat; var e = english.DateTimeFormat;
        d.Calendar = new System.Globalization.GregorianCalendar();
        (d.FirstDayOfWeek, d.ShortDatePattern, d.ShortTimePattern, d.LongTimePattern) = (e.FirstDayOfWeek, e.ShortDatePattern, e.ShortTimePattern, e.LongTimePattern);
        (d.AMDesignator, d.PMDesignator, d.TimeSeparator, d.DateSeparator) = (e.AMDesignator, e.PMDesignator, e.TimeSeparator, e.DateSeparator);
        return System.Globalization.CultureInfo.ReadOnly(c);
    }

    /// <summary>What somebody types in the launcher ("mar 3", "fri") is read as English, whatever the app shows.</summary>
    internal static System.Globalization.CultureInfo Typed
    {
        get
        {
            var now = System.Globalization.CultureInfo.CurrentCulture;
            return now.TwoLetterISOLanguageName == "en" ? now : field ??= English(now);
        }
    }
}

/// <summary>Skip overlapping timer ticks. The last reader releases the counters if shutdown
/// starts while a driver is busy, keeping the UI thread free to finish closing.</summary>
internal sealed class MonitorLifetime(Action read, Action release) : IDisposable
{
    private readonly object _gate = new();
    private bool _busy, _closed;

    internal void Tick()
    {
        lock (_gate)
        {
            if (_busy || _closed) return;
            _busy = true;
        }
        try { read(); }
        finally
        {
            bool closing;
            lock (_gate) { _busy = false; closing = _closed; }
            if (closing) release();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            if (_busy) return;
        }
        release();
    }
}
