using System.Text.Json;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Skylight;
using WinOrbit.Wallpaper;
using Xunit;
using Sky = WinOrbit.Skylight.Skylight;

namespace WinOrbit.Tests;

public sealed class SkylightTests
{
    private static DateTime Utc(int mo, int d, int h, int mi = 0) => new(2026, mo, d, h, mi, 0, DateTimeKind.Utc);
    private static readonly (double Lat, double Lon)[] Places = [(51.5, -0.1), (-33.9, 151.2), (1.3, 103.8), (69.6, 18.9), (35.8, -78.6)];

    [Fact]
    public void Where_a_light_lands_leads_back_to_it()
    {
        var sky = new SkyMath(Utc(3, 3, 9), 51.5, 0);
        var view = new SkyView(sky, 1920, 1080);
        foreach (var (x, y) in new[] { (30.0, 20.0), (960, 540), (1900, 800), (700, 850) })
        {
            var back = view.Place(view.Through(x, y))!.Value;
            Assert.Equal(x, back.X, 6);
            Assert.Equal(y, back.Y, 6);
        }
        Assert.Null(view.Place(Aim.At(view.Bearing + 180, 0)));
    }

    [Fact]
    public void The_sun_is_in_the_picture_whenever_it_is_up()
    {
        foreach (var (lat, lon) in Places)
            foreach (var month in new[] { 1, 3, 6, 9, 12 })
                for (var m = 0; m < 1440; m += 20)
                {
                    var sky = new SkyMath(Utc(month, 21, 0).AddMinutes(m), lat, lon);
                    if (sky.Sun.Height < 0) continue;
                    var at = new SkyView(sky, 1920, 1080).Place(sky.Sun);
                    Assert.True(at is { X: > 0 and < 1920, Y: > 0 and < 1080 }, $"{lat} month {month} minute {m}: {at}");
                }
    }

    [Fact]
    public void The_view_never_jumps_through_a_day()
    {
        foreach (var (lat, lon) in Places)
            foreach (var month in new[] { 1, 6, 12 })
            {
                double? before = null;
                for (var m = 0; m <= 1440; m += 2)
                {
                    var look = SkyView.Look(new SkyMath(Utc(month, 15, 0).AddMinutes(m), lat, lon));
                    if (before is { } b) Assert.InRange(Math.Abs(SkyMath.Wrap(look - b)), 0, 8);
                    before = look;
                }
            }
    }

    [Fact]
    public void White_reads_on_the_nearest_hill_at_any_hour()
    {
        for (var sun = -40.0; sun <= 90; sun += 1)
        {
            var soil = SkyGround.Soil(sun);
            Assert.True(ColorMath.Contrast(ColorMath.Lerp(soil, Colors.White, 0xC8 / 255.0), soil) >= 4.5, $"sun {sun}");
        }
    }

    [Fact]
    public void The_time_can_be_read_on_every_sky()
    {
        foreach (var (lat, lon) in Places)
            for (var m = 0; m < 1440; m += 15)
            {
                var sky = new SkyMath(Utc(4, 9, 0).AddMinutes(m), lat, lon);
                var air = SkyPaint.At(sky, Aim.At(SkyView.Look(sky), 9));
                foreach (var before in new[] { true, false })
                {
                    var ink = Sky.OnDark(air, before) ? Colors.White : ColorMath.Lerp(SkyGround.Soil(sky.Sun.Height), Colors.Black, 0.2);
                    Assert.True(ColorMath.Contrast(ink, air) >= 3, $"{lat} minute {m}: {air} {ink}");     // large type
                }
            }
    }

