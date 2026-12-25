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
        var most = 0f;
        try { foreach (var meter in _meters) if (meter.GetPeakValue(out var p) == 0) most = Math.Max(most, p); }
        catch { return 0; }
        return Math.Clamp(most, 0, 1);
    }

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

    /// <summary>
    /// Bar height for a peak: speech sits around 0.02–0.3, so a square-root curve lets a normal voice move the bars
    /// well without loud sounds pinning them. Silence keeps a small resting height.
    /// </summary>
    internal static double Level(double peak) => Math.Clamp(0.18 + Math.Sqrt(Math.Clamp(peak, 0, 1)) * 1.1, 0.18, 1);

    /// <summary>The pill's words: the app (and how many others), plus "muted" while Windows' microphone mute is on.</summary>
    internal static string Label(IReadOnlyList<string> apps, bool muted)
    {
        var who = apps.Count switch { 0 => Lang.T("Microphone"), 1 => apps[0], _ => $"{apps[0]} +{apps.Count - 1}" };
        return muted ? Lang.F($"{who} · muted") : who;
    }
}
