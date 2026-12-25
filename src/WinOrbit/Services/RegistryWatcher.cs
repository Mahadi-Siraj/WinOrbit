using Microsoft.Win32;

using static WinOrbit.Interop.Native;

using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>
/// Wakes up when a value under one registry key is written, using Windows' own change notification
/// (RegNotifyChangeKeyValue) — the process sleeps until then; nothing is polled. The callback runs on a thread-pool
/// thread and may fire for writes that leave the value unchanged, so callers compare before acting.
/// </summary>
internal sealed class RegistryWatcher : IDisposable
{
    private const uint NotifyLastSet = 0x4, NotifyThreadAgnostic = 0x10000000;

    private readonly RegistryKey _key;
    private readonly AutoResetEvent _signal = new(false);
    private readonly RegisteredWaitHandle _wait;
    private readonly Action _changed;
    private volatile bool _disposed;

    /// <param name="key">An open key; the watcher owns it and closes it on Dispose.</param>
    public RegistryWatcher(RegistryKey key, Action changed)
    {
        _key = key;
        _changed = changed;
        Arm();
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) =>
        {
            if (_disposed) return;
            Arm();   // one notification per registration: re-arm first so a quick second write isn't missed
            try { _changed(); } catch (Exception ex) { Log.WarnOnce("Registry change handler", ex); }
        }, null, Timeout.Infinite, false);
    }

    private void Arm()
    {
        // Thread-agnostic: the registration doesn't end when the thread that made it goes away.
        if (_disposed) return;
        var error = RegNotifyChangeKeyValue(_key.Handle, false, NotifyLastSet | NotifyThreadAgnostic, _signal.SafeWaitHandle, true);
        if (error != 0) Log.WarnOnce("Watching a registry key", new System.ComponentModel.Win32Exception(error));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _wait.Unregister(null);
        _key.Dispose();   // closing the key cancels the pending notification
        _signal.Dispose();
    }
}
