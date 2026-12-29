using System.Windows.Threading;

namespace WinOrbit.Widgets;

/// <summary>Ticks just after each full minute while it runs.</summary>
internal sealed class MinuteTimer
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);

    public MinuteTimer(Action tick) => _timer.Tick += (_, _) => { tick(); Start(); };

    public void Start()
    {
        _timer.Interval = TimeSpan.FromMilliseconds(60_050 - DateTime.Now.TimeOfDay.TotalMilliseconds % 60_000);
        _timer.Start();
    }

    public void Stop() => _timer.Stop();
}
