using System.IO;
using System.IO.Compression;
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
/// restart. Pictures pasted from the clipboard and "Zip all" archives are the only files the shelf writes, and they go
/// in WinOrbit's own "shelf" folder, which is tidied whenever they leave the shelf. Nothing here touches the network.
/// </summary>
public sealed class FileShelf
{
    internal const int MaxItems = 40, MaxText = 8000;

    private readonly Func<UserData> _data;
    private readonly Action _save;
    public event Action? Changed;

    public FileShelf(Store store) : this(() => store.Data, store.SaveData, System.IO.Path.Combine(Paths.Root, "shelf")) { }

    /// <param name="folder">WinOrbit's own folder for pasted pictures and zips.</param>
    internal FileShelf(Func<UserData> data, Action save, string folder)
    {
        _data = data;
        _save = save;
        Folder = folder;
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
        catch (Exception ex) { Log.Warn("Shelf picture: " + ex.Message); return false; }
    }

    public void Remove(ShelfItem item)
    {
        if (List.Remove(item)) Commit();
    }

    public void Clear()
    {
        if (List.Count == 0) return;
        List.Clear();
        Commit();
    }

    /// <summary>Drops items whose file is gone (moved or deleted). A file on a drive that isn't plugged in stays.</summary>
    public void Prune()
    {
        var n = List.RemoveAll(i => Gone(i, File.Exists, Directory.Exists));
        if (n > 0) Commit();
    }

