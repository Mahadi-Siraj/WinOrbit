using WinOrbit.Design;
using Xunit;

namespace WinOrbit.Tests;

public class PhysicsTests
{
    [Theory]
    [InlineData(596, 28, 0.5)]      // the tallest panel into the slimmest capsule at the strongest bounce
    [InlineData(300, 19, 0.5)]
    [InlineData(64, 38, 0.5)]
    [InlineData(596, 38, 0.92)]
    public void A_closing_island_never_dips_far_below_the_size_it_ends_at(double from, double to, double chosen)
    {
        double x = from, v = 0, lowest = from;
        var damping = Springs.Within(chosen, from - to, to / 6);
        Assert.InRange(damping, chosen, 1);
        for (var i = 0; i < 240; i++) { Springs.Advance(ref x, ref v, to, 2 * Math.PI / 0.36, damping, 1 / 60.0); lowest = Math.Min(lowest, x); }
        Assert.InRange(lowest, to - to / 6 - 0.01, to);
        Assert.InRange(x, to - 0.5, to + 0.5);
    }

    [Fact]
    public void A_short_way_keeps_the_chosen_bounce()
    {
        Assert.Equal(0.5, Springs.Within(0.5, 5, 6));
        Assert.Equal(0.5, Springs.Within(0.5, 0, 6));
        Assert.Equal(1, Springs.Within(0.5, 5, 0));
    }

    [Fact]
    public void Rubber_band_follows_at_first_then_resists_and_never_passes_its_limit()
    {
        Assert.Equal(0, Physics.RubberBand(0, 14));
        Assert.Equal(0, Physics.RubberBand(5, 0));        // no room: no stretch
        Assert.Equal(0, Physics.RubberBand(double.NaN, 14));
        var small = Physics.RubberBand(2, 14);
        Assert.InRange(small, 0.9, 2);                     // a small pull follows almost one to one
        double last = 0;
        foreach (var pull in new[] { 5.0, 20, 60, 200, 5000 })
        {
            var r = Physics.RubberBand(pull, 14);
            Assert.True(r > last, $"{pull}: keeps moving the further you pull");
            Assert.True(r < 14, $"{pull}: never reaches its limit");
            Assert.True(r - last < pull, "each extra pixel of pull moves it less");
            last = r;
        }
        Assert.Equal(-Physics.RubberBand(30, 14), Physics.RubberBand(-30, 14), 9);   // the same both ways
    }

    [Theory]
    [InlineData(50, 50)]      // inside: untouched
    [InlineData(0, 0)]
    [InlineData(120, 120)]
    public void Resist_leaves_values_inside_the_range_alone(double value, double expected)
        => Assert.Equal(expected, Physics.Resist(value, 0, 120, 14));

    [Fact]
    public void Resist_stretches_past_either_end_but_only_a_little()
    {
        var under = Physics.Resist(-40, 0, 120, 14);
        Assert.InRange(under, -14, -1);
        var over = Physics.Resist(400, 0, 120, 14);
        Assert.InRange(over, 121, 134);
    }

    [Fact]
    public void Stretch_lengthens_along_the_motion_thins_across_and_is_capped()
    {
        Assert.Equal((1.0, 1.0), Physics.Stretch(0));
        var (along, across) = Physics.Stretch(800);
        Assert.True(along > 1 && across < 1);
        Assert.Equal(Physics.Stretch(800), Physics.Stretch(-800));   // direction doesn't matter
        var (fast, _) = Physics.Stretch(1_000_000, 0.28);
        Assert.Equal(1.28, fast, 6);
        Assert.Equal((1.0, 1.0), Physics.Stretch(double.NaN));
    }

    [Fact]
    public void Press_sinks_the_edges_the_same_few_pixels_whatever_the_size()
    {
        var tile = Physics.PressScale(100, 4);
        Assert.Equal(0.92, tile, 6);
        Assert.True(Physics.PressScale(300, 4) > tile);     // a big panel barely moves
        Assert.Equal(0.86, Physics.PressScale(20, 4));       // a tiny one stops at the floor
        Assert.Equal(0.975, Physics.PressScale(10_000, 4));  // and a huge one still visibly reacts
        Assert.Equal(0.86, Physics.PressScale(0, 4));        // not laid out yet: no division by zero
    }

    [Theory]
    [InlineData(0.7, 0, true)]       // let go past the middle: on
    [InlineData(0.3, 0, false)]
    [InlineData(0.2, 600, true)]     // flicked on from near the off side
    [InlineData(0.9, -600, false)]   // flicked off from near the on side
    [InlineData(0.4, 120, false)]    // a slow drift is not a flick
    public void A_dragged_switch_lands_by_position_unless_flicked(double fraction, double velocity, bool on)
        => Assert.Equal(on, Physics.SwitchLands(fraction, velocity));

    [Fact]
    public void Pointer_velocity_is_smoothed_and_ignores_impossible_samples()
    {
        Assert.Equal(500, Physics.Velocity(500, 10, 0));            // no time passed: keep the old speed
        var v = Physics.Velocity(0, 10, 0.01);                       // 1000 px/s, smoothed
        Assert.Equal(600, v, 6);
        Assert.Equal(1000 * 0.6 + 600 * 0.4, Physics.Velocity(600, 10, 0.01), 6);
        Assert.Equal(60, Physics.Velocity(0, 10, 1), 6);             // a long pause counts as at most 0.1 s
    }

