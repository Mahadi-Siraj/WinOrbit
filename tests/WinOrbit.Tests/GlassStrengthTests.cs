using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Design;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>The glass strength that goes on top of every look.</summary>
public class GlassStrengthTests
{
    private static readonly GlassParams Clear = new() { TintOpacity = 0.05, Blur = 0, BackdropSaturation = 2, Liquid = 1 };
    private static readonly GlassParams Frosted = new() { TintOpacity = 0.46, Blur = 40, BackdropSaturation = 1.3, Liquid = 0 };

    [Fact]
    public void One_hundred_percent_is_the_look_as_it_was_made()
    {
        Assert.Same(Clear, ThemeEngine.Strengthen(Clear, 1));
        Assert.Same(Clear, ThemeEngine.Strengthen(Clear, double.NaN));
        Assert.Equal(1, JsonSerializer.Deserialize<GeneralSettings>("{}")!.GlassStrength);   // settings from before it existed
    }

    [Fact]
    public void Stronger_glass_is_clearer_and_bends_more_even_from_the_strongest_look()
    {
        var clear = ThemeEngine.Strengthen(Clear, 2);
        Assert.Equal(2, clear.Liquid);
        Assert.Equal(0, clear.Blur);   // a clear look never turns foggy
        var frosted = ThemeEngine.Strengthen(Frosted, 2);
        Assert.Equal(1, frosted.Liquid);   // no lens of its own: it gets one
        Assert.True(frosted.TintOpacity < Frosted.TintOpacity && frosted.Blur < Frosted.Blur && frosted.BackdropSaturation > Frosted.BackdropSaturation);
        Assert.Equal(0.46, Frosted.TintOpacity);   // the look itself is never changed
    }

    [Fact]
    public void Weaker_glass_is_calmer()
    {
        var calm = ThemeEngine.Strengthen(Clear, 0);
        Assert.Equal(0, calm.Liquid);
        Assert.True(calm.TintOpacity is > 0.8 and < 1 && calm.Blur >= 50);
        Assert.Equal(0.5, ThemeEngine.Strengthen(Clear, 0.5).Liquid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_solid_look_stays_solid(double strength)
    {
        var solid = new GlassParams { TintOpacity = 1 };
        Assert.Same(solid, ThemeEngine.Strengthen(solid, strength));
    }

    [Fact]
    public void Every_step_up_is_a_little_stronger()
    {
        for (var s = 0.0; s < 1.99; s += 0.05)
        {
            GlassParams a = ThemeEngine.Strengthen(Frosted, s), b = ThemeEngine.Strengthen(Frosted, s + 0.05);
            Assert.True(b.TintOpacity < a.TintOpacity && b.Blur < a.Blur && b.Liquid >= a.Liquid);
            foreach (var dark in new[] { true, false })
            {
                Assert.True(SurfaceTokens.FrostFor(s + 0.05, dark) < SurfaceTokens.FrostFor(s, dark));
                Assert.InRange(SurfaceTokens.FrostFor(s, dark), 0.15, 0.9);
            }
            var (thin, thick) = (LiquidLensEffect.Profile(460, 290, s), LiquidLensEffect.Profile(460, 290, s + 0.05));
            Assert.True(thick.Reach > thin.Reach && thick.Bevel >= thin.Bevel);
        }
        Assert.Equal((0.6, 0.5), (SurfaceTokens.FrostFor(1, true), SurfaceTokens.FrostFor(1, false)));
    }

    [Theory]
    [InlineData(200, 38)]
    [InlineData(460, 290)]
    [InlineData(38, 38)]
    [InlineData(10, 8)]
    public void The_strongest_lens_keeps_its_bevels_apart_and_has_the_margin_it_needs(double w, double h)
    {
        var (bevel, reach, split, rim) = LiquidLensEffect.Profile(w, h, LiquidLensEffect.Strongest);
        Assert.InRange(bevel, 0, Math.Min(w, h) / 2);
        Assert.InRange(split, 0, 0.25);
        Assert.InRange(rim, 0, 1.2);
        Assert.True(LiquidLensEffect.PadFor(w, h, LiquidLensEffect.Strongest) >= reach * (1 + LiquidLensEffect.MaxFlex) * (1 + split));
        Assert.Equal(LiquidLensEffect.Profile(w, h, 2), LiquidLensEffect.Profile(w, h, 9));
    }

    [Fact]
    public void A_look_file_cannot_ask_for_more_than_there_is()
    {
        var wild = new GlassParams { TintOpacity = 0.1, Liquid = 1.8 };
        Assert.Equal(1, ThemeEngine.Strengthen(wild, 1).Liquid);
        Assert.Equal(0.1, ThemeEngine.Strengthen(wild, 1).TintOpacity);
    }

    [Fact]
    public void A_look_has_a_lens_only_at_a_strength_that_shows_one()
    {
        var clear = new Theme { Dark = Clear, Light = Clear };
        var frosted = new Theme { Dark = Frosted, Light = Frosted };
        Assert.True(ThemeEngine.HasLiquid(clear) && ThemeEngine.HasLiquid(clear, 0.5) && !ThemeEngine.HasLiquid(clear, 0));
        Assert.True(!ThemeEngine.HasLiquid(frosted) && ThemeEngine.HasLiquid(frosted, 1.5));
    }
}
