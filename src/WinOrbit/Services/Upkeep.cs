using System.Windows.Threading;
using WinOrbit.Launcher;

namespace WinOrbit.Services;

/// <summary>
/// Looks once an hour whether a drive is almost full or Windows is waiting for a restart, and says so once: not again
/// until the drive had room, or the restart was done, in between. What was said is kept, so starting WinOrbit is no reason to repeat it.
/// </summary>
internal sealed class Upkeep
{
    internal const string Restart = "restart";
    private static readonly TimeSpan First = TimeSpan.FromMinutes(3), Every = TimeSpan.FromHours(1);
    private readonly DispatcherTimer _timer;

    /// <summary>A drive that is almost full, or null for a restart that is due. On the UI thread.</summary>
    internal event Action<WhatsWrong.Drive?>? Due;

    internal Upkeep(Dispatcher ui)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background, ui);
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = Every;
            var (drives, restart) = await Task.Run(() => (WhatsWrong.Drives(), WhatsWrong.RestartDue()));   // a drive that sleeps takes seconds to answer
            if (!_timer.IsEnabled || Due is null) return;
            var told = Hub.Store.Data.UpkeepTold;
            var before = told.ToList();
            var say = Next(told, drives, restart);
            if (!told.SequenceEqual(before)) Hub.Store.SaveData();
            if (say is { } s) Due(s == Restart ? null : drives.Find(d => d.Name == s));
        };
    }

    internal void SetEnabled(bool on)
    {
        if (on == _timer.IsEnabled) return;
        _timer.Interval = First;     // not in the middle of starting up
        _timer.IsEnabled = on;
    }

    /// <summary>What to say now, one thing at a time, the fullest drive first. <paramref name="told"/> is brought up to date.</summary>
    internal static string? Next(List<string> told, IReadOnlyList<WhatsWrong.Drive> drives, bool restart)
    {
        // Forgotten once it is well over: a drive that hovers at the limit isn't news every hour. One that is unplugged keeps its place.
        told.RemoveAll(t => t == Restart ? !restart : drives.Any(d => d.Name == t && d.Roomy));
        var say = drives.Where(d => d.Low && !told.Contains(d.Name)).OrderBy(d => (double)d.Free / d.Total).FirstOrDefault()?.Name ?? (restart && !told.Contains(Restart) ? Restart : null);
        if (say is not null) told.Add(say);
        return say;
    }
}
