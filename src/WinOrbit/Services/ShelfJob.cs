using System.IO;
using System.IO.Compression;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>What the island can do with files dropped on it, besides keeping them.</summary>
public enum ShelfAction { Zip, Smaller, Text }

public enum ShelfEnd { Done, NotSmaller, Cancelled, Failed, Busy }

/// <summary>What came of it. The sizes cover only what a file was made from; <paramref name="Already"/> pictures were small enough, <paramref name="Unread"/> could not be read.</summary>
public sealed record ShelfMade(ShelfEnd End, IReadOnlyList<string> Files, long Before = 0, long After = 0, int Already = 0, int Unread = 0);

/// <summary>The one zip or set of smaller copies being made.</summary>
public sealed class ShelfJob(ShelfAction what, IReadOnlyList<string> sources)
{
    private readonly CancellationTokenSource _stop = new();
    public ShelfAction What => what;
    public IReadOnlyList<string> Sources => sources;
    /// <summary>0 to 1.</summary>
    public double Done { get; internal set; }
    internal CancellationToken Stop => _stop.Token;
    public bool Cancelled => _stop.IsCancellationRequested;
    public void Cancel() => _stop.Cancel();
}

/// <summary>
/// Making something from files: a zip, or smaller copies of pictures. It happens off the UI thread in a folder of its
/// own ("making"), and only a finished file moves to where the shelf keeps such files. So cancelling, a failure or a
/// crash never leaves half a file, and the originals are only ever read.
/// </summary>
public sealed partial class FileShelf
{
    private string MakingFolder => System.IO.Path.Combine(Folder, "making");

    /// <summary>What is being made now; one thing at a time.</summary>
    public ShelfJob? Job { get; private set; }
    /// <summary>Something started, got further (at most once per percent) or ended.</summary>
    public event Action? JobChanged;

    /// <summary>Zips the files into one archive, or makes a smaller copy of each picture, and puts the result on the shelf.</summary>
    public async Task<ShelfMade> MakeAsync(ShelfAction what, IReadOnlyList<string> sources)
    {
        if (Job is not null) return new(ShelfEnd.Busy, []);
        var job = Job = new ShelfJob(what, sources);
        JobChanged?.Invoke();
        var progress = new Progress<double>(done =>
        {
            if (Job != job || done <= job.Done) return;
            job.Done = done;
            JobChanged?.Invoke();
        });
        var making = MakingFolder;
        try
        {
            var made = await Task.Run(() =>
            {
                Directory.CreateDirectory(making);
                return what == ShelfAction.Zip ? Pack(sources, making, progress, job.Stop) : Shrink(sources, making, progress, job.Stop);
            });
            job.Stop.ThrowIfCancellationRequested();
            var home = what == ShelfAction.Zip ? Folder : ConvertedFolder;
            Directory.CreateDirectory(home);
            var files = new List<string>();
            foreach (var f in made.Files)
            {
                var to = UniqueFile(home, System.IO.Path.GetFileName(f), File.Exists);
                File.Move(f, to);
                files.Add(to);
            }
            Job = null;
            AddPaths(files);   // at once: anything in these folders that isn't on the shelf is tidied away
            return made with { Files = files };
        }
        catch (OperationCanceledException) { return new(ShelfEnd.Cancelled, []); }
        catch (Exception ex) { Log.Warn($"Shelf {what}: {Log.Kind(ex)}"); return new(ShelfEnd.Failed, []); }
        finally
        {
            Job = null;
            ClearMaking();
            JobChanged?.Invoke();
        }
    }

    /// <summary>Packs files and whole folders into one archive in <paramref name="dir"/>. Missing ones are left out, and counted as unread.</summary>
    internal static ShelfMade Pack(IReadOnlyList<string> sources, string dir, IProgress<double>? progress, CancellationToken stop)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<(string? File, string Name)>();
        long before = 0;
        var missing = 0;
        foreach (var src in sources.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(src)) { Add(src, UniqueEntry(System.IO.Path.GetFileName(src), used)); continue; }
            if (!Directory.Exists(src)) { missing++; continue; }
            var root = UniqueEntry(System.IO.Path.GetFileName(src.TrimEnd('\\', '/')), used);
            var folders = new Stack<(string Path, string Name)>([(src, root + "/")]);
            while (folders.TryPop(out var folder))
            {
                List<FileSystemInfo> inside;
                try { inside = [.. new DirectoryInfo(folder.Path).EnumerateFileSystemInfos()]; }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { missing++; continue; }   // Windows keeps some folders shut
                if (inside.Count == 0) entries.Add((null, folder.Name));
                foreach (var item in inside)
                {
                    stop.ThrowIfCancellationRequested();
                    if (item is FileInfo file) { Add(file.FullName, folder.Name + file.Name); continue; }
                    // A link to a folder leads outside the one that was dropped, or round in circles. OneDrive's folders are
                    // marked like links too, but have no target.
                    if (item.LinkTarget is null && !item.FullName.Equals(dir, StringComparison.OrdinalIgnoreCase)) folders.Push((item.FullName, folder.Name + item.Name + "/"));
                }
            }
        }
        if (entries.Count == 0) throw new FileNotFoundException("nothing there to pack");

        var zip = System.IO.Path.Combine(dir, ZipName(DateTime.Now));
        var buffer = new byte[1 << 17];
        long read = 0;
        var told = 0;
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var (file, name) in entries)
            {
                stop.ThrowIfCancellationRequested();
                var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                if (file is null) continue;
                using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);   // also while it is open in another program
                if (File.GetLastWriteTime(file) is { Year: >= 1980 and <= 2107 } at) entry.LastWriteTime = at;   // what a zip can hold
                using var to = entry.Open();
                for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;)
                {
                    stop.ThrowIfCancellationRequested();
                    to.Write(buffer, 0, n);
                    read += n;
                    var percent = (int)Math.Min(100, read * 100 / Math.Max(1, before));
                    if (percent > told) progress?.Report((told = percent) / 100.0);
                }
            }
        return new(ShelfEnd.Done, [zip], before, new FileInfo(zip).Length, Unread: missing);

        void Add(string file, string name)
        {
            entries.Add((file, name));
            before += new FileInfo(file).Length;
        }
    }

    /// <summary>A smaller copy of each picture in <paramref name="dir"/>; one that would not be smaller is thrown away again.</summary>
    internal static ShelfMade Shrink(IReadOnlyList<string> sources, string dir, IProgress<double>? progress, CancellationToken stop)
    {
        var made = new List<string>();
        long before = 0, after = 0;
        int already = 0, unread = 0, seen = 0;
        foreach (var src in sources)
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                var copy = ConvertImage(src, dir, ShelfConvert.Smaller);
                long was = new FileInfo(src).Length, now = new FileInfo(copy).Length;
                if (now >= was) { File.Delete(copy); already++; }
                else { made.Add(copy); before += was; after += now; }
            }
            catch (Exception ex) { Log.Warn("Shelf smaller copy: " + Log.Kind(ex)); unread++; }
            progress?.Report((double)++seen / sources.Count);
        }
        return new(made.Count > 0 ? ShelfEnd.Done : already > 0 ? ShelfEnd.NotSmaller : ShelfEnd.Failed, made, before, after, already, unread);
    }
}
