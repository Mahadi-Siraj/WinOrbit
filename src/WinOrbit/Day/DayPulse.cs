using System.Windows.Threading;

namespace WinOrbit.Day;

/// <summary>Says when to look at the day again: something changed, or a minute went by. Silent between <see cref="Stop"/> and <see cref="Start"/>.</summary>
internal sealed class DayPulse(Dispatcher ui, Action look)
{
    private readonly DispatcherTimer _minute = new(DispatcherPriority.Background, ui);
    private bool _queued;

    internal bool Started { get; private set; }

    internal void Start()
    {
        if (Started) return;
        Started = true;
        Hub.Day.Changed += Queue;
        Hub.Store.DataChanged += Queue;
        _minute.Tick += OnMinute;
        look();
        NextMinute();
    }

    internal void Stop()
    {
        if (!Started) return;
        Started = false;
        Hub.Day.Changed -= Queue;
        Hub.Store.DataChanged -= Queue;
        _minute.Tick -= OnMinute;
        _minute.Stop();
    }

    /// <summary>One look for however many changes one press makes.</summary>
    internal void Queue()
    {
        if (!ui.CheckAccess()) { ui.BeginInvoke(Queue); return; }
        if (_queued) return;
        _queued = true;
        ui.BeginInvoke(DispatcherPriority.Loaded, () => { _queued = false; if (Started) look(); });
    }

    private void OnMinute(object? sender, EventArgs e) { look(); NextMinute(); }

    private void NextMinute()
    {
        _minute.Stop();
        var now = DateTime.Now;
        _minute.Interval = TimeSpan.FromMilliseconds(60_050 - now.Second * 1000 - now.Millisecond);
        _minute.Start();
    }
}
