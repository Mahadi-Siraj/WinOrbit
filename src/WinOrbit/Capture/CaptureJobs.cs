using WinOrbit.Core;

namespace WinOrbit.Capture;

/// <summary>Owned by the UI dispatcher. Quitting waits even when a stop already cleared the active recorder.</summary>
internal sealed class CaptureJobs
{
    private readonly HashSet<Task> _running = [];
    internal bool Closing { get; private set; }

    internal void Run(Func<Task> operation)
    {
        if (Closing) return;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_running) _running.Add(completion.Task);
        _ = Execute();

        async Task Execute()
        {
            try { await operation(); }
            catch (Exception ex) { Log.Error("Capture operation", ex); }
            finally
            {
                lock (_running) _running.Remove(completion.Task);
                completion.SetResult();
            }
        }
    }

    internal async Task FinishAsync(Func<Task> stopActive)
    {
        Closing = true;
        Task pending;
        lock (_running) pending = Task.WhenAll(_running);
        await pending;
        // A start that was already in flight can have produced a recorder while we waited.
        await stopActive();
    }
}
