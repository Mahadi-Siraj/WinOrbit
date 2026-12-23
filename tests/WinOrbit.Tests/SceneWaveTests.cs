using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public sealed class SceneWaveTests
{
    public static TheoryData<string> Scenes => [.. ChargeScene.Styles.Where(s => s.Style != ChargeStyle.Liquid).Select(s => s.Name)];

    [Theory, MemberData(nameof(Scenes))]
    public void Every_scene_starts_from_nothing_holds_the_level_and_is_gone_in_time(string name)
    {
        var style = ChargeScene.Named(name);
        var start = SceneWave.At(style, 0);
        Assert.Equal(0, start.In);
        Assert.Equal(0, start.Filled);
        Assert.Equal(0, start.Figure);

        for (var t = SceneWave.Settled; t <= SceneWave.Parts; t += 0.05)
        {
            var now = SceneWave.At(style, t);
            Assert.Equal(1, now.In, 3);
            Assert.Equal(1, now.Filled, 3);
            Assert.Equal(1, now.Figure, 3);
            Assert.Equal(0, now.Out);
        }
        Assert.Equal(1, SceneWave.At(style, ChargeWave.Seconds).Out);
        Assert.Equal(0, SceneWave.At(style, ChargeWave.Seconds).Figure);
    }

    [Theory, MemberData(nameof(Scenes))]
    public void The_level_only_climbs_and_nothing_jumps(string name)
    {
        var style = ChargeScene.Named(name);
        var last = SceneWave.At(style, 0);
        for (var t = 1 / 120d; t <= ChargeWave.Seconds; t += 1 / 120d)
        {
            var now = SceneWave.At(style, t);
            Assert.True(now.Filled >= last.Filled && now.In >= last.In && now.Out >= last.Out);
            Assert.InRange(Math.Abs(now.Ring - last.Ring), 0, 0.02);
            Assert.InRange(Math.Abs(now.Filled - last.Filled), 0, 0.05);
            Assert.InRange(Math.Abs(now.Moves - last.Moves), 0, 0.15);
            last = now;
        }
    }

    [Fact]
    public void Five_names_are_known_and_any_other_is_the_liquid_ball()
    {
        Assert.Equal(Enum.GetValues<ChargeStyle>(), ChargeScene.Styles.Select(s => s.Style));
        Assert.All(ChargeScene.Styles, s => Assert.Equal(s.Style, ChargeScene.Named(s.Name.ToLowerInvariant())));
        Assert.Equal(ChargeStyle.Liquid, ChargeScene.Named("Bubble"));
        Assert.Equal(ChargeStyle.Liquid, ChargeScene.Named(null));
    }

    [Theory]
    [InlineData(null, true, true, true)]     // not chosen: with the screen glow and its light for charging
    [InlineData(null, true, false, false)]
    [InlineData(null, false, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, true, false)]
    public void The_screen_follows_the_glow_until_it_is_chosen(bool? chosen, bool glow, bool power, bool expected) =>
        Assert.Equal(expected, new FeedbackSettings { ChargeScreen = chosen, Glow = glow, Power = power }.ChargeOnScreen);

    [Fact]
    public void Older_settings_load_with_the_liquid_ball_and_nothing_chosen()
    {
        var f = JsonSerializer.Deserialize<FeedbackSettings>("""{"Glow":true,"Bubble":true}""")!;
        Assert.Null(f.ChargeScreen);
        Assert.Equal("Liquid", f.ChargeStyle);
        Assert.True(f.ChargeOnScreen);
        Assert.DoesNotContain("ChargeOnScreen", JsonSerializer.Serialize(f));
    }
}
