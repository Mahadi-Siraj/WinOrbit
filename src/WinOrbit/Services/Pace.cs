using System.Windows.Threading;

namespace WinOrbit.Services;

/// <summary>
/// How often to look at the few things Windows has no event for (the lock keys, the keyboard's language, where the pointer
/// is). Every look wakes the processor, so they come further apart once nobody has touched the PC for a minute, and stop
/// while the screen is off or locked.
/// </summary>
internal static class Pace
{
    internal static readonly TimeSpan Away = TimeSpan.FromMinutes(1);
    private const double Slow = 500;

    internal static TimeSpan For(double ms, TimeSpan idle) => TimeSpan.FromMilliseconds(idle >= Away ? Math.Max(ms, Slow) : ms);

    /// <summary>Set the pace of a timer that is running. Unchanged, it is left alone: a new interval starts the wait again.</summary>
    internal static void Keep(DispatcherTimer timer, double ms)
    {
        var want = For(ms, StepAway.Idle());
        if (timer.Interval != want) timer.Interval = want;
    }

    /// <summary>Nobody can see the screen now: it is off, or the PC is locked.</summary>
    internal static bool Dark => Hub.Power is { } power && (power.Locked || power.Display == 0);
}
