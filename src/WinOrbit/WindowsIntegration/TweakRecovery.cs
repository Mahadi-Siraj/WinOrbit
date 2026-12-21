using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinOrbit.Core;

namespace WinOrbit.WindowsIntegration;

// The first four fields match the original windows-settings-backup.json format.
internal sealed class TweakBackup
{
    public DateTime Taken { get; set; }
    [JsonRequired] public Dictionary<string, int> Values { get; set; } = new();
    public string? AccentColor { get; set; }
    public string? Wallpaper { get; set; }
    public Dictionary<string, string> Failures { get; set; } = new();
    [JsonIgnore] public int Count => Values.Count + (AccentColor is null ? 0 : 1) + (Wallpaper is null ? 0 : 1);
}

internal sealed record RestoreResult(int Restored, IReadOnlyList<string> Problems)
{
    public string Summary => $"{Restored} setting(s) restored." +
        (Problems.Count == 0 ? "" : "\n\nStill pending. Try Revert all again.\n" + string.Join("\n", Problems));
}

/// <summary>One recovery file per installation. Only a missing file means there are no originals.</summary>
internal sealed class TweakRecovery(string path)
{
    public TweakBackup Load()
    {
        try
        {
            using var file = File.OpenRead(path);
            var b = JsonSerializer.Deserialize<TweakBackup>(file, Json.Options);
            if (b?.Values is null || b.Failures is null) throw new JsonException();
            return b;
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        catch (JsonException ex) { throw new InvalidDataException("The Windows backup is damaged. It was left untouched.", ex); }
    }

    // The uninstaller can run --revert-tweaks in another process. Never interleave read/modify/write cycles.
    private FileStream Acquire()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    public void Change(IEnumerable<Tweak> settings, Action apply, Func<string>? accent = null, Func<string>? wallpaper = null)
    {
        using var guard = Acquire();
        var b = Load();
        if (b.Count == 0) b.Taken = DateTime.Now;
        foreach (var t in settings)
            if (!b.Values.ContainsKey(t.Id)) b.Values[t.Id] = t.Read();
        b.AccentColor ??= accent?.Invoke();
        b.Wallpaper ??= wallpaper?.Invoke();
        if (!Json.Write(path, b))
            throw new IOException("Couldn’t save the Windows backup. Nothing was changed. Check folder permissions and free space.");
        apply();
    }

    public RestoreResult Restore(IReadOnlyList<Tweak> settings, Action<string> setAccent, Func<string, bool> setWallpaper)
    {
        using var guard = Acquire();
        var b = Load();
        if (b.Count == 0) return new(0, []);
        // Keep the original snapshot intact if a later checkpoint fails.
        File.Copy(path, path + $".before-revert-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}");
        var restored = 0;
        var problems = new List<string>();
        void Attempt(string id, string label, Action write, Action resolve)
        {
            try
            {
                write();
                resolve();
                b.Failures.Remove(id);
                restored++;
            }
            catch (Exception ex)
            {
                Log.Error($"Revert {id}", ex);
                b.Failures[id] = ex.Message;
                problems.Add($"{label} — {ex.Message}");
            }

            // Stop on a checkpoint error. Never discard the last readable recovery file.
            if (b.Count == 0) File.Delete(path);
            else if (!Json.Write(path, b))
                throw new IOException("Couldn’t record restore progress. Some settings may already be restored. The previous backup is still available.");
        }

        foreach (var (id, value) in b.Values.ToArray())
        {
            var t = settings.FirstOrDefault(x => x.Id == id);
            Attempt(id, t?.Name ?? id, () =>
            {
                if (t is null) throw new InvalidOperationException("Unknown setting in this version.");
                t.Write(value);
            }, () => b.Values.Remove(id));
        }
        if (b.AccentColor is { } accent)
            Attempt("accent", "Accent colour", () => setAccent(accent), () => b.AccentColor = null);
        if (b.Wallpaper is { } wp)
            Attempt("wallpaper", "Wallpaper", () =>
            {
                if (!File.Exists(wp)) throw new FileNotFoundException("Original wallpaper unavailable.");
                if (!setWallpaper(wp)) throw new IOException("Windows could not set the wallpaper.");
            }, () => b.Wallpaper = null);

        return new(restored, problems);
    }
}
