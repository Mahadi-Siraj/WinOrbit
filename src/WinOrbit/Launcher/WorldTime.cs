using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WinOrbit.Launcher;

/// <summary>
/// "time in Tokyo", "dhaka time", "what time is it in New York" → the time there, from Windows' own time-zone
/// data (no network). Cities and countries come from a short table, then from the city names Windows lists in
/// each zone's display name ("(UTC+06:00) Dhaka").
/// </summary>
public static class WorldTime
{
    private static readonly (string Zone, string Names)[] Table =
    {
        ("UTC", "utc,gmt,zulu"),
        ("Hawaiian Standard Time", "honolulu,hawaii"),
        ("Alaskan Standard Time", "anchorage,alaska"),
        ("Pacific Standard Time", "los angeles,la,san francisco,seattle,vancouver,las vegas,california,pacific,pst,pdt"),
        ("US Mountain Standard Time", "phoenix,arizona"),
        ("Mountain Standard Time", "denver,calgary,edmonton,mst,mdt"),
        ("Central Standard Time", "chicago,dallas,houston,austin,texas,cst,cdt"),
        ("Central Standard Time (Mexico)", "mexico city,mexico"),
        ("Eastern Standard Time", "new york,nyc,boston,washington,washington dc,miami,atlanta,toronto,montreal,ottawa,est,edt"),
        ("Atlantic Standard Time", "halifax"),
        ("Newfoundland Standard Time", "st johns,newfoundland"),
        ("SA Pacific Standard Time", "bogota,lima,colombia,peru"),
        ("E. South America Standard Time", "sao paulo,rio de janeiro,rio,brasilia,brazil"),
        ("Argentina Standard Time", "buenos aires,argentina"),
        ("Pacific SA Standard Time", "santiago,chile"),
        ("GMT Standard Time", "london,uk,united kingdom,england,britain,scotland,edinburgh,manchester,dublin,ireland,lisbon,portugal"),
        ("W. Europe Standard Time", "berlin,germany,munich,frankfurt,amsterdam,netherlands,rome,italy,milan,vienna,austria,stockholm,sweden,oslo,norway,zurich,switzerland,cet,cest"),
        ("Romance Standard Time", "paris,france,madrid,spain,barcelona,brussels,belgium,copenhagen,denmark"),
        ("Central European Standard Time", "warsaw,poland,zagreb,croatia"),
        ("Central Europe Standard Time", "prague,czechia,budapest,hungary,belgrade,serbia"),
        ("GTB Standard Time", "athens,greece,bucharest,romania"),
        ("FLE Standard Time", "helsinki,finland,kyiv,kiev,ukraine,riga,tallinn,vilnius,sofia,bulgaria"),
        ("Turkey Standard Time", "istanbul,ankara,turkey"),
        ("Russian Standard Time", "moscow,st petersburg,russia"),
        ("Israel Standard Time", "jerusalem,tel aviv,israel"),
        ("Egypt Standard Time", "cairo,egypt"),
        ("South Africa Standard Time", "johannesburg,cape town,south africa"),
        ("W. Central Africa Standard Time", "lagos,nigeria"),
        ("E. Africa Standard Time", "nairobi,kenya,addis ababa,ethiopia"),
        ("Morocco Standard Time", "casablanca,morocco"),
        ("Arab Standard Time", "riyadh,saudi arabia,jeddah,mecca,kuwait,doha,qatar,bahrain"),
        ("Arabian Standard Time", "dubai,abu dhabi,uae,united arab emirates,muscat,oman"),
        ("Iran Standard Time", "tehran,iran"),
        ("Afghanistan Standard Time", "kabul,afghanistan"),
        ("Pakistan Standard Time", "karachi,lahore,islamabad,pakistan"),
        ("India Standard Time", "mumbai,delhi,new delhi,bangalore,bengaluru,kolkata,chennai,hyderabad,india,ist"),
        ("Sri Lanka Standard Time", "colombo,sri lanka"),
        ("Nepal Standard Time", "kathmandu,nepal"),
        ("Bangladesh Standard Time", "dhaka,chittagong,chattogram,sylhet,bangladesh"),
        ("Myanmar Standard Time", "yangon,myanmar"),
        ("SE Asia Standard Time", "bangkok,thailand,jakarta,indonesia,hanoi,ho chi minh,ho chi minh city,saigon,vietnam"),
        ("Singapore Standard Time", "singapore,kuala lumpur,malaysia,manila,philippines"),
        ("China Standard Time", "beijing,shanghai,shenzhen,guangzhou,china,hong kong"),
        ("Taipei Standard Time", "taipei,taiwan"),
        ("Tokyo Standard Time", "tokyo,osaka,kyoto,japan,jst"),
        ("Korea Standard Time", "seoul,korea,south korea"),
        ("W. Australia Standard Time", "perth"),
        ("Cen. Australia Standard Time", "adelaide"),
        ("E. Australia Standard Time", "brisbane"),
        ("AUS Eastern Standard Time", "sydney,melbourne,canberra,australia,aest,aedt"),
        ("New Zealand Standard Time", "auckland,wellington,new zealand"),
    };

