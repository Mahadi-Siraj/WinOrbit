using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;
using Microsoft.Win32;

namespace WinOrbit.Services;

/// <summary>
/// Which apps are using the microphone, camera or location right now. Two sources, both read locally and never
/// stored or sent:
/// <list type="bullet">
/// <item>Microphone: the recording sessions on every active input device, from the documented Core Audio API (the
/// same sessions the Windows sound mixer knows about). An app is using the microphone while one of its sessions is
/// active. This works on every Windows version and needs no admin rights.</item>
/// <item>All three: the user's CapabilityAccessManager consent store in the registry, where Windows used to record
/// "currently in use" (LastUsedTimeStop = 0). Newer Windows 11 builds keep this in an admin-only database instead
/// and stop updating the registry, so on those the camera and location can't be seen; the microphone still is,
/// through Core Audio.</item>
/// </list>
/// Windows signals every change (registry change notifications, audio session events); nothing is polled.
/// </summary>
public sealed class PrivacyIndicator : IDisposable
{
    private const string Root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
    private const int ECapture = 1, DeviceStateActive = 1, ClsctxAll = 23;
    internal const int SessionActive = 1;

    public IReadOnlyList<string> Microphone { get; private set; } = Array.Empty<string>();
    public IReadOnlyList<string> Camera { get; private set; } = Array.Empty<string>();
    public IReadOnlyList<string> Location { get; private set; } = Array.Empty<string>();

    /// <summary>Raised on the UI thread when the set of apps changes.</summary>
    public event Action? Changed;

    /// <summary>How long the microphone has been in use, which is how long a call lasts.</summary>
    internal CallClock Call { get; } = new();
    /// <summary>The microphone is free again, and stayed so for a few seconds: the app that had it, and for how long. On the UI thread.</summary>
    internal event Action<string, TimeSpan>? CallEnded;

    private readonly Dispatcher _ui;
    private DispatcherTimer? _over;
    private Thread? _thread;
    private volatile bool _stop;
    private readonly AutoResetEvent _wake = new(false);
    private readonly AutoResetEvent _audio = new(false);
    private volatile bool _devicesChanged = true;

    // Core Audio state, touched only on the watcher thread (an MTA thread, as session notifications require).
    private IMMDeviceEnumerator? _enumerator;
    private DeviceClient? _deviceClient;
    private readonly List<(IAudioSessionManager2 Manager, SessionCreated Sink)> _managers = new();
    private readonly Dictionary<string, (IAudioSessionControl2 Control, IntPtr Sink)> _watched = new();
    private SessionEvents? _events;
    private bool _recorded;   // the registry names an app that is using something now
    private (IReadOnlyList<string> Mic, IReadOnlyList<string> Cam, IReadOnlyList<string> Loc) _read = ([], [], []);   // the watcher thread's own

    public PrivacyIndicator(Dispatcher ui) => _ui = ui;

