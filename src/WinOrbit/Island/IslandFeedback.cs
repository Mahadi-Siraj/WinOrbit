using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Devices.Radios;
using WinOrbit.Capture;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>One event subscription per app. The only timers are a pending greeting and the end of a glow.</summary>
internal sealed class IslandFeedback
{
    private readonly IslandController _island;
    private readonly Dispatcher _ui;
    private readonly GlowLimiter _limiter = new();
    private readonly DispatcherTimer _hello;
    private readonly GreetingQueue _greetings = new();
    private EdgeLight? _light;
    private bool _listening, _closed;
    private long _quietUntil = Environment.TickCount64 + 3500;
    private static FeedbackSettings F => Hub.Settings.Feedback;
    private static IslandSettings S => Hub.Settings.Island;

    internal IslandFeedback(IslandController island, Dispatcher ui)
    {
        _island = island;
        _ui = ui;
        _hello = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(1200) };
        _hello.Tick += (_, _) =>
        {
            _hello.Stop();
            if (_greetings.Take(Environment.TickCount64, Hub.Power.Locked || Hub.Power.Display == 0) is bool wake &&
                (wake ? F.OnWake : F.OnStart)) Greet(wake);
        };
        Hub.Power.Resumed += OnResume;
        Hub.Power.ScreenChanged += ScreenChanged;
        Hub.Foreground.FullscreenChanged += FullscreenChanged;
    }

    internal void Apply()
    {
        if (_closed) return;
        _light?.Clear();
        Listen(S.Enabled && F.Glow);
        if (!S.Enabled || (!F.OnStart && !F.OnWake)) { _hello.Stop(); _greetings.Clear(); }
    }

    private void Listen(bool on)
    {
        if (_listening == on) return;
        _listening = on;
        if (on)
        {
            Hub.Power.PowerSourceChanged += Source;
            Hub.Power.BatteryTransition += Charge;
            Hub.Devices.NetworkChanged += Network;
            Hub.Devices.BluetoothChanged += Bluetooth;
            Hub.Devices.RadioChanged += Radio;
            Hub.Media.TrackChanged += Track;
            Hub.Timers.Completed += Completed;
            Hub.AiChat.RequestFailed += AiFailure;
            _island.Activities.Finished += Finished;
            _island.Activities.NeedsYou += NeedsYou;
            _island.Agents.Finished += AgentDone;
            _island.Agents.NeedsYou += AgentAttention;
        }
        else
        {
            Hub.Power.PowerSourceChanged -= Source;
            Hub.Power.BatteryTransition -= Charge;
            Hub.Devices.NetworkChanged -= Network;
            Hub.Devices.BluetoothChanged -= Bluetooth;
            Hub.Devices.RadioChanged -= Radio;
            Hub.Media.TrackChanged -= Track;
            Hub.Timers.Completed -= Completed;
            Hub.AiChat.RequestFailed -= AiFailure;
            _island.Activities.Finished -= Finished;
            _island.Activities.NeedsYou -= NeedsYou;
            _island.Agents.Finished -= AgentDone;
            _island.Agents.NeedsYou -= AgentAttention;
        }
    }

    internal void Close()
    {
        _closed = true;
        _hello.Stop();
        _light?.Clear();
        Listen(false);
        Hub.Power.Resumed -= OnResume;
        Hub.Power.ScreenChanged -= ScreenChanged;
        Hub.Foreground.FullscreenChanged -= FullscreenChanged;
    }

    private void FullscreenChanged() { if (Hub.Foreground.IsFullscreen) _light?.Clear(); }

    private void ScreenChanged()
    {
        if (!_ui.CheckAccess()) { _ui.BeginInvoke(ScreenChanged); return; }
        if (_closed) return;
        if (Hub.Power.Locked || Hub.Power.Display == 0) { _light?.Clear(); _hello.Stop(); }
        else if (_greetings.Pending) Schedule();
    }

    private void Schedule() { _hello.Stop(); _hello.Start(); }

    internal void Startup()
    {
        if (S.Enabled && F.OnStart && _greetings.Request(false, Environment.TickCount64)) Schedule();
    }

    private void OnResume()
    {
        _light?.Clear();
        _quietUntil = Environment.TickCount64 + 3500; // let radios and media sessions reconnect quietly
        if (S.Enabled && F.OnWake && _greetings.Request(true, Environment.TickCount64)) Schedule();
    }

    private bool Available() => !_closed && _island.Showing && FeedbackRules.CanShow(S.Enabled, Hub.Power.Locked,
        Hub.Power.Display, Hub.Foreground.IsFullscreen, WinNotifications.Quiet(), SystemParameters.HighContrast,
        ScreenCapture.Active || ScreenCapture.Recording || TextGrab.Active);

    internal bool Greet(bool wake, bool preview = false)
    {
        if (!Available()) return false;
        var message = FeedbackRules.Greeting(wake, wake ? F.WakeText : F.StartText, DateTime.Now.Hour);
        var shown = false;
        foreach (var w in _island.Windows) shown |= w.TryGreet(message, preview);
        return shown;
    }

    private void Source(bool connected)
    {
        if (F.Power && S.BatteryAlerts && FeedbackRules.PowerSource(connected, Hub.Power.Battery) is { } cue) Pulse(cue);
    }

    private void Charge(int before, int after)
    {
        if (F.Power && S.BatteryAlerts && FeedbackRules.Charge(before, after, Hub.Power.OnAc) is { } cue) Pulse(cue);
    }

    private void Network(DeviceEvents.NetKind kind, string name, bool connected)
    {
        if (F.Connections && S.NetworkAlerts && kind == DeviceEvents.NetKind.WiFi)
            Pulse(connected ? GlowCue.Connected : GlowCue.Disconnected);
    }

    private void Bluetooth(string name, string kind, bool connected)
    {
        if (F.Connections && S.BluetoothAlerts) Pulse(connected ? GlowCue.Connected : GlowCue.Disconnected);
    }

    private void Radio(RadioKind kind, bool on)
    {
        // DeviceEvents suppresses individual drops when a radio is switched off.
        if (!on && F.Connections && (kind == RadioKind.WiFi && S.NetworkAlerts || kind == RadioKind.Bluetooth && S.BluetoothAlerts))
            Pulse(GlowCue.Disconnected);
    }

    private void Track()
    {
        if (F.Music && S.ShowMedia && Hub.Media.HasTrack && Hub.Media.IsPlaying) Pulse(GlowCue.Music);
    }

    private void Completed(TimerMode mode)
    {
        if (F.Reminders && S.ShowTimer) Pulse(mode == TimerMode.Countdown ? GlowCue.Attention : GlowCue.Success);
    }

    private void AiFailure() { if (F.Work && Hub.Settings.Ai.Enabled) Pulse(GlowCue.Failure); }
    private void AgentDone(AgentSession _) { if (F.Work && S.CodingAgents) Pulse(GlowCue.Success); }
    private void AgentAttention(AgentSession _) { if (F.Work && S.CodingAgents) Pulse(GlowCue.Attention); }
    private void Finished(AppActivity a) => Activity(a, GlowCue.Success);
    private void NeedsYou(AppActivity a) => Activity(a, GlowCue.Attention);
    private void Activity(AppActivity a, GlowCue normal)
    {
        if (F.Work && S.AppActivities && a.Sender != IslandController.PreviewSender)
            Pulse(a.Icon == "error" ? GlowCue.Failure : normal);
    }

    internal void Reminder() { if (F.Glow && F.Reminders && S.EventReminders) Pulse(GlowCue.Attention); }

    internal void ListFinished(int count)
    {
        if (!F.Glow || !F.Work || count < 1) return;
        if (Pulse(GlowCue.Success)) _island.Peek(Glyph.Check, count == 1 ? "Task complete" : $"All {count} tasks complete");
    }

    internal void CheckTasks(DateTime now)
    {
        // Called every minute by the island's own clock, so a check that can't be shown now is simply tried again.
        var data = Hub.Store.Data;
        if (!FeedbackRules.CheckDue(F, now, data.CheckedOn) || Environment.TickCount64 < _quietUntil || !Available()) return;
        var done = FeedbackRules.Check(FeedbackRules.OpenTasks(Hub.Settings, data), text =>
        {
            var shown = false;
            foreach (var w in _island.Windows) shown |= w.TryNote(Glyph.List, text);
            if (shown) Pulse(GlowCue.Attention);
            return shown;
        });
        if (!done) return;
        data.CheckedOn = DateTime.SpecifyKind(now.Date, DateTimeKind.Unspecified);   // a plain date: no time zone to shift it
        Hub.Store.SaveData();
    }

    internal bool Pulse(GlowCue cue, bool preview = false, GlowEdge? origin = null)
    {
        var now = Environment.TickCount64;
        if (!preview && (!F.Glow || now < _quietUntil)) return false;
        if (!Available() || !preview && !_limiter.Accept(cue, now)) return false;
        var targets = _island.Windows.Where(w => w.IsVisible).Select(w => Monitors.Find(w.Device)).DistinctBy(m => m.Device);
        Color? album = cue == GlowCue.Music ? _island.Windows.FirstOrDefault()?.AlbumAccent : null;
        return (_light ??= new EdgeLight()).Play(targets, cue, F.Strength, album, origin ?? GlowWave.Origin(F.Origin, S.Edge));
    }
}
