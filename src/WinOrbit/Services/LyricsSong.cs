using Recording = WinOrbit.Services.LyricsService.Recording;

namespace WinOrbit.Services;

/// <summary>
/// Decides when lyrics are looked up, so that one song means one lookup however its player reports it. Players publish a
/// new song in pieces (the old length first, the album late), and a live stream's length grows every second. A song is
/// its title and artist: the first lookup waits a moment for the rest to settle, and only a clearly different length
/// that then stays put (a live version after the studio one), or one first reported late, is looked up again. Pure; <see cref="LyricsService"/> keeps the clock.
/// </summary>
/// <param name="Heard">What the player said last.</param>
/// <param name="Began">When this song was first heard of.</param>
/// <param name="Moved">When the length last jumped.</param>
/// <param name="Length">The length the words belong to, following small steps (0 = not known yet).</param>
/// <param name="Other">A clearly different length that may be another recording, once it stays put.</param>
/// <param name="Rises">How often in a row the length has grown: twice or more is a stream, not another recording.</param>
/// <param name="Lookups">Lookups made for this song so far.</param>
internal sealed record LyricsSong(Recording Heard, TimeSpan Began, TimeSpan Moved, long Length, long? Other = null, int Rises = 0, int Lookups = 0)
{
    /// <summary>The first lookup waits this long after the song, or its length, last changed…</summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(800);
    /// <summary>…but never longer than this.</summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromSeconds(3);
    /// <summary>How long a clearly different length must stay put before it counts as another recording.</summary>
    internal static readonly TimeSpan SettleOther = TimeSpan.FromSeconds(8);
    /// <summary>A length that keeps growing is a live stream, or two adverts and then the song, which stands still in the end.</summary>
    internal static readonly TimeSpan SettleGrown = TimeSpan.FromSeconds(20);
    /// <summary>Seconds. Lyrics are matched to a length within 4 s (<see cref="LyricsService.Best"/>), so less is no difference.</summary>
    internal const int Small = 4;
    internal const int MostLookups = 3;

    internal static bool Same(Recording? a, Recording? b) => a?.Title == b?.Title && a?.Artist == b?.Artist;

    /// <summary>The song after the player reported <paramref name="heard"/> (a new one when the title or artist differ).</summary>
    internal static LyricsSong Hear(LyricsSong? song, Recording heard, TimeSpan now)
    {
        if (song is null || !Same(song.Heard, heard)) return new(heard, now, now, heard.Seconds);
        var last = song.Heard.Seconds;
        // Details that go missing for a moment are not news.
        heard = heard with { Seconds = heard.Seconds > 0 ? heard.Seconds : last, Album = heard.Album.Length > 0 ? heard.Album : song.Heard.Album };
        var next = heard.Seconds;
        var rises = next > last && last > 0 ? song.Rises + 1 : next < last ? 0 : song.Rises;
        // Words found without a length may be another version's, so a length that turns up later is worth a second look.
        var late = song.Length <= 0 && song.Lookups > 0 && next > 0;
        if (!late && (song.Length <= 0 || Math.Abs(next - song.Length) <= Small))
            return song with { Heard = heard, Length = next, Other = null, Rises = rises };
        // Before the first lookup a jump is the player correcting the last song's length.
        if (song.Lookups == 0) return song with { Heard = heard, Length = next, Moved = now, Rises = 0 };
        return song.Other is { } other && Math.Abs(next - other) <= 1
            ? song with { Heard = heard, Rises = rises }
            : song with { Heard = heard, Other = next, Moved = now, Rises = rises };
    }

    /// <summary>When the next lookup should be made, or null when there is nothing to look up.</summary>
    internal TimeSpan? Due =>
        Lookups == 0 ? (Moved + Settle < Began + Longest ? Moved + Settle : Began + Longest)
        : Other is null || Lookups >= MostLookups ? null
        : Moved + (Length <= 0 ? Settle : Rises >= 2 ? SettleGrown : SettleOther);

    internal LyricsSong LookedUp() => this with { Lookups = Lookups + 1, Length = Heard.Seconds, Other = null };
}