    [Fact]
    public void Touch_always_answers_with_a_bounce_and_lively_bounces_more()
    {
        var calm = WinOrbit.Island.IslandFeel.Calm.TapDamping;
        var lively = WinOrbit.Island.IslandFeel.Lively.TapDamping;
        Assert.InRange(calm, 0.5, 0.8);     // under 1: a small overshoot even in Calm
        Assert.True(lively < calm);
    }

    [Fact]
    public void The_magnet_holds_draws_in_and_lets_go_without_a_jump()
    {
        double last = Physics.Magnet(-200, 14, 64);
        for (var hand = -199.5; hand <= 200; hand += 0.5)
        {
            var at = Physics.Magnet(hand, 14, 64);
            Assert.InRange(at - last, 0, 0.95);              // always the hand's way, never a jump
            Assert.True(Math.Abs(at) <= Math.Abs(hand));     // only ever towards the middle
            if (Math.Abs(hand) <= 14) Assert.Equal(0, at);
            if (Math.Abs(hand) >= 64) Assert.Equal(hand, at);
            last = at;
        }
        Assert.Equal(-Physics.Magnet(40, 14, 64), Physics.Magnet(-40, 14, 64));
    }

    [Theory]
    [InlineData(300, 0, 300)]        // put down: stays
    [InlineData(300, 200, 300)]      // let go while still drifting: stays
    [InlineData(300, 1000, 460)]     // thrown: goes on
    [InlineData(300, -1000, 140)]
    [InlineData(300, -1700, 0)]      // thrown to near the middle: the middle
    [InlineData(300, -6000, -660)]   // thrown right across: doesn't get stuck there
    [InlineData(300, 90000, 900)]    // never off the edge
    public void A_throw_carries_it_on(double at, double speed, double rests) =>
        Assert.Equal(rests, Physics.Throw(at, speed, -900, 900, 64), 3);

    [Fact]
    public void A_throw_survives_nonsense_and_can_ignore_the_middle()
    {
        Assert.Equal(20, Physics.Throw(20, double.NaN, -900, 900, 0));
        Assert.Equal(20, Physics.Throw(20, 0, -900, 900, 0));
        Assert.Equal(0, Physics.Throw(20, 0, 0, 0, 0));
    }

    [Theory]
    [InlineData(0)] [InlineData(5)] [InlineData(-30)] [InlineData(63)] [InlineData(200)]
    public void Picking_up_near_the_magnet_moves_nothing(double at) =>
        Assert.Equal(at, Physics.Magnet(Physics.Unmagnet(at, 14, 64), 14, 64), 2);

    [Fact]
    public void A_held_card_trails_swings_back_and_comes_to_rest()
    {
        (double Angle, double Turning) at = (0, 0);
        for (var i = 0; i < 60; i++) at = Physics.Swing(at.Angle, at.Turning, 1500, 1 / 60.0);
        Assert.InRange(at.Angle, 10, 24);                  // to the right: its lower end stays behind, on the left
        var least = 0.0;
        for (var i = 0; i < 180; i++) { at = Physics.Swing(at.Angle, at.Turning, 0, 1 / 60.0); least = Math.Min(least, at.Angle); }
        Assert.True(least < -2);                           // it swings past the middle when the hand stops
        Assert.InRange(at.Angle, -0.1, 0.1);
        Assert.InRange(Physics.Swing(0, 0, 1e9, 5).Angle, 0, 24);
        Assert.Equal(0, Physics.Swing(0, 0, double.NaN, 0.016).Angle);
    }

    [Fact]
    public void A_drop_lengthens_with_speed_but_never_past_the_most()
    {
        Assert.Equal(0, Physics.Flow(0, 0.13));
        Assert.Equal(0, Physics.Flow(double.NaN, 0.13));
        Assert.True(Physics.Flow(300, 0.13) < Physics.Flow(900, 0.13));
        Assert.InRange(Physics.Flow(1e9, 0.13), 0.12, 0.13);
        Assert.Equal(-Physics.Flow(900, 0.13), Physics.Flow(-900, 0.13));
    }

    [Theory]
    [InlineData("Top"), InlineData("Bottom"), InlineData("Left"), InlineData("Right")]
    public void The_island_can_go_as_far_as_its_window_does(string edge)
    {
        var b = new WinOrbit.Interop.Native.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        foreach (var scale in new[] { 1.0, 1.5 })
        {
            var limit = WinOrbit.Island.IslandWindow.AlongLimit(edge, b, scale);
            (int X, int Y) At(double along) => WinOrbit.Island.IslandWindow.WindowSpot(edge, (along, 10), false, b, b, scale, 560, 420);
            Assert.Equal(At(limit), At(limit + 50));
            Assert.NotEqual(At(limit), At(limit - 5));
        }
    }

    [Fact]
    public void The_centre_outline_wakes_up_as_the_island_comes_near()
    {
        Assert.Equal(1, WinOrbit.Island.CentreSeat.Closeness(0));
        Assert.Equal(0, WinOrbit.Island.CentreSeat.Closeness(900));
        Assert.Equal(WinOrbit.Island.CentreSeat.Closeness(60), WinOrbit.Island.CentreSeat.Closeness(-60));
        Assert.True(WinOrbit.Island.CentreSeat.Closeness(40) > WinOrbit.Island.CentreSeat.Closeness(120));
    }
}
