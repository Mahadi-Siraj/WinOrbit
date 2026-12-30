using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class WeatherThreadTests
{
    private static readonly DateTime Noon = new(2026, 7, 1, 12, 0, 0);
    private static WeatherHour Hour(int i, double t, int rain = 0, int code = 0) => new(Noon.AddHours(i), t, code, true, rain);

    [Theory]
    [InlineData(-50, 0)]
    [InlineData(15, 0)]
    [InlineData(255, 12)]     // the middle of a line from 15 to 495
    [InlineData(9999, 24)]
    public void The_pointer_finds_the_nearest_hour(double x, int hour) => Assert.Equal(hour, WeatherThread.Nearest(x, 510, 25, false));

    [Fact]
    public void In_the_week_a_whole_column_is_its_day()
    {
        Assert.Equal(0, WeatherThread.Nearest(1, 700, 7, true));
        Assert.Equal(0, WeatherThread.Nearest(99, 700, 7, true));
        Assert.Equal(1, WeatherThread.Nearest(101, 700, 7, true));
        Assert.Equal(6, WeatherThread.Nearest(700, 700, 7, true));
        Assert.Equal(-1, WeatherThread.Nearest(10, 700, 0, true));
    }

    [Fact]
    public void Just_under_zero_is_not_minus_zero()
    {
        using var json = System.Text.Json.JsonDocument.Parse("""{"current":{"temperature_2m":-0.3,"apparent_temperature":-2.4,"wind_speed_10m":1,"weather_code":0},"daily":{"time":["2026-12-30"],"temperature_2m_max":[-0.0],"temperature_2m_min":[-0.4],"weather_code":[0]}}""");
        var r = WeatherService.Parse(json.RootElement);
        Assert.Equal("0", $"{r.Temperature:0}");
        Assert.Equal(-2.4, r.Feels);
        Assert.Equal("0 0", $"{r.Days[0].Max:0} {r.Days[0].Min:0}");
    }

    [Fact]
    public void The_curve_never_shows_a_temperature_the_forecast_does_not_have()
    {
        double[] y = [10, 10, 14, 30, 30, 12, 5, 5, 6];
        var m = WeatherThread.Slopes(y);
        for (var i = 1; i < y.Length; i++)
            for (var t = 0.0; t <= 1; t += 0.05)
            {
                double a = y[i - 1], b = a + m[i - 1] / 3, d = y[i], c = d - m[i] / 3, u = 1 - t;
                var at = u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
                Assert.InRange(at, Math.Min(a, d) - 1e-9, Math.Max(a, d) + 1e-9);
            }
        Assert.Empty(WeatherThread.Slopes([]));
        Assert.Single(WeatherThread.Slopes([3]));
    }

    [Fact]
    public void Frost_is_blue_and_a_heatwave_is_red()
    {
        var cold = WeatherThread.Heat(-30);
        var hot = WeatherThread.Heat(45);
        Assert.True(cold.B > cold.R);
        Assert.True(hot.R > hot.B + 100);
        Assert.Equal(WeatherThread.Heat(-10), cold);
        Assert.Equal(cold, WeatherThread.Heat(double.NaN));
        for (var t = -15.0; t < 45; t += 0.5)   // no jumps on the way
            Assert.True(Math.Abs(WeatherThread.Heat(t).R - WeatherThread.Heat(t + 0.5).R) < 14);
    }

    [Fact]
    public void A_screen_reader_hears_the_day()
    {
        var words = WeatherThread.DayWords([Hour(0, 20), Hour(1, 24), Hour(2, double.NaN), Hour(3, 15, 60, 61)], true);
        Assert.Contains("highest 24° at 13:00", words);
        Assert.Contains("lowest 15° at 15:00", words);
        Assert.Contains("rain most likely at 15:00, 60%", words);
        Assert.Contains("hardly any rain", WeatherThread.DayWords([Hour(0, 20), Hour(1, 24)], false));
        Assert.Contains("1 PM", WeatherThread.DayWords([Hour(0, 20), Hour(1, 24)], false), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("The next hours are not known", WeatherThread.DayWords([Hour(0, double.NaN)], true));
    }

    [Fact]
    public void The_page_tells_about_the_hour_looked_at()
    {
        var p = new PrivacySettings { WeatherPlace = "London" };
        var r = new WeatherReport { Temperature = 21, Feels = 19, Wind = 8, Humidity = 40, Hours = [Hour(0, 21), Hour(14, 11.6, 35, 71)] };
        Assert.Equal("LONDON", WeatherGlimpse.Now(r, p, true, true).Label);
        Assert.Contains("40%", WeatherGlimpse.Now(r, p, true, true).Small);
        Assert.DoesNotContain("40%", WeatherGlimpse.Now(r, p, true, false).Small);
        var later = WeatherGlimpse.Of(r.Hours[1], r, true);
        Assert.Equal("12°", later.Big);
        Assert.EndsWith("02:00", later.Label);
        Assert.DoesNotContain("TODAY", later.Label);
        Assert.Equal("35% chance of snow", later.Small);
        Assert.Equal("–", WeatherGlimpse.Of(Hour(1, double.NaN), r, true).Big);
    }

    [Fact]
    public void A_day_without_sun_times_or_rain_says_less_instead_of_nonsense()
    {
        var p = new PrivacySettings();
        Assert.Equal("", WeatherGlimpse.Of(new WeatherDay(Noon.Date, 5, 9, 3), true, false).Small);
        Assert.Equal("Dry · sun 05:10–20:40", WeatherGlimpse.Of(new WeatherDay(Noon.Date, 5, 9, 0, 0, Noon.Date.AddMinutes(310), Noon.Date.AddMinutes(1240)), true, true).Small);
        Assert.Equal("Dry", WeatherGlimpse.Of(new WeatherDay(Noon.Date, 5, 9, 0, 0, DateTime.MinValue, DateTime.MinValue), true, true).Small);
    }

    [Fact]
    public void A_sunset_the_forecast_left_out_is_not_announced()
    {
        var day = new DateTime(2026, 12, 30);
        string? Event(DateTime sunrise, DateTime sunset) => WinOrbit.Island.WeatherGlimpse.SunEvent(
            new WeatherReport { Days = [new WeatherDay(day, 0, 0, 0, Sunrise: sunrise, Sunset: sunset)] }, true);
        Assert.Null(Event(day.AddHours(7), DateTime.MinValue));
        Assert.Null(Event(DateTime.MinValue, DateTime.MinValue));
        Assert.NotNull(Event(day.AddHours(7), day.AddHours(16)));
    }
}
