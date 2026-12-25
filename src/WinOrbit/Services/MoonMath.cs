namespace WinOrbit.Services;

internal enum MoonPhase { New, WaxingCrescent, FirstQuarter, WaxingGibbous, Full, WaningGibbous, LastQuarter, WaningCrescent }

/// <summary>
/// The moon's phase worked out from where the moon and the sun stand (Meeus, "Astronomical Algorithms", the larger terms).
/// Good to a few minutes for the moment of a full or new moon. No internet, and no place needed: the phase is the same everywhere.
/// </summary>
internal static class MoonMath
{
    /// <summary>From one new moon to the next, on average (days).</summary>
    internal const double Month = 29.530588;
    private const double Rad = Math.PI / 180;

    /// <summary>How far the moon is ahead of the sun, 0 to 360: 0 new, 90 first quarter, 180 full, 270 last quarter.</summary>
    internal static double Ahead(DateTime utc)
    {
        var (sun, moon, _) = Longitudes(utc);
        return Turn(moon - sun);
    }

    /// <summary>Where the sun and the moon stand along the ecliptic, and how far the moon is above it (degrees).</summary>
    internal static (double Sun, double Moon, double Above) Longitudes(DateTime utc)
    {
        // The sky runs on a clock about 69 seconds ahead of ours.
        var t = ((utc - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays + 69.0 / 86400) / 36525;
        double sun = 280.46646 + 36000.76983 * t, moon = 218.3164477 + 481267.88123421 * t;
        double d = (297.8501921 + 445267.1114034 * t) * Rad, m = (357.5291092 + 35999.0502909 * t) * Rad,
            a = (134.9633964 + 477198.8675055 * t) * Rad, f = (93.272095 + 483202.0175233 * t) * Rad;
        sun += (1.914602 - 0.004817 * t) * Math.Sin(m) + 0.019993 * Math.Sin(2 * m) + 0.000289 * Math.Sin(3 * m) - 0.00569;
        moon += 6.288774 * Math.Sin(a) + 1.274027 * Math.Sin(2 * d - a) + 0.658314 * Math.Sin(2 * d) + 0.213618 * Math.Sin(2 * a)
            - 0.185116 * Math.Sin(m) - 0.114332 * Math.Sin(2 * f) + 0.058793 * Math.Sin(2 * d - 2 * a) + 0.057066 * Math.Sin(2 * d - m - a)
            + 0.053322 * Math.Sin(2 * d + a) + 0.045758 * Math.Sin(2 * d - m) - 0.040923 * Math.Sin(m - a) - 0.03472 * Math.Sin(d)
            - 0.030383 * Math.Sin(m + a) + 0.015327 * Math.Sin(2 * d - 2 * f) - 0.012528 * Math.Sin(a + 2 * f) + 0.01098 * Math.Sin(a - 2 * f)
            + 0.010675 * Math.Sin(4 * d - a) + 0.010034 * Math.Sin(3 * a);
        var above = 5.128122 * Math.Sin(f) + 0.280602 * Math.Sin(a + f) + 0.277693 * Math.Sin(a - f) + 0.173237 * Math.Sin(2 * d - f)
            + 0.055413 * Math.Sin(2 * d - a + f) + 0.046271 * Math.Sin(2 * d - a - f) + 0.032573 * Math.Sin(2 * d + f);
        return (Turn(sun), Turn(moon), above);
    }

    private static double Turn(double degrees) => (degrees % 360 + 360) % 360;

    /// <summary>The share of the disc that is lit, 0 to 1.</summary>
    internal static double Lit(double ahead) => (1 - Math.Cos(ahead * Rad)) / 2;

    /// <summary>The phase's name. New, full and the quarters are moments: they keep their name for about half a day on both sides.</summary>
    internal static MoonPhase Phase(double ahead)
    {
        var quarter = (int)Math.Round(ahead / 90);
        return Math.Abs(ahead - quarter * 90) <= 6.1 ? (MoonPhase)(quarter % 4 * 2) : (MoonPhase)((int)(ahead / 90) * 2 + 1);
    }

    internal static string Name(MoonPhase phase) => phase switch
    {
        MoonPhase.New => Lang.T("New moon"), MoonPhase.WaxingCrescent => Lang.T("Waxing crescent"), MoonPhase.FirstQuarter => Lang.T("First quarter"), MoonPhase.WaxingGibbous => Lang.T("Waxing gibbous"),
        MoonPhase.Full => Lang.T("Full moon"), MoonPhase.WaningGibbous => Lang.T("Waning gibbous"), MoonPhase.LastQuarter => Lang.T("Last quarter"), _ => Lang.T("Waning crescent")
    };

    /// <summary>The next moment the moon is <paramref name="ahead"/> degrees ahead of the sun: 0 for new, 180 for full.</summary>
    internal static DateTime Next(DateTime utc, double ahead)
    {
        var t = utc.AddDays(Turn(ahead - Ahead(utc)) / 360 * Month);
        for (var i = 0; i < 6; i++) t = t.AddDays(Off(t) / 360 * Month);
        if (t > utc) return t;
        // It was a moment ago: the one after.
        t = t.AddDays(Month);
        for (var i = 0; i < 6; i++) t = t.AddDays(Off(t) / 360 * Month);
        return t;

        double Off(DateTime at) => Turn(ahead - Ahead(at) + 180) - 180;
    }

    /// <summary>"today", "tomorrow" or "in 12 days", by the calendar.</summary>
    internal static string When(DateTime day, DateTime today) => (day.Date - today.Date).Days switch { <= 0 => Lang.T("today"), 1 => Lang.T("tomorrow"), var n => Lang.F($"in {n} days") };

    /// <summary>Whether the moon is seen upside down, as it is from the south: known from a place, else guessed from the clock's zone.</summary>
    internal static bool FromSouth(double? latitude, string zone) => latitude is { } lat ? lat < 0 : South.Contains(zone);

    private static readonly HashSet<string> South =
    [
        "AUS Eastern Standard Time", "E. Australia Standard Time", "AUS Central Standard Time", "Cen. Australia Standard Time", "W. Australia Standard Time",
        "Aus Central W. Standard Time", "Tasmania Standard Time", "Lord Howe Standard Time", "New Zealand Standard Time", "Chatham Islands Standard Time",
        "Fiji Standard Time", "Tonga Standard Time", "Samoa Standard Time", "E. South America Standard Time", "Bahia Standard Time", "Argentina Standard Time",
        "Pacific SA Standard Time", "Magallanes Standard Time", "Paraguay Standard Time", "Montevideo Standard Time", "South Africa Standard Time",
        "Namibia Standard Time", "Mauritius Standard Time"
    ];
}
