using System.IO;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>
/// The launcher before you type: what is going on right now (the next event, a timer, what you just downloaded or
/// copied, the song you paused), then what you usually open at this time of day. All of it is already known to
/// WinOrbit on this PC; nothing is looked up for it.
/// </summary>
internal static class RightNow
{
    internal const int Most = 3;
    /// <summary>How far ahead an event is worth a line, and how long something new stays new.</summary>
    internal static readonly TimeSpan Ahead = TimeSpan.FromHours(2), FreshFile = TimeSpan.FromMinutes(15), FreshLink = TimeSpan.FromMinutes(5);

    internal static List<LauncherItem> Items(DateTime now)
    {
        var items = new List<LauncherItem>();
        var h24 = Hub.Settings.General.Use24Hour;
        if (Next(Hub.Store.Data.Events, now) is { } e)
            items.Add(Row("event", e.Title.Trim(), $"{In(e.Start!.Value - now)} · {Fmt.Said(e.Start.Value, h24)}", Glyph.Calendar, () => Hub.Island.OpenTab("calendar")));
        if (Hub.Timers is { IsActive: true } timer)
        {
            var left = timer.Mode == TimerMode.Stopwatch ? Lang.F($"{DayMath.Long(timer.Elapsed)} so far") : Lang.F($"{Left(timer.Remaining)} left");
            items.Add(Row("timer", $"{timer.ModeLabel} · {left}", timer.Running ? Lang.T("Running · Enter shows it") : Lang.T("Paused · Enter goes on"), Glyph.Stopwatch,
                () => { if (timer.Running) Hub.Island.OpenTab("focus"); else timer.Start(); }));   // never stops one: Enter is pressed out of habit
        }
        if (Hub.Island?.Downloads is { Last: { } last } && Fresh(last.At, now, FreshFile) && File.Exists(last.Path))
        {
            var safe = IslandWindow.SafeToOpen(last.Path);
            items.Add(new LauncherItem
            {
                Kind = ItemKind.File, Key = "file", Title = Path.GetFileName(last.Path), Glyph = Glyph.Download,
                Subtitle = Lang.F($"Just downloaded · Enter {(safe ? Lang.T("opens it") : Lang.T("shows it in its folder"))}"), File = () => new(last.Path),
                Run = () => { if (safe) IslandWindow.OpenFile(last.Path); else ResultActions.ShowInFolder(last.Path); }
            });
        }
        if (Hub.Clipboard?.Items.FirstOrDefault() is { Kind: ClipKind.Link, Pinned: false } clip && Fresh(clip.At, now, FreshLink) && Site(clip.Text) is { } site)
            items.Add(new LauncherItem { Kind = ItemKind.Clip, Key = "clip", Title = Lang.F($"Open {site}"), Subtitle = Lang.T("The link you just copied"), Glyph = Glyph.Link, Run = () => IslandWindow.OpenLink(clip.Text) });
        if (Hub.Media is { HasTrack: true, IsPlaying: false } media && !string.IsNullOrWhiteSpace(media.Title))
            items.Add(Row("song", Lang.F($"Carry on with {media.Title}"), string.IsNullOrWhiteSpace(media.Artist) ? Lang.T("Paused") : Lang.F($"{media.Artist} · paused"), Glyph.Play, media.PlayPause));
        return items.Take(Most).ToList();
    }

    // Calc: what is said here is never counted as something you open.
    private static LauncherItem Row(string key, string title, string subtitle, string glyph, Action run) =>
        new() { Kind = ItemKind.Now, Key = "now:" + key, Title = title, Subtitle = subtitle, Glyph = glyph, Run = run };

    /// <summary>The first event that has not begun and does so soon; reminders count too.</summary>
    internal static CalendarEvent? Next(IEnumerable<CalendarEvent> all, DateTime now) =>
        all.Where(e => e.Start is { } at && at > now && at - now <= Ahead && !string.IsNullOrWhiteSpace(e.Title)).MinBy(e => e.Start);

    internal static bool Fresh(DateTime at, DateTime now, TimeSpan most) => at <= now.AddSeconds(2) && now - at <= most;

    internal static string In(TimeSpan ahead) => ahead <= TimeSpan.FromMinutes(1) ? Lang.T("In a minute") : Lang.F($"In {Left(ahead)}");

    /// <summary>Rounded up: with 90 seconds to go there are two minutes on the clock.</summary>
    internal static string Left(TimeSpan t) => t < TimeSpan.FromMinutes(1) ? Lang.T("under a minute") : LeaveBy.Length((int)Math.Ceiling(t.TotalMinutes));

    /// <summary>Where a link goes, by name only: what comes after it can be private and long.</summary>
    internal static string? Site(string link) =>
        ClipboardHistory.IsLink(link) && Uri.TryCreate(link.Trim(), UriKind.Absolute, out var u) && u.Host.Length > 0
            ? u.IdnHost.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.IdnHost[4..] : u.IdnHost : null;

    // ---- the time of day ----

    /// <summary>The day in eight parts of three hours; the last one ends at midnight.</summary>
    internal const int Parts = 8;
    internal static int Part(DateTime local) => local.Hour * Parts / 24;

    /// <summary>One more time opened in this part of the day. Old habits fade: past 40 times everything counts half.</summary>
    internal static int[] Opened(int[]? before, int part)
    {
        var parts = before is { Length: Parts } ? before : new int[Parts];
        if (parts.Sum() >= 40) for (var i = 0; i < Parts; i++) parts[i] /= 2;
        parts[part]++;
        return parts;
    }

    /// <summary>How much of its use falls in this part of the day (0 to 1), the parts beside it counting half. 0 until there is a habit to speak of.</summary>
    internal static double Habit(int[]? parts, int part)
    {
        if (parts is not { Length: Parts }) return 0;
        var total = parts.Sum(p => (double)Math.Max(0, p));
        if (total < 4) return 0;
        double At(int i) => Math.Max(0, parts[(i + Parts) % Parts]);
        return Math.Min(1, (At(part) + (At(part - 1) + At(part + 1)) / 2) / total);
    }

    internal const double HabitCounts = 0.6;

    // ---- something to try ----

    /// <summary>Lines that work on any PC, straight away and without the internet.</summary>
    private const string Louder = "volume 30";
    internal static readonly string[] All =
        ["timer 10 min", "time in Tokyo", "12 * 8.5", "6 ft in cm", "full moon", "skylight", "pc health", "days until 1 january", Louder, "remind me in 20 min to stretch", "stopwatch"];

    /// <summary>What works on this PC: one with nothing to hear sound on has no volume.</summary>
    internal static string[] ToTry => Audio.GetVolume() is null ? Silent : All;
    internal static readonly string[] Silent = [.. All.Where(l => l != Louder)];

    /// <summary>Three of them, others each time.</summary>
    internal static string[] Three(int opened) => Three(opened, ToTry);
    internal static string[] Three(int opened, string[] of) => [.. Enumerable.Range(0, 3).Select(i => of[(int)(((long)Math.Max(0, opened) * 3 + i) % of.Length)])];
}
