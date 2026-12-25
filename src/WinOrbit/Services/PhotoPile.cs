using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using WinOrbit.Island;

namespace WinOrbit.Services;

/// <summary>Which pictures the photo pile holds and in what order. Pictures are only read, never copied, changed or sent.</summary>
internal static partial class PhotoPile
{
    /// <summary>More than anyone looks through on a desktop; a whole disk chosen by mistake stops here.</summary>
    internal const int Most = 5000;

    // Files that are only in the cloud: opening one would download it.
    private const FileAttributes InTheCloud = FileAttributes.Offline | (FileAttributes)0x400000 | (FileAttributes)0x40000;

    /// <summary>The pictures of a folder and the folders in it, or null when it isn't there. Slow: not on the UI thread.</summary>
    internal static List<(string Path, DateTime Written)>? In(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        var found = new List<(string, DateTime)>();
        var how = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        try
        {
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", how))
            {
                if (!MusicBackdrop.IsPicture(f.Name) || (f.Attributes & InTheCloud) != 0) continue;
                found.Add((f.FullName, f.LastWriteTime));
                if (found.Count == Most) break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // pulled out half-way: what was read is shown
        return found;
    }

    [GeneratedRegex(@"(?<!\d)((?:19|20)\d\d)[-_.]?([01]\d)[-_.]?([0-3]\d)(?!\d)")]
    private static partial Regex DateInName();

    /// <summary>The day in a name like IMG_20240612_101500.jpg or 2024-06-12.png, or null.</summary>
    internal static DateTime? DayInName(string path)
    {
        var m = DateInName().Match(Path.GetFileNameWithoutExtension(path));
        return m.Success && DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    /// <summary>When the picture was taken: as the camera wrote it, else from its name. Null when neither says.</summary>
    internal static DateTime? Taken(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var meta = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].Metadata as BitmapMetadata;
            if (meta?.DateTaken is { Length: > 0 } text && DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out var d) && d.Year > 1900) return d;
        }
        catch { }   // no such tag in this format, or not a picture after all: its name may still say
        return DayInName(path);
    }

    /// <summary>Whole years since this very day, or 0. A 29 February is remembered on the 28th when there is no 29th.</summary>
    internal static int YearsAgoToday(DateTime? taken, DateTime today)
    {
        if (taken is not { } t || t.Year >= today.Year) return 0;
        var day = t is { Month: 2, Day: 29 } && !DateTime.IsLeapYear(today.Year) ? 28 : t.Day;
        return t.Month == today.Month && day == today.Day ? today.Year - t.Year : 0;
    }

    /// <summary>What is written under a picture.</summary>
    internal static string Caption(DateTime? taken, DateTime today) => taken is not { } t ? "" :
        YearsAgoToday(t, today) switch
        {
            0 => t.ToString("MMMM yyyy", CultureInfo.CurrentCulture),
            1 => Lang.T("A year ago today"),
            var n => Lang.F($"{n} years ago today")
        };

    /// <summary>The day's order: what was taken on this day in earlier years, then the rest shuffled, another way each day.</summary>
    internal static List<string> Order(IEnumerable<string> pictures, Func<string, bool> onThisDay, int day) =>
        [.. pictures.OrderByDescending(onThisDay).ThenBy(p => Mix(p, day)).ThenBy(p => p, StringComparer.OrdinalIgnoreCase)];

    /// <summary>A number that is always the same for the same picture and day.</summary>
    internal static uint Mix(string text, int salt)
    {
        var h = 2166136261u ^ (uint)salt * 0x9E3779B1u;
        foreach (var c in text) h = (h ^ char.ToLowerInvariant(c)) * 16777619u;
        h ^= h >> 15; h *= 0x85EBCA6B; h ^= h >> 13;
        return h;
    }

    /// <summary>The stretch of time <paramref name="now"/> is in: a new picture comes when this changes. "" when only a click changes it.</summary>
    internal static string Stretch(DateTime now, string every) => every switch
    {
        "never" => "",
        "day" => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => now.ToString("yyyy-MM-dd HH", CultureInfo.InvariantCulture)
    };

    /// <summary>Where the pile goes next: one on in a new stretch, back to the start when a new day has shuffled it.</summary>
    internal static int Turn(string seen, int at, string stretch, bool shuffled) =>
        stretch.Length == 0 || seen == stretch ? at
        : seen.Length == 0 ? 0
        : shuffled && (seen.Length < 10 || !stretch.StartsWith(seen[..10], StringComparison.Ordinal)) ? 0
        : at + 1;

    /// <summary>The size of a picture whose print, border and all, fits in the room even when it lies at an angle.</summary>
    internal static Size Fit(Size room, double aspect, double border, double foot, double degrees)
    {
        aspect = Math.Clamp(aspect, 0.62, 1.8);   // a panorama is cropped, or it would be a ribbon
        double s = Math.Sin(degrees * Math.PI / 180), c = Math.Cos(degrees * Math.PI / 180);
        // The turned print is (w·c + h·s) by (w·s + h·c), with w = aspect·y + 2·border and h = y + border + foot.
        double bw = 2 * border, bh = border + foot;
        var byWidth = (room.Width - bw * c - bh * s) / (aspect * c + s);
        var byHeight = (room.Height - bw * s - bh * c) / (aspect * s + c);
        var y = Math.Max(8, Math.Min(byWidth, byHeight));
        return new Size(y * aspect, y);
    }
}
