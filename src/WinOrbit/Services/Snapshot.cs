using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// "Screenshot with WinOrbit": a picture of every screen that includes the island and widgets, also while Live glass
/// keeps them out of captures: it lets them in for the moment it takes. Saved to the Screenshots folder and copied to
/// the clipboard; nothing is sent anywhere.
/// </summary>
public static class Snapshot
{
    /// <summary>The file name for a snapshot taken at <paramref name="at"/>.</summary>
    internal static string FileName(DateTime at) => $"WinOrbit {at:yyyy-MM-dd HHmmss}.png";

    /// <summary>Take the picture, save it and copy it. Returns the saved file, or null if it failed.</summary>
    public static async Task<string?> Take(string? folder = null)
    {
        try
        {
            int x = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), y = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int w = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), h = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
            if (w <= 0 || h <= 0) return null;
            if (Hub.LiveGlass is { } glass) await glass.ReadyForShot();
            var all = CaptureScreens(x, y, w, h);

            var dir = folder ?? ScreenshotWatcher.Folder() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, FileName(DateTime.Now));
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(all));
            using (var fs = File.Create(file)) png.Save(fs);
            try { Clipboard.SetImage(all); } catch { }   // the clipboard can be busy; the file is what matters
            Log.Info("Screenshot with WinOrbit saved");
            return file;
        }
        catch (Exception ex)
        {
            Log.Error("Screenshot with WinOrbit", ex);
            return null;
        }
    }

    /// <summary>All screens as Windows shows them (WinOrbit's hidden windows are not in it).</summary>
    internal static BitmapSource CaptureScreens(int x, int y, int w, int h)
    {
        var screen = Native.GetDC(IntPtr.Zero);
        var mem = Native.CreateCompatibleDC(screen);
        var bmi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var dib = Native.CreateDIBSection(mem, ref bmi, 0, out var bits, IntPtr.Zero, 0);
        try
        {
            var old = Native.SelectObject(mem, dib);
            Native.BitBlt(mem, 0, 0, w, h, screen, x, y, Native.SRCCOPY | Native.CAPTUREBLT);
            Native.SelectObject(mem, old);
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, bits, w * h * 4, w * 4);
            src.Freeze();
            return src;
        }
        finally
        {
            Native.DeleteObject(dib);
            Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
