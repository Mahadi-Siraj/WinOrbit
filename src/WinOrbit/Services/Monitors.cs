using System.Runtime.InteropServices;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>A display: where it is, what the taskbar leaves of it, and its scale.</summary>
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
