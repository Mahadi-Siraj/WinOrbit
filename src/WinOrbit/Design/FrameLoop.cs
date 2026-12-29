using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>
/// Calls back on every frame the screen shows, with the seconds since the last one, for things that keep moving for as
/// long as something plays (the bars, the music line, the island's eyes). A timer can't do this: one set to 50 ms drew
/// 17 uneven frames a second. On battery, or on a small PC, it draws every other frame. Whoever starts it stops it when nobody can see
/// the result. <c>full</c> draws every frame, for a short movement under the user's hand. For something that moves to a place and rests there, use <see cref="Springs"/>.
/// </summary>
internal sealed class FrameLoop(Action<double> frame, bool full = false)
{
    private TimeSpan _last;

    internal bool Running { get; private set; }

    internal void Run(bool on)
    {
        if (on == Running) return;
        Running = on;
        _last = TimeSpan.Zero;
        if (on) CompositionTarget.Rendering += OnFrame; else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_last == TimeSpan.Zero) { _last = now; return; }
        var gap = (now - _last).TotalSeconds;
        if (full ? gap <= 0 : !Due(gap, Services.PcFit.Saving)) return;
        _last = now;
        frame(Math.Min(gap, 0.1));   // after a hitch it goes on from where it was
    }

    /// <summary>
    /// Whether to draw this frame. WPF can report one frame twice, and above 100 Hz every other frame is plenty for
    /// something this small, so it draws 60 to 100 times a second on any screen; about 30 on battery.
    /// </summary>
    internal static bool Due(double gap, bool battery) => gap >= (battery ? 0.026 : 0.0095);

    /// <summary>
    /// Move from one value towards another at the same speed whatever the frame rate: about two thirds of the way in
    /// <paramref name="rise"/> seconds going up, or <paramref name="fall"/> seconds coming down.
    /// </summary>
    internal static double Follow(double from, double to, double dt, double rise, double fall) =>
        from + (to - from) * (1 - Math.Exp(-dt / (to > from ? rise : fall)));
}

/// <summary>
/// Three bars that follow a loudness. The loudness is read 20 times a second, with a little chance in it so that the
/// bars differ, and the bars glide there on every frame: up quickly, down slowly.
/// </summary>
internal sealed class LevelBars(double floor, double[] gain, double least, double chance, double rise, double fall)
{
    internal const double Every = 0.05;
    /// <summary>Less than this moves no bar that anyone could see move.</summary>
    internal const double Heard = 0.02;
    private readonly double[] _target = [floor, floor, floor];
    private readonly Random _rng = new();
    private double _next;

    internal double[] Now { get; } = [0.3, 0.3, 0.3];
    private double _quiet;

    /// <summary>Nothing has been heard for half a second and the bars lie still: no need for a frame until something is.</summary>
    internal bool Resting => _quiet >= 0.5 && Now.All(v => Math.Abs(v - floor) < 0.03);

    /// <summary>Something was heard: read the loudness again with the next frame.</summary>
    internal void Wake() => _quiet = _next = 0;

    /// <param name="loudness">Asked only when a new reading is due; 0 (silence) to about 1.</param>
    internal void Step(double dt, Func<double> loudness)
    {
        if ((_next -= dt) <= 0)
        {
            _next = Math.Max(_next + Every, 0);
            var loud = loudness();
            _quiet = loud > Heard ? 0 : _quiet + Every;
            for (var i = 0; i < 3; i++) _target[i] = floor + loud * gain[i] * (least + chance * _rng.NextDouble());
        }
        for (var i = 0; i < 3; i++)
        {
            Now[i] = FrameLoop.Follow(Now[i], _target[i], dt, rise, fall);
            if (Math.Abs(Now[i] - _target[i]) < 0.004) Now[i] = _target[i];   // at rest nothing is drawn again
        }
    }
}
