using System.Windows.Threading;

namespace WinOrbit.Services;

/// <summary>How loud a song was at each place you have heard: what the line under it is drawn from.</summary>
internal sealed class SongRelief
{
    internal const int Places = 120;
    private const int Enough = 60;      // samples in one place; more, on a second listen, would change nothing
    private readonly double[] _sum = new double[Places];
    private readonly int[] _count = new int[Places];

    /// <summary>Goes up with every new place, so a drawing knows when it is out of date.</summary>
    internal int Version { get; private set; }

    /// <param name="at">Where in the song, 0..1.</param>
    /// <param name="level">Windows' output level, 0..1.</param>
    internal void Hear(double at, double level)
    {
        if (!(at >= 0 && at <= 1)) return;
        var i = Math.Min(Places - 1, (int)(at * Places));
        if (_count[i] >= Enough) return;
        _sum[i] += level;
        if (_count[i]++ % 4 == 0) Version++;
    }

    /// <summary>
    /// The height of each place, 0..1, and 0 where nothing was heard yet. Today's songs are loud from start to end, so the
    /// difference between their quietest and loudest place is what counts, unless there is hardly any.
    /// </summary>
    internal double[] Heights()
    {
        var heights = new double[Places];
        double low = double.MaxValue, high = 0;
        for (var i = 0; i < Places; i++)
        {
            if (_count[i] == 0) continue;
            var v = _sum[i] / _count[i];
            low = Math.Min(low, v);
            high = Math.Max(high, v);
        }
        if (high < 0.002) return heights;                // muted in the player, or silence
        var span = Math.Max(high - low, high * 0.45);
        for (var i = 0; i < Places; i++)
            if (_count[i] > 0) heights[i] = Math.Clamp(Math.Pow((_sum[i] / _count[i] - (high - span)) / span, 1.4), 0.05, 1);
        return heights;
    }
}

/// <summary>
/// Listens along, five looks a second at Windows' own output meter, only while a song with a known length plays. The shapes
/// of the last songs stay in memory until WinOrbit closes; nothing is recorded or saved.
/// </summary>
internal sealed class SongReliefs
{
    private const int Kept = 40;
    private readonly DispatcherTimer _look = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly List<(string Key, SongRelief Shape)> _songs = [];

    internal SongReliefs()
    {
        _look.Tick += (_, _) => { if (Current is { } shape) shape.Hear(Hub.Media.Position / Hub.Media.Duration, Hub.Audio.Peak()); };
        Hub.Media.Changed += Update;
        Hub.Power.ScreenChanged += () => _look.Dispatcher.BeginInvoke(Update);
    }

    /// <summary>The shape of the song that plays, or null when there is none to draw.</summary>
    internal SongRelief? Current { get; private set; }

    internal void Update()
    {
        var m = Hub.Media;
        Current = Hub.Settings.Island.SongRelief && m.HasTrack && Key(m.Title, m.Artist, m.Duration) is { } key ? Of(key) : null;
        _look.IsEnabled = Current is not null && m.IsPlaying && !Pace.Dark;   // nobody sees the line grow
    }

    /// <summary>A stream or a clip has no shape worth drawing.</summary>
    internal static string? Key(string title, string artist, TimeSpan length) =>
        title.Length > 0 && length.TotalSeconds is >= 30 and <= 3 * 3600 ? $"{title}\n{artist}\n{length.TotalSeconds:0}" : null;

    internal SongRelief Of(string key)
    {
        var i = _songs.FindIndex(s => s.Key == key);
        var song = i >= 0 ? _songs[i] : (key, new SongRelief());
        if (i == 0) return song.Item2;
        if (i > 0) _songs.RemoveAt(i);
        _songs.Insert(0, song);
        if (_songs.Count > Kept) _songs.RemoveAt(Kept);
        return song.Item2;
    }
}
