using WinOrbit.Services;
using WinOrbit.Skylight;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>Checked against events whose dates and places are known.</summary>
public sealed class SkyMathTests
{
    private static DateTime Utc(int y, int mo, int d, int h, int mi = 0) => new(y, mo, d, h, mi, 0, DateTimeKind.Utc);
    private static Aim Sun(DateTime t) => MoonMath.Longitudes(t).Sun * Aim.Rad is var l ? Aim.Ecliptic(Math.Cos(l), Math.Sin(l), 0) : default;

    [Fact]
    public void Jupiter_and_Saturn_met_in_December_2020()
    {
        double Apart(DateTime t) => SkyMath.Planet(Wanderer.Jupiter, t).From(SkyMath.Planet(Wanderer.Saturn, t));
        Assert.InRange(Apart(Utc(2020, 12, 21, 18)), 0, 0.3);
        Assert.InRange(Apart(Utc(2020, 6, 21, 18)), 4, 8);
    }

    [Fact]
    public void Venus_crossed_the_sun_in_June_2012() => Assert.InRange(SkyMath.Planet(Wanderer.Venus, Utc(2012, 6, 6, 1, 30)).From(Sun(Utc(2012, 6, 6, 1, 30))), 0, 0.4);

    [Theory]
    [InlineData(2020, 10, 13)]
    [InlineData(2025, 1, 16)]
    public void Mars_stood_opposite_the_sun(int y, int m, int d) => Assert.InRange(SkyMath.Planet(Wanderer.Mars, Utc(y, m, d, 12)).From(Sun(Utc(y, m, d, 12))), 173, 180);

    [Fact]
    public void The_moon_covered_the_sun_over_Mexico_in_April_2024()
    {
        var sky = new SkyMath(Utc(2024, 4, 8, 18, 17), 25.3, -104.1);   // the middle of the total eclipse
        Assert.InRange(sky.Sun.From(sky.Moon), 0, 0.35);
        Assert.InRange(sky.Sun.Height, 67, 72);
    }

    [Fact]
    public void The_sun_agrees_with_the_prayer_times()
    {
        foreach (var (lat, lon) in new[] { (51.5, -0.1), (-33.9, 151.2), (0.0, 0.0), (78.2, 15.6) })
            for (var h = 0; h < 24; h += 3)
                Assert.Equal(SunMath.Altitude(Utc(2026, 5, 9, h), lat, lon), new SkyMath(Utc(2026, 5, 9, h), lat, lon).Sun.Height, 6);
    }

    [Fact]
    public void The_sun_goes_from_east_to_west()
    {
        var day = new DateTime(2026, 3, 20);
        var noon = SunMath.Noon(day, 0);
        Assert.InRange(new SkyMath(noon.AddHours(-6), 51.5, 0).Sun.Bearing, 87, 93);
        Assert.InRange(new SkyMath(noon, 51.5, 0).Sun.Bearing, 179, 181);
        Assert.InRange(new SkyMath(noon.AddHours(6), 51.5, 0).Sun.Bearing, 267, 273);
        Assert.True(new SkyMath(noon, 51.5, 0).South);
        Assert.False(new SkyMath(noon, -33.9, 0).South);
        Assert.Equal(0, new SkyMath(noon, 51.5, 0).Hour, 0.1);
    }

    [Fact]
    public void The_pole_star_stands_as_high_as_the_place_is_north()
    {
        var polaris = Aim.Star(37.95, 89.264);
        for (var h = 0; h < 24; h += 5)
        {
            var at = new SkyMath(Utc(2026, 1, 1, h), 51.5, 0).Over(polaris);
            Assert.InRange(at.Height, 50.7, 52.3);
            Assert.InRange(Math.Abs(SkyMath.Wrap(at.Bearing)), 0, 1.3);
        }
    }

    [Fact]
    public void Sirius_is_highest_at_midnight_around_new_year()
    {
        var at = new SkyMath(Utc(2026, 1, 1, 0, 3), 51.5, 0).Over(Aim.Star(6.7525 * 15, -16.716));
        Assert.InRange(at.Bearing, 176, 184);
        Assert.InRange(at.Height, 21, 22.2);
    }

    [Fact]
    public void Behind_undoes_over()
    {
        var sky = new SkyMath(Utc(2026, 8, 3, 21, 17), 41, 29);
        var star = Aim.Star(210, -37);
        Assert.InRange(sky.Behind(sky.Over(star)).From(star), 0, 1e-5);
    }

    [Fact]
    public void Wrap_keeps_half_a_turn_each_way()
    {
        Assert.Equal(-170, SkyMath.Wrap(190));
        Assert.Equal(170, SkyMath.Wrap(-190));
        Assert.Equal(0, SkyMath.Wrap(720));
    }
}
