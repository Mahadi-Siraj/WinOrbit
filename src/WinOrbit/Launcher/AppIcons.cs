using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Interop;

namespace WinOrbit.Launcher;

/// <summary>App icons from the Windows shell (what Start shows), fetched lazily for visible rows and cached.</summary>
public static class AppIcons
{
    private static readonly ShellImageCache Cache = new(maxEntries: 400, maxBytes: 16 * 1024 * 1024);

    /// <summary>Icon for an AppsFolder id, or null. Call on the UI thread.</summary>
    public static ImageSource? Get(string appId, int size = 32) => Shell("shell:AppsFolder\\" + appId, size, 0x5);   // SIIGBF_ICONONLY | BIGGERSIZEOK

    /// <summary>The icon of a program file (an .exe), as Explorer shows it, or null. Call on the UI thread.</summary>
    public static ImageSource? ForFile(string path, int size = 32) => Shell(path, size, 0x5);

    /// <summary>
    /// A file's real thumbnail — for music files, the embedded album cover Explorer shows — or null when the
    /// file has none (no generic icon is returned).
    /// </summary>
    public static ImageSource? Thumbnail(string path, int size = 256) => Shell(path, size, 0x8 | 0x1);              // SIIGBF_THUMBNAILONLY | BIGGERSIZEOK

    /// <summary>The same without holding up the caller, which has to be the UI thread (the cache belongs to it).</summary>
    public static Task<ImageSource?> ThumbnailAsync(string path, int size = 256) => LoadAsync(path, size, 0x8 | 0x1);

    /// <summary>What Explorer shows for a file: the picture itself, or the icon of its kind. UI thread, without holding it up.</summary>
    public static Task<ImageSource?> PictureAsync(string path, int size = 64) => LoadAsync(path, size, 0x1);        // SIIGBF_BIGGERSIZEOK

    private static async Task<ImageSource?> LoadAsync(string path, int size, int flags)
    {
        var key = path + "|" + size + "|" + flags;
        if (Cache.TryGet(key, Environment.TickCount64, out var cached)) return cached;
        var done = new TaskCompletionSource<BitmapSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Thumbnail handlers are shell extensions and expect a single-threaded apartment.
        var reader = new Thread(() =>
        {
            try { done.SetResult(ReadShellImage(path, size, flags)); }
            catch (Exception) { done.SetResult(null); }   // no cover is an answer too
        }) { IsBackground = true, Name = "Cover" };
        reader.SetApartmentState(ApartmentState.STA);
        reader.Start();
        var image = await done.Task;
        Cache.Put(key, image, Environment.TickCount64);
        return image;
    }

    private static ImageSource? Shell(string parsingName, int size, int flags)
    {
        var cacheKey = parsingName + "|" + size + "|" + flags;
        if (Cache.TryGet(cacheKey, Environment.TickCount64, out var cached)) return cached;
        BitmapSource? result = null;
        try
        {
            result = ReadShellImage(parsingName, size, flags);
        }
        catch (Exception ex)
        {
            // A missing icon falls back to the launcher glyph. Do not log the path.
            if (Core.Log.FirstTime("Loading a shell image")) Core.Log.Warn($"Shell image unavailable ({ex.GetType().Name})");
        }
        Cache.Put(cacheKey, result, Environment.TickCount64);
        return result;
    }

    private static BitmapSource? ReadShellImage(string parsingName, int size, int flags)
    {
        var factory = Native.ShellImageFactory(parsingName);
        if (factory is null) return null;
        var bitmap = IntPtr.Zero;
        try
        {
            if (factory.GetImage(new Native.SIZE { cx = size, cy = size }, flags, out bitmap) != 0 || bitmap == IntPtr.Zero)
                return null;
            var bmp = new Native.BITMAP();
            Native.GetObject(bitmap, Marshal.SizeOf<Native.BITMAP>(), ref bmp);
            if (bmp.bmBits == IntPtr.Zero || bmp.bmBitsPixel != 32) return null;
            // Windows stores icons bottom row first and covers top row first, and nothing in the bitmap's own description
            // says which. GetDIBits knows, so it is asked for the top row first (a negative height). It keeps the alpha,
            // which CreateBitmapSourceFromHBitmap drops.
            var stride = checked(bmp.bmWidth * 4);
            var pixels = new byte[checked(stride * bmp.bmHeight)];
            var layout = new Native.BITMAPINFOHEADER { biSize = Marshal.SizeOf<Native.BITMAPINFOHEADER>(), biWidth = bmp.bmWidth, biHeight = -bmp.bmHeight, biPlanes = 1, biBitCount = 32 };
            var screen = Native.GetDC(IntPtr.Zero);
            int rows;
            try { rows = Native.GetDIBits(screen, bitmap, 0, (uint)bmp.bmHeight, pixels, ref layout, 0); }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
            if (rows != bmp.bmHeight) return null;
            var image = BitmapSource.Create(bmp.bmWidth, bmp.bmHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            image.Freeze();
            return image;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
            Marshal.ReleaseComObject(factory);
        }
    }
}
