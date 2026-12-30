using System.Windows.Threading;
using WinOrbit.Core;

namespace WinOrbit.Services;

public enum TimerMode { Focus, Break, Countdown, Stopwatch }

/// <summary>Focus timer, countdown and stopwatch, shared by the island and the widgets.</summary>
public sealed class TimerService
{
    public TimerMode Mode { get; private set; } = TimerMode.Focus;
    public bool Running { get; private set; }
    public TimeSpan Total { get; private set; }
    public TimeSpan Elapsed => _banked + (Running ? DateTime.UtcNow - _startedAt : TimeSpan.Zero);
    public TimeSpan Remaining => Mode == TimerMode.Stopwatch ? Elapsed : (Total - Elapsed < TimeSpan.Zero ? TimeSpan.Zero : Total - Elapsed);
    public double Progress => Mode == TimerMode.Stopwatch || Total.TotalSeconds <= 0 ? 0 : Math.Clamp(Elapsed.TotalSeconds / Total.TotalSeconds, 0, 1);
    public bool IsActive => Running || _banked > TimeSpan.Zero;
    /// <summary>Your usual lengths, kept in the settings.</summary>
    public int FocusMinutes
    {
        get => _store.Settings.General.FocusMinutes;
        set { if (value == FocusMinutes) return; _store.Settings.General.FocusMinutes = value; _store.Save(); }
    }
    public int BreakMinutes
    {
        get => _store.Settings.General.BreakMinutes;
        set { if (value == BreakMinutes) return; _store.Settings.General.BreakMinutes = value; _store.Save(); }
    }
    public int CompletedToday => _store.Data.Sessions.Count(s => s.Start.Date == DateTime.Today);
    public int MinutesToday => _store.Data.Sessions.Where(s => s.Start.Date == DateTime.Today).Sum(s => s.Minutes);

    /// <summary>Raised once a second while running, and on every state change.</summary>
    public event Action? Changed;
    /// <summary>Raised when a focus block, break or countdown reaches zero.</summary>
    public event Action<TimerMode>? Completed;

    private readonly Store _store;
    private readonly DispatcherTimer _tick;
    private TimeSpan _banked;
    private DateTime _startedAt;

    public TimerService(Store store)
    {
        _store = store;
        Total = TimeSpan.FromMinutes(FocusMinutes);
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => OnTick();
    }

    /// <summary><paramref name="remember"/>: a focus length given here becomes the usual one.</summary>
    public void SetMode(TimerMode mode, int? minutes = null, bool remember = true)
    {
        Stop(false);
        Mode = mode;
        Label = null;
        _banked = TimeSpan.Zero;
        Total = mode switch
        {
            TimerMode.Focus => TimeSpan.FromMinutes(minutes ?? FocusMinutes),
            TimerMode.Break => TimeSpan.FromMinutes(minutes ?? BreakMinutes),
            TimerMode.Countdown => TimeSpan.FromMinutes(minutes ?? 10),
            _ => TimeSpan.Zero
        };
        if (remember && mode == TimerMode.Focus && minutes is { } m) FocusMinutes = m;
        Changed?.Invoke();
    }

    /// <summary>The − and + buttons. In "10 more" they change that one block, not your usual length. A paused timer keeps its time and its name.</summary>
    public void Adjust(int delta)
    {
        if (Mode == TimerMode.Stopwatch || Running) return;
        var now = (int)Math.Round(Total.TotalMinutes);
        var minutes = Math.Clamp(now + delta, Math.Min(5, now), Math.Max(180, now));   // a longer one from the launcher is not cut short
        var total = TimeSpan.FromMinutes(minutes);
        if (total <= _banked) return;   // more than that has gone by already
        var usual = Mode == TimerMode.Focus && Total == TimeSpan.FromMinutes(FocusMinutes);
        Total = total;
        if (usual) FocusMinutes = minutes;
        Changed?.Invoke();
    }

