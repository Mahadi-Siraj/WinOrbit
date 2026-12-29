using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// Event-driven audio state for the island: Windows calls us when the volume or mute changes (keyboard keys,
/// the taskbar flyout, another app) and when the default output device changes. Nothing is polled. The peak
/// meter is read on demand, only while music is playing and the capsule is on screen.
/// </summary>
public sealed class AudioWatcher : IDisposable
{
    /// <summary>Volume 0..1 and mute, raised on the UI thread.</summary>
    public event Action<double, bool>? VolumeChanged;

    /// <summary>An output came or went, or another one is the default now. On the UI thread.</summary>
    internal event Action? OutputsChanged;

    private string? _output;
    /// <summary>What the sound comes out of, when there is a choice; "" with a single output. Asked for once per change.</summary>
    internal string Output => _output ??= AudioDevices.List() is { Count: > 1 } all && all.Find(d => d.IsDefault) is { } now ? now.Name : "";
    private void Changed() { _output = null; OutputsChanged?.Invoke(); }

    private readonly Dispatcher _ui;
    private IMMDeviceEnumerator? _enumerator;
    private IAudioEndpointVolume? _volume;
    private IAudioMeterInformation? _meter;
    private readonly MeterCheck _check = new();
    private IntPtr _callbackPtr;
    private VolumeCallback? _callback;
    private DeviceClient? _client;

    public AudioWatcher(Dispatcher ui) => _ui = ui;

    public void Start()
    {
        try
        {
            _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            _client = new DeviceClient(this);
            _enumerator.RegisterEndpointNotificationCallback(_client);
            Attach();
        }
        catch (Exception ex) { Log.Warn("Audio events unavailable: " + ex.Message); }
    }

    /// <summary>
    /// True for a change WinOrbit made and already shows (see <see cref="Audio.QuietContext"/>), so it isn't announced
    /// again. Changes from keys, the taskbar, other apps and the island's scroll wheel carry another context.
    /// </summary>
    internal static bool IsQuiet(Guid eventContext) => eventContext == Audio.QuietContext;

    private void Attach()
    {
        Detach();
        try
        {
            if (_enumerator is null || _enumerator.GetDefaultAudioEndpoint(0, 1, out var device) != 0) return;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 23, IntPtr.Zero, out var vol) == 0) _volume = (IAudioEndpointVolume)vol;
            var mid = typeof(IAudioMeterInformation).GUID;
            if (device.Activate(ref mid, 23, IntPtr.Zero, out var meter) == 0) _meter = (IAudioMeterInformation)meter;
            if (_volume is not null)
            {
                _callback = new VolumeCallback(this);
                _callbackPtr = Marshal.GetComInterfaceForObject(_callback, typeof(IAudioEndpointVolumeCallback));
                _volume.RegisterControlChangeNotify(_callbackPtr);
            }
        }
        catch (Exception ex) { Log.Warn("Audio attach: " + ex.Message); }
    }

    private void Detach()
    {
        try { if (_volume is not null && _callbackPtr != IntPtr.Zero) _volume.UnregisterControlChangeNotify(_callbackPtr); } catch { /* the device is gone, and its events with it */ }
        if (_callbackPtr != IntPtr.Zero) { Marshal.Release(_callbackPtr); _callbackPtr = IntPtr.Zero; }
        _volume = null; _meter = null; _callback = null;
    }

    /// <summary>
    /// Loudness of one app's audio right now (0..1), from its session in the volume mixer — used to tell whether a
    /// player that doesn't report to Windows (classic VLC) is playing or paused. Call on the UI thread.
    /// </summary>
    public double ProcessPeak(int pid)
    {
        try
        {
            if (_enumerator is null || _enumerator.GetDefaultAudioEndpoint(0, 1, out var device) != 0) return 0;
            var iid = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iid, 23, IntPtr.Zero, out var obj) != 0) return 0;
            var manager = (IAudioSessionManager2)obj;
            if (manager.GetSessionEnumerator(out var sessions) != 0) return 0;
            sessions.GetCount(out var count);
            double peak = 0;
            for (var i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var session) != 0 || session is null) continue;
                if (session is IAudioSessionControl2 control && control.GetProcessId(out var p) == 0 && p == pid && session is IAudioMeterInformation meter && meter.GetPeakValue(out var v) == 0)
                    peak = Math.Max(peak, v);
                Marshal.ReleaseComObject(session);
            }
            Marshal.ReleaseComObject(sessions);
            Marshal.ReleaseComObject(manager);
            return peak;
        }
        catch { return 0; }
    }

    /// <summary>Current output peak 0..1 (what is audible right now), or 0 when unavailable. Call on the UI thread.</summary>
    public double Peak()
    {
        var peak = Read(out var error);
        if (_enumerator is null) return peak;
        var trying = _check.Trying;
        if (_check.Again(error != 0, peak, Environment.TickCount64))
        {
            if (error != 0 && !trying) Log.Warn($"The sound meter failed (0x{error:X8}): looked up again");
            Attach();
            return Read(out _);
        }
        if (trying && !_check.Trying) Log.Info("The sound meter is heard again");
        return peak;
    }

    private double Read(out int error)
    {
        error = 0;
        if (_meter is null) { error = -1; return 0; }
        try { return (error = _meter.GetPeakValue(out var p)) == 0 ? Math.Clamp(p, 0, 1) : 0; }
        catch (Exception ex) { error = ex.HResult; return 0; }
    }

    private void OnNotify(IntPtr data)
    {
        // AUDIO_VOLUME_NOTIFICATION_DATA: GUID context (16 bytes), BOOL muted, float master volume, ...
        if (IsQuiet(Marshal.PtrToStructure<Guid>(data))) return;
        var muted = Marshal.ReadInt32(data, 16) != 0;
        var level = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(data, 20));
        _ui.BeginInvoke(() => VolumeChanged?.Invoke(Math.Clamp(level, 0, 1), muted));
    }

    public void Dispose()
    {
        Detach();
        try { if (_enumerator is not null && _client is not null) _enumerator.UnregisterEndpointNotificationCallback(_client); } catch { /* as above */ }
    }

    private sealed class VolumeCallback : IAudioEndpointVolumeCallback
    {
        private readonly AudioWatcher _owner;
        public VolumeCallback(AudioWatcher owner) => _owner = owner;
        public int OnNotify(IntPtr data) { try { _owner.OnNotify(data); } catch (Exception ex) { Log.WarnOnce("Volume notification", ex); } return 0; }
    }

    private sealed class DeviceClient : IMMNotificationClient
    {
        private readonly AudioWatcher _owner;
        public DeviceClient(AudioWatcher owner) => _owner = owner;
        public int OnDeviceStateChanged(string id, int state)
        {
            MicMeter.Stale();
            _owner._ui.BeginInvoke(_owner.Changed);
            return 0;
        }
        public int OnDeviceAdded(string id) => 0;
        public int OnDeviceRemoved(string id) => 0;
        public int OnDefaultDeviceChanged(int flow, int role, string? id)
        {
            if (flow == 1) MicMeter.Stale();   // eCapture
            if (flow == 0 && role == 0) _owner._ui.BeginInvoke(MusicEar.Stale);   // eRender, eConsole
            if (flow == 0 && role == 1) _owner._ui.BeginInvoke(() => { _owner.Attach(); _owner.Changed(); });   // eRender, eMultimedia
            return 0;
        }
        public int OnPropertyValueChanged(string id, PropertyKey key) => 0;
    }
}
