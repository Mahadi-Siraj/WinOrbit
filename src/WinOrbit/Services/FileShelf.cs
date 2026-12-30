using System.IO;
using System.Windows.Media.Imaging;
using WinOrbit.Core;

namespace WinOrbit.Services;

public enum ShelfKind { File, Folder, Text }

/// <summary>What a picture on the shelf can be turned into.</summary>
public enum ShelfConvert { Jpg, Png, Smaller }

/// <summary>One thing parked on the island's shelf: a file or folder (by path; the file itself stays where it is) or a bit of text.</summary>
public sealed class ShelfItem
{
    public ShelfKind Kind { get; set; }
    public string Path { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime Added { get; set; } = DateTime.Now;
}

/// <summary>
/// The island's file shelf. Drop files, folders, text or links on the island, then drag them out into any app later.
/// Items are references: WinOrbit never copies or moves your files. The list is kept in data.json so it survives a
/// restart. Pasted pictures, zips and converted copies (ShelfJob.cs) are the only files the shelf writes, and they go in
/// WinOrbit's own "shelf" folder; one that leaves the shelf goes to the Recycle Bin. Nothing here touches the network.
/// </summary>
public sealed partial class FileShelf
{
    internal const int MaxItems = 40, MaxText = 8000;

    private readonly Func<UserData> _data;
    private readonly Action _save;
    private readonly Action<string> _discard;
    private bool _looking;
    public event Action? Changed;

    public FileShelf(Store store) : this(() => store.Data, store.SaveData, System.IO.Path.Combine(Paths.Root, "shelf")) { }

    /// <param name="folder">WinOrbit's own folder for pasted pictures and zips.</param>
    /// <param name="discard">What happens to a file of WinOrbit's own that nobody needs any more; the Recycle Bin unless a test says otherwise.</param>
    internal FileShelf(Func<UserData> data, Action save, string folder, Action<string>? discard = null)
    {
        _discard = discard ?? (path => Task.Run(() => { if (!Interop.Native.Recycle(path)) Log.Warn("Shelf tidy: a file couldn't go to the Recycle Bin and stays in the shelf folder"); }));
        _data = data;
        _save = save;
        Folder = folder;
        ClearMaking();   // left by a crash or a sudden sign-out; it can be as large as what was being zipped
        TidyUsed(DateTime.UtcNow);
    }

    /// <summary>WinOrbit's own folder for pasted pictures and zips.</summary>
    public string Folder { get; }
    private List<ShelfItem> List { get => _data().Shelf; set => _data().Shelf = value; }

    public IReadOnlyList<ShelfItem> Items => List;
    public int Count => List.Count;
    public IEnumerable<string> FilePaths => Items.Where(i => i.Kind != ShelfKind.Text).Select(i => i.Path);

    /// <summary>Adds files and folders that exist; returns how many were new.</summary>
    public int AddPaths(IEnumerable<string> paths)
    {
        var incoming = paths.Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => new ShelfItem { Kind = Directory.Exists(p) ? ShelfKind.Folder : ShelfKind.File, Path = p })
            .Where(i => i.Kind == ShelfKind.Folder || File.Exists(i.Path));
        return Apply(incoming);
    }

    /// <summary>Adds a bit of text or a link; returns whether something was added.</summary>
    public bool AddText(string? text) => CleanText(text) is { } t && Apply(new[] { new ShelfItem { Kind = ShelfKind.Text, Text = t } }) > 0;

