using System.IO;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// Notices new screenshots (Win+PrtScn, the Snipping Tool's auto-save, Game Bar captures saved there) by watching
/// the Screenshots folder for new image files. Windows reports each new file; nothing is checked on a timer.
/// Reads only the new file's name and, for the card's thumbnail, the image itself — locally.
/// </summary>
public sealed class ScreenshotWatcher : IDisposable
{
    /// <summary>FOLDERID_Screenshots: Pictures\Screenshots, or wherever the user moved it (OneDrive…).</summary>
    private static readonly Guid ScreenshotsFolder = new("b7bede81-df94-4682-a7d8-57a52620b86f");
    private static readonly string[] Images = { ".png", ".jpg", ".jpeg" };

    private readonly Dispatcher _ui;
    private FileSystemWatcher? _watcher;
    private string _last = "";
    private DateTime _lastAt;

    /// <summary>A finished screenshot, with its full path. Raised on the UI thread.</summary>
    public event Action<string>? Saved;

    public ScreenshotWatcher(Dispatcher ui) => _ui = ui;

    public static string? Folder()
    {
        var known = Native.KnownFolder(ScreenshotsFolder);
        if (!string.IsNullOrEmpty(known) && Directory.Exists(known)) return known;
        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        return Directory.Exists(fallback) ? fallback : null;
    }

    /// <summary>Windows makes the Screenshots folder with the first picture: until then the one it goes in is watched.</summary>
    private void WaitForFolder()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (!Directory.Exists(pictures)) return;
        _watcher = new FileSystemWatcher(pictures) { NotifyFilter = NotifyFilters.DirectoryName, EnableRaisingEvents = true };
        _watcher.Created += (sender, _) => _ui.BeginInvoke(() =>
        {
            if (_watcher != sender || Folder() is not { } dir) return;
            SetEnabled(false);
            SetEnabled(true);
            // The picture that made the folder may be in it already.
            foreach (var first in Directory.EnumerateFiles(dir).Take(1)) Arrived(first);
        });
    }

    public void SetEnabled(bool on)
    {
        if (on == (_watcher is not null)) return;
        if (!on) { _watcher?.Dispose(); _watcher = null; return; }
        try
        {
            if (Folder() is not { } dir) { WaitForFolder(); return; }
            _watcher = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName, IncludeSubdirectories = false, EnableRaisingEvents = true };
            _watcher.Created += (_, e) => Arrived(e.FullPath);
            _watcher.Renamed += (_, e) => Arrived(e.FullPath);   // some tools write a temp name, then rename
        }
        catch (Exception ex) { Log.Warn("Screenshot watcher: " + ex.Message); }
    }

    /// <summary>WinOrbit is about to save this screenshot itself and shows its own card: don't announce it twice.</summary>
    public void Expect(string path) { _last = path; _lastAt = DateTime.UtcNow; }

    /// <summary>Only finished pictures count: not temp files, not hidden thumbnails.</summary>
    internal static bool IsScreenshot(string path)
    {
        var name = Path.GetFileName(path);
        if (string.IsNullOrEmpty(name) || name.StartsWith('.') || name.StartsWith('~')) return false;
        return Images.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);
    }

    private void Arrived(string path)
    {
        if (!IsScreenshot(path)) return;
        // The capture tool is still writing: wait until the file opens for reading (up to about 3 s), off the UI thread.
        _ = Task.Run(async () =>
        {
            for (var i = 0; i < 15; i++)
            {
                await Task.Delay(200);
                try
                {
                    using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (f.Length > 0) break;
                }
                catch (FileNotFoundException) { return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { return; }
            }
            _ = _ui.BeginInvoke(() =>
            {
                // Created and Renamed can both fire for one capture.
                if (string.Equals(path, _last, StringComparison.OrdinalIgnoreCase) && (DateTime.UtcNow - _lastAt).TotalSeconds < 5) return;
                _last = path; _lastAt = DateTime.UtcNow;
                if (File.Exists(path)) Saved?.Invoke(path);
            });
        });
    }

    public void Dispose() { _watcher?.Dispose(); _watcher = null; }
}
