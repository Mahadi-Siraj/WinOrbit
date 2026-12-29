using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>One reading of the shared sampler, which only runs while somebody is looking.</summary>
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
