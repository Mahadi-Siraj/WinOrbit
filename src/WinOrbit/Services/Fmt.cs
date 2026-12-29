
namespace WinOrbit.Services;

/// <summary>Formatting helpers shared by widgets and the island.</summary>
public static class Fmt
{
    public static string Rate(double bytesPerSecond)
    {
        if (bytesPerSecond >= 1048576) return $"{bytesPerSecond / 1048576:0.0} MB/s";
        if (bytesPerSecond >= 1024) return $"{bytesPerSecond / 1024:0} KB/s";
        return $"{bytesPerSecond:0} B/s";
    }

    public static string Size(long bytes)
    {
        if (bytes >= 1073741824) return $"{bytes / 1073741824.0:0.0} GB";
        if (bytes >= 1048576) return $"{bytes / 1048576.0:0.0} MB";
        if (bytes >= 1024) return $"{bytes / 1024.0:0} KB";
        return $"{bytes} B";
    }

    /// <summary>"0:05", "12:34", "1:02:03".</summary>
    public static string Clock(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>"20 min", "1 h", "1 h 30 min".</summary>
    public static string Length(int minutes) =>
        minutes < 60 ? Lang.F($"{minutes} min") : minutes % 60 == 0 ? $"{minutes / 60} h" : Lang.F($"{minutes / 60} h {minutes % 60} min");

    public static string Uptime(TimeSpan t) => t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" : $"{t.Hours}h {t.Minutes}m";

    public static string Time(DateTime t, bool h24) => t.ToString(h24 ? "HH:mm" : "h:mm");

    /// <summary>The time with its minutes, whatever they are: "15:00", "3:00 PM".</summary>
    internal static string Exact(DateTime t, bool h24) => t.ToString(h24 ? "HH:mm" : "h:mm tt", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>A date in the culture's words, with what the language puts between them: "25 December", "25 de diciembre", "25. Dezember".</summary>
    public static string On(DateTime d, string pattern) => d.ToString(Joined(pattern, System.Globalization.CultureInfo.CurrentCulture.TwoLetterISOLanguageName), System.Globalization.CultureInfo.CurrentCulture);

    internal static string Joined(string pattern, string language) => language switch
    {
        "es" or "pt" => pattern.Replace("d MMMM", "d 'de' MMMM").Replace("MMMM yyyy", "MMMM 'de' yyyy"),
        "de" or "cs" => pattern.Replace("d MMM", "d. MMM"),
        _ => pattern
    };

    /// <summary>A time that isn't now, where half a day matters: "15:30", "3:30 PM" or, on the hour, "6 PM".</summary>
    /// <summary>The time as a clock shows it, by the 24-hour switch: "15:05" or "3:05".</summary>
    internal static string Clock(DateTime t) => t.ToString(Hub.Settings.General.Use24Hour ? "HH:mm" : "h:mm", System.Globalization.CultureInfo.InvariantCulture);

    public static string Said(DateTime t, bool h24) => t.ToString(h24 ? "HH:mm" : t.Minute == 0 ? "h tt" : "h:mm tt", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>The first day of the week everywhere in WinOrbit: your own choice, else the region's.</summary>
    internal static DayOfWeek FirstDay => FirstDayOf(Hub.Store?.Settings.General.WeekStart, System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek);

    internal static DayOfWeek FirstDayOf(string? chosen, DayOfWeek region) => chosen switch
    {
        "sunday" => DayOfWeek.Sunday,
        "monday" => DayOfWeek.Monday,
        "saturday" => DayOfWeek.Saturday,
        _ => region
    };

    /// <summary>
    /// The culture WinOrbit runs in: English everywhere (day and month names, AM/PM, numbers), whatever language
    /// Windows uses, so a clock never mixes "quarta-feira" with "It's 2:31 at night". Only the first day of the week,
    /// and whether 3/4 is in March or April, come from the user's region: they are about the calendar, not the language.
    /// </summary>
    public static System.Globalization.CultureInfo English(System.Globalization.CultureInfo region)
    {
        var c = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.GetCultureInfo("en-US").Clone();
        c.DateTimeFormat.FirstDayOfWeek = region.DateTimeFormat.FirstDayOfWeek;
        var written = region.DateTimeFormat.ShortDatePattern;
        if (written.IndexOf('d') is >= 0 and var d && d < written.IndexOf('M')) c.DateTimeFormat.ShortDatePattern = "d/M/yyyy";
        return System.Globalization.CultureInfo.ReadOnly(c);
    }

    /// <summary>
    /// The same in the language WinOrbit is set to: its names for days and months and its capital letters. Numbers and
    /// times keep the English form, because sizes, speeds and typed sums are written that way all over the app.
    /// </summary>
    public static System.Globalization.CultureInfo Spoken(System.Globalization.CultureInfo region, string language)
    {
        var english = English(region);
        if (language == "en") return english;
        System.Globalization.CultureInfo c;
        try { c = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.CreateSpecificCulture(language).Clone(); }
        catch (System.Globalization.CultureNotFoundException) { return english; }
        c.NumberFormat = (System.Globalization.NumberFormatInfo)english.NumberFormat.Clone();
        var d = c.DateTimeFormat; var e = english.DateTimeFormat;
        d.Calendar = new System.Globalization.GregorianCalendar();
        (d.FirstDayOfWeek, d.ShortDatePattern, d.ShortTimePattern, d.LongTimePattern) = (e.FirstDayOfWeek, e.ShortDatePattern, e.ShortTimePattern, e.LongTimePattern);
        (d.AMDesignator, d.PMDesignator, d.TimeSeparator, d.DateSeparator) = (e.AMDesignator, e.PMDesignator, e.TimeSeparator, e.DateSeparator);
        return System.Globalization.CultureInfo.ReadOnly(c);
    }

    /// <summary>What somebody types in the launcher ("mar 3", "fri") is read as English, whatever the app shows.</summary>
    internal static System.Globalization.CultureInfo Typed
    {
        get
        {
            var now = System.Globalization.CultureInfo.CurrentCulture;
            return now.TwoLetterISOLanguageName == "en" ? now : field ??= English(now);
        }
    }
}