    public void Start()
    {
        _thread = new Thread(Watch) { IsBackground = true, Name = "WinOrbit privacy indicator", Priority = ThreadPriority.BelowNormal };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    private void Watch()
    {
        try
        {
            using var mic = Registry.CurrentUser.OpenSubKey(Root + @"\microphone");
            using var cam = Registry.CurrentUser.OpenSubKey(Root + @"\webcam");
            using var loc = Registry.CurrentUser.OpenSubKey(Root + @"\location");
            using var micEvt = new AutoResetEvent(false);
            using var camEvt = new AutoResetEvent(false);
            using var locEvt = new AutoResetEvent(false);
            const uint filter = 0x1 | 0x4;   // REG_NOTIFY_CHANGE_NAME | REG_NOTIFY_CHANGE_LAST_SET
            _events = new SessionEvents(_audio);
            RegistryKey?[] keys = [mic, cam, loc];
            AutoResetEvent[] events = [micEvt, camEvt, locEvt, _audio, _wake];
            var watched = new bool[keys.Length];
            while (!_stop)
            {
                // Watched before it is read, so that nothing falls in between. Windows tells once, and only then may it be asked again.
                for (var i = 0; i < keys.Length; i++)
                    if (!watched[i] && keys[i] is { } key) watched[i] = Native.RegNotifyChangeKeyValue(key.Handle, true, filter, events[i].SafeWaitHandle, true) == 0;
                Evaluate();
                // An app that is closed by force never writes that it stopped, so while a record says "in use" it is checked again now and then.
                var told = WaitHandle.WaitAny(events, _recorded ? 5000 : Timeout.Infinite);
                if (_stop) break;
                Thread.Sleep(150);   // a start/stop raises several events; read once they settle
                for (var i = 0; i < keys.Length; i++)
                    if (told == i || events[i].WaitOne(0)) watched[i] = false;
            }
        }
        catch (Exception ex) { Log.Warn("Privacy indicator stopped: " + ex.Message); }
        finally { DetachAudio(); }
    }

    private void Evaluate()
    {
        var running = new Lazy<List<Running>>(RunningNow);   // one look at the running programs for all three
        var recording = RecordingApps();
        // A packaged app is named after its package in the record and after its program by Windows' sound: keep the second.
        var heard = recording.Select(r => Family(r.Path)).Where(f => f.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var twice = false;
        List<string> micRecord = InUse("microphone", running, f => heard.Contains(f) && (twice = true)), cam = InUse("webcam", running), loc = InUse("location", running);
        _recorded = twice || micRecord.Count + cam.Count + loc.Count > 0;
        var mic = Merge(micRecord, recording.Select(r => r.Name));
        // Compared with what was read last, not with what the UI thread has got round to showing.
        if (mic.SequenceEqual(_read.Mic) && cam.SequenceEqual(_read.Cam) && loc.SequenceEqual(_read.Loc)) return;
        _read = (mic, cam, loc);
        _ui.BeginInvoke(() =>
        {
            Microphone = mic; Camera = cam; Location = loc;
            var ended = Call.Use(mic.FirstOrDefault(), DateTime.UtcNow);
            Changed?.Invoke();
            if (mic.Count > 0) _over?.Stop();   // it was only a change of headset
            if (ended is not { } call) return;
            _over?.Stop();
            _over = new DispatcherTimer(TimeSpan.FromSeconds(6), DispatcherPriority.Background, (s, _) => { ((DispatcherTimer)s!).Stop(); CallEnded?.Invoke(call.Who, call.Length); }, _ui);
        });
    }

    // ------------------------------------------------------------------ microphone through Core Audio

    /// <summary>One recording session, as plain data so the decision can be tested.</summary>
    internal readonly record struct CaptureSession(uint Pid, int State, bool System);

    /// <summary>The processes recording right now: active sessions of real apps, never WinOrbit itself.</summary>
    internal static List<uint> Recording(IEnumerable<CaptureSession> sessions, uint self) =>
        sessions.Where(s => s.State == SessionActive && !s.System && s.Pid != 0 && s.Pid != self)
            .Select(s => s.Pid).Distinct().ToList();

    /// <summary>Both sources, one name per app, sorted.</summary>
    internal static List<string> Merge(IEnumerable<string> a, IEnumerable<string> b) =>
        a.Concat(b).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

    private List<(string Name, string Path)> RecordingApps()
    {
        try
        {
            if (_devicesChanged) { _devicesChanged = false; AttachAudio(); }
            var sessions = new List<CaptureSession>();
            var seen = new HashSet<string>();
            foreach (var (manager, _) in _managers)
            {
                if (manager.GetSessionEnumerator(out var list) != 0 || list is null) continue;
                list.GetCount(out var count);
                for (var i = 0; i < count; i++)
                {
                    if (list.GetSession(i, out var session) != 0 || session is not IAudioSessionControl2 control) continue;
                    control.GetState(out var state);
                    control.GetProcessId(out var pid);
                    sessions.Add(new CaptureSession(pid, state, control.IsSystemSoundsSession() == 0));
                    if (Instance(control) is { } id) { seen.Add(id); Follow(id, control); }
                }
            }
            // Stop following sessions that ended.
            foreach (var id in _watched.Keys.Where(k => !seen.Contains(k)).ToList()) Unfollow(id);
            return Recording(sessions, (uint)Environment.ProcessId)
                .Select(pid => AppVolume.ProcessOf(pid))
                .Select(p => (p.Description is { Length: > 0 } d ? d : p.Name, p.Exe ?? ""))
                .ToList();
        }
        catch (Exception ex) { Log.Warn("Recording apps: " + ex.Message); return new(); }
    }

    private static string? Instance(IAudioSessionControl2 control)
    {
        if (control.GetSessionInstanceIdentifier(out var ptr) != 0 || ptr == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(ptr); }
        finally { Marshal.FreeCoTaskMem(ptr); }
    }

    /// <summary>Ask Windows to tell us when this session starts or stops recording.</summary>
    private void Follow(string id, IAudioSessionControl2 control)
    {
        if (_events is null || _watched.ContainsKey(id)) return;
        var sink = Marshal.GetComInterfaceForObject(_events, typeof(IAudioSessionEvents));
        if (control.RegisterAudioSessionNotification(sink) == 0) _watched[id] = (control, sink);
        else Marshal.Release(sink);
    }

    private void Unfollow(string id)
    {
        if (!_watched.Remove(id, out var w)) return;
        try { w.Control.UnregisterAudioSessionNotification(w.Sink); } catch { }   // the session may already be gone
        Marshal.Release(w.Sink);
    }

    /// <summary>Watch every active input device for new sessions (and the device list for microphones coming and going).</summary>
    private void AttachAudio()
    {
        DetachManagers();
        if (_enumerator is null)
        {
            _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            _deviceClient = new DeviceClient(this);
            _enumerator.RegisterEndpointNotificationCallback(_deviceClient);
        }
        if (_enumerator.EnumAudioEndpoints(ECapture, DeviceStateActive, out var ptr) != 0 || ptr == IntPtr.Zero) return;
        var devices = (IMMDeviceCollection)Marshal.GetObjectForIUnknown(ptr);
        Marshal.Release(ptr);
        devices.GetCount(out var count);
        var iid = typeof(IAudioSessionManager2).GUID;
        for (var i = 0; i < count; i++)
        {
            if (devices.Item(i, out var device) != 0 || device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out var obj) != 0) continue;
            var manager = (IAudioSessionManager2)obj;
            manager.GetSessionEnumerator(out _);   // Windows sends session notifications only after this was called once
            var sink = new SessionCreated(_audio);
            if (manager.RegisterSessionNotification(sink) == 0) _managers.Add((manager, sink));
        }
    }

    private void DetachManagers()
    {
        foreach (var id in _watched.Keys.ToList()) Unfollow(id);
        foreach (var (manager, sink) in _managers) { try { manager.UnregisterSessionNotification(sink); } catch { } }   // shutting down: nothing useful to do if this fails
        _managers.Clear();
    }

    private void DetachAudio()
    {
        try
        {
            DetachManagers();
            if (_enumerator is not null && _deviceClient is not null) _enumerator.UnregisterEndpointNotificationCallback(_deviceClient);
        }
        catch { }   // shutting down: nothing useful to do if this fails
    }

    public void Dispose() { _stop = true; _wake.Set(); }

    private sealed class SessionCreated(AutoResetEvent signal) : IAudioSessionNotification
    {
        public int OnSessionCreated(IntPtr newSession) { signal.Set(); return 0; }
    }

    private sealed class SessionEvents(AutoResetEvent signal) : IAudioSessionEvents
    {
        public int OnDisplayNameChanged(IntPtr name, IntPtr ctx) => 0;
        public int OnIconPathChanged(IntPtr path, IntPtr ctx) => 0;
        public int OnSimpleVolumeChanged(float volume, int mute, IntPtr ctx) => 0;
        public int OnChannelVolumeChanged(uint count, IntPtr volumes, uint changed, IntPtr ctx) => 0;
        public int OnGroupingParamChanged(IntPtr param, IntPtr ctx) => 0;
        public int OnStateChanged(int state) { signal.Set(); return 0; }
        public int OnSessionDisconnected(int reason) { signal.Set(); return 0; }
    }

    private sealed class DeviceClient(PrivacyIndicator owner) : IMMNotificationClient
    {
        private int Changed() { owner._devicesChanged = true; owner._audio.Set(); return 0; }
        public int OnDeviceStateChanged(string id, int state) => Changed();
        public int OnDeviceAdded(string id) => Changed();
        public int OnDeviceRemoved(string id) => Changed();
        public int OnDefaultDeviceChanged(int flow, int role, string? id) => 0;
        public int OnPropertyValueChanged(string id, PropertyKey key) => 0;
    }

    // ------------------------------------------------------------------ the registry consent store

    internal static List<string> InUse(string capability) => InUse(capability, new(RunningNow));
    /// <param name="listed">The package of a packaged app that is named already, and is to be left out.</param>
    internal static List<string> InUse(string capability, Lazy<List<Running>> running, Func<string, bool>? listed = null)
    {
        var apps = new List<string>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Root + "\\" + capability);
            if (key is null) return apps;
            void Scan(RegistryKey parent, bool packaged)
            {
                foreach (var name in parent.GetSubKeyNames())
                {
                    if (name == "NonPackaged") continue;
                    using var app = parent.OpenSubKey(name);
                    if (app?.GetValue("LastUsedTimeStart") is long start && start != 0 && app.GetValue("LastUsedTimeStop") is long stop && stop == 0
                        && StillOn(name, packaged, DateTime.FromFileTimeUtc(start), running.Value)
                        && !(packaged && listed?.Invoke(name) == true))
                        apps.Add(Friendly(name, packaged));
                }
            }
            Scan(key, true);
            using var np = key.OpenSubKey("NonPackaged");
            if (np is not null) Scan(np, false);
        }
        catch (Exception ex) { Log.WarnOnce("Privacy indicator: reading which apps use the mic or camera", ex); }
        return apps.Distinct().OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>One running program, as plain data so the decision can be tested.</summary>
    internal readonly record struct Running(string Path, DateTime StartedUtc);

