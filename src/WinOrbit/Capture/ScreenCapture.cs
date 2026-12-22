using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>A window that can be clicked to capture it: its handle and where it is drawn, in screen pixels.</summary>
internal sealed record CaptureWindow(IntPtr Handle, Int32Rect Bounds, bool Maximized);

/// <summary>
/// Screenshots and screen recordings, like the screenshot bar on a Mac. The shortcut freezes every screen and shows a
/// glass toolbar: <b>Photo</b> (drag an area, click a window, or Space for the whole screen; it is copied, saved in
/// the Screenshots folder and shown on the island) or <b>Video</b> (choose an area, press Record; the island shows the
/// time and a stop button; the MP4 goes to Videos › Screen Recordings), and <b>Text</b> hands over to Copy text from
/// screen. Everything stays on this PC.
/// </summary>
public static class ScreenCapture
{
    private static readonly List<CaptureOverlay> Open = new();
    private static readonly CaptureJobs Jobs = new();
    private static Recorder? _rec;
    private static RecordFrame? _frame;
    private static BitmapSource? _still;
    private static bool _busy, _cancelCountdown;

    public static bool Active => Open.Count > 0;
    public static bool Recording => _rec is not null;
    public static TimeSpan Elapsed => _rec?.Elapsed ?? TimeSpan.Zero;

    /// <summary>A recording started or ended (UI thread).</summary>
    public static event Action? RecordingChanged;

    internal static CaptureSettings Options => Hub.Settings.Capture;
    internal static bool VideoMode => Options.Mode == "video";
    private static Color Red => Color.FromRgb(0xFF, 0x45, 0x3A);

