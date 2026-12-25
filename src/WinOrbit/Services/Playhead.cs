namespace WinOrbit.Services;

/// <summary>
/// Where the song is. Players say so only now and then (some every few seconds, some just once), so in between it is
/// worked out from the last thing known.
/// </summary>
/// <param name="At">The position at <paramref name="When"/>.</param>
/// <param name="When">When that was; default when the player never said, and then it is not carried on.</param>
/// <param name="Rate">1 is normal speed; 0 while a browser waits for more of the song.</param>
internal readonly record struct Playhead(TimeSpan At, DateTimeOffset When, double Rate, bool Playing)
{
    /// <summary>What a player reported, and when it did.</summary>
    internal readonly record struct Report(TimeSpan Position, DateTimeOffset When);

    internal TimeSpan Now(DateTimeOffset now) => !Playing || When == default || now <= When ? At : At + (now - When) * Rate;

    /// <summary>
    /// The same report again is old news: since then you may have jumped, paused or changed the speed. So it goes on from
    /// where it has got to, not from there. Only a new report moves it, or one without a time: nobody can tell whether that is new.
    /// </summary>
    internal Playhead Next(Report? before, Report report, double rate, bool playing, DateTimeOffset now) =>
        before != report || report.When == default ? new(report.Position, report.When, rate, playing)
        : rate == Rate && playing == Playing ? this
        : new(Now(now), now, rate, playing);

    internal static double Sane(double? rate) => rate is { } r && r >= 0 && double.IsFinite(r) ? r : 1;
}
