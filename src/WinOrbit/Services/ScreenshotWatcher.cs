using System.IO;
using System.Windows.Threading;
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
    private FolderWatch? _watch;
    private string _last = "";
    private DateTime _lastAt;

    /// <summary>A finished screenshot, with its full path. Raised on the UI thread.</summary>
    public event Action<string>? Saved;

    public ScreenshotWatcher(Dispatcher ui) => _ui = ui;

    /// <summary>Where Windows saves them. It makes the folder with the first picture, so it need not be there yet.</summary>
    public static string Folder()
    {
        var known = Native.KnownFolder(ScreenshotsFolder);
        return !string.IsNullOrEmpty(known) && Directory.Exists(known) ? known : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
    }

    public void SetEnabled(bool on)
    {
        if (!on) { _watch?.Dispose(); return; }
        _watch ??= new FolderWatch("Screenshot watcher", Folder, NotifyFilters.FileName, w =>
        {
            w.Created += (_, e) => Arrived(e.FullPath);
            w.Renamed += (_, e) => Arrived(e.FullPath);   // some tools write a temp name, then rename
        }, _ui, made: dir => { foreach (var first in MadeIt(dir, DateTime.UtcNow)) Arrived(first); });   // the picture that made the folder may be in it already
        _watch.Start();
    }

    /// <summary>
    /// The picture that made the folder, if it is one. A folder that only comes back (a drive, a restore) holds old
    /// pictures, which are not news; two minutes covers the watcher's one-minute retry.
    /// </summary>
    internal static IEnumerable<string> MadeIt(string dir, DateTime nowUtc) => new DirectoryInfo(dir).EnumerateFiles()
        .Where(f => IsScreenshot(f.Name) && nowUtc - f.CreationTimeUtc < TimeSpan.FromMinutes(2)).Select(f => f.FullName).Take(1);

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

    public void Dispose() => _watch?.Dispose();
}
