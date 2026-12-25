using System.IO;
using System.Text;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>
/// Lyrics files (.lrc) the user added for a song. They win over the ones found online and work with the internet off.
/// Kept in the data folder's "lyrics" folder under a code made from the song's name (<see cref="MusicModeSettings.SongKey"/>).
/// </summary>
internal sealed class OwnLyrics(string folder)
{
    internal const int MostBytes = 1024 * 1024;
    private string? _key;
    private Task<List<LyricLine>?>? _words;

    private string FileFor(string key) => Path.Combine(folder, key + ".lrc");

    /// <summary>The song's own lyrics: the same task until they change, or null when it has none.</summary>
    internal Task<List<LyricLine>?>? For(string title, string artist)
    {
        var key = MusicModeSettings.SongKey(title, artist);
        if (key == _key) return _words;
        Task<List<LyricLine>?>? words = null;
        try
        {
            if (File.Exists(FileFor(key)) && LyricsService.Parse(File.ReadAllText(FileFor(key))) is { } lines) words = Task.FromResult<List<LyricLine>?>(lines);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It is there, so the song is still not looked up online. Not remembered: the next look tries again.
            Log.WarnOnce("Lyrics file", ex);
            _key = null;
            return LyricsService.Nothing;
        }
        _key = key;
        return _words = words;
    }

    /// <summary>Copies a lyrics file in for a song. Returns what is wrong with it, or null when it was added.</summary>
    internal string? Add(string title, string artist, string source)
    {
        try
        {
            if (new FileInfo(source).Length > MostBytes) return Lang.T("That file is too big to be lyrics.");
            if (Decode(File.ReadAllBytes(source), CodePagesEncodingProvider.Instance.GetEncoding(0) ?? Encoding.Latin1) is not { } text)
                return Lang.T("That file uses an older text format. Open it in the app it came from, save it as UTF-8 and add it again.");
            if (LyricsService.Parse(text) is not { } lines || LyricTiming.Build(lines, 0).Count == 0) return Lang.T("That file has no timed lyrics. It needs lines like [00:12.50] words.");
            Directory.CreateDirectory(folder);
            var target = FileFor(MusicModeSettings.SongKey(title, artist));
            File.WriteAllText(target + ".tmp", text);
            File.Move(target + ".tmp", target, true);
            _key = null;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("Couldn't add a lyrics file: " + ex.GetType().Name);
            return Lang.T("The file couldn't be read or saved.");
        }
    }

    /// <summary>
    /// The text of a lyrics file. Older files are not UTF-8 but in the PC's own <paramref name="old"/> encoding; null when it
    /// is clearly another language's, whose letters would come out wrong.
    /// </summary>
    internal static string? Decode(byte[] file, Encoding old)
    {
        try
        {
            using var reader = new StreamReader(new MemoryStream(file), new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException) { }
        // Western text has an accent here and there. Mostly high bytes, or high bytes side by side, are Chinese, Korean, Cyrillic and so on.
        if (old.CodePage is 28591 or 1250 or 1252 or 1254 or 1257)
        {
            int letters = 0, high = 0, together = 0;
            for (var i = 0; i < file.Length; i++)
            {
                if (char.IsAsciiLetter((char)file[i])) letters++;
                if (file[i] < 0x80) continue;
                high++;
                if (i > 0 && file[i - 1] >= 0x80 || i + 1 < file.Length && file[i + 1] >= 0x80) together++;
            }
            if (high > letters / 2 || together >= 6 && together > high / 2) return null;
        }
        return old.GetString(file);
    }

    /// <summary>Whether this is what one of these files is called: a song's code and ".lrc".</summary>
    internal static bool IsName(string file) => file.Length == 24 && file.EndsWith(".lrc", StringComparison.OrdinalIgnoreCase) && file[..20].All(char.IsAsciiHexDigit);

    /// <summary>The files may have changed (a backup was restored): read them again.</summary>
    internal void Forget() => _key = null;

    internal bool Remove(string title, string artist)
    {
        try { File.Delete(FileFor(MusicModeSettings.SongKey(title, artist))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn("Couldn't remove a lyrics file: " + ex.GetType().Name); return false; }
        _key = null;
        return true;
    }
}
