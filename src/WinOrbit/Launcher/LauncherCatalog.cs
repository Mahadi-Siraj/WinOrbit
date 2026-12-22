using System.Runtime.InteropServices;
using WinOrbit.Core;

namespace WinOrbit.Launcher;

/// <summary>Publish complete snapshots. A slow shell extension can occupy at most one worker per source.</summary>
internal sealed class LauncherCatalog(string name, TimeSpan lifetime, Func<IReadOnlyList<LauncherItem>> load)
{
    private readonly Lock _gate = new();
    private Task _pending = Task.CompletedTask;
    private volatile IReadOnlyList<LauncherItem> _items = [];
    private long? _finishedAt;

    internal IReadOnlyList<LauncherItem> Items => _items;

    internal Task Refresh()
    {
        lock (_gate)
        {
            if (!_pending.IsCompleted) return _pending;
            if (_finishedAt is { } last && Environment.TickCount64 - last < lifetime.TotalMilliseconds)
                return Task.CompletedTask;

            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                var found = false;
                try
                {
                    var items = load();
                    _items = items;
                    found = items.Count > 0;
                }
                catch (Exception ex)
                {
                    // Shell exceptions can contain personal paths. Keep the previous working snapshot.
                    Log.Warn($"Launcher {name} unavailable ({ex.GetType().Name})");
                }
                finally
                {
                    // A failed or empty scan is tried again on the next open.
                    if (found) lock (_gate) _finishedAt = Environment.TickCount64;
                    done.SetResult();
                }
            }) { IsBackground = true, Name = "WinOrbit " + name };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return _pending = done.Task;
        }
    }

    internal static void Release(object? owned)
    {
        if (owned is not null && Marshal.IsComObject(owned)) Marshal.ReleaseComObject(owned);
    }
}