    /// <summary>
    /// The shortcut. Opens the capture bar (in <paramref name="mode"/>, or the last one used). Pressed again it closes
    /// the bar, cancels a countdown, or stops the recording.
    /// </summary>
    public static void Start(string? mode = null)
    {
        if (Jobs.Closing) return;
        if (_rec is not null) { StopRecording(); return; }
        if (_busy) { _cancelCountdown = true; return; }
        if (Active) { CloseAll(); return; }
        if (mode == "text") { TextGrab.Start(); return; }
        if (mode is "photo" or "video") Options.Mode = mode;
        if (TextGrab.Active) TextGrab.CloseAll();
        try
        {
            int x = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), y = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int w = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), h = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
            if (w <= 0 || h <= 0) return;
            var windows = ListWindows();
            var screens = Snapshot.CaptureScreens(x, y, w, h);
            Native.GetCursorPos(out var cursor);
            CaptureOverlay? focus = null;
            foreach (var mon in Monitors.All())
            {
                var part = new Int32Rect(mon.Bounds.Left - x, mon.Bounds.Top - y, mon.Bounds.Width, mon.Bounds.Height);
                if (part.X < 0 || part.Y < 0 || part.X + part.Width > w || part.Y + part.Height > h || part.Width <= 0 || part.Height <= 0) continue;
                var shot = new CroppedBitmap(screens, part);
                shot.Freeze();
                var mine = windows.Where(win => Overlaps(win.Bounds, mon.Bounds)).ToList();
                var overlay = new CaptureOverlay(mon, shot, mine);
                Open.Add(overlay);
                overlay.Show();
                if (cursor.X >= mon.Bounds.Left && cursor.X < mon.Bounds.Right && cursor.Y >= mon.Bounds.Top && cursor.Y < mon.Bounds.Bottom) focus = overlay;
            }
            (focus ?? Open.FirstOrDefault())?.TakeFocus();
            Log.Info($"Screen capture: opened on {Open.Count} screen(s), {Options.Mode}");
        }
        catch (Exception ex)
        {
            Log.Error("Screen capture", ex);
            CloseAll();
        }
    }

    /// <summary>Start after <paramref name="ms"/>, so a menu or the launcher that asked for it has gone from the screen first.</summary>
    public static void StartSoon(string? mode = null, int ms = 220)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); Start(mode); };
        t.Start();
    }

    internal static void CloseAll()
    {
        foreach (var o in Open.ToList()) o.Close();
        Open.Clear();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        t.Tick += (_, _) => { t.Stop(); if (!Active && !Recording) App.TrimMemory(); };
        t.Start();
    }

    internal static void Forget(CaptureOverlay overlay) => Open.Remove(overlay);

    /// <summary>Every screen's bar shows the same mode and options.</summary>
    internal static void Changed(Action change)
    {
        change();
        Hub.Store.Save();
        foreach (var o in Open) o.Refresh();
    }

    internal static void SwitchToText()
    {
        CloseAll();
        TextGrab.StartSoon(120);
    }

    // ------------------------------------------------------------------ photos

    /// <summary>Copy the picture, keep it in the Screenshots folder (unless turned off) and show it on the island.</summary>
    internal static void FinishPhoto(BitmapSource picture) => Jobs.Run(() => FinishPhotoAsync(picture));

    private static async Task FinishPhotoAsync(BitmapSource picture)
    {
        try
        {
            var png = await Task.Run(() => Png(picture));
            string? path = null;
            if (Options.SavePhotos)
            {
                try
                {
                    var dir = PhotosFolder();
                    path = Unique(dir, PhotoName(DateTime.Now), File.Exists);
                    Hub.Island?.Screenshots.Expect(path);
                    await SaveNewPhotoAsync(path, png);
                }
                catch (Exception ex) { Log.Warn("Screenshot: couldn't save — " + ex.Message); path = null; }
            }
            var copied = await CopyImageAsync(picture, png);
            var detail = $"{picture.PixelWidth} × {picture.PixelHeight}" + (copied ? "" : " · clipboard unavailable")
                + (Options.SavePhotos && path is null ? " · save failed" : "");
            Log.Info($"Screenshot: {picture.PixelWidth}×{picture.PixelHeight}, {(copied ? "copied" : "not copied")}{(path is null ? "" : ", saved")}");
            if (!Jobs.Closing && !(Hub.Island?.Captured(path, Thumb(picture), false, detail, copied) ?? false)
                && (!copied || (Options.SavePhotos && path is null)))
                Dialogs.Message(PhotoTitle(copied, path is not null), detail);
        }
        catch (Exception ex)
        {
            Log.Error("Screenshot", ex);
            if (!Jobs.Closing) Dialogs.Message("Couldn’t finish the screenshot", ex.Message);
        }
    }

    internal static string PhotoTitle(bool copied, bool saved) => (copied, saved) switch
    {
        (true, true) => "Screenshot copied and saved",
        (true, false) => "Screenshot copied",
        (false, true) => "Screenshot saved",
        _ => "Screenshot couldn’t be kept"
    };

    internal static async Task SaveNewPhotoAsync(string path, byte[] png)
    {
        // Publish only a complete PNG. A name taken between selection and publication belongs to someone else.
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, png);
            File.Move(temp, path);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) { Log.WarnOnce("Removing temporary screenshot", ex); }
        }
    }

    private static byte[] Png(BitmapSource picture)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(picture));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>As a picture (for most apps) and as PNG (keeps see-through corners, for chat apps and browsers).</summary>
    private static async Task<bool> CopyImageAsync(BitmapSource picture, byte[] png)
    {
        for (var i = 0; i < 5; i++)
        {
            try
            {
                var data = new DataObject();
                data.SetImage(picture);
                data.SetData("PNG", new MemoryStream(png), false);
                Clipboard.SetDataObject(data, true);
                return true;
            }
            catch (ExternalException ex)
            {
                if (i == 4) { Log.WarnOnce("Copying screenshot", ex); break; }
                await Task.Delay(40);
            }
        }
        return false;
    }

    private static BitmapSource Thumb(BitmapSource picture)
    {
        var scale = Math.Min(1, 160.0 / Math.Max(1, Math.Max(picture.PixelWidth, picture.PixelHeight)));
        var t = new TransformedBitmap(picture, new ScaleTransform(scale, scale));
        var frozen = new WriteableBitmap(t);
        frozen.Freeze();
        return frozen;
    }

    /// <summary>Pictures › Screenshots (or wherever Windows has it), made if it doesn't exist yet.</summary>
    private static string PhotosFolder() =>
        ScreenshotWatcher.Folder() ?? Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots")).FullName;

    /// <summary>Videos › Screen Recordings, where the Snipping Tool keeps its recordings too.</summary>
    internal static string VideosFolder()
    {
        var videos = Native.KnownFolder(new Guid("18989B1D-99B5-455B-841C-AB7C74E4DDFC")) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        return Directory.CreateDirectory(Path.Combine(videos, "Screen Recordings")).FullName;
    }

    // ------------------------------------------------------------------ recording

    /// <summary>
    /// Record <paramref name="area"/> (the screen's own pixels, from its top-left) of <paramref name="mon"/>, after a
    /// 3-2-1 countdown when that's on. <paramref name="still"/> is the frozen picture of the area, for the card.
    /// </summary>
    internal static void Record(MonitorInfo mon, Int32Rect area, BitmapSource? still) =>
        Jobs.Run(() => RecordAsync(mon, area, still));

    private static async Task RecordAsync(MonitorInfo mon, Int32Rect area, BitmapSource? still)
    {
        CloseAll();
        if (_busy || _rec is not null) return;
        if (EvenArea(area, mon.Bounds.Width, mon.Bounds.Height) is not { } even) return;
        _busy = true;
        _cancelCountdown = false;
        try
        {
            var dir = VideosFolder();
            var free = FreeBytes(dir);
            if (free is { } f && f < 1L << 30) throw new IOException($"Only {Size(f)} free on that drive; a recording needs at least 1 GB.");
            var path = Unique(dir, VideoName(DateTime.Now), File.Exists);
            _frame = new RecordFrame(mon, even);
            _frame.Show();
            if (Options.Countdown && !await _frame.CountdownAsync(() => _cancelCountdown))
            {
                Log.Info("Screen recording: cancelled during the countdown");
                return;
            }
            var o = new RecordOptions(Options.Fps == 30 ? 30 : 60, Options.ShowPointer, Options.SystemSound);
            var rec = await Recorder.StartAsync(mon.Handle, even, o, path);
            rec.Failed += msg => Application.Current?.Dispatcher.BeginInvoke(() => { if (_rec == rec) StopRecording(); });
            _rec = rec;
            _still = still;
            _frame.Recording(stopButton: !(Hub.Island?.Showing ?? false));
            RecordingChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error("Screen recording", ex);
            Hub.Island?.Card(Glyph.Warning, "Couldn't start recording", ex.Message, Red, 6, () => { });
        }
        finally
        {
            _busy = false;
            if (_rec is null) { _frame?.Close(); _frame = null; }
        }
    }

    /// <summary>Stop the recording and finish the file; the island shows it when it's ready.</summary>
    public static void StopRecording() => Jobs.Run(StopAndReportAsync);

    internal static Task FinishAsync()
    {
        _cancelCountdown = true;
        return Jobs.FinishAsync(StopAndReportAsync);
    }

    private static async Task StopAndReportAsync()
    {
        if (await StopAsync() is not { } done) return;
        var still = _still;
        _still = null;
        if (Jobs.Closing) return;
        var (path, saved, problem, length) = done;
        if (!saved)
        {
            Hub.Island?.Card(Glyph.Warning, "The recording couldn't be saved", problem ?? "Something went wrong.", Red, 6, () => { });
            return;
        }
        var size = File.Exists(path) ? Size(new FileInfo(path).Length) : "";
        var detail = $"{Clock(length)} · {size}" + (problem is null ? "" : " · " + problem);
        var thumb = Launcher.AppIcons.Thumbnail(path, 160) ?? still;
        if (!(Hub.Island?.Captured(path, thumb, true, detail) ?? false))
        {
            // No island to show it on: show the file in its folder instead.
            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); }
            catch (Exception ex) { Log.WarnOnce("Showing saved recording", ex); Dialogs.Message("Recording saved", path); }
        }
    }

    /// <summary>Stop and wait for the file (also used when WinOrbit quits). Null when nothing was recording.</summary>
    internal static async Task<(string Path, bool Saved, string? Problem, TimeSpan Length)?> StopAsync()
    {
        var rec = _rec;
        if (rec is null || _busy) return null;
        _busy = true;
        _rec = null;
        try
        {
            // A broken overlay or observer must never prevent the encoder from closing the file.
            try { _frame?.Close(); } catch (Exception ex) { Log.WarnOnce("Closing recording frame", ex); }
            _frame = null;
            try { RecordingChanged?.Invoke(); } catch (Exception ex) { Log.WarnOnce("Recording status", ex); }
            var (saved, problem) = await rec.StopAsync();
            if (!saved) Recorder.RemovePartial(rec.Path);
            return (rec.Path, saved, problem, rec.Elapsed);
        }
        finally { _busy = false; }
    }

    private static long? FreeBytes(string dir)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).AvailableFreeSpace; }
        catch { return null; }
    }

    // ------------------------------------------------------------------ windows under the pointer

    /// <summary>Real windows from front to back, in screen pixels: visible, not cloaked, not WinOrbit's own, not click-through overlays.</summary>
    private static List<CaptureWindow> ListWindows()
    {
        var own = (uint)Environment.ProcessId;
        var list = new List<CaptureWindow>();
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out var cloaked, 4) == 0 && cloaked != 0) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == own) return true;
            var ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
            if ((ex & Native.WS_EX_TRANSPARENT) != 0) return true;   // overlays you can click through
            var cls = Native.ClassNameOf(h);
            if (cls is "Progman" or "WorkerW") return true;            // the desktop: a click there takes the whole screen
            if (Native.DwmGetWindowRect(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out var r, Marshal.SizeOf<Native.RECT>()) != 0 && !Native.GetWindowRect(h, out r)) return true;
            if (r.Width < 24 || r.Height < 24) return true;
            var maximized = (Native.GetWindowLongPtr(h, Native.GWL_STYLE).ToInt64() & 0x01000000) != 0;   // WS_MAXIMIZE
            list.Add(new CaptureWindow(h, new Int32Rect(r.Left, r.Top, r.Width, r.Height), maximized));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // ------------------------------------------------------------------ decisions (tested)

    internal static bool Overlaps(Int32Rect a, Native.RECT b) =>
        a.X < b.Right && a.X + a.Width > b.Left && a.Y < b.Bottom && a.Y + a.Height > b.Top;

    /// <summary>The front-most window under a point (screen pixels), or null.</summary>
    internal static CaptureWindow? WindowAt(IReadOnlyList<CaptureWindow> windows, int x, int y) =>
        windows.FirstOrDefault(w => x >= w.Bounds.X && x < w.Bounds.X + w.Bounds.Width && y >= w.Bounds.Y && y < w.Bounds.Y + w.Bounds.Height);

    internal static string PhotoName(DateTime at) => $"Screenshot {at:yyyy-MM-dd HHmmss}.png";
    internal static string VideoName(DateTime at) => $"Screen Recording {at:yyyy-MM-dd HHmmss}.mp4";

    /// <summary><paramref name="name"/> in <paramref name="dir"/>, or "name (2).ext" and so on when it's taken.</summary>
    internal static string Unique(string dir, string name, Func<string, bool> exists)
    {
        var path = Path.Combine(dir, name);
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (var i = 2; exists(path); i++)
        {
            if (i >= 1000) throw new IOException("No available capture file name. Try again in a moment.");
            path = Path.Combine(dir, $"{stem} ({i}){ext}");
        }
        return path;
    }

    /// <summary>
    /// The area to record: kept inside the screen, with an even width and height (the video encoder needs both).
    /// Null when what's left is too small to be worth recording.
    /// </summary>
    internal static Int32Rect? EvenArea(Int32Rect r, int screenW, int screenH)
    {
        var x = Math.Clamp(r.X, 0, screenW);
        var y = Math.Clamp(r.Y, 0, screenH);
        var w = Math.Min(r.X + r.Width, screenW) - x;
        var h = Math.Min(r.Y + r.Height, screenH) - y;
        w -= w % 2;
        h -= h % 2;
        return w >= 32 && h >= 32 ? new Int32Rect(x, y, w, h) : null;
    }

    /// <summary>The video's size: the area itself, scaled down to fit 4K (3840 × 2160 either way round) when it's bigger.</summary>
    internal static (int W, int H) OutputSize(int w, int h)
    {
        var scale = Math.Min(1.0, Math.Min(3840.0 / Math.Max(w, h), 2160.0 / Math.Max(1, Math.Min(w, h))));
        int ow = (int)(w * scale), oh = (int)(h * scale);
        return (Math.Max(2, ow - ow % 2), Math.Max(2, oh - oh % 2));
    }

    /// <summary>Bits per second: generous for crisp text (0.12 bits a pixel a frame), between 2 and 50 Mbit/s.</summary>
    internal static uint Bitrate(int w, int h, int fps) => (uint)Math.Clamp((long)w * h * fps * 12 / 100, 2_000_000, 50_000_000);

    /// <summary>"0:05", "12:34", "1:02:03".</summary>
    internal static string Clock(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    internal static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        _ => $"{Math.Max(1, bytes / 1024)} KB",
    };
}
