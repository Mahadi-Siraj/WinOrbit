using System.Windows.Threading;

namespace WinOrbit.Services;

/// <summary>The loudness of one output, held on to so it goes back to the same one even if another becomes the default.</summary>
internal interface ISoundLevel
{
    string? Id { get; }
    /// <summary>0..1, or null when the output is gone.</summary>
    double? Level { get; }
    /// <summary>False when the output is gone.</summary>
    bool Set(double level);
}

/// <summary>How loud an output was before the fade. Kept on disk until it is back.</summary>
public sealed record SoundBefore(string? Output, double Level);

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
    /// <summary>Between two songs, or while a page loads the next one, players stop for a moment. That isn't a pause.</summary>
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(5);

    private readonly IPlayer _player;
    private readonly Func<Task<bool>> _pause;
    private readonly Func<bool> _anyPlaying;
    private readonly Func<string?, ISoundLevel?> _output;
    private readonly Func<DateTime> _now;
    private readonly Action<SoundBefore?> _remember;
    private readonly DispatcherTimer _timer = new();
    private DateTime? _end;
    private TimeSpan _fade;
    private string? _song, _songFrom;
    private DateTime? _songEnds, _songGone, _quietSince;
    private SoundBefore? _owed;
    private ISoundLevel? _sound;
    private double _from, _set;
    private bool _stopping;

    /// <param name="pause">Pauses everything that plays; false when something still does.</param>
    /// <param name="anyPlaying">Whether any app plays, not only the one on show.</param>
    /// <param name="output">The output with this id, or the default one for null.</param>
    /// <param name="remember">Keeps the volume from before the fade on disk, or null when it is back.</param>
    /// <param name="owed">What was kept when WinOrbit last stopped in the middle of a fade.</param>
    internal SleepTimer(IPlayer player, Func<Task<bool>> pause, Func<bool> anyPlaying, Func<string?, ISoundLevel?> output, Action<SoundBefore?> remember, SoundBefore? owed = null, Func<DateTime>? now = null)
    {
        (_player, _pause, _anyPlaying, _output, _remember, _owed, _now) = (player, pause, anyPlaying, output, remember, owed, now ?? (() => DateTime.UtcNow));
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
            if (!OnSong)
            {
                if (_player.Title.Length > 0 && _player.Source == _songFrom) return TimeSpan.Zero;   // the next one
                // Another app took over the display, or the player shows nothing for a moment: the song goes on behind it.
                if (_songEnds is { } ends) return Positive(ends - _now());
                return _songGone is { } gone && _now() - gone > Gap ? TimeSpan.Zero : null;
            }
            if (!_player.IsPlaying || _player.Duration <= TimeSpan.Zero) return null;
            return Positive((_player.Duration - _player.Position - SongEnd) / Math.Max(0.1, _player.Rate));
        }
    }

    private bool OnSong => _player.Title == _song && _player.Source == _songFrom;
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
        (_song, _songFrom, _fade) = (_player.Title, _player.Source, SongFade);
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

    private DateTime _sleptAt;

    /// <summary>Wakes when someone used the PC after the music stopped: the lights stay down for that night, not for the next day too.</summary>
    /// <param name="idle">How long nobody has touched the PC.</param>
    internal void WakeIfUsed(TimeSpan idle) { if (_sound is null && Down >= 1 && idle < _now() - _sleptAt) Wake(); }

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
        (_end, _song, _songFrom, Length) = (null, null, null, null);
        (_songEnds, _songGone, _quietSince) = (null, null, null);
    }

    private void Restore()
    {
        if (_sound is not { } sound) return;
        _sound = null;
        if (!sound.Set(_from)) _owed = new(sound.Id, _from);   // headphones that went out: when they are back
        _remember(_owed);
    }

    /// <summary>An output came or went, or another one is the default now.</summary>
    internal void OutputsChanged()
    {
        if (_owed is { } owed && _sound?.Id != owed.Output && _output(owed.Output) is { Level: { } now } back && (now >= owed.Level || back.Set(owed.Level)))
        {
            _owed = null;
            _remember(_sound is null ? null : new(_sound.Id, _from));
        }
        if (_sound is not null && _output(null) is { } other && other.Id != _sound.Id)
        {
            Restore();
            if (Active) Look();   // goes on where it was, on the new one
            else Quieter(1);      // a player that would not pause must not wake anyone there either
        }
    }

    internal void Look()
    {
        if (!Active) { AfterRefusal(); return; }
        var now = _now();
        if (_song is not null)
        {
            if (OnSong) (_songGone, _songEnds) = (null, Left is { } rest ? now + rest : null);
            else _songGone ??= now;
        }
        var left = Left;
        if (left == TimeSpan.Zero) { _ = SleepAsync(); return; }
        var playing = _song is not null && OnSong ? _player.IsPlaying : _anyPlaying();
        _quietSince = playing ? null : _quietSince ?? now;
        var gap = Down > 0 && now - _quietSince <= Gap;
        var down = left is null ? gap ? Down : 0 : left < _fade && (playing || gap) ? 1 - left.Value / _fade : 0;
        if (down > 0 && !Quieter(down)) return;
        if (down == 0) Restore();   // paused, or gone back in the song
        Down = down;
        _timer.Interval = down > 0 ? TimeSpan.FromMilliseconds(200) : left is null ? TimeSpan.FromSeconds(_songGone is null ? 30 : 1)
            : left <= _fade ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(Math.Clamp((left.Value - _fade).TotalSeconds, 0.05, 30));
        _timer.Start();
        Changed?.Invoke();
    }

    /// <summary>One step of the fade. False when the volume was turned up meanwhile, which ends the timer.</summary>
    private bool Quieter(double down)
    {
        if (_sound is null)
        {
            if (_output(null) is not { Level: > 0 and var level } sound) return true;   // nothing to turn down
            (_sound, _from, _set) = (sound, level, level);
            if (_owed?.Output == sound.Id) (_from, _owed) = (Math.Max(_from, _owed!.Level), null);   // still low from last time
            _remember(new(sound.Id, _from));
            if (Down == 0) Fading?.Invoke();
        }
        if (_sound.Level is not { } heard) return true;
        if (heard > _set + 0.015) { Cancel(); return false; }
        if (heard < _set - 0.015 && Down < 0.98) _from = Math.Min(_from, heard / (1 - Down));   // turned down by hand: that much less in the morning too
        _sound.Set(_from * (1 - down));
        _set = _sound.Level ?? 0;   // outputs round to their own steps
        return true;
    }

    private async Task SleepAsync()
    {
        End();
        (Down, _sleptAt) = (1, _now());
        _stopping = true;
        Changed?.Invoke();
        bool quiet;
        try { quiet = await _pause(); }
        finally { _stopping = false; }
        // A new timer may have been set, or this one's sound given back, while the players were stopping.
        if (Active) return;
        if (quiet) Restore();
        else if (_sound is not null) Begin();   // it plays on: better silent than back at full volume in the night
        Slept?.Invoke(quiet);
    }

    /// <summary>Something refused to pause and plays on without a sound. Once it stops, the volume is given back.</summary>
    private void AfterRefusal()
    {
        if (_stopping || _sound is not { } sound) return;
        if (sound.Level > _set + 0.015) { _sound = null; _remember(_owed); End(); return; }   // turned up by hand: that is how loud it should be
        if (!_anyPlaying()) { Restore(); End(); return; }
        _timer.Interval = TimeSpan.FromSeconds(10);
        _timer.Start();
    }
}
