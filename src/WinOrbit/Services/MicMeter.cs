using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// The default microphone's level and mute switch, for the island's microphone pill. It reads Windows' own peak
/// meter on the capture device: that never opens the microphone or records anything, it only reports how loud
/// the stream another app already has open is. Read on demand (20 times a second while the pill is on screen).
/// </summary>
public sealed class MicMeter
{
    private List<IAudioEndpointVolume> _volumes = [];
    private List<IAudioMeterInformation> _meters = [];
    private readonly MeterCheck _check = new();
    private readonly MicEar _ear = new();
    private static int _changes;
    private int _seen;

    /// <summary>A microphone came or went, or another one is the default: look them up again before the next answer.</summary>
    internal static void Stale() => Interlocked.Increment(ref _changes);

    /// <summary>Look up the current default microphones again (call when the pill appears).</summary>
    public void Attach()
    {
        _seen = Volatile.Read(ref _changes);
        (_volumes, _meters) = ([], []);
        try
        {
            foreach (var (_, device, volume) in Audio.Microphones())
            {
                _volumes.Add(volume);
                var mid = typeof(IAudioMeterInformation).GUID;
                if (device.Activate(ref mid, 23, IntPtr.Zero, out var meter) == 0) _meters.Add((IAudioMeterInformation)meter);
            }
        }
        catch (Exception ex) { Log.Warn("Microphone meter unavailable: " + ex.Message); }
    }

    private void Fresh() { if (_seen != Volatile.Read(ref _changes)) Attach(); }

    /// <summary>Peak level 0..1 of what the microphones hear right now, or 0.</summary>
    public double Peak()
    {
        Fresh();
        var most = Read(out var error);
        var trying = _check.Trying;
        if (_check.Again(error != 0, most, Environment.TickCount64))
        {
            if (error != 0 && !trying) Log.Warn($"The microphone's meter failed (0x{error:X8}): looked up again");
            Attach();
            most = Read(out _);
        }
        else if (trying && !_check.Trying) Log.Info("The microphone's meter is heard again");
        return most;
    }

    private double Read(out int error)
    {
        var most = 0f;
        error = 0;
        try
        {
            foreach (var meter in _meters)
                if (meter.GetPeakValue(out var p) is var hr and not 0) error = hr; else most = Math.Max(most, p);
        }
        catch (Exception ex) { error = ex.HResult; }
        return Math.Clamp(most, 0, 1);
    }

    /// <summary>How high the bars go, 0..1, for the peak now. Call it at a steady pace.</summary>
    internal double Loudness(double seconds) => _ear.Hear(Peak(), seconds);

    /// <summary>Windows' microphone mute (the same switch as the taskbar and Settings), or null with no microphone.</summary>
    public bool? Muted
    {
        get
        {
            Fresh();
            try { return Audio.AllMuted(_volumes.Select(v => v.GetMute(out var off) == 0 ? off : (bool?)null)); }
            catch { return null; }
        }
    }

    /// <summary>The pill's words: the app (and how many others), plus "muted" while Windows' microphone mute is on.</summary>
    internal static string Label(IReadOnlyList<string> apps, bool muted)
    {
        var who = apps.Count switch { 0 => Lang.T("Microphone"), 1 => apps[0], _ => $"{apps[0]} +{apps.Count - 1}" };
        return muted ? Lang.F($"{who} · muted") : who;
    }
}

/// <summary>
/// Speech is a peak of 0.01 on one laptop's microphone and 0.3 on a headset. So the bars measure it against the loudest
/// of the last seconds, less the hiss every microphone has, and a normal voice moves them well on both.
/// </summary>
internal sealed class MicEar
{
    /// <summary>A quiet room peaks at up to about 0.007 now and then: below this, and nothing louder for a second, nobody speaks.</summary>
    internal const double Room = 0.0075;
    private const double Hiss = 0.002, Quietest = 0.012, Fades = 8, Pause = 1;
    private double _loudest = Quietest, _still = Pause;

    internal double Hear(double peak, double seconds)
    {
        _still = peak >= Room ? 0 : _still + seconds;
        var heard = _still >= Pause ? 0 : Math.Max(0, peak - Hiss);
        _loudest = Math.Max(Math.Max(heard, Quietest), _loudest * Math.Exp(-seconds / Fades));
        return Math.Sqrt(Math.Min(1, heard / _loudest));
    }
}
