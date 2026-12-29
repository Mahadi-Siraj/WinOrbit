using System.Collections;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace WinOrbit.Core;

internal sealed class StorageException(string message, Exception? inner = null) : IOException(message, inner);

public static class Json
{
    /// <summary>A text field of an object; null when there is none, it isn't text, or this isn't an object.</summary>
    internal static string? Text(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : null;

    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Only read the selected file. Never copy a failed import or use an adjacent backup.</summary>
    internal static T? Import<T>(string path) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOptions); }
        catch (JsonException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StorageException(Lang.T("Couldn’t read this file. Check its location and permissions."), ex);
        }
    }

    public static T? Read<T>(string path) where T : class => Read<T>(path, out _);

    internal static T? Read<T>(string path, out bool recovered) where T : class => Read<T>(path, out recovered, out _);

    /// <param name="recovered">The file is damaged and its previous save was used: repair the file.</param>
    /// <param name="unread">The file couldn't be opened (another program holds it). It may well be fine and newer than what
    /// is returned here, so call <see cref="KeepUnread"/> before writing over it.</param>
    /// <param name="patient">Wait up to a second for a file that is held, not a fifth of one: for the settings and data
    /// files only, because themes and sets are read one after another before any window shows.</param>
    internal static T? Read<T>(string path, out bool recovered, out bool unread, bool patient = false) where T : class
    {
        recovered = unread = false;
        if (!File.Exists(path))
        {
            // Only settings and data have a previous save. Without the file itself it is the newest there is.
            var kept = FromBackup<T>(path);
            recovered = kept is not null;
            return kept;
        }
        try
        {
            return JsonSerializer.Deserialize<T>(ReadText(path, patient ? 480 : 120), ReadOptions)
                ?? throw new JsonException("Expected a saved object.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not open {Path.GetFileName(path)}: {ex.GetType().Name}");
            unread = true;
            return FromBackup<T>(path);
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not read {Path.GetFileName(path)}: {ex.Message}");
            // Keep the unreadable file so nothing is lost silently.
            try { File.Copy(path, path + ".corrupt", true); }
            catch (Exception copyError) { Log.WarnOnce("Keeping damaged file", copyError); }
            var previous = FromBackup<T>(path);
            recovered = previous is not null;
            return previous;
        }
    }

    /// <summary>Virus scanners, sync and backup tools can hold a file for a moment, so try again, waiting up to about twice <paramref name="longest"/> ms.</summary>
    internal static string ReadText(string path, int longest)
    {
        for (var wait = 30; ; wait *= 2)
        {
            try { return File.ReadAllText(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && wait <= longest) { Thread.Sleep(wait); }
        }
    }

    /// <summary>Copies a file that couldn't be read earlier to <c>.newer-date</c> before it is replaced. False: it still can't be read, so don't replace it.</summary>
    internal static bool KeepUnread(string path)
    {
        try
        {
            if (File.Exists(path)) File.Copy(path, $"{path}.newer-{DateTime.Now:yyyyMMdd-HHmmss-fff}");
            return true;
        }
        catch (Exception ex) { Log.WarnOnce("Keeping " + Path.GetFileName(path), ex); return false; }
    }

    /// <summary>The previous save (<c>.bak</c>, kept by <see cref="Write"/> with keepPrevious), when the file itself is unreadable.</summary>
    private static T? FromBackup<T>(string path) where T : class
    {
        var bak = path + BackupSuffix;
        try
        {
            if (File.Exists(bak) && JsonSerializer.Deserialize<T>(File.ReadAllText(bak), ReadOptions) is { } value)
            {
                Log.Warn($"Used the previous save of {Path.GetFileName(path)} instead");
                return value;
            }
        }
        catch (Exception ex) { Log.Warn($"The previous save of {Path.GetFileName(path)} is unreadable too: {ex.Message}"); }
        return null;
    }

    internal static readonly JsonSerializerOptions ReadOptions = CreateReadOptions();

    private static JsonSerializerOptions CreateReadOptions()
    {
        // RespectNullableAnnotations checks properties but does not check generic collection entries.
        // WinOrbit's persisted lists and dictionaries all require non-null elements/values.
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type =>
        {
            if (!type.Type.IsGenericType) return;
            var definition = type.Type.GetGenericTypeDefinition();
            if (definition != typeof(List<>) && definition != typeof(Dictionary<,>)) return;
            if (type.Type.GetGenericArguments()[^1].IsValueType) return;
            type.OnDeserialized = collection =>
            {
                var entries = collection is IDictionary map ? map.Values : (IEnumerable)collection;
                foreach (var item in entries)
                    if (item is null) throw new JsonException("Missing collection entry.");
            };
        });
        return new(Options) { RespectNullableAnnotations = true, TypeInfoResolver = resolver };
    }

    internal static void WriteRequired<T>(string path, T value)
    {
        if (!Write(path, value))
            throw new StorageException(Lang.F($"Couldn’t save {Path.GetFileName(path)}. Check free space and write access, then try again."));
    }

    internal static void DeleteRequired(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StorageException(Lang.F($"Couldn’t remove {Path.GetFileName(path)}. Check file permissions, then try again."), ex);
        }
    }

    /// <summary>The previous save of an important file sits next to it with this ending.</summary>
    public const string BackupSuffix = ".bak";

    /// <summary>
    /// Atomic write: a crash mid-save can never leave a half-written file. The new content is written to a temporary
    /// file and forced onto the disk (not just into Windows' cache) before it replaces the old one, so a power cut can't
    /// leave an empty file either. With <paramref name="keepPrevious"/> the old file is kept as <c>.bak</c>, which
    /// <see cref="Read"/> falls back to if the file is ever unreadable.
    /// </summary>
    public static bool Write<T>(string path, T value, bool keepPrevious = false)
    {
        string? pending = null;
        try
        {
            var directory = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var tmp = Path.Combine(directory.FullName, Path.GetRandomFileName() + ".tmp");
            using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                pending = tmp;
                JsonSerializer.Serialize(file, value, Options);
                file.Flush(flushToDisk: true);
            }
            if (keepPrevious && File.Exists(path))
            {
                try
                {
                    File.Replace(tmp, path, path + BackupSuffix, ignoreMetadataErrors: true);
                    pending = null;
                    return true;
                }
                catch (IOException ex) { Log.WarnOnce("Keeping the previous save", ex); }   // falls back to a plain swap below
            }
            File.Move(tmp, path, true);
            pending = null;
            return true;
        }
        catch (Exception ex) { Log.Error($"Could not write {Path.GetFileName(path)}", ex); return false; }
        finally
        {
            if (pending is not null)
                try { File.Delete(pending); }
                catch (Exception ex) { Log.WarnOnce("Removing incomplete save", ex); }
        }
    }

    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Options), Options)!;
}
