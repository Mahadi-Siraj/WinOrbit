using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class BluetoothSessionTests
{
    private sealed class Link : IDisposable
    {
        public int Releases { get; private set; }
        public void Dispose() => Releases++;
    }

    private static BluetoothSession.Device Device() => new("id", "Headset", "audio", Guid.Empty, false);

    [Fact]
    public void Both_sources_settle_before_alerts_and_duplicate_reports_are_silent()
    {
        using var session = new BluetoothSession();
        var d = Device();
        session.Add(d);
        session.Ready(false);
        Assert.Null(session.Transition(d.Id, true, d));
        session.Ready(true);
        Assert.Null(session.Transition(d.Id, true, null));
        var first = session.Transition(d.Id, false, null);
        Assert.NotNull(first);
        Assert.True(session.Current(first.Value));
        Assert.Null(session.Transition(d.Id, false, d));
    }

    [Fact]
    public void Late_drops_and_battery_readings_expire_even_after_the_same_state_returns()
    {
        using var session = new BluetoothSession();
        session.Ready(false);
        session.Ready(true);
        var d = Device();
        session.Add(d);
        var battery = session.Transition(d.Id, true, d)!.Value;
        var drop = session.Transition(d.Id, false, null)!.Value;
        var again = session.Transition(d.Id, true, d)!.Value;
        Assert.False(session.Current(battery));
        Assert.False(session.Current(drop));
        Assert.True(session.Current(again));
        session.Remove(d.Id);
        Assert.False(session.Current(again));
    }

    [Fact]
    public void Removal_and_reenable_cannot_attach_an_old_link_to_a_reused_id()
    {
        using var session = new BluetoothSession();
        session.Ready(false);
        session.Ready(true);
        var d = Device();
        session.Add(d);
        var attached = new Link();
        session.Attach(d, attached);
        var next = Device();
        session.Add(next);
        Assert.Equal(1, attached.Releases);
        var late = new Link();
        session.Attach(d, late);
        Assert.Equal(1, late.Releases);
        Assert.Null(session.Transition(d.Id, true, d));
        var active = new Link();
        session.Attach(next, active);
        var pending = session.Transition(next.Id, true, next)!.Value;
        session.Dispose();
        Assert.False(session.Current(pending));
        Assert.False(session.Add(Device()));
        var after = new Link();
        session.Attach(next, after);
        Assert.Equal(1, after.Releases);
        session.Dispose();
        Assert.Equal(1, active.Releases);
    }
}
