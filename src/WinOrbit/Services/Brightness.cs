using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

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
