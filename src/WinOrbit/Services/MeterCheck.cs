namespace WinOrbit.Services;

/// <summary>
/// When to look a peak meter up again. Windows drops a meter without a word when the sound device is reset (another
/// format, a driver restart, sound enhancements switched): from then on it fails, or answers exactly 0 for ever. So a
/// failure asks for a new meter at once, and so do a few seconds of complete silence, which real sound never is; each
/// further try waits twice as long, until something is heard.
/// </summary>
internal sealed class MeterCheck
{
    internal const long SilentMs = 4000, FirstWaitMs = 1000, LongestWaitMs = 60_000, PauseMs = 1000;
    private long _silentSince = -1, _asked = long.MinValue / 2, _wait = FirstWaitMs, _seen = long.MinValue / 2;

    /// <summary>The meter was looked up again because of what came before, and nothing has been heard since.</summary>
    internal bool Trying { get; private set; }

    /// <summary>What the meter just said. True: look it up again now.</summary>
    internal bool Again(bool failed, double peak, long now)
    {
        if (now - _seen > PauseMs) _silentSince = -1;   // nobody asked for a while: that was no silence
        _seen = now;
        if (!failed && peak > 0) { (_silentSince, _wait, Trying) = (-1, FirstWaitMs, false); return false; }
        if (_silentSince < 0) _silentSince = now;
        if (!failed && now - _silentSince < SilentMs || now - _asked < _wait) return false;
        (_asked, _silentSince, Trying) = (now, now, true);
        _wait = Math.Min(_wait * 2, LongestWaitMs);
        return true;
    }
}
