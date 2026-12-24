using System.Windows.Threading;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>The loudness of one output, held on to so it goes back to the same one even if another becomes the default.</summary>
internal interface ISoundLevel
{
    /// <summary>0..1, or null when the output is gone.</summary>
    double? Level { get; set; }
}

/// <summary>
/// Music to fall asleep to: after a while, or at the end of the song, the sound fades away, whatever plays is paused
/// and the volume goes back to where it was, for the morning. Turning the volume up during the fade means you are still
/// awake, and ends the timer. Call on the UI thread.
/// </summary>
public sealed class SleepTimer
{
    internal static readonly TimeSpan Fade = TimeSpan.FromSeconds(60), SongFade = TimeSpan.FromSeconds(12);
    /// <summary>Paused this close to the end of the song, before the player goes on to the next one.</summary>
    private static readonly TimeSpan SongEnd = TimeSpan.FromSeconds(0.8);

    private readonly IPlayer _player;
    private readonly Func<Task<bool>> _pause;
    private readonly Func<ISoundLevel?> _output;
    private readonly Func<DateTime> _now;
    private readonly Action<double?> _remember;
    private readonly DispatcherTimer _timer = new();
    private DateTime? _end;
    private TimeSpan _fade;
    private string? _song;
    private ISoundLevel? _sound;
    private double _from, _set;
    private bool _stopping;

    /// <param name="pause">Pauses everything that plays; false when something still does.</param>
    /// <param name="remember">Keeps the volume from before the fade on disk, or null when it is back.</param>
    internal SleepTimer(IPlayer player, Func<Task<bool>> pause, Func<ISoundLevel?> output, Action<double?> remember, Func<DateTime>? now = null)
    {
        (_player, _pause, _output, _remember, _now) = (player, pause, output, remember, now ?? (() => DateTime.UtcNow));
        _timer.Tick += (_, _) => Look();
    }

    public bool Active => _end is not null || AfterSong;
    public bool AfterSong => _song is not null;
    /// <summary>The length that was asked for, or null (at the end of the song, or off).</summary>
    public TimeSpan? Length { get; private set; }
    /// <summary>How far the sound and the lights are down: 0 is as always, 1 is asleep. Stays at 1 until someone is awake again.</summary>
    public double Down { get; private set; }

    /// <summary>Something above changed, on the UI thread.</summary>
    public event Action? Changed;
    /// <summary>The sound begins to fade.</summary>
    internal event Action? Fading;
    /// <summary>Everything is paused, or (false) something refused, and stays turned down.</summary>
    internal event Action<bool>? Slept;

    /// <summary>How long until the music stops, or null when that isn't known (a song without a length, or a paused one).</summary>
    public TimeSpan? Left
    {
        get
        {
            if (_end is { } end) return Positive(end - _now());
            if (_song is null) return null;
            if (_player.Title != _song) return TimeSpan.Zero;
            if (!_player.IsPlaying || _player.Duration <= TimeSpan.Zero) return null;
            return Positive((_player.Duration - _player.Position - SongEnd) / Math.Max(0.1, _player.Rate));
        }
    }

    private static TimeSpan Positive(TimeSpan t) => t > TimeSpan.Zero ? t : TimeSpan.Zero;

    public void Start(TimeSpan length)
    {
        Clear();
        (_end, Length, _fade) = (_now() + length, length, length / 2 < Fade ? length / 2 : Fade);
        Begin();
    }

    /// <summary>False when nothing plays, so there is no song to wait for.</summary>
    public bool StartAfterSong()
    {
        if (!_player.HasTrack || !_player.IsPlaying) return false;
        Clear();
        (_song, _fade) = (_player.Title, SongFade);
        Begin();
        return true;
    }

    private void Begin()
    {
        if (_player is MediaService m) m.Changed += Look;
        Look();
    }

    /// <summary>Off, with the sound as it was before.</summary>
    public void Cancel()
    {
        if (!Active && Down == 0) return;
        Clear();
        Changed?.Invoke();
    }

    /// <summary>Someone is here again after the music stopped: the lights come back.</summary>
    internal void Wake() { if (!Active && !_stopping && Down > 0) Cancel(); }

    private void Clear()
    {
        Restore();
        End();
        Down = 0;
    }

    private void End()
    {
        _timer.Stop();
        if (_player is MediaService m) m.Changed -= Look;
        (_end, _song, Length) = (null, null, null);
    }

    private void Restore()
    {
        if (_sound is not { } sound) return;
        _sound = null;
        sound.Level = _from;
        _remember(null);
    }

    internal void Look()
    {
        if (!Active) return;
        var left = Left;
        if (left == TimeSpan.Zero) { _ = SleepAsync(); return; }
        var down = left is { } l && l < _fade && _player.IsPlaying ? 1 - l / _fade : 0;
        if (down > 0 && !Quieter(down)) return;
        if (down == 0) Restore();   // paused, or gone back in the song
        Down = down;
        _timer.Interval = left is null ? TimeSpan.FromSeconds(30) : down > 0 ? TimeSpan.FromMilliseconds(200)
            : TimeSpan.FromSeconds(Math.Clamp((left.Value - _fade).TotalSeconds, 0.05, 30));
        _timer.Start();
        Changed?.Invoke();
    }

    /// <summary>One step of the fade. False when the volume was turned up meanwhile, which ends the timer.</summary>
    private bool Quieter(double down)
    {
        if (_sound is null)
        {
            if (_output() is not { Level: > 0 and var level } sound) return true;   // nothing to turn down
            (_sound, _from, _set) = (sound, level, level);
            _remember(_from);
            Fading?.Invoke();
        }
        if (_sound.Level is not { } heard) return true;
        if (heard > _set + 0.015) { Cancel(); return false; }
        if (heard < _set - 0.015 && Down < 0.98) _from = Math.Min(_from, heard / (1 - Down));   // turned down by hand: that much less in the morning too
        _sound.Level = _from * (1 - down);
        _set = _sound.Level ?? 0;   // outputs round to their own steps
        return true;
    }

    private async Task SleepAsync()
    {
        End();
        Down = 1;
        _stopping = true;
        Changed?.Invoke();
        bool quiet;
        try { quiet = !_player.IsPlaying && _sound is null || await _pause(); }
        finally { _stopping = false; }
        // A new timer may have been set, or this one's sound given back, while the players were stopping.
        if (Active) return;
        if (quiet) Restore();
        else if (_sound is not null) { _sound = null; _remember(null); }   // it plays on: better silent than back at full volume in the night
        Slept?.Invoke(quiet);
    }
}
