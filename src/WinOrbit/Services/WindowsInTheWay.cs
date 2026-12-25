using System.Runtime.InteropServices;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// Whether an ordinary window covers a spot on the screen, for "Make way for windows". Reads only where windows are,
/// never what is in them, and only when a window came to the front, moved or closed.
/// </summary>
internal static class WindowsInTheWay
{
    private const long ToolWindow = 0x80, NoActivate = 0x08000000;

    internal static bool Over(Native.RECT spot)
    {
        var found = false;
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            if (!Counts(Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64(), Native.ClassNameOf(h))) return true;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out var cloaked, 4) == 0 && cloaked != 0) return true;   // on another desktop, or a sleeping Store app
            if (Native.DwmGetWindowRect(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out var r, Marshal.SizeOf<Native.RECT>()) != 0 && !Native.GetWindowRect(h, out r)) return true;
            found = Covers(r, spot);
            return !found;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Not the desktop, the taskbar, small tool windows (WinOrbit's own island and widgets too) or overlays you can click through.</summary>
    internal static bool Counts(long exStyle, string cls) =>
        (exStyle & (ToolWindow | NoActivate | Native.WS_EX_TRANSPARENT)) == 0 && cls is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");

    /// <summary>They really overlap; sharing an edge or a pixel or two doesn't count.</summary>
    internal static bool Covers(Native.RECT window, Native.RECT spot) =>
        Math.Min(window.Right, spot.Right) - Math.Max(window.Left, spot.Left) > 2 && Math.Min(window.Bottom, spot.Bottom) - Math.Max(window.Top, spot.Top) > 2;
}
