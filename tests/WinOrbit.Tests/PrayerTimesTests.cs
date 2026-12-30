using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class PrayerTimesTests
{
    [Theory]
    [InlineData("2026-12-29 08:00", "2027-01-01 12:00")]   // a Tuesday
    [InlineData("2027-01-01 08:00", "2027-01-01 12:00")]   // Friday, still ahead
    [InlineData("2027-01-01 13:00", "2027-01-08 12:00")]   // Friday, over
    public void Jumuah_is_the_next_Fridays_midday_prayer(string now, string then)
    {
        static DateTime At(string s) => DateTime.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        static DateTime[] Day(DateTime d) => [d.AddHours(5), d.AddHours(6), d.AddHours(12), d.AddHours(15), d.AddHours(17), d.AddHours(19)];
        Assert.Equal(At(then), PrayerCommand.NextJumuah(At(now), Day));
    }

    private static PrayerMethod M(string id) => PrayerTimes.MethodFor(id, "");

    private static string[] Local(DateTime[]? day, double offset) =>
        day!.Select(t => t.AddHours(offset).ToString("H:mm", System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    /// <summary>The timetables the open-source Adhan libraries are checked against (Raleigh, North Carolina).</summary>
    [Fact]
    public void Known_timetables_come_out_right()
    {
        var summer = PrayerTimes.Day(new DateTime(2015, 7, 12), 35.7750, -78.6336, M("isna"), 2);
        Assert.Equal(new[] { "4:42", "6:08", "13:21", "18:22", "20:32", "21:57" }, Local(summer, -4));

        var winter = PrayerTimes.Day(new DateTime(2015, 12, 1), 35.7750, -78.6336, M("mwl"), 1);
        Assert.Equal(new[] { "5:35", "7:06", "12:05", "14:42", "17:01", "18:26" }, Local(winter, -5));
    }

    [Theory]
    [InlineData(21.42, 39.83, "makkah")]
    [InlineData(-33.87, 151.21, "mwl")]
    [InlineData(51.51, -0.13, "mwl")]
    [InlineData(59.33, 18.07, "mwl")]
    [InlineData(1.35, 103.82, "singapore")]
    [InlineData(-18.14, 178.44, "mwl")]     // next to the date line
    public void The_times_are_in_order_on_every_day_of_the_year(double lat, double lon, string method)
    {
        for (var d = new DateTime(2027, 1, 1); d.Year == 2027; d = d.AddDays(1))
        {
            var t = PrayerTimes.Day(d, lat, lon, M(method), 1);
            Assert.NotNull(t);
            for (var i = 1; i < 6; i++) Assert.True(t[i] > t[i - 1], $"{d:d} {(Prayer)i}");
            Assert.True(t[5] - t[0] < TimeSpan.FromHours(24));
        }
    }

    [Fact]
    public void The_sun_really_is_at_the_horizon_at_sunrise_and_highest_at_noon()
    {
        var date = new DateTime(2026, 12, 25);
        var t = SunMath.Passes(date, 21.5, 39.2, _ => SunMath.Rise, true)!.Value;
        Assert.Equal(SunMath.Rise, SunMath.Altitude(t, 21.5, 39.2), 1);
        var noon = SunMath.Noon(date, 39.2);
        Assert.True(SunMath.Altitude(noon, 21.5, 39.2) > SunMath.Altitude(noon.AddMinutes(20), 21.5, 39.2));
        Assert.True(SunMath.Altitude(noon, 21.5, 39.2) > SunMath.Altitude(noon.AddMinutes(-20), 21.5, 39.2));
    }

    [Fact]
    public void Where_the_sun_does_not_set_there_are_no_times()
    {
        Assert.Null(PrayerTimes.Day(new DateTime(2026, 6, 21), 69.65, 18.96, M("mwl"), 1));
        Assert.Null(PrayerTimes.Day(new DateTime(2026, 6, 21), double.NaN, 18.96, M("mwl"), 1));
        Assert.Null(PrayerTimes.Day(new DateTime(2026, 6, 21), 95, 0, M("mwl"), 1));
    }

    [Fact]
    public void Umm_al_Qura_waits_half_an_hour_longer_in_Ramadan()
    {
        var ramadan = PrayerTimes.Day(new DateTime(2026, 3, 1), 21.42, 39.83, M("makkah"), 1)!;
        var after = PrayerTimes.Day(new DateTime(2026, 4, 1), 21.42, 39.83, M("makkah"), 1)!;
        Assert.InRange((ramadan[5] - ramadan[4]).TotalMinutes, 119, 121);
        Assert.InRange((after[5] - after[4]).TotalMinutes, 89, 91);
    }

    [Fact]
    public void The_next_prayer_is_found_across_midnight_and_sunrise_is_not_one()
    {
        DateTime[]? Day(DateTime d) => [d.AddHours(5), d.AddHours(6.5), d.AddHours(12), d.AddHours(15), d.AddHours(18), d.AddHours(19.5)];
        var date = new DateTime(2026, 12, 25);
        var (last, next) = PrayerTimes.Around(date.AddHours(5.5), Day);
        Assert.Equal(Prayer.Fajr, last!.Value.Prayer);
        Assert.Equal(Prayer.Dhuhr, next!.Value.Prayer);
        (last, next) = PrayerTimes.Around(date.AddHours(23), Day);
        Assert.Equal(Prayer.Isha, last!.Value.Prayer);
        Assert.Equal((Prayer.Fajr, date.AddDays(1).AddHours(5)), next!.Value);
        (last, _) = PrayerTimes.Around(date.AddHours(1), Day);
        Assert.Equal((Prayer.Isha, date.AddDays(-1).AddHours(19.5)), last!.Value);
        Assert.Null(PrayerTimes.Around(date, _ => null).Next);
    }

    [Theory]
    [InlineData("auto", "SA", "makkah")]
    [InlineData("auto", "us", "isna")]
    [InlineData("auto", "SE", "mwl")]
    [InlineData("nonsense", "", "mwl")]
    [InlineData("egypt", "SA", "egypt")]
    public void Automatic_follows_the_region(string setting, string region, string method) =>
        Assert.Equal(method, PrayerTimes.MethodFor(setting, region).Id);

    [Fact]
    public void Corrections_move_their_own_time_only()
    {
        var date = new DateTime(2026, 12, 25);
        var plain = PrayerTimes.Day(date, 21.42, 39.83, M("makkah"), 1)!;
        var moved = PrayerTimes.Day(date, 21.42, 39.83, M("makkah"), 1, [0, 0, 3, 0, -2, 0])!;
        Assert.Equal(new[] { 0d, 0, 3, 0, -2, 0 }, moved.Zip(plain, (a, b) => (a - b).TotalMinutes));
    }

    [Fact]
    public void What_is_typed_is_read_or_refused()
    {
        Assert.Equal((21.49, 39.19), PrayerTimes.Coordinates("21.49, 39.19"));
        Assert.Equal((-33.9, 151.2), PrayerTimes.Coordinates(" -33.9 151.2 "));
        Assert.Null(PrayerTimes.Coordinates("Paris"));
        Assert.Null(PrayerTimes.Coordinates("91, 0"));
        Assert.Null(PrayerTimes.Coordinates("NaN, 0"));
        Assert.Equal(new[] { 0, 2, 0, 0, -3 }, PrayerTimes.Corrections("0 2 0 0 -3"));
        Assert.Null(PrayerTimes.Corrections("0 2 0"));
        Assert.Null(PrayerTimes.Corrections("0 2 0 0 99"));
    }

    [Fact]
    public void A_place_far_from_the_clock_is_noticed()
    {
        Assert.False(PrayerTimes.FarZone(39.8, TimeSpan.FromHours(3)));
        Assert.False(PrayerTimes.FarZone(75.9, TimeSpan.FromHours(8)));      // Kashgar on Beijing's time
        Assert.False(PrayerTimes.FarZone(-172, TimeSpan.FromHours(13)));     // Samoa, across the date line
        Assert.True(PrayerTimes.FarZone(151, TimeSpan.Zero));
    }

    [Fact]
    public void Hijri_dates()
    {
        Assert.Equal("1 Ramadan 1447", PrayerTimes.Hijri(new DateTime(2026, 2, 18), 0)!.Value.Text);
        Assert.Equal("2 Ramadan 1447", PrayerTimes.Hijri(new DateTime(2026, 2, 18), 1)!.Value.Text);
        Assert.Null(PrayerTimes.Hijri(new DateTime(2150, 1, 1), 0));
    }

    [Theory]
    [InlineData(130, "in 2 h 10 min")]
    [InlineData(60, "in 1 h")]
    [InlineData(8.2, "in 9 min")]
    [InlineData(0, "now")]
    public void Time_left_in_words(double minutes, string text) => Assert.Equal(text, PrayerTimes.In(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void Settings_from_before_still_load()
    {
        var s = JsonSerializer.Deserialize<AppSettings>("{}")!;
        Assert.False(s.Prayer.Remind);
        Assert.Equal("auto", s.Prayer.Method);
        Assert.Null(s.Place.Lat);
        Assert.Empty(s.Prayer.Corrections);
    }

    [Theory]
    [InlineData("next prayer", null)]
    [InlineData("prayer times", null)]
    [InlineData("Asr", Prayer.Asr)]
    [InlineData("when is maghrib?", Prayer.Maghrib)]
    [InlineData("iftar", Prayer.Maghrib)]
    [InlineData("dhuhr time", Prayer.Dhuhr)]
    [InlineData("jumuah", Prayer.Dhuhr)]
    public void The_launcher_understands(string typed, object? prayer) => Assert.Equal((true, (Prayer?)prayer), PrayerCommand.Read(typed));

    [Theory]
    [InlineData("prayer app")]
    [InlineData("asrock")]
    [InlineData("")]
    public void Other_words_stay_searches(string typed) => Assert.False(PrayerCommand.Read(typed).Is);

    [Fact]
    public void A_prayer_is_said_once_and_not_long_after()
    {
        var at = new DateTime(2026, 12, 25, 15, 0, 0);
        Assert.True(IslandWindow.PrayerDue(at, at, default));
        Assert.True(IslandWindow.PrayerDue(at, at.AddMinutes(9), default));
        Assert.False(IslandWindow.PrayerDue(at, at.AddMinutes(1), at));
        Assert.False(IslandWindow.PrayerDue(at, at.AddMinutes(10), default));   // WinOrbit was started later, or the PC slept
        Assert.False(IslandWindow.PrayerDue(null, at, default));
        // A reminder that stays also finds one that began while the PC slept, but none from before that.
        Assert.True(Reminders.PrayerDue(at, at.AddMinutes(-10), at.AddMinutes(20)));
        Assert.False(Reminders.PrayerDue(at, at.AddMinutes(1), at.AddMinutes(20)));
    }

    [Fact]
    public void A_clock_a_day_ahead_of_the_sun_still_gets_its_own_day()
    {
        var samoa = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(13), "t", "t");
        var date = new DateTime(2027, 3, 3);
        var times = PrayerTimes.OnClock(date, d => PrayerTimes.Day(d, -13.8, -171.8, PrayerTimes.Methods[0], 1), samoa)!;
        Assert.All(times, t => Assert.Equal(date, t.Date));
        var london = PrayerTimes.OnClock(date, d => PrayerTimes.Day(d, 51.5, -0.1, PrayerTimes.Methods[0], 1), TimeZoneInfo.Utc)!;
        Assert.Equal(PrayerTimes.Day(date, 51.5, -0.1, PrayerTimes.Methods[0], 1), london);
    }
}