    /// <summary>A countdown of any length from 1 second to 24 hours (the launcher's "timer 90s", "timer 1h 30m").</summary>
    /// <param name="label">What it is for ("Tea"): shown while it runs and on the card at the end.</param>
    public void SetCountdown(TimeSpan length, string? label = null)
    {
        Stop(false);
        Mode = TimerMode.Countdown;
        Label = label;
        _banked = TimeSpan.Zero;
        Total = length < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : length > TimeSpan.FromHours(24) ? TimeSpan.FromHours(24) : length;
        Changed?.Invoke();
    }

    public void Toggle() { if (Running) Stop(); else Start(); }

    public void Start()
    {
        if (Running) return;
        if (Mode != TimerMode.Stopwatch && Remaining <= TimeSpan.Zero) _banked = TimeSpan.Zero;
        _startedAt = DateTime.UtcNow;
        Running = true;
        _tick.Start();          // the 1 s tick exists only while a timer is running
        Changed?.Invoke();
    }

    /// <summary>Some more focus after a finished block. Your usual block length stays as it is.</summary>
    public void MoreFocus(int minutes)
    {
        if (IsActive) return;
        Mode = TimerMode.Focus;
        Total = TimeSpan.FromMinutes(minutes);
        Start();
    }

    /// <summary>For tests: as if it had been running for so much longer.</summary>
    internal void Ago(TimeSpan more) => _startedAt -= more;

    public void Stop(bool notify = true)
    {
        if (Running) { _banked += DateTime.UtcNow - _startedAt; Running = false; }
        _tick.Stop();
        if (notify) Changed?.Invoke();
    }

    public void Reset()
    {
        Stop(false);
        _banked = TimeSpan.Zero;
        if (Mode == TimerMode.Focus) Total = TimeSpan.FromMinutes(FocusMinutes);   // "10 more" was only for once
        Changed?.Invoke();
    }

    /// <summary>When the last one ran out, local time: earlier than its card when the PC slept.</summary>
    internal DateTime Ended { get; private set; }

    internal void OnTick()
    {
        if (Mode != TimerMode.Stopwatch && Elapsed >= Total)
        {
            var finished = Mode;
            var late = Elapsed - Total;   // it ran out while the PC slept
            Ended = DateTime.Now - late;
            Stop(false);
            _banked = TimeSpan.Zero;
            if (finished == TimerMode.Focus)
            {
                _store.Data.Sessions.Add(new FocusSession { Start = DateTime.Now - late - Total, Minutes = (int)Math.Round(Total.TotalMinutes) });
                if (_store.Data.Sessions.Count > 2000) _store.Data.Sessions.RemoveRange(0, 500);
                _store.SaveData();
                Mode = TimerMode.Break;
                Total = TimeSpan.FromMinutes(BreakMinutes);
            }
            else if (finished == TimerMode.Break)
            {
                Mode = TimerMode.Focus;
                Total = TimeSpan.FromMinutes(FocusMinutes);
            }
            try { System.Media.SystemSounds.Asterisk.Play(); } catch { }   // the chime is optional
            Completed?.Invoke(finished);
        }
        Changed?.Invoke();
    }

    public string Display
    {
        get
        {
            var t = Remaining;
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        }
    }

    public string ModeLabel => Mode switch { TimerMode.Focus => Lang.T("Focus"), TimerMode.Break => Lang.T("Break"), TimerMode.Countdown => Label ?? Lang.T("Countdown"), _ => Lang.T("Stopwatch") };

    /// <summary>What a countdown is for, or null.</summary>
    public string? Label { get; private set; }

    /// <summary>The running timer inside a sentence: "focus", "countdown", "“Tea” timer".</summary>
    internal string Spoken => Mode == TimerMode.Countdown && Label is { } l ? Lang.F($"“{l}” timer") : ModeLabel.ToLowerInvariant();
}
