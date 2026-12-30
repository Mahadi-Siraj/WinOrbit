using System.Windows.Threading;
using WinOrbit.Interop;
using WinOrbit.WindowsIntegration;

namespace WinOrbit.Services;

/// <summary>
/// "When I step away": nobody has touched the PC for a while, so Music Mode (with music on) or the Skylight opens by
/// itself, and goes at the first touch. Nothing runs unless one of them is switched on; then one timer waits for the
/// moment the PC could have been left long enough. Windows only says when the last input was, never what it was.
/// </summary>
internal sealed class StepAway
{
    internal static readonly int[] Choices = [0, 1, 3, 5, 10, 15];
    private static readonly TimeSpan Soonest = TimeSpan.FromSeconds(5), Again = TimeSpan.FromMinutes(1);

    private readonly DispatcherTimer _timer = new();

    internal StepAway()
    {
        _timer.Tick += (_, _) => Check();
        Hub.Media.Changed += Arm;
        Hub.Power.ScreenChanged += () => _timer.Dispatcher.BeginInvoke(Arm);
    }

    private int _waiting;

    /// <summary>How long to wait, and for which of the two. 0 minutes: for neither.</summary>
    internal static (int Minutes, bool Music) Wanted(bool playing, int music, int sky) => playing && music > 0 ? (music, true) : (sky, false);
    private static (int Minutes, bool Music) Wish => Wanted(Hub.Media.HasTrack && Hub.Media.IsPlaying,
        Hub.Settings.MusicMode is { Enabled: true } m ? m.WhenAway : 0, Hub.Settings.General.SkylightAway);

    /// <summary>Music started or stopped, or the setting changed.</summary>
    internal void Arm()
    {
        var (minutes, _) = Wish;
        if (minutes == 0 || !Hub.Power.IsScreenShowing) { _timer.Stop(); return; }
        if (_timer.IsEnabled && minutes == _waiting) return;   // players report every few seconds; the wait goes on
        Wait(Left(_waiting = minutes, Idle()));
    }

    /// <summary>The setting changed: count again from now.</summary>
    internal void Renew() { _timer.Stop(); Arm(); }

    private void Wait(TimeSpan time) { _timer.Interval = time < Soonest ? Soonest : time; _timer.Start(); }

    private void Check()
    {
        _timer.Stop();
        var (minutes, music) = Wish;
        if (minutes == 0 || !Hub.Power.IsScreenShowing) return;
        var left = Left(_waiting = minutes, Idle());
        if (left > TimeSpan.Zero) { Wait(left); return; }
        Hub.Sleep.WakeIfUsed(Idle());
        // The Skylight opened by hand stays; Music Mode in a pause is about to close by itself.
        if (!Island.MusicMode.IsOpen && !(Skylight.Skylight.IsOpen && !(music && Skylight.Skylight.IsAway))
            && MayOpen(Hub.Foreground.IsFullscreen, SomethingToWatch() || Hub.Privacy.Microphone.Count > 0 || Capture.ScreenCapture.Recording, Hub.Sleep.Down > 0))
        {
            if (music) Island.MusicMode.OpenAway(); else Skylight.Skylight.OpenAway();
        }
        Wait(Again);
    }

    /// <summary>How much longer nobody may touch the PC before it counts as left.</summary>
    internal static TimeSpan Left(int minutes, TimeSpan idle) => TimeSpan.FromMinutes(minutes) - idle is var t && t > TimeSpan.Zero ? t : TimeSpan.Zero;

    /// <summary>Not over a game, a film, a call or a presentation, and not once the lights go down for the sleep timer.</summary>
    internal static bool MayOpen(bool fullscreen, bool watching, bool fallingAsleep) => !fullscreen && !watching && !fallingAsleep;

    /// <summary>
    /// Whether a hand is back on the PC. A desk that shakes moves the pointer a few pixels, which doesn't count; a key or
    /// a click leaves it where it was, which does.
    /// </summary>
    internal static bool IsBack(int dx, int dy, bool input) =>
        Math.Abs(dx) > 12 || Math.Abs(dy) > 12 || input && dx == 0 && dy == 0;

    /// <summary>An app asks Windows to keep the screen on, as videos, calls and presentations do. While WinOrbit's own Keep awake is on, Windows can't tell the two apart, so it says nothing.</summary>
    private static bool SomethingToWatch() => !QuickControls.KeepAwake
        && Native.CallNtPowerInformation(Native.SystemExecutionState, IntPtr.Zero, 0, out var flags, sizeof(uint)) == 0 && (flags & Native.ES_DISPLAY_REQUIRED) != 0;

    /// <summary>When the last key, click or move was, as Windows counts it (milliseconds that start over after 49 days).</summary>
    internal static uint LastInput()
    {
        var last = Native.LASTINPUTINFO.Create();
        return Native.GetLastInputInfo(ref last) ? last.Time : (uint)Environment.TickCount;
    }

    internal static TimeSpan Idle() => Since(LastInput(), (uint)Environment.TickCount);
    internal static TimeSpan Since(uint last, uint now) => TimeSpan.FromMilliseconds(unchecked((int)(now - last)) is > 0 and var ms ? ms : 0);
}