    /// <summary>Where the best-known of these cities are, for their sunrise and sunset. A country has no one place.</summary>
    private static readonly Dictionary<string, (double Lat, double Lon)> Spots = new()
    {
        ["honolulu"] = (21.31, -157.86), ["anchorage"] = (61.22, -149.9), ["los angeles"] = (34.05, -118.24), ["la"] = (34.05, -118.24), ["san francisco"] = (37.77, -122.42),
        ["seattle"] = (47.61, -122.33), ["vancouver"] = (49.28, -123.12), ["las vegas"] = (36.17, -115.14), ["phoenix"] = (33.45, -112.07), ["denver"] = (39.74, -104.99),
        ["calgary"] = (51.05, -114.07), ["edmonton"] = (53.55, -113.49), ["chicago"] = (41.88, -87.63), ["dallas"] = (32.78, -96.8), ["houston"] = (29.76, -95.37),
        ["austin"] = (30.27, -97.74), ["mexico city"] = (19.43, -99.13), ["new york"] = (40.71, -74.01), ["nyc"] = (40.71, -74.01), ["boston"] = (42.36, -71.06),
        ["washington"] = (38.91, -77.04), ["washington dc"] = (38.91, -77.04), ["miami"] = (25.76, -80.19), ["atlanta"] = (33.75, -84.39), ["toronto"] = (43.65, -79.38),
        ["montreal"] = (45.5, -73.57), ["ottawa"] = (45.42, -75.7), ["halifax"] = (44.65, -63.57), ["bogota"] = (4.71, -74.07), ["lima"] = (-12.05, -77.04),
        ["sao paulo"] = (-23.55, -46.63), ["rio de janeiro"] = (-22.91, -43.17), ["buenos aires"] = (-34.6, -58.38), ["santiago"] = (-33.45, -70.67),
        ["london"] = (51.51, -0.13), ["edinburgh"] = (55.95, -3.19), ["manchester"] = (53.48, -2.24), ["dublin"] = (53.35, -6.26), ["lisbon"] = (38.72, -9.14),
        ["berlin"] = (52.52, 13.41), ["munich"] = (48.14, 11.58), ["frankfurt"] = (50.11, 8.68), ["amsterdam"] = (52.37, 4.9), ["rome"] = (41.9, 12.5), ["milan"] = (45.46, 9.19),
        ["vienna"] = (48.21, 16.37), ["stockholm"] = (59.33, 18.07), ["oslo"] = (59.91, 10.75), ["zurich"] = (47.38, 8.54), ["paris"] = (48.86, 2.35), ["madrid"] = (40.42, -3.7),
        ["barcelona"] = (41.39, 2.17), ["brussels"] = (50.85, 4.35), ["copenhagen"] = (55.68, 12.57), ["warsaw"] = (52.23, 21.01), ["prague"] = (50.08, 14.44),
        ["budapest"] = (47.5, 19.04), ["athens"] = (37.98, 23.73), ["bucharest"] = (44.43, 26.1), ["helsinki"] = (60.17, 24.94), ["kyiv"] = (50.45, 30.52), ["istanbul"] = (41.01, 28.98),
        ["ankara"] = (39.93, 32.86), ["moscow"] = (55.76, 37.62), ["jerusalem"] = (31.77, 35.21), ["tel aviv"] = (32.09, 34.78), ["cairo"] = (30.04, 31.24),
        ["johannesburg"] = (-26.2, 28.05), ["cape town"] = (-33.92, 18.42), ["lagos"] = (6.52, 3.38), ["nairobi"] = (-1.29, 36.82), ["addis ababa"] = (9.03, 38.74),
        ["casablanca"] = (33.57, -7.59), ["riyadh"] = (24.71, 46.68), ["jeddah"] = (21.49, 39.19), ["mecca"] = (21.39, 39.86), ["kuwait"] = (29.38, 47.98), ["doha"] = (25.29, 51.53),
        ["dubai"] = (25.2, 55.27), ["abu dhabi"] = (24.45, 54.38), ["muscat"] = (23.59, 58.38), ["tehran"] = (35.69, 51.39), ["kabul"] = (34.56, 69.21), ["karachi"] = (24.86, 67.0),
        ["lahore"] = (31.55, 74.34), ["islamabad"] = (33.68, 73.05), ["mumbai"] = (19.08, 72.88), ["delhi"] = (28.61, 77.21), ["new delhi"] = (28.61, 77.21),
        ["bangalore"] = (12.97, 77.59), ["bengaluru"] = (12.97, 77.59), ["kolkata"] = (22.57, 88.36), ["chennai"] = (13.08, 80.27), ["hyderabad"] = (17.39, 78.49),
        ["colombo"] = (6.93, 79.85), ["kathmandu"] = (27.72, 85.32), ["dhaka"] = (23.81, 90.41), ["yangon"] = (16.87, 96.2), ["bangkok"] = (13.76, 100.5), ["jakarta"] = (-6.2, 106.85),
        ["hanoi"] = (21.03, 105.85), ["ho chi minh city"] = (10.82, 106.63), ["singapore"] = (1.35, 103.82), ["kuala lumpur"] = (3.14, 101.69), ["manila"] = (14.6, 120.98),
        ["beijing"] = (39.9, 116.41), ["shanghai"] = (31.23, 121.47), ["hong kong"] = (22.32, 114.17), ["taipei"] = (25.03, 121.57), ["tokyo"] = (35.68, 139.69), ["osaka"] = (34.69, 135.5),
        ["kyoto"] = (35.01, 135.77), ["seoul"] = (37.57, 126.98), ["perth"] = (-31.95, 115.86), ["adelaide"] = (-34.93, 138.6), ["brisbane"] = (-27.47, 153.03),
        ["sydney"] = (-33.87, 151.21), ["melbourne"] = (-37.81, 144.96), ["canberra"] = (-35.28, 149.13), ["auckland"] = (-36.85, 174.76), ["wellington"] = (-41.29, 174.78),
    };

