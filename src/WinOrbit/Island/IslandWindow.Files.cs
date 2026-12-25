using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Cards about files: a screenshot that was just saved (with its thumbnail) and a download that just finished.
/// Click the card to open the file, drag it straight into another app, or use the folder button to see it in
/// File Explorer.
/// </summary>
public partial class IslandWindow
{
    private static readonly Color Shot = Color.FromRgb(0x64, 0xD2, 0xFF);
    private static (string Path, ImageSource Image)? _thumb;

    private void InitFiles() => Hub.Island.Screenshots.Saved += OnScreenshot;
    private void CleanupFiles() => Hub.Island.Screenshots.Saved -= OnScreenshot;

    private void OnScreenshot(string path)
    {
        if (!S.ScreenshotCards) return;
        ShowScreenshotCard(path, Thumbnail(path));
    }

    private void ShowScreenshotCard(string path, ImageSource? thumb, string? title = null)
    {
        ShowCard(Glyph.Photo, title ?? Lang.T("Screenshot saved"), Lang.T("Click to open · drag to share"), Shot, 6, art: thumb,
            onClick: () => OpenFile(path), files: [path], actions: PictureActions(path));
    }

    /// <summary>A screenshot's card can also open it for marking up.</summary>
    private (string, string, Action)[] PictureActions(string path) => [(Glyph.Edit, Lang.T("Mark up"), () => Capture.MarkupWindow.Open(path)), .. FileActions(path)];

    /// <summary>The buttons on a file card: show it in its folder, and put it on the shelf (when the shelf tab is on).</summary>
    private (string, string, Action)[] FileActions(string path) => S.Modules.Contains("shelf")
        ? new (string, string, Action)[] { (GlyphShelf, Lang.T("Put on the shelf"), () => ShelveFromCard(path)), (Glyph.Folder, Lang.T("Show in folder"), () => ShowInFolder(path)) }
        : new (string, string, Action)[] { (Glyph.Folder, Lang.T("Show in folder"), () => ShowInFolder(path)) };

    private void ShowDownloadCard(string path)
    {
        var name = Path.GetFileName(path);
        var open = SafeToOpen(path);
        // Programs and scripts are never run from a click on the island: the card shows them in their folder instead.
        ShowCard(Glyph.Download, name, open ? Lang.T("Downloaded · click to open") : Lang.T("Downloaded · click to show in folder"), Connected, 6, finishFrom: OwnColour("download"),
            onClick: open ? () => OpenFile(path) : () => ShowInFolder(path), files: [path], actions: FileActions(path));
    }

    /// <summary>A small, decoded-once thumbnail; the same one serves every display's island.</summary>
    private static ImageSource? Thumbnail(string path)
    {
        if (_thumb is { } t && string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase)) return t.Image;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;   // read now, so the file isn't held open
            img.DecodePixelHeight = 96;                    // 44 px tile at up to 2× scaling
            img.StreamSource = stream;
            img.EndInit();
            img.Freeze();
            _thumb = (path, img);
            return img;
        }
        catch (Exception ex) { Log.Warn("Screenshot thumbnail: " + ex.GetType().Name); return null; }
    }

    /// <summary>
    /// Whether a click may open this file directly. Anything that isn't a well-known picture, sound, video, document or
    /// archive (so also programs, installers, scripts and shortcuts) is shown in its folder instead, so a stray click on the island can never start a program.
    /// </summary>
    internal static bool SafeToOpen(string path)
    {
        var ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return false;
        return Harmless.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    // The harmless ones are listed, not the harmful ones: which types run code depends on what is installed, and nobody
    // can list them all. Office files that can hold macros (.doc, .xlsm…) are left out.
    private static readonly string[] Harmless =
    {
        ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".webp", ".avif", ".heic", ".heif", ".tif", ".tiff", ".svg", ".ico", ".psd", ".dng", ".cr2", ".nef", ".arw",
        ".mp4", ".m4v", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".mpg", ".mpeg", ".mp3", ".m4a", ".wav", ".flac", ".ogg", ".opus", ".aac", ".wma",
        ".pdf", ".txt", ".md", ".log", ".csv", ".rtf", ".epub", ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp", ".srt", ".lrc", ".ics", ".vcf",
        ".zip", ".7z", ".rar", ".tar", ".gz",
    };

    internal static void OpenFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Warn("Open file: " + ex.Message); }
    }

    private static void ShowInFolder(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Path.GetDirectoryName(path) is { } dir && Directory.Exists(dir)) Process.Start("explorer.exe", $"\"{dir}\"");
        }
        catch (Exception ex) { Log.Warn("Show in folder: " + ex.Message); }
    }

    /// <summary>Preview: the newest picture in the Screenshots folder, or a sample card when there is none.</summary>
    private void DemoScreenshot()
    {
        var latest = ScreenshotLatest();
        if (latest is not null) ShowScreenshotCard(latest, Thumbnail(latest), Lang.T("Latest screenshot"));
        else ShowCard(Glyph.Photo, Lang.T("Screenshot saved"), Lang.T("Click to open · drag to share"), Shot, 4);
    }

    private static string? ScreenshotLatest()
    {
        try
        {
            if (Services.ScreenshotWatcher.Folder() is not { } dir) return null;
            return new DirectoryInfo(dir).EnumerateFiles()
                .Where(f => Services.ScreenshotWatcher.IsScreenshot(f.FullName))
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
        }
        catch { return null; }
    }
}
