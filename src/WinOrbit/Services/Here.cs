using System.Globalization;
using WinOrbit.Launcher;

namespace WinOrbit.Services;

/// <summary>Where this PC is, as far as the owner has said. For the sun, the moon and the sky; it never leaves the PC.</summary>
internal static class Here
{
    /// <summary>The place chosen in Settings › Your place, or the weather's.</summary>
    internal static (double Lat, double Lon, string Name)? Place
    {
        get
        {
            var s = Hub.Settings.Place;
            if (s.Lat is { } lat && s.Lon is { } lon && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180)
                return (lat, lon, s.Name.Length > 0 ? s.Name : string.Create(CultureInfo.InvariantCulture, $"{lat:0.##}, {lon:0.##}"));
            var p = Hub.Settings.Privacy;
            return p.WeatherPlace.Length > 0 ? (p.WeatherLat, p.WeatherLon, p.WeatherPlace) : null;
        }
    }

    /// <summary>What was typed: a well-known city, or latitude and longitude (the name is then empty). Null when it is neither.</summary>
    internal static (double Lat, double Lon, string Name)? Read(string? typed)
    {
        var text = (typed ?? "").Trim();
        if (PrayerTimes.Coordinates(text) is { } at) return (at.Lat, at.Lon, "");
        return WorldTime.Where(text) is { } city ? (city.Lat, city.Lon, CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.ToLowerInvariant())) : null;
    }
}