    [Fact]
    public void The_hills_close_the_circle()
    {
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(SkyGround.Bare(i, 0), SkyGround.Bare(i, 360), 6);
            for (var b = 0; b < 360; b++) Assert.InRange(SkyGround.Bare(i, b), -8, 6);
        }
    }

    [Theory]
    [InlineData(12, true)]
    [InlineData(23, false)]
    public void It_paints_a_day_and_a_night(int hour, bool bright)
    {
        const int w = 320, h = 180;
        var utc = Utc(6, 14, hour);
        var sky = new SkyMath(utc, 51.5, 0);
        var view = new SkyView(sky, w, h);
        int[] px = new int[w * h], ground = new int[w * (h - SkyGround.From(h))];
        SkyPaint.Paint(px, w, h, sky, view, Sky.Planets(sky, utc), null);
        SkyGround.Paint(ground, w, h, sky, view);
        var middle = Enumerable.Range(0, w).Average(x => px[60 * w + x] & 255);
        Assert.True(bright ? middle > 150 : middle < 70, $"{middle}");
        Assert.All(ground[^w..], c => Assert.Equal(255, c >>> 24));      // the hill in front is whole
        Assert.Contains(ground[..w], c => c == 0);                          // and there is sky above it
    }

    [Fact]
    public void Pooling_keeps_the_colour()
    {
        var (small, side) = SkyPaint.Pool([.. Enumerable.Repeat(0x204060, 64)], 8, 3);
        Assert.Equal(2, side);
        Assert.All(small, c => Assert.Equal(0x204060, c));
    }

    [Fact]
    public void Every_figure_is_made_of_stars_that_are_there()
    {
        Assert.Equal(Stars.Bright.Length, Stars.ByName.Count);
        foreach (var (name, lines) in Stars.Figures)
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i] == "|") continue;
                Assert.True(Stars.ByName.ContainsKey(lines[i]), $"{name}: {lines[i]}");
                // A slip in a star's place would draw a line across half the sky.
                if (i > 0 && lines[i - 1] != "|") Assert.InRange(Stars.ByName[lines[i]].At.From(Stars.ByName[lines[i - 1]].At), 0.05, 28);
            }
    }

    [Fact]
    public void Orions_belt_is_straight_and_short()
    {
        Aim a = Stars.ByName["Alnitak"].At, b = Stars.ByName["Alnilam"].At, c = Stars.ByName["Mintaka"].At;
        Assert.InRange(a.From(c), 2.5, 3);
        Assert.InRange(a.From(b) + b.From(c) - a.From(c), 0, 0.03);
    }

    [Fact]
    public void By_day_only_sun_and_moon_have_names_and_at_night_the_stars()
    {
        List<SkyThing> Seen(DateTime t) { var s = new SkyMath(t, 51.5, 0); return SkyChart.Things(s, new SkyView(s, 1920, 1080), t); }
        var day = Seen(Utc(6, 14, 12));
        Assert.Contains(day, t => t.Name == "The sun");
        Assert.DoesNotContain(day, t => t.Lines is not null);
        var night = Seen(Utc(1, 14, 23));
        Assert.DoesNotContain(night, t => t.Name == "The sun");
        var rigel = night.Single(t => t.Name == "Rigel");
        Assert.Equal("Part of Orion", rigel.About);
        Assert.Same(rigel, SkyChart.At(night, rigel.X + 3, rigel.Y - 2));
        Assert.Null(SkyChart.At([rigel], rigel.X + 200, rigel.Y));
    }

    [Fact]
    public void Lines_leave_out_the_pen_strokes_in_the_air()
    {
        var t = Utc(1, 14, 23);
        var sky = new SkyMath(t, 51.5, 0);
        Assert.Equal(3, SkyChart.Lines(["Betelgeuse", "Bellatrix", "|", "Alnitak", "Alnilam", "Mintaka"], sky, new SkyView(sky, 1920, 1080)).Count());
    }

    [Theory]
    [InlineData(45, "in 45 min")]
    [InlineData(-120, "2 h ago")]
    [InlineData(195, "in 3 h 15 min")]
    [InlineData(1440, "in 1 day")]
    [InlineData(-3060, "2 days 3 h ago")]
    public void It_says_how_far_from_now(int minutes, string said) => Assert.Equal(said, Sky.Ago(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void It_says_what_the_sun_does_next()
    {
        SunDay Day(DateTime d) => SunDay.Of(d, 51.5, 0, TimeZoneInfo.Utc);
        Assert.StartsWith("Sunset at ", Sky.Next(new(2026, 3, 20, 12, 0, 0), Day, t => t.ToString("HH:mm")));
        Assert.StartsWith("Sunrise at ", Sky.Next(new(2026, 3, 20, 23, 0, 0), Day, t => t.ToString("HH:mm")));
        Assert.Equal("The sun doesn't set today", Sky.Next(new(2026, 6, 20, 12, 0, 0), d => SunDay.Of(d, 78, 15, TimeZoneInfo.Utc), t => ""));
    }

    [Fact]
    public void Without_a_town_it_guesses_from_the_clock()
    {
        Assert.Equal((10, 20), Sky.Over((10, 20), TimeZoneInfo.Utc));
        Assert.True(Sky.Over(null, TimeZoneInfo.FindSystemTimeZoneById("AUS Eastern Standard Time")) is { Lat: < 0, Lon: 150 });
        Assert.True(Sky.Over(null, TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time")) is { Lat: > 0, Lon: -75 });
    }

    [Fact]
    public void Dragging_across_is_a_day()
    {
        Assert.Equal(1440, Sky.Dragged(1920, 1920));
        Assert.Equal(-60, Sky.Dragged(-80, 1920));
        Assert.Equal(366 * 1440, Sky.Within(1e9));
    }

    [Theory]
    [InlineData(true, 5, 10, 5, true)]
    [InlineData(true, 0, 10, 10, false)]
    [InlineData(false, 5, 10, 10, false)]
    [InlineData(false, 5, 0, 0, false)]
    public void Stepping_away_opens_music_with_music_and_the_sky_without(bool playing, int music, int sky, int minutes, bool isMusic) =>
        Assert.Equal((minutes, isMusic), StepAway.Wanted(playing, music, sky));

    [Fact]
    public void It_never_opens_by_itself_unless_asked()
    {
        Assert.Equal(0, new GeneralSettings().SkylightAway);
        Assert.Equal(0, JsonSerializer.Deserialize<GeneralSettings>("{}")!.SkylightAway);
        Assert.Equal(60, JsonSerializer.Deserialize<GeneralSettings>("{\"SkylightAway\":500}")!.SkylightAway);
    }
}