    /// <summary>Packs every file and folder on the shelf into one zip in the shelf folder and puts the zip on the shelf.</summary>
    public string? ZipAll()
    {
        var sources = FilePaths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (sources.Count == 0) return null;
        try
        {
            Directory.CreateDirectory(Folder);
            var zip = System.IO.Path.Combine(Folder, ZipName(DateTime.Now));
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var src in sources)
                {
                    if (File.Exists(src)) archive.CreateEntryFromFile(src, UniqueEntry(System.IO.Path.GetFileName(src), used), CompressionLevel.Optimal);
                    else
                    {
                        var root = UniqueEntry(System.IO.Path.GetFileName(src.TrimEnd('\\', '/')), used);
                        foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
                            archive.CreateEntryFromFile(f, root + "/" + System.IO.Path.GetRelativePath(src, f).Replace('\\', '/'), CompressionLevel.Optimal);
                    }
                }
            }
            AddPaths(new[] { zip });
            return zip;
        }
        catch (Exception ex) { Log.Warn("Shelf zip: " + ex.Message); return null; }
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
        catch (Exception ex) { Log.Warn($"Shelf convert ({to}): {ex.Message}"); return null; }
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

    /// <summary>A picture turned upright, decoded at most <paramref name="maxSide"/> pixels on its longest side (0 = full size).</summary>
    internal static BitmapSource Load(string path, int maxSide)
    {
        int width, height, orientation;
        using (var probe = File.OpenRead(path))
        {
            var frame = BitmapDecoder.Create(probe, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            width = frame.PixelWidth; height = frame.PixelHeight;
            orientation = OrientationOf(frame.Metadata as BitmapMetadata);
        }
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.UriSource = new Uri(path);
        var (w, h) = FitWithin(width, height, maxSide);
        if (w < width) { if (width >= height) img.DecodePixelWidth = w; else img.DecodePixelHeight = h; }
        img.EndInit();
        img.Freeze();
        var (turn, mirror) = Upright(orientation);
        if (turn == 0 && !mirror) return img;
        var t = new System.Windows.Media.TransformGroup();
        if (turn != 0) t.Children.Add(new System.Windows.Media.RotateTransform(turn));
        if (mirror) t.Children.Add(new System.Windows.Media.ScaleTransform(-1, 1));
        var upright = new TransformedBitmap(img, t);
        upright.Freeze();
        return upright;
    }

    private static int OrientationOf(BitmapMetadata? meta)
    {
        try { return meta?.GetQuery("System.Photo.Orientation") is ushort o ? o : 1; }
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
        var merged = Merge(List, incoming, MaxItems, out var added);
        if (added == 0 && merged.SequenceEqual(List)) return 0;
        List = merged;
        Commit();
        return added;
    }

    private void Commit()
    {
        _save();
        Tidy();
        Changed?.Invoke();
    }

    /// <summary>Deletes pasted pictures and zips in the shelf folder that are no longer on the shelf.</summary>
    private void Tidy()
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            var keep = new HashSet<string>(FilePaths, StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.EnumerateFiles(Folder).Where(f => OwnFile(f) && !keep.Contains(f))) File.Delete(f);
            // Only the shelf writes into "converted", so whatever there is off the shelf can go.
            if (Directory.Exists(ConvertedFolder))
                foreach (var f in Directory.EnumerateFiles(ConvertedFolder).Where(f => !keep.Contains(f))) File.Delete(f);
        }
        catch (Exception ex) { Log.Warn("Shelf tidy: " + ex.Message); }
    }

    // ------------------------------------------------------------------ decisions (tested)

    /// <summary>
    /// New items go first; an item already on the shelf moves to the front instead of appearing twice (same path, or
    /// the same text). The oldest fall off past <paramref name="max"/>.
    /// </summary>
    internal static List<ShelfItem> Merge(IReadOnlyList<ShelfItem> existing, IEnumerable<ShelfItem> incoming, int max, out int added)
    {
        var result = new List<ShelfItem>();
        added = 0;
        foreach (var item in incoming)
        {
            if (result.Any(r => Same(r, item))) continue;
            if (!existing.Any(e => Same(e, item))) added++;
            result.Add(item);
        }
        result.AddRange(existing.Where(e => !result.Any(r => Same(r, e))));
        if (result.Count > max) result.RemoveRange(max, result.Count - max);
        added = Math.Min(added, result.Count);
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

    /// <summary>A file counts as gone only if its drive is still there; a USB stick that's unplugged keeps its items.</summary>
    internal static bool Gone(ShelfItem item, Func<string, bool> fileExists, Func<string, bool> dirExists)
    {
        if (item.Kind == ShelfKind.Text) return false;
        if (fileExists(item.Path) || dirExists(item.Path)) return false;
        var root = System.IO.Path.GetPathRoot(item.Path);
        return string.IsNullOrEmpty(root) || dirExists(root);
    }

    internal static bool IsLink(string text) =>
        !text.Contains('\n') && Uri.TryCreate(text, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    /// <summary>Pictures (HEIC/HEIF, WebP and AVIF need Windows' free image extensions; without them the thumbnail and converting just don't work).</summary>
    internal static bool IsImage(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".heic" or ".heif" or ".tif" or ".tiff" or ".avif";

    /// <summary>What a picture can be turned into: another format than its own, and always a smaller copy.</summary>
    internal static IReadOnlyList<(string Label, ShelfConvert To)> ConvertChoices(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        var choices = new List<(string, ShelfConvert)>();
        if (ext is not (".jpg" or ".jpeg")) choices.Add(("Save as JPG", ShelfConvert.Jpg));
        if (ext != ".png") choices.Add(("Save as PNG", ShelfConvert.Png));
        choices.Add(("Smaller copy for sharing", ShelfConvert.Smaller));
        return choices;
    }

    /// <summary>The copy's name: the original's, with the new extension ("IMG_0042.heic" → "IMG_0042.jpg"), marked "(small)" for a smaller copy.</summary>
    internal static string ConvertedName(string source, string extension, bool smaller)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(source);
        if (string.IsNullOrWhiteSpace(name)) name = "picture";
        return name + (smaller ? " (small)" : "") + extension;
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
        (0, 0) => "File shelf",
        (_, 0) => files == 1 ? "1 file" : $"{files} files",
        (0, _) => texts == 1 ? "1 snippet" : $"{texts} snippets",
        _ => $"{(files == 1 ? "1 file" : $"{files} files")} · {(texts == 1 ? "1 snippet" : $"{texts} snippets")}",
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
                link.Description = "Put these on WinOrbit's file shelf";
                link.IconLocation = (Environment.ProcessPath ?? exe) + ",0";
                link.Save();
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
            return true;
        }
        catch (Exception ex) { Log.Warn("Send to shortcut: " + ex.Message); return false; }
    }
}
