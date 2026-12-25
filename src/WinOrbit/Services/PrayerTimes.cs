using System.Globalization;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>The five prayers, and sunrise (when the time for Fajr ends).</summary>
internal enum Prayer { Fajr, Sunrise, Dhuhr, Asr, Maghrib, Isha }

/// <summary>
/// How a community sets the times: the sun's depth below the horizon at Fajr and Isha (or minutes after Maghrib for Isha),
/// and the small corrections it adds to each time, in the order of <see cref="Prayer"/>.
/// </summary>
internal sealed record PrayerMethod(string Id, string Name, double Fajr, double Isha, int IshaMinutes = 0, int[]? Adjust = null, string Regions = "");

/// <summary>Where the sun is. Good to about a minute of time, which is what prayer times are given in.</summary>
internal static class SunMath
{
    internal const double Rad = Math.PI / 180;
    /// <summary>The sun's middle at sunrise and sunset: half its width, and the light bent by the air.</summary>
    internal const double Rise = -0.8333;

    /// <summary>The sun's declination (degrees) and the equation of time (minutes) at a moment in UTC.</summary>
    internal static (double Declination, double Equation) At(DateTime utc)
    {
        var t = (utc - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays / 36525;
        var l0 = (280.46646 + t * (36000.76983 + t * 0.0003032)) % 360;
        var m = (357.52911 + t * (35999.05029 - 0.0001537 * t)) * Rad;
        var e = 0.016708634 - t * (0.000042037 + 0.0000001267 * t);
        var centre = Math.Sin(m) * (1.914602 - t * (0.004817 + 0.000014 * t)) + Math.Sin(2 * m) * (0.019993 - 0.000101 * t) + Math.Sin(3 * m) * 0.000289;
        var omega = (125.04 - 1934.136 * t) * Rad;
        var lambda = (l0 + centre - 0.00569 - 0.00478 * Math.Sin(omega)) * Rad;
        var tilt = (23.4392911 - 0.0130042 * t + 0.00256 * Math.Cos(omega)) * Rad;
        var y = Math.Pow(Math.Tan(tilt / 2), 2);
        var l = l0 * Rad;
        var eq = y * Math.Sin(2 * l) - 2 * e * Math.Sin(m) + 4 * e * y * Math.Sin(m) * Math.Cos(2 * l) - 0.5 * y * y * Math.Sin(4 * l) - 1.25 * e * e * Math.Sin(2 * m);
        return (Math.Asin(Math.Sin(tilt) * Math.Sin(lambda)) / Rad, 4 * eq / Rad);
    }

    /// <summary>How high the sun stands (degrees above the horizon; below is negative), without the air's bending.</summary>
    internal static double Altitude(DateTime utc, double lat, double lon)
    {
        var (dec, eq) = At(utc);
        var hour = (utc.TimeOfDay.TotalMinutes + eq + 4 * lon) / 4 - 180;
        return Math.Asin(Math.Clamp(Math.Sin(lat * Rad) * Math.Sin(dec * Rad) + Math.Cos(lat * Rad) * Math.Cos(dec * Rad) * Math.Cos(hour * Rad), -1, 1)) / Rad;
    }

    /// <summary>When the sun is highest on the calendar day <paramref name="date"/> of the place (UTC).</summary>
    internal static DateTime Noon(DateTime date, double lon)
    {
        var midnight = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
        var t = midnight.AddMinutes(720 - 4 * lon);
        for (var i = 0; i < 3; i++) t = midnight.AddMinutes(720 - 4 * lon - At(t).Equation);
        return t;
    }

    /// <summary>When the sun passes a height, before or after noon (UTC). Null when it does not that day.</summary>
    internal static DateTime? Passes(DateTime date, double lat, double lon, Func<double, double> height, bool before)
    {
        var midnight = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
        var t = Noon(date, lon);
        for (var i = 0; i < 5; i++)
        {
            var (dec, eq) = At(t);
            var cos = (Math.Sin(height(dec) * Rad) - Math.Sin(lat * Rad) * Math.Sin(dec * Rad)) / (Math.Cos(lat * Rad) * Math.Cos(dec * Rad));
            if (!(cos is >= -1 and <= 1)) return null;
            var minutes = Math.Acos(cos) / Rad * 4;
            t = midnight.AddMinutes(720 - 4 * lon - eq + (before ? -minutes : minutes));
        }
        return t;
    }
}

/// <summary>
/// Prayer times worked out on this PC from the sun's position: no internet, no timetable. The rules and each method's
/// numbers are the published ones; mosques may differ by some minutes, so every time can be corrected by hand.
/// </summary>
internal static class PrayerTimes
{
    internal static readonly PrayerMethod[] Methods =
    [
        new("mwl", "Muslim World League", 18, 17, 0, [0, 0, 1, 0, 0, 0]),
        new("makkah", "Umm al-Qura, Makkah", 18.5, 0, 90, null, "SA"),
        new("egypt", "Egyptian General Authority", 19.5, 17.5, 0, [0, 0, 1, 0, 0, 0], "EG SD LY SY LB IQ"),
        new("karachi", "University of Islamic Sciences, Karachi", 18, 18, 0, [0, 0, 1, 0, 0, 0], "PK IN BD AF"),
        new("isna", "ISNA, North America", 15, 15, 0, [0, 0, 1, 0, 0, 0], "US CA"),
        new("dubai", "Dubai", 18.2, 18.2, 0, [0, -3, 3, 3, 3, 0], "AE"),
        new("kuwait", "Kuwait", 18, 17.5, 0, null, "KW"),
        new("qatar", "Qatar", 18, 0, 90, null, "QA"),
        new("turkey", "Diyanet, Türkiye", 18, 17, 0, [0, -7, 5, 4, 7, 0], "TR"),
        new("singapore", "Singapore, Malaysia, Indonesia", 20, 18, 0, [0, 0, 1, 0, 0, 0], "SG MY ID BN"),
    ];

