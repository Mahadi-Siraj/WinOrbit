using System.IO;

namespace WinOrbit.Wallpaper;

/// <summary>
/// The decisions behind the island's Wallpaper tab, kept free of Windows and the screen so they can be tested:
/// which files count as pictures, what comes next, shuffling, where to start and what Undo goes back to.
/// </summary>
internal static class WallpaperPicker
{
    private static readonly HashSet<string> Formats = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".tif", ".tiff" };

    /// <summary>The picture formats Windows takes as a wallpaper.</summary>
    public static bool IsImage(string path) => Formats.Contains(Path.GetExtension(path));

    /// <summary>The pictures in <paramref name="folder"/> itself (not its subfolders), by file name, at most <paramref name="max"/>. Empty if it can't be read.</summary>
    public static IReadOnlyList<string> List(string folder, int max = 60)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return Array.Empty<string>();
            var found = new List<string>();
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (!IsImage(file)) continue;
                try { if ((File.GetAttributes(file) & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                found.Add(file);
            }
            found.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(a), Path.GetFileName(b)));
            return found.Count > max ? found.GetRange(0, max) : found;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { Core.Log.WarnOnce("Wallpaper folder", ex); return Array.Empty<string>(); }
    }

    /// <summary>The next (or previous) picture, wrapping around. From something not in the list: the first going forward, the last going back.</summary>
    public static string? Step(IReadOnlyList<string> images, string? current, bool forward)
    {
        if (images.Count == 0) return null;
        var at = -1;
        if (current is not null)
            for (var i = 0; i < images.Count; i++)
                if (string.Equals(images[i], current, StringComparison.OrdinalIgnoreCase)) { at = i; break; }
        if (at < 0) return forward ? images[0] : images[^1];
        return images[(at + (forward ? 1 : images.Count - 1)) % images.Count];
    }

    /// <summary>A random picture other than <paramref name="current"/> (unless it's the only one).</summary>
    public static string? Shuffle(IReadOnlyList<string> images, string? current, Random random)
    {
        if (images.Count == 0) return null;
        if (images.Count == 1) return images[0];
        string pick;
        var guard = 0;
        do pick = images[random.Next(images.Count)];
        while (string.Equals(pick, current, StringComparison.OrdinalIgnoreCase) && ++guard < 64);
        if (!string.Equals(pick, current, StringComparison.OrdinalIgnoreCase)) return pick;
        return Step(images, current, true);   // only reached if the random draws kept landing on the current one
    }

    /// <summary>Where the tab looks first: your folder, else the current wallpaper's, else Pictures\Wallpapers, else Pictures.</summary>
    public static string StartFolder(string? configured, string? currentWallpaper, string pictures)
    {
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured)) return configured;
        try
        {
            var dir = string.IsNullOrEmpty(currentWallpaper) ? null : Path.GetDirectoryName(currentWallpaper);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
        }
        catch (ArgumentException) { }
        var wallpapers = Path.Combine(pictures, "Wallpapers");
        return Directory.Exists(wallpapers) ? wallpapers : pictures;
    }

    internal enum StepMode { Folder, Slideshow }

    /// <summary>Previous and Next drive the Windows slideshow while one is running, else they walk the folder.</summary>
    public static StepMode ModeFor(bool slideshowRunning) => slideshowRunning ? StepMode.Slideshow : StepMode.Folder;

    /// <summary>Remembers the wallpaper from before a burst of changes, so Undo goes back to that one.</summary>
    internal sealed class UndoMemory
    {
        private string? _before;
        private bool _pending;

        /// <summary>Call before each change with the current wallpaper; only the first call of a burst is kept.</summary>
        public void Changing(string? before)
        {
            if (_pending) return;
            _before = before;
            _pending = true;
        }

        public bool Any => _pending && _before is not null;

        /// <summary>The recorded wallpaper (null if none), and forget it.</summary>
        public string? Take()
        {
            var b = _pending ? _before : null;
            Clear();
            return b;
        }

        /// <summary>Drop it: the Undo window has closed.</summary>
        public void Clear() { _before = null; _pending = false; }
    }
}
