namespace WinOrbit.Services;

/// <summary>
/// One day's light at a place, on a clock. Rise and Set are null where the sun does not cross the horizon that day;
/// <paramref name="Up"/> then says whether it stays up or stays down.
/// </summary>
internal sealed record SunDay(DateTime Date, DateTime Noon, DateTime? Rise, DateTime? Set, bool Up, DateTime? Climbed, DateTime? Sinking)
{
    /// <summary>Under this height the sun's light is long and warm: the photographers' golden hour.</summary>
    internal const double Gold = 6;

    internal TimeSpan Light => Rise is { } r && Set is { } s ? s - r : Up ? TimeSpan.FromDays(1) : TimeSpan.Zero;

    /// <summary>The golden hour after sunrise and the one before sunset; in a winter that never climbs past it they meet at noon.</summary>
    internal (DateTime From, DateTime To)[] Golden => Rise is { } r && Set is { } s ? [(r, Climbed ?? Noon), (Sinking ?? Noon, s)] : [];

    internal static SunDay Of(DateTime date, double lat, double lon, TimeZoneInfo zone)
    {
        DateTime Clock(DateTime utc) => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(utc, zone), DateTimeKind.Unspecified);
        // Where the clock runs a day ahead of the sun's own time (Samoa), this date's noon belongs to the sun's day before.
        date = date.Date;
        date = date.AddDays((date - Clock(SunMath.Noon(date, lon)).Date).Days);
        DateTime? At(double height, bool before) => SunMath.Passes(date, lat, lon, _ => height, before) is { } t ? Clock(t) : null;
        var noon = SunMath.Noon(date, lon);
        DateTime? rise = At(SunMath.Rise, true), set = At(SunMath.Rise, false);
        if (rise is null || set is null) (rise, set) = (null, null);
        return new(Clock(noon).Date, Clock(noon), rise, set, SunMath.Altitude(noon, lat, lon) > SunMath.Rise, At(Gold, true), At(Gold, false));
    }

    /// <summary>The next sunrise or sunset. Null in the weeks without one.</summary>
    internal static (bool Rise, DateTime At)? Next(DateTime now, Func<DateTime, SunDay> day)
    {
        for (var d = -1; d <= 1; d++)       // far north a summer's sunset can fall after midnight
        {
            var on = day(now.Date.AddDays(d));
            if (on.Rise > now) return (true, on.Rise.Value);
            if (on.Set > now) return (false, on.Set.Value);
        }
        return null;
    }

    internal static string Length(TimeSpan light)
    {
        var minutes = (int)Math.Round(light.TotalMinutes);
        return minutes % 60 == 0 && minutes > 0 ? $"{minutes / 60} h" : minutes < 60 ? Lang.F($"{minutes} min") : Lang.F($"{minutes / 60} h {minutes % 60} min");
    }

    /// <summary>"1 min 48 s longer than yesterday".</summary>
    internal static string Change(TimeSpan today, TimeSpan yesterday, bool ahead = false)
    {
        var s = (int)Math.Round((today - yesterday).TotalSeconds);
        var (m, rest) = Math.DivRem(Math.Abs(s), 60);
        if (Math.Abs(s) < 5) return ahead ? Lang.T("as long as today") : Lang.T("as long as yesterday");
        var by = m == 0 ? $"{rest} s" : rest == 0 || m >= 10 ? Lang.F($"{m} min") : Lang.F($"{m} min {rest} s");
        if (ahead) return s > 0 ? Lang.F($"{by} longer than today") : Lang.F($"{by} shorter than today");
        return (s > 0 ? Lang.F($"{by} longer than yesterday") : Lang.F($"{by} shorter than yesterday"));
    }

    /// <summary>What to say in the weeks without a sunrise or a sunset.</summary>
    internal string Still => Stays(false);

    internal string Stays(bool tomorrow) => (Up, tomorrow) switch
    {
        (true, false) => Lang.T("The sun doesn't set today"), (true, true) => Lang.T("The sun doesn't set tomorrow"),
        (false, false) => Lang.T("The sun doesn't rise today"), (false, true) => Lang.T("The sun doesn't rise tomorrow")
    };
}
