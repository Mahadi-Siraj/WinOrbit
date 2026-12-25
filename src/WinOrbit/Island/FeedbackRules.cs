using System.Globalization;
using WinOrbit.Core;
using WinOrbit.Services;

namespace WinOrbit.Island;

internal enum GlowCue { Charging, Full, Connected, Disconnected, Low, Attention, Success, Failure, Music }

internal static class FeedbackRules
{
    internal static GlowCue? PowerSource(bool connected, int? percent) => (connected, percent) switch
    {
        (true, 100) => GlowCue.Full,
        (true, _) => GlowCue.Charging,
        (false, >= 0 and < 100) => GlowCue.Disconnected,
        _ => null
    };

    internal static GlowCue? Charge(int before, int after, bool? onAc)
    {
        if (before is < 0 or > 100 || after is < 0 or > 100) return null;
        if (onAc == true && before < 100 && after == 100) return GlowCue.Full;
        if (onAc == false && PowerEvents.LowBatteryWarning(before, after) != null) return GlowCue.Low;
        return null;
    }

    /// <summary>The battery's level, on the events that show it. A preview on a PC without a battery makes one up.</summary>
    internal static int? Level(GlowCue cue, int? battery, bool preview) => cue switch
    {
        GlowCue.Full => 100,
        GlowCue.Charging => battery ?? (preview ? PreviewLevel : null),
        _ => null
    };
    internal const int PreviewLevel = 64;

    /// <summary>
    /// How long the island shows that the charger is in. With the scene on the screen the island has the last word: the
    /// eye ends there, and the bubbles go into it.
    /// </summary>
    internal static double ChargeAlert(double? scene) => scene is double seconds ? seconds + 1.2 : 3.2;

    // Daily check-in, not a deadline inferred from the contents of a task.
    internal static int OpenTasks(AppSettings settings, UserData data)
    {
        return TaskLists.Visible(settings)
            .Sum(w => data.Tasks.TryGetValue(w.Id, out var list) ? list.Count(TaskLists.Open) : 0);
    }

    /// <summary>Due from the chosen hour until midnight, so a check the PC slept through still comes, once, that day.</summary>
    internal static bool CheckDue(FeedbackSettings s, DateTime now, DateTime? checkedOn) =>
        s.Glow && s.Checklist && now.Hour >= Math.Clamp(s.CheckHour, 0, 23) && checkedOn != now.Date;

    /// <summary>
    /// Runs the check and says whether the day's check is finished: when the note was really shown, or when nothing was
    /// open (a task added later that evening must not set it off).
    /// </summary>
    internal static bool Check(int open, Func<string, bool> show) =>
        open == 0 || show(open == 1 ? Lang.T("1 task still open") : Lang.F($"{open} tasks still open"));

    internal static string Greeting(bool wake, string? message, int hour)
    {
        var clean = string.Join(' ', (message ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0)
            return wake ? Lang.T("Welcome back") : hour switch
            {
                < 5 => Lang.T("Hello, night owl"), < 12 => Lang.T("Good morning"), < 18 => Lang.T("Good afternoon"), _ => Lang.T("Good evening")
            };
        // Cut between text elements so a joined emoji or a combining mark stays intact.
        var starts = StringInfo.ParseCombiningCharacters(clean);
        return starts.Length > 48 ? clean[..starts[48]] : clean;
    }

    internal static bool CanShow(bool enabled, bool locked, int? display, bool fullScreen, bool quiet,
        bool highContrast, bool capturing) => enabled && !locked && display != 0 && !fullScreen && !quiet && !highContrast && !capturing;
}

/// <summary>One limiter for all displays. Never queue a burst of effects after a quiet period.</summary>
internal sealed class GlowLimiter
{
    private long? _last;
    private GlowCue _previous;
    private long? _track, _ripple;
    private long _lasts = Pause;
    internal const int Pause = 2200, RipplePause = 8000, Settle = 700;

    private static int Priority(GlowCue cue) => cue switch
    {
        GlowCue.Music => 0,
        GlowCue.Low or GlowCue.Failure or GlowCue.Full => 3,
        GlowCue.Attention or GlowCue.Disconnected => 2,
        _ => 1
    };

    /// <param name="lasts">How long this glow shows, in ms: only something more important may cut it short.</param>
    internal bool Accept(GlowCue cue, long now, long lasts = Pause)
    {
        if (cue == GlowCue.Music && _track is long track && now - track < 8000) return false;
        // Plugged back in: the light for the plug coming out is no longer true. A loose plug still can't make it flicker.
        bool back = cue == GlowCue.Charging && _previous == GlowCue.Disconnected;
        if (_last is long last && now - last < (back ? Settle : _lasts) && Priority(cue) <= Priority(_previous)) return false;
        if (cue == GlowCue.Music) _track = now;
        _last = now;
        _previous = cue;
        _lasts = Math.Max(Pause, lasts);
        return true;
    }

    /// <summary>The last glow was stopped early, so nothing is showing.</summary>
    internal void Ended() => _last = null;

    /// <summary>A run of events shows one ripple; the ones that follow soon after only light the edges.</summary>
    internal bool Ripple(long now)
    {
        if (_ripple is long last && now - last < RipplePause) return false;
        _ripple = now;
        return true;
    }
}

/// <summary>Only an actual resume schedules a welcome back. Unlock alone can deliver, never create, a greeting.</summary>
internal sealed class GreetingQueue
{
    private bool? _wake;
    private long _requested;
    private long? _resumeAt;
    internal bool Pending => _wake.HasValue;
    internal void Clear() => _wake = null;

    internal bool Request(bool wake, long now)
    {
        if (wake && _resumeAt is long previous && now - previous < 10000) return false;
        if (wake) _resumeAt = now;
        _wake = wake;
        _requested = now;
        return true;
    }

    internal bool? Take(long now, bool blocked)
    {
        if (now - _requested > 600000) Clear();
        if (blocked) return null;
        var result = _wake;
        Clear();
        return result;
    }
}
