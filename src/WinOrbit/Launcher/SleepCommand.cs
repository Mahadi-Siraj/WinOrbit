using System.Text.RegularExpressions;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>"sleep timer 45", "stop the music in 20 min", "pause music after this song", "sleep timer off".</summary>
internal static class SleepCommand
{
    /// <param name="Length">Null for the end of the song.</param>
    internal sealed record Command(TimeSpan? Length, bool Off = false);

    private const string Music = @"(?:stop|pause|fade(?: out)?) (?:the |my )?(?:music|song|sound|audio|video|player|playing)";

    internal static Command? Parse(string query)
    {
        var q = Regex.Replace(query.Trim().ToLowerInvariant(), @"\s+", " ");
        if (q.Length is 0 or > 60) return null;
        if (q is "sleep timer" or "music sleep timer") return new(TimeSpan.FromMinutes(30));
        if (Regex.IsMatch(q, @"^(?:sleep timer off|(?:stop|cancel|end) (?:the )?sleep timer)$")) return new(null, true);
        if (Regex.IsMatch(q, $@"^(?:{Music}|sleep timer|sleep) (?:after|at the end of) (?:this|the) (?:song|track|video)$")) return new(null);
        var m = Regex.Match(q, $@"^(?:{Music} (?:in|after)|sleep timer(?: for| in| of)?) (.+)$");
        if (!m.Success) m = Regex.Match(q, @"^(.+?)[ -]sleep timer$");
        if (!m.Success) return null;
        var text = m.Groups[1].Value;
        var length = Regex.IsMatch(text, "^[0-9]{1,3}$") ? TimeSpan.FromMinutes(int.Parse(text)) : TimerCommand.Duration(text.Replace("half an hour", "30 min").Replace("an hour", "1 hour").Replace('-', ' '));
        return length is { } l && l >= TimeSpan.FromSeconds(10) && l <= TimeSpan.FromHours(12) ? new(l) : null;
    }

    internal static LauncherItem? Item(string query, SleepTimer sleep, bool playing)
    {
        if (Parse(query) is not { } c) return null;
        if (c.Off) return null;   // the action below it is found by its words
        if (c.Length is { } length) return Row(Lang.F($"Stop the music in {Long(length)}"), Lang.F($"At {Said(length)}: it fades out, then whatever plays is paused"));
        return playing ? Row(Lang.T("Stop the music after this song"), Lang.T("It fades out, then pauses")) : null;

        LauncherItem Row(string title, string about) => new()
        {
            Kind = ItemKind.Action, Key = "act:sleep-timer", Glyph = Glyph.Moon, Score = 10_000, Title = title, Subtitle = about, Run = () => Start(sleep, c.Length)
        };
    }

    internal static LauncherItem Stop(SleepTimer sleep) => new()
    {
        Kind = ItemKind.Action, Key = "act:sleep-off", Glyph = Glyph.Moon, Keywords = "sleep timer music cancel stop end off",
        Title = Lang.T("Stop the sleep timer"), English = "Stop the sleep timer", Subtitle = Words(sleep), Run = sleep.Cancel
    };

    /// <summary>Sets the timer and lets the island say so.</summary>
    internal static void Start(SleepTimer sleep, TimeSpan? length)
    {
        if (length is { } l) sleep.Start(l);
        else if (!sleep.StartAfterSong()) { Hub.Island.Peek(Glyph.Moon, Lang.T("Nothing is playing")); return; }
        Hub.Island.Peek(Glyph.Moon, length is { } n ? Lang.F($"Music stops in {Long(n)}") : Lang.T("Music stops after this song"));
    }

    internal static string Words(SleepTimer sleep) =>
        !sleep.Active ? "" : sleep.AfterSong ? Lang.T("The music stops after this song") : Lang.F($"The music stops at {Said(sleep.Left ?? TimeSpan.Zero)}");

    private static string Said(TimeSpan ahead) => Fmt.Said(DateTime.Now + ahead, Hub.Settings.General.Use24Hour);

    internal static string Long(TimeSpan t) => t < TimeSpan.FromMinutes(1) ? $"{(int)t.TotalSeconds} s" : Fmt.Length((int)Math.Round(t.TotalMinutes));
}
