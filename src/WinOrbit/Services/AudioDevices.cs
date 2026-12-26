using System.Runtime.InteropServices;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// The playback devices (speakers, headphones, HDMI, Bluetooth…), the microphones, and which one is the default, for the
/// island's pickers. Listing uses the documented Core Audio API. Changing the default uses <see cref="IPolicyConfig"/>,
/// which Windows doesn't document; if it fails, the picker opens Windows' Sound settings instead.
/// </summary>
public static class AudioDevices
{
    /// <param name="ForCalls">Windows can keep another device for calls; then this is that one, and not the default.</param>
    public sealed record Device(string Id, string Name, bool IsDefault, bool ForCalls = false);

    private const int Render = 0, Capture = 1, Active = 1, Multimedia = 1, Calls = 2;
    // PKEY_Device_FriendlyName: "Speakers (Realtek(R) Audio)".
    private static readonly PropertyKey FriendlyName = new() { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };

    /// <summary>Active playback devices (or microphones), default first, then by name.</summary>
    public static List<Device> List(bool microphones = false)
    {
        var flow = microphones ? Capture : Render;
        var list = new List<Device>();
        IMMDeviceEnumerator? en = null;
        try
        {
            en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            var defaultId = DefaultOf(en, flow, Multimedia);
            var callsId = DefaultOf(en, flow, Calls);
            if (en.EnumAudioEndpoints(flow, Active, out var ptr) != 0 || ptr == IntPtr.Zero) return list;
            var all = (IMMDeviceCollection)Marshal.GetObjectForIUnknown(ptr);
            Marshal.Release(ptr);
            try
            {
                all.GetCount(out var n);
                for (var i = 0; i < n; i++)
                {
                    if (all.Item(i, out var d) != 0 || d is null) continue;
                    try
                    {
                        if (IdOf(d) is { } id) list.Add(new Device(id, NameOf(d) ?? Lang.T("Audio device"), id == defaultId, id == callsId && id != defaultId));
                    }
                    finally { Marshal.ReleaseComObject(d); }
                }
            }
            finally { Marshal.ReleaseComObject(all); }
        }
        catch (Exception ex) { Log.Warn("Audio devices: " + ex.Message); }
        finally { if (en is not null) Marshal.ReleaseComObject(en); }
        return Order(list);
    }

    private static string? DefaultOf(IMMDeviceEnumerator en, int flow, int role)
    {
        if (en.GetDefaultAudioEndpoint(flow, role, out var d) != 0 || d is null) return null;
        try { return IdOf(d); }
        finally { Marshal.ReleaseComObject(d); }
    }

    internal static List<Device> Order(IEnumerable<Device> devices) =>
        devices.OrderByDescending(d => d.IsDefault).ThenByDescending(d => d.ForCalls).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>"Speakers (Realtek(R) Audio)" → ("Speakers", "Realtek(R) Audio"); names without brackets stay whole.</summary>
    internal static (string Name, string Detail) Split(string friendly)
    {
        var open = friendly.IndexOf(" (", StringComparison.Ordinal);
        if (open <= 0 || !friendly.EndsWith(')')) return (friendly, "");
        return (friendly[..open], friendly[(open + 2)..^1]);
    }

    /// <summary>Make a device the default for music, games and calls alike — what Windows' Sound settings does.</summary>
    public static bool SetDefault(string id)
    {
        IPolicyConfig? pc = null;
        try
        {
            pc = (IPolicyConfig)new PolicyConfigCom();
            var ok = true;
            for (var role = 0; role <= 2; role++) ok &= pc.SetDefaultEndpoint(id, role) == 0;   // console, multimedia, communications
            return ok;
        }
        catch (Exception ex) { Log.Warn("Set default audio device: " + ex.Message); return false; }
        finally { if (pc is not null) Marshal.ReleaseComObject(pc); }
    }

    internal static string? IdOf(IMMDevice d)
    {
        if (d.GetId(out var p) != 0 || p == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    private static string? NameOf(IMMDevice d)
    {
        if (d.OpenPropertyStore(0 /* STGM_READ */, out var store) != 0 || store is null) return null;
        try { return store.Text(FriendlyName); }
        finally { Marshal.ReleaseComObject(store); }
    }
}

/// <summary>The default speakers, opened for playing to them or for listening to what they play.</summary>
internal static class Speakers
{
    public static IAudioClient Open()
    {
        var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        Marshal.ThrowExceptionForHR(en.GetDefaultAudioEndpoint(0 /* render */, 0 /* console */, out var device));
        var iid = Native.IID_IAudioClient;
        try
        {
            Marshal.ThrowExceptionForHR(device.Activate(ref iid, Native.CLSCTX_ALL, IntPtr.Zero, out var o));
            return (IAudioClient)o;
        }
        finally   // the client holds on to what it needs
        {
            Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(en);
        }
    }

    /// <summary>Set <paramref name="client"/> up to record what is playing; null, and nothing set up, for a sound format WinOrbit can't read.</summary>
    public static Capture.AudioMath.Format? OpenLoopback(IAudioClient client, long buffer)
    {
        Marshal.ThrowExceptionForHR(client.GetMixFormat(out var mix));
        try
        {
            var raw = new byte[Math.Clamp(18 + Marshal.ReadInt16(mix, 16), 18, 64)];
            Marshal.Copy(mix, raw, 0, raw.Length);
            if (Capture.AudioMath.ParseFormat(raw) is not { } format) return null;
            Marshal.ThrowExceptionForHR(client.Initialize(Native.AUDCLNT_SHAREMODE_SHARED, Native.AUDCLNT_STREAMFLAGS_LOOPBACK, buffer, 0, mix, IntPtr.Zero));
            return format;
        }
        finally { Marshal.FreeCoTaskMem(mix); }
    }
}
