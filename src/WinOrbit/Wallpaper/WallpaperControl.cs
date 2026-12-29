using System.IO;
using System.Runtime.InteropServices;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Wallpaper;

/// <summary>One screen the desktop picture can be set on. <see cref="Id"/> is Windows' monitor path.</summary>
public sealed record WallpaperScreen(string Id, string Label);

/// <summary>
/// Changes the Windows wallpaper through the documented <c>IDesktopWallpaper</c> shell interface (no admin, no network).
/// Every call runs on a short-lived STA thread so the UI thread never waits on COM. Nothing here logs a file name.
/// </summary>
public static class WallpaperControl
{
    private const uint SlideshowRunning = 0x02;   // DSS_SLIDESHOW

    /// <summary>Set one picture on one screen (or on all, when <paramref name="screenId"/> is null). False if the file is missing or Windows refuses; never throws.</summary>
    public static async Task<bool> SetAsync(string path, string? screenId)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            return await OnSta(_ => Set(path, screenId));
        }
        catch (Exception ex) { Log.WarnOnce("Changing the wallpaper", ex); return false; }
    }

    /// <summary>The picture on one screen, or on all of them; null when the screens differ or none is set.</summary>
    public static async Task<string?> CurrentAsync(string? screenId)
    {
        try
        {
            return await OnSta(dw =>
            {
                if (screenId is not null) return dw.GetWallpaper(screenId, out var one) == 0 && !string.IsNullOrEmpty(one) ? one : null;
                if (dw.GetMonitorDevicePathCount(out var n) != 0) return null;
                string? first = null;
                for (uint i = 0; i < n; i++)
                {
                    if (dw.GetMonitorDevicePathAt(i, out var id) != 0 || string.IsNullOrEmpty(id)) continue;
                    if (dw.GetWallpaper(id, out var p) != 0 || string.IsNullOrEmpty(p)) return null;
                    if (first is null) first = p;
                    else if (!string.Equals(first, p, StringComparison.OrdinalIgnoreCase)) return null;
                }
                return first;
            });
        }
        catch (Exception ex) { Log.WarnOnce("Reading the wallpaper", ex); return null; }
    }

    /// <summary>What each screen shows, for putting it back when they differ.</summary>
    public static async Task<IReadOnlyList<(string Screen, string Path)>> EachAsync()
    {
        try
        {
            return await OnSta<IReadOnlyList<(string, string)>>(dw =>
            {
                var list = new List<(string, string)>();
                if (dw.GetMonitorDevicePathCount(out var n) != 0) return list;
                for (uint i = 0; i < n; i++)
                    if (dw.GetMonitorDevicePathAt(i, out var id) == 0 && !string.IsNullOrEmpty(id) && dw.GetWallpaper(id, out var p) == 0 && !string.IsNullOrEmpty(p)) list.Add((id, p));
                return list;
            });
        }
        catch (Exception ex) { Log.WarnOnce("Reading the wallpaper", ex); return []; }
    }

    /// <summary>The screens that can show their own picture, in Windows' order.</summary>
    public static async Task<IReadOnlyList<WallpaperScreen>> ScreensAsync()
    {
        try
        {
            return await OnSta<IReadOnlyList<WallpaperScreen>>(dw =>
            {
                var list = new List<WallpaperScreen>();
                if (dw.GetMonitorDevicePathCount(out var n) != 0) return list;
                for (uint i = 0; i < n; i++)
                {
                    if (dw.GetMonitorDevicePathAt(i, out var id) != 0 || string.IsNullOrEmpty(id)) continue;
                    if (dw.GetMonitorRECT(id, out _) != 0) continue;   // a detached display
                    list.Add(new WallpaperScreen(id, Lang.F($"Screen {(list.Count + 1)}")));
                }
                return list;
            });
        }
        catch (Exception ex) { Log.WarnOnce("Listing the screens", ex); return Array.Empty<WallpaperScreen>(); }
    }

    /// <summary>Whether a Windows picture slideshow is running (then Previous and Next drive it).</summary>
    public static async Task<bool> SlideshowRunningAsync()
    {
        try { return await OnSta(dw => dw.GetStatus(out var state) == 0 && (state & SlideshowRunning) != 0); }
        catch (Exception ex) { Log.WarnOnce("Reading the slideshow", ex); return false; }
    }

    /// <summary>Step the Windows slideshow forward or back (DSD_FORWARD = 0, DSD_BACKWARD = 1).</summary>
    public static async Task<bool> AdvanceAsync(string? screenId, bool forward)
    {
        try { return await OnSta(dw => Succeeded("Advancing the slideshow", dw.AdvanceSlideshow(screenId, forward ? 0 : 1))); }
        catch (Exception ex) { Log.WarnOnce("Advancing the slideshow", ex); return false; }
    }

    /// <summary>The synchronous core: the shell interface, then the old system call (all screens only) if the interface can't be made.</summary>
    internal static bool Set(string path, string? screenId)
    {
        // No picture, just the background colour: the system call documents "" for that, the shell interface doesn't.
        if (path.Length == 0) return screenId is null && Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, "", Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
        try
        {
            var dw = (IDesktopWallpaper)new DesktopWallpaperCom();
            try { return Succeeded("Changing the wallpaper", dw.SetWallpaper(screenId, path)); }
            finally { Marshal.ReleaseComObject(dw); }
        }
        catch (Exception ex) when (screenId is null)
        {
            Log.WarnOnce("Changing the wallpaper", ex);
            return Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, path, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
        }
        catch (Exception ex) { Log.WarnOnce("Changing the wallpaper", ex); return false; }
    }

    /// <summary>Runs <paramref name="call"/> with a fresh interface on its own STA thread, and releases it before the thread ends.</summary>
    internal static Task<T> OnSta<T>(Func<IDesktopWallpaper, T> call)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            IDesktopWallpaper? dw = null;
            try
            {
                dw = (IDesktopWallpaper)new DesktopWallpaperCom();
                done.SetResult(call(dw));
            }
            catch (Exception ex) { done.SetException(ex); }
            finally { if (dw is not null) Marshal.ReleaseComObject(dw); }
        }) { IsBackground = true, Name = "WinOrbit wallpaper" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    /// <summary>True for S_OK; otherwise logs the HRESULT only (never a path).</summary>
    private static bool Succeeded(string what, int hr)
    {
        if (hr == 0) return true;
        Log.WarnOnce(what, new COMException("HRESULT 0x" + hr.ToString("X8"), hr));
        return false;
    }
}
