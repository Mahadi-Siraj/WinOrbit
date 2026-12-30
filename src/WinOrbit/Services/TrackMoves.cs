using System.Globalization;
using System.Text.RegularExpressions;
using WinOrbit.Launcher;

namespace WinOrbit.Services;

/// <summary>Moving about in what plays: how far the jump buttons go, how fast it runs, and the words for it in the launcher.</summary>
internal static class TrackMoves
{
    /// <summary>From here on it is a podcast, a talk or a film, not a song.</summary>
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(20);

    /// <summary>Seconds back and forward: ten in a song; in something long 15 back to hear a sentence again, 30 ahead past the adverts.</summary>
    internal static (int Back, int Ahead) Jump(TimeSpan duration) => duration >= Long ? (15, 30) : (10, 10);

    internal static readonly double[] Speeds = [0.75, 1, 1.25, 1.5, 1.75, 2];
    internal const double Slowest = 0.25, Fastest = 3;

    internal static string Speed(double rate) => rate.ToString("0.##", CultureInfo.CurrentCulture) + "×";

    /// <summary>The end of the bar: how long it is, or how much is left of it.</summary>
    internal static string End(TimeSpan duration, TimeSpan position, bool left) =>
        left ? "−" + Fmt.Clock(duration > position ? duration - position : TimeSpan.Zero) : Fmt.Clock(duration);

    /// <param name="By">So far on from here (or back).</param>
    /// <param name="To">To this moment.</param>
    /// <param name="Rate">This fast.</param>
    internal sealed record Move(TimeSpan? By = null, TimeSpan? To = null, double? Rate = null);

    /// <summary>"back 30", "forward 2 min", "skip ahead 1:30", "jump to 12:30", "start over", "speed 1.5", "normal speed".</summary>
    internal static Move? Parse(string query)
    {
        var q = Regex.Replace(query.Trim().ToLowerInvariant(), @"\s+", " ");
        if (q.Length is 0 or > 40) return null;
        if (q is "start over" or "from the start" or "from the beginning" or "restart song" or "restart the song" or "restart track") return new(To: TimeSpan.Zero);
        if (q is "normal speed" or "speed normal") return new(Rate: 1);

        // [0-9]: \d takes every script's digits, and Parse only these.
        var speed = Regex.Match(q, "^(?:(?:playback )?speed(?: to)? (?<n>[0-9](?:[.,][0-9]{1,2})?) ?[x×]?|(?<n>[0-9](?:[.,][0-9]{1,2})?) ?[x×] speed)$");
        if (speed.Success)
        {
            var rate = double.Parse(speed.Groups["n"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            return rate is >= Slowest and <= Fastest ? new(Rate: rate) : null;
        }

        var to = Regex.Match(q, "^(?:jump|go|seek|skip) to (?<t>.+)$");
        if (to.Success) return Length(to.Groups["t"].Value, false) is { } at ? new(To: at) : null;

        var by = Regex.Match(q, "^(?:(?<back>(?:go |skip |jump )?back|rewind)|(?:go |skip |jump |fast )?(?:forward|ahead)|skip)(?: by)? (?<t>.+)$");
        return by.Success && Length(by.Groups["t"].Value, true) is { } far && far > TimeSpan.Zero ? new(By: by.Groups["back"].Success ? -far : far) : null;
    }

    /// <summary>"1:30", "1:02:30", "2 min"; a bare number is seconds where that can be meant.</summary>
    private static TimeSpan? Length(string text, bool bare)
    {
        if (Regex.Match(text, "^(?:(?<h>[0-9]{1,2}):)?(?<m>[0-9]{1,3}):(?<s>[0-5][0-9])$") is { Success: true } clock)
            return new TimeSpan(clock.Groups["h"].Success ? N(clock.Groups["h"]) : 0, N(clock.Groups["m"]), N(clock.Groups["s"]));
        if (bare && Regex.IsMatch(text, "^[0-9]{1,3}$")) return TimeSpan.FromSeconds(int.Parse(text, CultureInfo.InvariantCulture));
        return TimerCommand.Duration(text);

        static int N(Group g) => int.Parse(g.Value, CultureInfo.InvariantCulture);
    }

    /// <summary>Where a jump ends up: never before the start, and a second before the end rather than past it.</summary>
    internal static TimeSpan Target(Move move, TimeSpan position, TimeSpan duration)
    {
        var at = move.To ?? position + (move.By ?? TimeSpan.Zero);
        var last = duration - TimeSpan.FromSeconds(1);
        return at < TimeSpan.Zero || last < TimeSpan.Zero ? TimeSpan.Zero : at > last ? last : at;
    }

    /// <summary>The launcher's answer; none when nothing plays that lets itself be moved.</summary>
    internal static LauncherItem? Item(string query)
    {
        if (Parse(query) is not { } move || Hub.Media is not { HasTrack: true } media) return null;
        if (move.Rate is { } rate)
            return !media.CanChangeSpeed ? null : Row(Lang.F($"Play at {Speed(rate)}"), Lang.F($"{Speed(media.Rate)} now · {media.DisplayTitle}"), async () =>
            {
                if (!await media.SetSpeedAsync(rate)) Hub.Island.Peek(Design.Glyph.Warning, Lang.F($"{media.Source} didn't change its speed"));
            });
        if (!media.CanSeek) return null;
        var to = Target(move, media.Position, media.Duration);
        var title = move.To == TimeSpan.Zero ? Lang.T("Start over") : move.To is not null ? Lang.F($"Jump to {Fmt.Clock(to)}")
            : (move.By < TimeSpan.Zero ? Lang.T("Back ") : Lang.T("Forward ")) + Fmt.Clock(move.By!.Value.Duration());
        return Row(title, Lang.F($"To {Fmt.Clock(to)} of {Fmt.Clock(media.Duration)} · {media.DisplayTitle}"), async () =>
        {
            // From where it is when you press Enter, not from where it was when you typed.
            if (!await media.SeekAsync(Target(move, media.Position, media.Duration))) Hub.Island.Peek(Design.Glyph.Warning, Lang.F($"{media.Source} didn't move"));
        });

        LauncherItem Row(string title, string about, Action run) =>
            new() { Kind = ItemKind.Action, Key = "act:level", Glyph = Design.Glyph.Music, Score = 10_000, Title = title, Subtitle = about, Run = run };
    }
}
