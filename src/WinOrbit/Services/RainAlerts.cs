using System.Windows.Threading;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>
/// Optional "rain soon" alert, and the look at the sky for weather in the island's glass. Both are off by default and only
/// run while weather is turned on in Privacy: every
/// 30 minutes it asks for the forecast of the user's place (the same request, and the same 30-minute cache, as
/// the weather widget and tab; each one shows in the network ledger) and raises <see cref="RainSoon"/> once when
/// rain or snow is likely within the next two hours while it is dry now.
/// </summary>
public sealed class RainAlerts
{
    private readonly DispatcherTimer _timer;
    private DispatcherTimer? _first;
    private int _generation;
    private DateTime _alertedFor = DateTime.MinValue;

    /// <summary>(minutes until it starts, chance in % or -1, what: "Rain", "Showers", "Snow"…). On the UI thread.</summary>
    public event Action<int, int, string>? RainSoon;

    /// <summary>The forecast was looked at, whatever it says.</summary>
    internal event Action? Checked;

    public RainAlerts(Dispatcher ui)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMinutes(31) };   // just longer than a forecast is kept, or every other look would get the old one
        _timer.Tick += async (_, _) => await CheckAsync();
    }

    public void SetEnabled(bool on)
    {
        if (on == _timer.IsEnabled) return;
        ++_generation;
        _first?.Stop();
        Hub.Weather.Invalidated -= OnInvalidated;
        if (!on) { _timer.Stop(); return; }
        Hub.Weather.Invalidated += OnInvalidated;
        _timer.Start();
        LookIn(TimeSpan.FromMinutes(1));   // after start-up (or after switching it on), not in the middle of it
    }

    /// <summary>Weather was turned on, or it is another place now: a few seconds later, so that several changes are one look.</summary>
    private void OnInvalidated() => LookIn(TimeSpan.FromSeconds(4));

    private void LookIn(TimeSpan time)
    {
        _first?.Stop();
        var first = _first = new DispatcherTimer(DispatcherPriority.Background, _timer.Dispatcher) { Interval = time };
        first.Tick += async (_, _) => { first.Stop(); if (_timer.IsEnabled) await CheckAsync(); };
        first.Start();
    }

    private async Task CheckAsync()
    {
        if (!Hub.Weather.Enabled) return;
        var generation = _generation;
        WeatherReport? report = null;
        try { report = await Hub.Weather.GetAsync(); }
        catch (Exception ex) { Log.Warn("Rain alert: " + ex.Message); }
        if (!_timer.IsEnabled || generation != _generation) return;
        try
        {
            Checked?.Invoke();   // also without an answer: the last forecast may be too old by now
            if (!Hub.Settings.Island.RainAlerts || report is null || Soon(report, (int)(report.Fetched.Minute + (DateTime.Now - report.Fetched).TotalMinutes)) is not { } soon) return;
            // One alert per spell of rain: the hour it starts, not again for three hours after that.
            var starts = DateTime.Now.AddMinutes(soon.Minutes);
            if (Math.Abs((starts - _alertedFor).TotalHours) < 3) return;
            _alertedFor = starts;
            RainSoon?.Invoke(soon.Minutes, soon.Chance, soon.What);
        }
        catch (Exception ex) { Log.Warn("Rain alert: " + ex.Message); }
    }

    /// <summary>Rain, drizzle, showers, snow or thunder (WMO codes).</summary>
    internal static bool IsWet(int code) => code is >= 51 and <= 67 or >= 71 and <= 77 or >= 80 and <= 86 or >= 95;

    /// <summary>
    /// Whether rain is likely within about two hours while it is dry now. <paramref name="minutes"/> counts from the start
    /// of the forecast's first hour, which may be over: a report is up to half an hour old.
    /// </summary>
    internal static (int Minutes, int Chance, string What)? Soon(WeatherReport r, int minutes)
    {
        var hours = r.Hours.Skip(Math.Max(0, minutes) / 60).ToList();
        var minuteOfHour = Math.Max(0, minutes) % 60;
        if (IsWet(r.Code) || hours.Count < 2) return null;
        if (hours[0].RainChance >= 70 || IsWet(hours[0].Code)) return null;   // already as good as raining: nothing new to say
        for (var i = 1; i <= 2 && i < hours.Count; i++)
        {
            var h = hours[i];
            var likely = IsWet(h.Code) ? h.RainChance is < 0 or >= 40 : h.RainChance >= 70;
            if (!likely) continue;
            var what = IsWet(h.Code) ? WeatherService.Describe(h.Code).Text : Lang.T("Rain");
            return (Math.Max(5, i * 60 - minuteOfHour), h.RainChance, what);
        }
        return null;
    }

    /// <summary>"Rain in about 40 min", "Snow in about an hour"…</summary>
    internal static string Title(int minutes, string what) =>
        Lang.F($"{what} {(minutes <= 10 ? Lang.T("any minute now") : minutes < 50 ? Lang.F($"in about {(int)Math.Round(minutes / 5.0) * 5} min") : minutes < 75 ? Lang.T("in about an hour") : Lang.T("in under two hours"))}");
}