    /// <summary>Saves a pasted picture as a PNG in the shelf folder and puts it on the shelf.</summary>
    public bool AddImage(BitmapSource image)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = System.IO.Path.Combine(Folder, ImageName(DateTime.Now));
            using (var fs = File.Create(path))
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(image));
                enc.Save(fs);
            }
            return AddPaths(new[] { path }) > 0;
        }
        catch (Exception ex) { Log.Warn("Shelf picture: " + Log.Kind(ex)); return false; }
    }

    public void Remove(ShelfItem item)
    {
        var before = OwnPaths();
        if (List.Remove(item)) Commit(before);
    }

    public void Clear()
    {
        if (List.Count == 0) return;
        var before = OwnPaths();
        List.Clear();
        Commit(before);
    }

    /// <summary>
    /// "Use once": these were dragged out. The program they went to may read a file only later (a web page, when its upload
    /// starts), so WinOrbit's own files stay for a day and go to the Recycle Bin at a later start.
    /// </summary>
    internal void Used(IEnumerable<ShelfItem> items)
    {
        var gone = items.Where(List.Contains).ToList();
        if (gone.Count == 0) return;
        foreach (var i in gone)
        {
            List.Remove(i);
            if (i.Kind != ShelfKind.Text && Made(i.Path)) _data().ShelfUsed[i.Path] = DateTime.UtcNow;
        }
        Commit([]);
    }

    internal void TidyUsed(DateTime utcNow)
    {
        foreach (var (path, at) in _data().ShelfUsed.ToList())
        {
            if (utcNow - at < TimeSpan.FromDays(1)) continue;
            _data().ShelfUsed.Remove(path);
            if (Made(path) && File.Exists(path) && !FilePaths.Contains(path, StringComparer.OrdinalIgnoreCase)) _discard(path);
        }
    }

    /// <summary>
    /// Drops items whose file is gone (moved or deleted). A file on a drive that isn't plugged in stays. A network drive that
    /// doesn't answer can take many seconds to say so, so those are looked at in the background.
    /// </summary>
    public void Prune()
    {
        var before = OwnPaths();
        if (List.RemoveAll(i => !Far(i.Path) && Gone(i, File.Exists, Directory.Exists)) > 0) Commit(before);
        if (!_looking && List.Any(i => i.Kind != ShelfKind.Text && Far(i.Path))) _ = PruneFarAsync();
    }

    private async Task PruneFarAsync()
    {
        _looking = true;
        try
        {
            var far = List.Where(i => i.Kind != ShelfKind.Text && Far(i.Path)).ToList();
            var gone = await Task.Run(() => far.GroupBy(i => System.IO.Path.GetPathRoot(i.Path) ?? "", StringComparer.OrdinalIgnoreCase)
                .Where(g => Directory.Exists(g.Key))   // each drive is asked once; one that is away keeps its items
                .SelectMany(g => g.Where(i => Gone(i, File.Exists, Directory.Exists))).ToList());
            var before = OwnPaths();
            if (List.RemoveAll(gone.Contains) > 0) Commit(before);
        }
        catch (Exception ex) { Log.WarnOnce("Looking for the shelf's files on the network", ex); }
        finally { _looking = false; }
    }

    /// <summary>On another computer: any look at it may wait for the network. Asks only what kind of drive the letter stands for.</summary>
    internal static bool Far(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) return !path.StartsWith(@"\\?\", StringComparison.Ordinal);
        try { return path.Length > 1 && path[1] == ':' && new DriveInfo(path[..1]).DriveType == DriveType.Network; }
        catch (ArgumentException) { return false; }   // not a drive letter
    }

    // ------------------------------------------------------------------ pictures: convert and shrink

    /// <summary>Converted copies, kept apart from pasted pictures and zips so they keep the original's name.</summary>
    public string ConvertedFolder => System.IO.Path.Combine(Folder, "converted");

    /// <summary>
    /// Saves a converted copy of a picture in the shelf's own folder and puts it on the shelf; the original is untouched.
    /// The work runs off the UI thread. Returns the new file, or null if the picture couldn't be read or written.
    /// </summary>
    public async Task<string?> ConvertAsync(string source, ShelfConvert to)
    {
        try
        {
            var dir = ConvertedFolder;
            var path = await Task.Run(() => ConvertImage(source, dir, to));
            AddPaths(new[] { path });
            return path;
        }
        catch (Exception ex) { Log.Warn($"Shelf convert ({to}): {Log.Kind(ex)}"); return null; }
    }

    /// <summary>
    /// Writes the copy. Turned upright from the photo's orientation tag (phones store pictures sideways and say so);
    /// see-through parts go onto white for JPG, which has no transparency; "smaller" decodes straight at the reduced
    /// size, so a 48-megapixel photo never needs its full size in memory. Hidden details (EXIF, location) aren't copied.
    /// </summary>
    internal static string ConvertImage(string source, string dir, ShelfConvert to)
    {
        var smaller = to == ShelfConvert.Smaller;
        var img = Load(source, smaller ? SmallerMax : 0);
        var pixels = ToBgra(img, out var transparent);
        var jpg = to == ShelfConvert.Jpg || (smaller && !transparent);
        // No see-through pixels possible: plain 32-bit colour, which both encoders take (a CMYK JPEG wouldn't go into a PNG).
        BitmapSource output = new FormatConvertedBitmap(img, System.Windows.Media.PixelFormats.Bgr32, null, 0);
        if (pixels is not null)
        {
            if (jpg && transparent) OnWhite(pixels);
            output = BitmapSource.Create(img.PixelWidth, img.PixelHeight, 96, 96, jpg ? System.Windows.Media.PixelFormats.Bgr32 : System.Windows.Media.PixelFormats.Bgra32, null, pixels, img.PixelWidth * 4);
        }
        Directory.CreateDirectory(dir);
        var path = UniqueFile(dir, ConvertedName(source, jpg ? ".jpg" : ".png", smaller), File.Exists);
        BitmapEncoder enc = jpg ? new JpegBitmapEncoder { QualityLevel = smaller ? 85 : 92 } : new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(output));
        using (var fs = File.Create(path)) enc.Save(fs);
        return path;
    }

    /// <summary>The longest side of a "smaller copy": sharp on a phone, light enough for any chat app.</summary>
    internal const int SmallerMax = 1920;

    /// <summary>A small thumbnail, turned upright and decoded now so the file isn't held open.</summary>
    internal static BitmapSource Thumb(string path)
    {
        const int high = 96;   // 44 px tile at up to 2× scaling
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var orientation = OrientationOf(BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]);
        stream.Position = 0;
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        if (Upright(orientation).Turn % 180 == 0) img.DecodePixelHeight = high; else img.DecodePixelWidth = high;   // its width becomes the height
        img.StreamSource = stream;
        img.EndInit();
        img.Freeze();
        return TurnUpright(img, orientation);
    }

    /// <summary>A picture turned upright, decoded at most <paramref name="maxSide"/> pixels on its longest side (0 = full size).</summary>
    internal static BitmapSource Load(string path, int maxSide)
    {
        int width, height, orientation;
        using (var probe = File.OpenRead(path))
        {
            var frame = BitmapDecoder.Create(probe, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            width = frame.PixelWidth; height = frame.PixelHeight;
            orientation = OrientationOf(frame);
        }
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.CreateOptions = BitmapCreateOptions.IgnoreImageCache;   // it may have been edited since it was last read
        img.UriSource = new Uri(path);
        var (w, h) = FitWithin(width, height, maxSide);
        if (w < width) { if (width >= height) img.DecodePixelWidth = w; else img.DecodePixelHeight = h; }
        img.EndInit();
        img.Freeze();
        return TurnUpright(img, orientation);
    }

    /// <summary>WPF ignores a photo's orientation tag, so the picture is turned here.</summary>
    private static BitmapSource TurnUpright(BitmapSource img, int orientation)
    {
        var (turn, mirror) = Upright(orientation);
        if (turn == 0 && !mirror) return img;
        var t = new System.Windows.Media.TransformGroup();
        if (turn != 0) t.Children.Add(new System.Windows.Media.RotateTransform(turn));
        if (mirror) t.Children.Add(new System.Windows.Media.ScaleTransform(-1, 1));
        var upright = new TransformedBitmap(img, t);
        upright.Freeze();
        return upright;
    }

    private static int OrientationOf(BitmapFrame frame)
    {
        try { return (frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") is ushort o ? o : 1; }
        catch { return 1; }   // formats without that tag
    }

    /// <summary>The picture as 32-bit BGRA bytes when it may have see-through pixels (null when it can't), and whether any pixel is see-through.</summary>
    private static byte[]? ToBgra(BitmapSource img, out bool transparent)
    {
        transparent = false;
        if (!MayHaveAlpha(img.Format)) return null;
        var bgra = new FormatConvertedBitmap(img, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var px = new byte[img.PixelWidth * img.PixelHeight * 4];
        bgra.CopyPixels(px, img.PixelWidth * 4, 0);
        for (var i = 3; i < px.Length; i += 4) if (px[i] < 255) { transparent = true; break; }
        return px;
    }

    internal static bool MayHaveAlpha(System.Windows.Media.PixelFormat f) =>
        f == System.Windows.Media.PixelFormats.Bgra32 || f == System.Windows.Media.PixelFormats.Pbgra32 || f == System.Windows.Media.PixelFormats.Rgba64
        || f == System.Windows.Media.PixelFormats.Prgba64 || f == System.Windows.Media.PixelFormats.Rgba128Float || f == System.Windows.Media.PixelFormats.Prgba128Float
        || f == System.Windows.Media.PixelFormats.Indexed1 || f == System.Windows.Media.PixelFormats.Indexed2 || f == System.Windows.Media.PixelFormats.Indexed4 || f == System.Windows.Media.PixelFormats.Indexed8;

    /// <summary>Lays BGRA pixels over white (in place), as a JPG viewer would expect.</summary>
    internal static void OnWhite(byte[] bgra)
    {
        for (var i = 0; i < bgra.Length; i += 4)
        {
            var a = bgra[i + 3];
            if (a == 255) continue;
            for (var c = 0; c < 3; c++) bgra[i + c] = (byte)((bgra[i + c] * a + 255 * (255 - a) + 127) / 255);
            bgra[i + 3] = 255;
        }
    }

    private int Apply(IEnumerable<ShelfItem> incoming)
    {
        var before = OwnPaths();
        var merged = Merge(List, incoming, MaxItems, out var added, i => Made(i.Path));
        if (added == 0 && merged.SequenceEqual(List)) return 0;
        List = merged;
        Commit(before);
        return added;
    }

    private void Commit(IReadOnlyCollection<string> before)
    {
        _save();
        var keep = new HashSet<string>(FilePaths, StringComparer.OrdinalIgnoreCase);
        // Only what has just left the shelf. A file that merely isn't listed may be the only copy of a picture: after a
        // backup is restored the list is an older one, and the files are newer.
        foreach (var f in before.Where(f => !keep.Contains(f)))
            if (File.Exists(f)) _discard(f);
        Changed?.Invoke();
    }

    /// <summary>The files on the shelf that the shelf made itself: pasted pictures, zips and converted copies.</summary>
    private List<string> OwnPaths() => [.. FilePaths.Where(Made)];

    internal bool Made(string path) => System.IO.Path.GetDirectoryName(path) is { } dir
        && (dir.Equals(ConvertedFolder, StringComparison.OrdinalIgnoreCase) || (dir.Equals(Folder, StringComparison.OrdinalIgnoreCase) && OwnFile(path)));

    private void ClearMaking()
    {
        try { if (Directory.Exists(MakingFolder)) Directory.Delete(MakingFolder, true); }
        catch (Exception ex) { Log.Warn("Shelf tidy: " + Log.Kind(ex)); }
    }

    // ------------------------------------------------------------------ decisions (tested)

    /// <summary>
    /// New items go first; an item already on the shelf moves to the front instead of appearing twice (same path, or
    /// the same text). The oldest fall off past <paramref name="max"/>. One that is <paramref name="precious"/> (its file goes
    /// with it) stays before anything that is only a path, new ones included; just the first new one always gets its place.
    /// </summary>
    internal static List<ShelfItem> Merge(IReadOnlyList<ShelfItem> existing, IEnumerable<ShelfItem> incoming, int max, out int added, Func<ShelfItem, bool>? precious = null)
    {
        var result = new List<ShelfItem>();
        foreach (var item in incoming)
            if (!result.Any(r => Same(r, item))) result.Add(item);
        result.AddRange(existing.Where(e => !result.Any(r => Same(r, e))));
        for (var i = result.Count - 1; precious is not null && i > 0 && result.Count > max; i--)
            if (!precious(result[i])) result.RemoveAt(i);
        if (result.Count > max) result.RemoveRange(max, result.Count - max);
        added = result.Count(r => !existing.Any(e => Same(e, r)));
        return result;
    }

    internal static bool Same(ShelfItem a, ShelfItem b) =>
        (a.Kind == ShelfKind.Text) == (b.Kind == ShelfKind.Text)
        && (a.Kind == ShelfKind.Text ? a.Text == b.Text : string.Equals(Normalize(a.Path), Normalize(b.Path), StringComparison.OrdinalIgnoreCase));

    private static string Normalize(string path) => path.TrimEnd('\\', '/');

    /// <summary>Text to keep: trimmed, at most <see cref="MaxText"/> characters; nothing for blank text.</summary>
    internal static string? CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        return t.Length > MaxText ? t[..MaxText] : t;
    }

    /// <summary>Whether <see cref="CleanText"/> leaves off the end.</summary>
    internal static bool IsCut(string text) => text.Trim().Length > MaxText;

    /// <summary>A file counts as gone only if its drive is still there; a USB stick that's unplugged keeps its items.</summary>
    internal static bool Gone(ShelfItem item, Func<string, bool> fileExists, Func<string, bool> dirExists)
    {
        if (item.Kind == ShelfKind.Text) return false;
        if (fileExists(item.Path) || dirExists(item.Path)) return false;
        var root = System.IO.Path.GetPathRoot(item.Path);
        return string.IsNullOrEmpty(root) || dirExists(root);
    }

    /// <summary>Pictures (HEIC/HEIF, WebP and AVIF need Windows' free image extensions; without them the thumbnail and converting just don't work).</summary>
    internal static bool IsImage(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".heic" or ".heif" or ".tif" or ".tiff" or ".avif";

    /// <summary>What a picture can be turned into: another format than its own, and always a smaller copy.</summary>
    internal static IReadOnlyList<(string Label, ShelfConvert To)> ConvertChoices(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        var choices = new List<(string, ShelfConvert)>();
        if (ext is not (".jpg" or ".jpeg")) choices.Add((Lang.T("Save as JPG"), ShelfConvert.Jpg));
        if (ext != ".png") choices.Add((Lang.T("Save as PNG"), ShelfConvert.Png));
        choices.Add((Lang.T("Smaller copy for sharing"), ShelfConvert.Smaller));
        return choices;
    }

    /// <summary>The copy's name: the original's, with the new extension ("IMG_0042.heic" → "IMG_0042.jpg"), marked "(small)" for a smaller copy.</summary>
    internal static string ConvertedName(string source, string extension, bool smaller)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(source);
        if (string.IsNullOrWhiteSpace(name)) name = "picture";
        return name + (smaller ? Lang.T(" (small)") : "") + extension;
    }

    /// <summary>A free file name in <paramref name="dir"/>: "name.ext", else "name (2).ext", "name (3).ext"…</summary>
    internal static string UniqueFile(string dir, string name, Func<string, bool> exists)
    {
        var path = System.IO.Path.Combine(dir, name);
        for (var n = 2; exists(path); n++)
            path = System.IO.Path.Combine(dir, $"{System.IO.Path.GetFileNameWithoutExtension(name)} ({n}){System.IO.Path.GetExtension(name)}");
        return path;
    }

    /// <summary>The size that fits inside <paramref name="max"/> on its longest side, keeping the shape; 0 or a smaller picture keeps the size.</summary>
    internal static (int Width, int Height) FitWithin(int width, int height, int max)
    {
        if (max <= 0 || (width <= max && height <= max)) return (width, height);
        var scale = (double)max / Math.Max(width, height);
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>
    /// How to turn a picture upright from its EXIF orientation (1–8): degrees clockwise, then whether to mirror
    /// left-right. Anything else counts as already upright.
    /// </summary>
    internal static (int Turn, bool Mirror) Upright(int orientation) => orientation switch
    {
        2 => (0, true),
        3 => (180, false),
        4 => (180, true),
        5 => (90, true),
        6 => (90, false),
        7 => (270, true),
        8 => (270, false),
        _ => (0, false),
    };

    internal static string ZipName(DateTime at) => $"Shelf {at:yyyy-MM-dd HHmmss}.zip";
    internal static string ImageName(DateTime at) => $"Pasted {at:yyyy-MM-dd HHmmss}.png";

    /// <summary>Only files the shelf itself made are ever deleted from its folder.</summary>
    internal static bool OwnFile(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        return (name.StartsWith("Shelf ", StringComparison.Ordinal) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            || (name.StartsWith("Pasted ", StringComparison.Ordinal) && name.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Two files with the same name in one zip get "name (2).ext".</summary>
    internal static string UniqueEntry(string name, HashSet<string> used)
    {
        if (string.IsNullOrEmpty(name)) name = "item";
        var candidate = name;
        for (var n = 2; !used.Add(candidate); n++)
            candidate = $"{System.IO.Path.GetFileNameWithoutExtension(name)} ({n}){System.IO.Path.GetExtension(name)}";
        return candidate;
    }

    /// <summary>"WinOrbit.exe --shelf a.txt b.png": every argument after --shelf is a path; null without --shelf.</summary>
    internal static string[]? CommandLine(string[] args)
    {
        var i = Array.FindIndex(args, a => string.Equals(a, "--shelf", StringComparison.OrdinalIgnoreCase));
        return i < 0 ? null : args.Skip(i + 1).Where(a => !string.IsNullOrWhiteSpace(a)).ToArray();
    }

    /// <summary>How the shelf's header reads.</summary>
    internal static string Summary(int files, int texts) => (files, texts) switch
    {
        (0, 0) => Lang.T("File shelf"),
        (_, 0) => files == 1 ? Lang.T("1 file") : Lang.F($"{files} files"),
        (0, _) => texts == 1 ? Lang.T("1 snippet") : Lang.F($"{texts} snippets"),
        _ => $"{(files == 1 ? Lang.T("1 file") : Lang.F($"{files} files"))} · {(texts == 1 ? Lang.T("1 snippet") : Lang.F($"{texts} snippets"))}",
    };
}

/// <summary>
/// "WinOrbit shelf" in File Explorer's Send to menu: one shortcut in the user's own SendTo folder that runs
/// "WinOrbit.exe --shelf" with the chosen files. Only this one shortcut is ever created or deleted; turning the setting
/// off (or uninstalling the installer version) removes it.
/// </summary>
public static class ShelfSendTo
{
    public const string FileName = "WinOrbit shelf.lnk";

    public static string ShortcutPath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), FileName);

    /// <summary>Creates or removes the shortcut to match <paramref name="on"/>; refreshes its target when on (the exe may have moved).</summary>
    public static bool Apply(bool on)
    {
        try
        {
            var path = ShortcutPath;
            if (!on)
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            var exe = AgentSetup.HookExe(Environment.ProcessPath, AppPackage.Packaged, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            if (Type.GetTypeFromProgID("WScript.Shell") is not { } t) return false;
            dynamic shell = Activator.CreateInstance(t)!;
            try
            {
                var link = shell.CreateShortcut(path);
                link.TargetPath = exe;
                link.Arguments = "--shelf";
                link.Description = Lang.T("Put these on WinOrbit's file shelf");
                link.IconLocation = (Environment.ProcessPath ?? exe) + ",0";
                link.Save();
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
            return true;
        }
        catch (Exception ex) { Log.Warn("Send to shortcut: " + ex.Message); return false; }
    }
}