    /// <summary>Where a city is, when it is one of those above.</summary>
    internal static (double Lat, double Lon)? Where(string city) => Spots.TryGetValue(Key(city), out var at) ? at : null;
    internal static IEnumerable<KeyValuePair<string, (double Lat, double Lon)>> AllSpots => Spots;

    internal static IEnumerable<string> TableZones => Table.Select(t => t.Zone);

    private static readonly Regex[] Forms =
    {
        new(@"^(?:what(?:'s| is)? )?(?:the )?(?:current )?time(?: is it)? in (?<p>.+?)\??$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"^(?<p>.+?) time$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"^time (?<p>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
    };

    /// <summary>The place asked about, or null when the text isn't a time question.</summary>
    internal static string? Place(string query)
    {
        var q = Regex.Replace(query.Trim(), @"\s+", " ");
        if (q.Length is < 6 or > 60) return null;
        foreach (var re in Forms)
            if (re.Match(q) is { Success: true } m) return m.Groups["p"].Value.Trim();
        return null;
    }

    private static string Key(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var b = new StringBuilder();
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        return Regex.Replace(b.ToString(), @"\s+", " ").Trim();
    }

    /// <summary>The zone for a city, country or abbreviation ("São Paulo", "sao paulo", "Japan", "PST"), or null.</summary>
    internal static (TimeZoneInfo Zone, string Name)? Zone(string place)
    {
        var key = Key(place);
        if (key.Length < 2) return null;
        foreach (var (zone, names) in Table)
            if (names.Split(',').Any(n => n == key))
                try { return (TimeZoneInfo.FindSystemTimeZoneById(zone), Title(place, key)); } catch { /* this Windows lacks the zone: look on in its own list */ }
        // Windows' own list: "(UTC+06:00) Dhaka", "(UTC+03:00) Kuwait, Riyadh".
        if (key.Length < 4) return null;
        foreach (var tz in TimeZoneInfo.GetSystemTimeZones())
        {
            var close = tz.DisplayName.IndexOf(')');
            var cities = close >= 0 ? tz.DisplayName[(close + 1)..] : tz.DisplayName;
            foreach (var c in cities.Split(','))
                if (Key(c) == key) return (tz, c.Trim());
        }
        return null;
    }

    /// <summary>Written in capitals. Other short names are names: Rome, Oslo, Lima.</summary>
    private static readonly HashSet<string> Capitals = [.. "utc gmt la nyc uk uae pst pdt mst mdt cst cdt est edt cet cest ist jst aest aedt".Split(' ')];

    private static string Title(string typed, string key) =>
        Capitals.Contains(key) ? typed.Trim().ToUpperInvariant() : CultureInfo.CurrentCulture.TextInfo.ToTitleCase(typed.Trim().ToLower(CultureInfo.CurrentCulture));

    /// <summary>"3 h ahead of you", "5 h 30 min behind you", "same time as you".</summary>
    internal static string Relative(TimeSpan diff)
    {
        if (diff == TimeSpan.Zero) return Lang.T("same time as you");
        var text = Services.Fmt.Length((int)diff.Duration().TotalMinutes);
        return diff > TimeSpan.Zero ? Lang.F($"{text} ahead of you") : Lang.F($"{text} behind you");
    }

    internal static LauncherItem? Item(string query)
    {
        if (Place(query) is not { } place || Zone(place) is not { } found) return null;
        var utc = DateTime.UtcNow;
        var there = TimeZoneInfo.ConvertTimeFromUtc(utc, found.Zone);
        var diff = found.Zone.GetUtcOffset(utc) - TimeZoneInfo.Local.GetUtcOffset(utc);
        var time = Services.Fmt.Said(there, Hub.Settings.General.Use24Hour);
        var day = Services.Fmt.On(there, "ddd d MMM");
        var title = Lang.F($"{time} in {found.Name}");
        var copy = $"{title} ({day})";
        return new LauncherItem
        {
            Kind = ItemKind.Calc, Key = "time", Title = title, Subtitle = Lang.F($"{day} · {Relative(diff)} · Enter copies"), Glyph = Design.Glyph.Globe, Score = 10_000, Copies = true,
            Run = () => System.Windows.Clipboard.SetText(copy)
        };
    }
}
