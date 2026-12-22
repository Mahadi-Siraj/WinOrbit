using System.IO;
using System.Text.Json;
using WinOrbit.Core;

namespace WinOrbit.WindowsIntegration;

/// <summary>Owns the original Windows values across UI, quick actions and command-line recovery.
/// Only the small recovery record is persisted. The callbacks can be exercised without touching Windows.</summary>
internal sealed class WindowsRecovery(string path)
{
    internal readonly record struct Result(int Restored, int Pending);

    // The command-line recovery mode runs before the normal single-instance check.
    private FileStream Acquire()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    internal Tweaks.Backup Read()
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var backup = JsonSerializer.Deserialize<Tweaks.Backup>(file, Json.Options);
            if (backup?.Values is null) throw new JsonException();
            return backup;
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The Windows settings backup is damaged. Keep the original file and check the backups folder before making changes.", ex);
        }
    }

    // Snapshot the entire batch before the first system call. Never replace a saved original on a later edit.
    internal void Apply(IReadOnlyList<(Tweak Setting, int Value)> changes,
        Func<string>? readAccent = null, Action? writeAccent = null)
    {
        using var lease = Acquire();
        var backup = Read();
        var before = backup.Count;
        foreach (var (setting, value) in changes)
        {
            if ((uint)value >= (uint)setting.Options.Length) throw new ArgumentOutOfRangeException(nameof(changes));
            if (backup.Values.ContainsKey(setting.Id)) continue;
            var original = setting.Read();
            if ((uint)original >= (uint)setting.Options.Length)
                throw new InvalidDataException("The original Windows value is outside the supported range.");
            backup.Values.Add(setting.Id, original);
        }
        if (readAccent is not null) backup.AccentColor ??= readAccent();
        if (backup.Count != before) Save(backup);
        foreach (var (setting, value) in changes) setting.Write(value);
        writeAccent?.Invoke();
    }

    internal void ApplyWallpaper(Func<string> readOriginal, Action apply)
    {
        using var lease = Acquire();
        var backup = Read();
        if (backup.Wallpaper is null)
        {
            backup.Wallpaper = readOriginal();
            Save(backup);
        }
        apply();
    }

    private void Save(Tweaks.Backup backup)
    {
        if (backup.Taken == default) backup.Taken = DateTime.Now;
        if (!Json.Write(path, backup))
            throw new IOException("Couldn’t save the Windows recovery file. Check free space and write access to the backups folder.");
    }

    internal Result Restore(IReadOnlyList<Tweak> settings, Action<string> accent, Func<string, bool> wallpaper)
    {
        using var lease = Acquire();
        var pending = Read();
        int count = pending.Count;
        if (count == 0) return default;
        foreach (var (id, value) in pending.Values.ToArray())
        {
            var setting = settings.FirstOrDefault(t => t.Id == id);
            if (setting is null || (uint)value >= (uint)setting.Options.Length) continue;
            try { setting.Write(value); pending.Values.Remove(id); }
            catch (Exception ex) { Log.WarnOnce("Restoring " + setting.Id, ex); }
        }
        if (pending.AccentColor is { } colour)
        {
            try { accent(colour); pending.AccentColor = null; }
            catch (Exception ex) { Log.WarnOnce("Restoring accent", ex); }
        }
        if (pending.Wallpaper is { } image)
        {
            try { if (wallpaper(image)) pending.Wallpaper = null; }
            catch (Exception ex) { Log.WarnOnce("Restoring wallpaper", ex); }
        }

        if (pending.Count == 0)
            File.Move(path, path + $".restored-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}");
        else if (pending.Count < count)
            Save(pending);
        return new(count - pending.Count, pending.Count);
    }
}