    /// <summary>
    /// Whether a record without an end can be true. An app that crashed, or a PC that lost power, leaves one behind for
    /// good, so the app has to be running still, and to have been running when it says the use began.
    /// </summary>
    internal static bool StillOn(string app, bool packaged, DateTime sinceUtc, IEnumerable<Running> running)
    {
        var path = app.Replace('#', '\\');
        return running.Any(p => p.StartedUtc <= sinceUtc.AddSeconds(1)
            && string.Equals(packaged ? Family(p.Path) : p.Path, packaged ? app : path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The package a program belongs to, from its folder: "…\WindowsApps\Name_1.2.0.0_x64__hash\App.exe" is Name_hash. "" for an ordinary program.</summary>
    internal static string Family(string path)
    {
        var parts = path.Split('\\');
        var at = Array.FindLastIndex(parts, p => p.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase) || p.Equals("SystemApps", StringComparison.OrdinalIgnoreCase));
        if (at < 0 || at + 2 >= parts.Length) return "";
        var name = parts[at + 1].Split('_');
        return name.Length < 2 ? "" : name[0] + "_" + name[^1];
    }

    private static List<Running> RunningNow()
    {
        var list = new List<Running>();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                if (Native.ProcessImagePath((uint)p.Id) is not { } path) continue;
                var started = DateTime.MinValue;   // a program that doesn't tell gets the benefit of the doubt
                try { started = p.StartTime.ToUniversalTime(); } catch { /* run as administrator, or gone */ }
                list.Add(new Running(path, started));
            }
        return list;
    }

    private static string Friendly(string name, bool packaged)
    {
        if (packaged)
        {
            var s = name.Split('_')[0];
            var dot = s.LastIndexOf('.');
            return dot >= 0 ? s[(dot + 1)..] : s;
        }
        var path = name.Replace('#', '\\');
        try
        {
            if (File.Exists(path) && FileVersionInfo.GetVersionInfo(path).FileDescription is { Length: > 0 } d) return d.Trim();
        }
        catch { }   // falls back to the program file name
        return Path.GetFileNameWithoutExtension(path);
    }
}

/// <summary>The length of a call: from the moment an app takes the microphone until none has it. Apps let go of it for a moment when they change device or rejoin, which is still the same call.</summary>
internal sealed class CallClock
{
    internal static readonly TimeSpan Gap = TimeSpan.FromSeconds(20);
    private string? _who;
    private DateTime _since, _free = DateTime.MinValue;
    private bool _on;

    /// <summary>Who has the microphone now, or null. Returns the call that this ended.</summary>
    internal (string Who, TimeSpan Length)? Use(string? who, DateTime now)
    {
        if (who is null)
        {
            if (!_on) return null;
            (_on, _free) = (false, now);
            return (_who!, now - _since);
        }
        if (!_on && now - _free > Gap) (_who, _since) = (who, now);
        _on = true;
        return null;
    }

    internal TimeSpan Length(DateTime now) => _on && now > _since ? now - _since : TimeSpan.Zero;
}
