using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// Short waits that end when they should. Windows' ordinary timers move in steps of about 16 ms, so waiting 2 ms takes
/// up to 16 and waiting 33 takes 32 to 47. This uses one high-resolution timer per wait, which (unlike
/// <c>timeBeginPeriod</c>) doesn't make the whole PC tick faster. Only for work already limited to a few dozen times a
/// second.
/// </summary>
internal static class PreciseDelay
{
    /// <summary>Milliseconds on a clock fine enough to space pictures with.</summary>
    internal static long Now => Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1000);

    internal static Task Wait(int ms)
    {
        if (ms <= 0) return Task.CompletedTask;
        var handle = Native.HighResolutionTimer(ms);
        return handle == IntPtr.Zero ? Task.Delay(ms) : Rung(handle, ms);
    }

    private static async Task Rung(IntPtr handle, int ms)
    {
        using var bell = new Bell(handle);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // The limit is only a safety net: a wait must never last for ever.
        var wait = ThreadPool.RegisterWaitForSingleObject(bell, static (state, _) => ((TaskCompletionSource)state!).TrySetResult(), done, ms + 500, executeOnlyOnce: true);
        await done.Task.ConfigureAwait(false);
        wait.Unregister(null);
    }

    private sealed class Bell : WaitHandle
    {
        internal Bell(IntPtr handle) => SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true);
    }
}