    /// <summary>The method chosen, or for "auto" the one used in Windows' region. Unknown values are automatic.</summary>
    internal static PrayerMethod MethodFor(string? id, string region) =>
        Methods.FirstOrDefault(m => m.Id == id)
        ?? Methods.FirstOrDefault(m => region.Length == 2 && m.Regions.Contains(region, StringComparison.OrdinalIgnoreCase))
        ?? Methods[0];

    /// <summary>
    /// The six times of a day in UTC, or null where the sun does not rise or set that day. <paramref name="shadow"/> is 1,
    /// or 2 for the Hanafi Asr. Where the night never gets dark enough, Fajr and Isha take a share of the night instead.
    /// </summary>
    internal static DateTime[]? Day(DateTime date, double lat, double lon, PrayerMethod method, int shadow, IReadOnlyList<int>? corrections = null)
    {
        if (!(Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180)) return null;
        if (SunMath.Passes(date, lat, lon, _ => SunMath.Rise, true) is not { } rise || SunMath.Passes(date, lat, lon, _ => SunMath.Rise, false) is not { } set) return null;
        if (SunMath.Passes(date, lat, lon, dec => Math.Atan(1 / (shadow + Math.Tan(Math.Abs(lat - dec) * SunMath.Rad))) / SunMath.Rad, false) is not { } asr) return null;
        var night = TimeSpan.FromDays(1) - (set - rise);
        var share = night / (Math.Abs(lat) > 48 ? 7 : 2);
        var fajr = SunMath.Passes(date, lat, lon, _ => -method.Fajr, true);
        if (fajr is null || fajr < rise - share) fajr = rise - share;
        DateTime isha;
        if (method.IshaMinutes > 0) isha = set.AddMinutes(method.IshaMinutes + (method.Id == "makkah" && Hijri(date, 0)?.Month == 9 ? 30 : 0));
        else
        {
            var dark = SunMath.Passes(date, lat, lon, _ => -method.Isha, false);
            isha = dark is null || dark > set + share ? set + share : dark.Value;
        }
        DateTime[] times = [fajr.Value, rise, SunMath.Noon(date, lon), asr, set, isha];
        for (var i = 0; i < times.Length; i++)
        {
            var add = method.Adjust?[i] ?? 0;
            if (corrections is not null && i < corrections.Count) add += Math.Clamp(corrections[i], -60, 60);
            times[i] = Minute(times[i]).AddMinutes(add);
        }
        return times;
    }

    private static DateTime Minute(DateTime t) => new((t.Ticks + TimeSpan.TicksPerMinute / 2) / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute, t.Kind);

    /// <summary>
    /// A day's times on a clock. Where the clock runs a day ahead of the sun's own time (Samoa, Tonga), the times worked
    /// out for a date fall on the next one there, so they are worked out for the date whose noon falls on this one.
    /// </summary>
    internal static DateTime[]? OnClock(DateTime date, Func<DateTime, DateTime[]?> day, TimeZoneInfo zone)
    {
        DateTime[]? There(DateTime d) => day(d) is { } utc ? Array.ConvertAll(utc, t => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(t, zone), DateTimeKind.Local)) : null;
        var times = There(date);
        var off = times is null ? 0 : (times[(int)Prayer.Dhuhr].Date - date).Days;
        return off == 0 ? times : There(date.AddDays(-off));
    }

    /// <summary>
    /// The prayer after <paramref name="now"/> (never sunrise), looking from yesterday, whose Isha can fall after midnight in
    /// the far north, to tomorrow's Fajr; and the one whose time began last.
    /// </summary>
    internal static ((Prayer Prayer, DateTime At)? Last, (Prayer Prayer, DateTime At)? Next) Around(DateTime now, Func<DateTime, DateTime[]?> day)
    {
        (Prayer, DateTime)? last = null;
        for (var d = -1; d <= 1; d++)
        {
            if (day(now.Date.AddDays(d)) is not { } times) continue;
            for (var i = 0; i < times.Length; i++)
            {
                if ((Prayer)i == Prayer.Sunrise) continue;
                if (times[i] > now) return (last, ((Prayer)i, times[i]));
                last = ((Prayer)i, times[i]);
            }
        }
        return (last, null);
    }

