using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;
using WinOrbit.WindowsIntegration;

namespace WinOrbit.Services;

/// <summary>
/// "When I step away": music is playing and nobody has touched the PC for a while, so Music Mode opens by itself, and
/// goes at the first touch. Nothing runs unless it is switched on and music plays; then one timer waits for the moment
/// the PC could have been left long enough. Windows only says when the last input was, never what it was.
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

    private static int Minutes => Hub.Settings.MusicMode is { Enabled: true, WhenAway: > 0 and var m } ? m : 0;
    private static bool Playing => Hub.Media.HasTrack && Hub.Media.IsPlaying;

    /// <summary>Music started or stopped, or the setting changed.</summary>
    internal void Arm()
    {
        if (Minutes == 0 || !Playing || !Hub.Power.IsScreenShowing) { _timer.Stop(); return; }
        if (_timer.IsEnabled) return;   // players report every few seconds; the wait goes on
        Wait(Left(Minutes, Idle()));
    }

    /// <summary>The setting changed: count again from now.</summary>
    internal void Renew() { _timer.Stop(); Arm(); }

    private void Wait(TimeSpan time) { _timer.Interval = time < Soonest ? Soonest : time; _timer.Start(); }

    private void Check()
    {
        _timer.Stop();
        if (Minutes == 0 || !Playing || !Hub.Power.IsScreenShowing) return;
        var left = Left(Minutes, Idle());
        if (left > TimeSpan.Zero) { Wait(left); return; }
        if (!Island.MusicMode.IsOpen && MayOpen(Hub.Foreground.IsFullscreen, SomethingToWatch(), Hub.Sleep.Down > 0)) Island.MusicMode.OpenAway();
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

    /// <summary>An app asks Windows to keep the screen on, as videos, calls and presentations do. WinOrbit's own Keep awake doesn't count.</summary>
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
