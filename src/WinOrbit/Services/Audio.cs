using System.Runtime.InteropServices;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>The volume of the default speakers, and whether they are muted (Core Audio).</summary>
public static class Audio
{
    private static IAudioEndpointVolume? Endpoint()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out var device) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            return device.Activate(ref iid, 23, IntPtr.Zero, out var obj) == 0 ? (IAudioEndpointVolume)obj : null;
        }
        catch (Exception ex) { Log.WarnOnce("Sound output", ex); return null; }
    }

    /// <summary>Master volume 0..1, or null when there is no output device.</summary>
    public static double? GetVolume()
    {
        var ep = Endpoint();
        return ep is not null && ep.GetMasterVolumeLevelScalar(out var v) == 0 ? v : null;
    }

    /// <summary>
    /// Event context WinOrbit passes with a volume change it already shows on screen (the music view's own slider).
    /// Windows hands it back in every volume notification, so <see cref="AudioWatcher"/> can tell the change was ours
    /// and keep the island's volume meter from popping up on top of the slider.
    /// </summary>
    internal static readonly Guid QuietContext = new("6f1d7a52-3c0e-4b8e-9a51-2d4f8c7e0b13");

    /// <param name="quiet">True when the caller shows the new level itself, so the island's volume meter stays hidden.</param>
    public static void SetVolume(double value, bool quiet = false)
    {
        var ctx = quiet ? QuietContext : Guid.Empty;
        if (Endpoint()?.SetMasterVolumeLevelScalar((float)Math.Clamp(value, 0, 1), ref ctx) is { } failed and < 0) Log.WarnOnce("Setting the volume", Marshal.GetExceptionForHR(failed)!);
    }

    /// <summary>The output with this id, or the default one for null, to fade and give back; null when it isn't there.</summary>
    internal static ISoundLevel? Output(string? id)
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice device;
            if ((id is null ? enumerator.GetDefaultAudioEndpoint(0, 1, out device) : enumerator.GetDevice(id, out device)) != 0) return null;
            return Volume(device) is { } ep ? new EndpointLevel(ep, AudioDevices.IdOf(device)) : null;
        }
        catch (Exception ex) { Log.WarnOnce("Sound output by its name", ex); return null; }
    }

    private static IAudioEndpointVolume? Volume(IMMDevice device)
    {
        var iid = typeof(IAudioEndpointVolume).GUID;
        return device.Activate(ref iid, 23, IntPtr.Zero, out var obj) == 0 ? (IAudioEndpointVolume)obj : null;
    }

    private sealed class EndpointLevel(IAudioEndpointVolume ep, string? id) : ISoundLevel
    {
        public string? Id => id;
        public double? Level => ep.GetMasterVolumeLevelScalar(out var v) == 0 ? v : null;
        public bool Set(double level) { var ctx = QuietContext; return ep.SetMasterVolumeLevelScalar((float)Math.Clamp(level, 0, 1), ref ctx) == 0; }
    }

    public static bool GetMute() => Endpoint() is { } ep && ep.GetMute(out var m) == 0 && m;

    /// <summary>
    /// The microphones apps use without being told which: Windows has one default for calls and one for everything else,
    /// and with a headset they are often different ones.
    /// </summary>
    internal static List<(string Id, IMMDevice Device, IAudioEndpointVolume Volume)> Microphones()
    {
        var list = new List<(string, IMMDevice, IAudioEndpointVolume)>();
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            foreach (var role in (int[])[0, 2])   // eConsole, eCommunications
                if (enumerator.GetDefaultAudioEndpoint(1, role, out var device) == 0 && AudioDevices.IdOf(device) is { } id && list.All(m => m.Item1 != id) && Volume(device) is { } volume)
                    list.Add((id, device, volume));
        }
        catch (Exception ex) { Log.WarnOnce("Looking up the microphones", ex); }
        return list;
    }

    /// <summary>True when every one of them is muted: while one is live, someone can still hear you. Null when there is none.</summary>
    public static bool? GetMicMute() => AllMuted(Microphones().Select(m => m.Volume.GetMute(out var off) == 0 ? off : (bool?)null));
    internal static bool? AllMuted(IEnumerable<bool?> each) => each.Where(m => m is not null).ToList() is { Count: > 0 } known ? known.All(m => m == true) : null;

    private static readonly HashSet<string> MutedHere = [];

    /// <summary>All of them off; or on again those that this turned off, and all when it was none. False when one refused.</summary>
    public static bool SetMicMute(bool mute)
    {
        var mics = Microphones().Select(m => (m.Id, m.Volume, Muted: m.Volume.GetMute(out var off) == 0 && off)).ToList();
        var ok = mics.Count > 0;
        foreach (var id in ToSwitch(mics.Select(m => (m.Id, m.Muted)), MutedHere, mute))
        {
            var ctx = Guid.Empty;
            ok &= mics.First(m => m.Id == id).Volume.SetMute(mute, ref ctx) == 0;
            if (mute) MutedHere.Add(id);
        }
        if (!mute) MutedHere.ExceptWith(mics.Select(m => m.Id));
        return ok;
    }

    /// <summary>
    /// Another microphone for everything. While you are muted the new one is muted first, so that changing it never lets
    /// anybody hear you; and one that was muted here comes back live when you are not. False when Windows refused.
    /// </summary>
    public static bool UseMicrophone(string id)
    {
        var quiet = GetMicMute() == true;
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.GetDevice(id, out var device) != 0 || Volume(device) is not { } mic || mic.GetMute(out var off) != 0) return false;
            var turn = TurnFor(quiet, off, MutedHere.Contains(id));
            var ctx = Guid.Empty;
            if (turn is { } to && mic.SetMute(to, ref ctx) != 0 && to) return false;
            if (!AudioDevices.SetDefault(id))
            {
                if (turn is not null) mic.SetMute(off, ref ctx);
                return false;
            }
            if (turn == true) MutedHere.Add(id); else if (turn == false) MutedHere.Remove(id);
            return true;
        }
        catch (Exception ex) { Log.Warn("Changing the microphone: " + ex.Message); return false; }
    }

    /// <summary>What to do to the mute of the microphone that is taken next; null: leave it.</summary>
    internal static bool? TurnFor(bool quiet, bool muted, bool mutedHere) => quiet ? (muted ? null : true) : muted && mutedHere ? false : null;

    /// <summary>A webcam's microphone that you keep muted stays muted when you come back to the call.</summary>
    internal static List<string> ToSwitch(IEnumerable<(string Id, bool Muted)> mics, IReadOnlySet<string> mutedHere, bool mute)
    {
        var others = mics.Where(m => m.Muted != mute).Select(m => m.Id).ToList();
        var ours = others.Where(mutedHere.Contains).ToList();
        return !mute && ours.Count > 0 ? ours : others;
    }

    public static void SetMute(bool mute)
    {
        var ctx = Guid.Empty;
        Endpoint()?.SetMute(mute, ref ctx);
    }
}
