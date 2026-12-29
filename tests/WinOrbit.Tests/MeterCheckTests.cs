using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class MeterCheckTests
{
    /// <summary>Asks every 50 ms, as the bars do, and says at which moments the meter is looked up again.</summary>
    private static List<long> Run(MeterCheck check, long from, long to, Func<long, (bool Failed, double Peak)> says)
    {
        var again = new List<long>();
        for (var t = from; t < to; t += 50) { var (failed, peak) = says(t); if (check.Again(failed, peak, t)) again.Add(t); }
        return again;
    }

    [Fact]
    public void A_meter_that_fails_is_looked_up_at_once_and_then_ever_less_often()
    {
        var again = Run(new MeterCheck(), 0, 10_000, _ => (true, 0));
        Assert.Equal([0, 2000, 6000], again);
    }

    [Fact]
    public void Complete_silence_counts_as_a_broken_meter_after_a_few_seconds()
    {
        var check = new MeterCheck();
        Assert.Empty(Run(check, 0, 5000, t => (false, t % 3000 == 0 ? 0.001 : 0)));   // quiet, but alive
        Assert.Equal([7050], Run(check, 5000, 9000, _ => (false, 0)));
        Assert.True(check.Trying);
        Assert.False(check.Again(false, 0.2, 9000));
        Assert.False(check.Trying);
    }

    [Fact]
    public void Sound_makes_the_next_failure_count_at_once_again()
    {
        var check = new MeterCheck();
        Run(check, 0, 30_000, _ => (true, 0));
        Run(check, 30_000, 31_000, _ => (false, 0.4));
        Assert.Equal([31_000], Run(check, 31_000, 32_000, _ => (true, 0)));
    }

    [Fact]
    public void A_pause_between_songs_is_no_silence()
    {
        var check = new MeterCheck();
        Run(check, 0, 3000, _ => (false, 0));
        Assert.Empty(Run(check, 60_000, 63_500, _ => (false, 0)));
    }

    [Theory]
    [InlineData(0.012)]   // a quiet laptop microphone
    [InlineData(0.25)]    // a loud headset
    public void Speech_moves_the_bars_whatever_the_microphone_makes_of_it(double speech)
    {
        var ear = new MicEar();
        double top = 0;
        for (var i = 0; i < 40; i++) top = Math.Max(top, ear.Hear(i % 4 == 0 ? speech : speech / 4, 0.05));
        Assert.InRange(top, 0.6, 1);
        Assert.InRange(ear.Hear(speech / 6, 0.05), 0, 0.5);   // between words they drop
    }

    [Fact]
    public void A_room_where_nobody_speaks_leaves_the_bars_at_rest_and_the_first_word_moves_them()
    {
        var ear = new MicEar();
        for (var i = 0; i < 100; i++) Assert.Equal(0, ear.Hear(i % 9 == 0 ? 0.0068 : 0.003, 0.05));   // measured in a quiet room
        Assert.InRange(ear.Hear(0.012, 0.05), 0.6, 1);
        Assert.True(ear.Hear(0.004, 0.05) > 0);          // the soft end of a word still counts
        for (var i = 0; i < 25; i++) ear.Hear(0.004, 0.05);
        Assert.Equal(0, ear.Hear(0.004, 0.05));
    }

    [Fact]
    public void The_hiss_of_a_quiet_room_leaves_the_bars_at_rest()
    {
        var ear = new MicEar();
        for (var i = 0; i < 400; i++) Assert.InRange(ear.Hear(0.0015, 0.05), 0, 0.05);
    }
}
