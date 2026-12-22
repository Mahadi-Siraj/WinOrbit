using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class MonitorLifetimeTests
{
    [Fact]
    public async Task Shutdown_defers_release_until_the_active_read_finishes_and_drops_extra_ticks()
    {
        using var entered = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        int reads = 0, releases = 0;
        using var sampler = new MonitorLifetime(() =>
        {
            if (Interlocked.Increment(ref reads) != 1) return;
            entered.Set();
            Assert.True(resume.Wait(TimeSpan.FromSeconds(10)));
        }, () => Interlocked.Increment(ref releases));
        var first = Task.Run(sampler.Tick);
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            sampler.Tick();
            sampler.Dispose();
            Assert.Equal(0, releases);
        }
        finally { resume.Set(); }
        await first;
        sampler.Dispose();
        sampler.Tick();
        Assert.Equal(1, reads);
        Assert.Equal(1, releases);
    }

    [Fact]
    public void A_failed_read_does_not_block_the_next_sample()
    {
        int reads = 0, releases = 0;
        var sampler = new MonitorLifetime(() => { if (++reads == 1) throw new InvalidOperationException(); }, () => releases++);
        Assert.Throws<InvalidOperationException>(sampler.Tick);
        sampler.Tick();
        sampler.Dispose();
        sampler.Tick();
        Assert.Equal(2, reads);
        Assert.Equal(1, releases);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(0d, 100)]
    [InlineData(18d, 82)]
    [InlineData(101d, 0)]
    public void Missing_idle_readings_do_not_show_a_saturated_disk(double? idle, double expected)
        => Assert.Equal(expected, SystemMonitor.DiskActivity(idle));
}