    internal static string Name(Prayer p, DayOfWeek day) => p == Prayer.Dhuhr && day == DayOfWeek.Friday ? "Jumuah" : p.ToString();

    /// <summary>"in 2 h 10 min", "in 9 min", "now".</summary>
    internal static string In(TimeSpan left)
    {
        var m = (int)Math.Ceiling(left.TotalMinutes);
        return m <= 0 ? "now" : m < 60 ? $"in {m} min" : m % 60 == 0 ? $"in {m / 60} h" : $"in {m / 60} h {m % 60} min";
    }

    /// <summary>The place lies so far east or west that the PC's clock is hardly its own.</summary>
    internal static bool FarZone(double lon, TimeSpan offset)
    {
        var apart = Math.Abs(lon / 15 - offset.TotalHours) % 24;
        return Math.Min(apart, 24 - apart) > 3.2;   // western China keeps its clock almost three hours ahead of the sun
    }

    private static readonly UmAlQuraCalendar UmmAlQura = new();
    private static readonly string[] Months =
        ["Muharram", "Safar", "Rabi I", "Rabi II", "Jumada I", "Jumada II", "Rajab", "Shaban", "Ramadan", "Shawwal", "Dhu al-Qidah", "Dhu al-Hijjah"];

    /// <summary>The Hijri date by the Umm al-Qura calendar, moved by a day where the moon is sighted locally. Null outside its years.</summary>
    internal static (int Day, int Month, int Year, string Text)? Hijri(DateTime date, int shift)
    {
        var d = date.Date.AddDays(Math.Clamp(shift, -2, 2));
        if (d < UmmAlQura.MinSupportedDateTime || d > UmmAlQura.MaxSupportedDateTime) return null;
        int day = UmmAlQura.GetDayOfMonth(d), month = UmmAlQura.GetMonth(d), year = UmmAlQura.GetYear(d);
        return (day, month, year, $"{day} {Months[month - 1]} {year}");
    }

    /// <summary>"21.49, 39.19" as typed: two numbers in range, or null.</summary>
    internal static (double Lat, double Lon)? Coordinates(string? text)
    {
        var parts = (text ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2) return null;
        var ok = double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) & double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon);
        return ok && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 ? (lat, lon) : null;
    }

    /// <summary>"0 2 0 0 -3" as typed: minutes for Fajr, Dhuhr, Asr, Maghrib, Isha. Null when it is anything else.</summary>
    internal static int[]? Corrections(string? text)
    {
        var parts = (text ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 5) return null;
        var five = new int[5];
        for (var i = 0; i < 5; i++)
            if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out five[i]) || Math.Abs(five[i]) > 60) return null;
        return five;
    }
}

/// <summary>The prayer times for the owner's place and choices, kept for the days asked about.</summary>
internal static class Prayers
{
    private static PrayerSettings S => Hub.Settings.Prayer;
    private static string _key = "";
    private static readonly Dictionary<DateTime, DateTime[]?> Kept = [];

    /// <summary>The place typed for prayer times, or the weather's.</summary>
    internal static (double Lat, double Lon, string Name)? Place
    {
        get
        {
            if (S.Lat is { } lat && S.Lon is { } lon && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180)
                return (lat, lon, string.Create(CultureInfo.InvariantCulture, $"{lat:0.##}, {lon:0.##}"));
            var p = Hub.Settings.Privacy;
            return p.WeatherPlace.Length > 0 ? (p.WeatherLat, p.WeatherLon, p.WeatherPlace) : null;
        }
    }

    internal static PrayerMethod Method
    {
        get
        {
            string region;
            try { region = RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { region = ""; }
            return PrayerTimes.MethodFor(S.Method, region);
        }
    }

    /// <summary>The six times of a day on this PC's clock. Null without a place, or where the sun does not set.</summary>
    internal static DateTime[]? On(DateTime date)
    {
        if (Place is not { } place) return null;
        var c = S.Corrections;
        int[] six = c.Count == 5 ? [c[0], 0, c[1], c[2], c[3], c[4]] : [];
        var key = $"{place.Lat}|{place.Lon}|{Method.Id}|{S.Hanafi}|{string.Join(' ', six)}|{TimeZoneInfo.Local.Id}";
        if (key != _key || Kept.Count > 12) { Kept.Clear(); _key = key; }
        if (Kept.TryGetValue(date.Date, out var known)) return known;
        return Kept[date.Date] = PrayerTimes.OnClock(date.Date, d => PrayerTimes.Day(d, place.Lat, place.Lon, Method, S.Hanafi ? 2 : 1, six), TimeZoneInfo.Local);
    }

    internal static ((Prayer Prayer, DateTime At)? Last, (Prayer Prayer, DateTime At)? Next) Around(DateTime now) => PrayerTimes.Around(now, On);

    internal static string Time(DateTime at) => Fmt.Time(at, Hub.Settings.General.Use24Hour);
}
