using WinOrbit.Services;
using WinOrbit.WindowsIntegration;
using Xunit;

namespace WinOrbit.Tests;

public class HealthTests
{
    [Theory]
    [InlineData(true, 0x80000003u)]
    [InlineData(false, 0x80000000u)]
    public void Keep_awake_distinguishes_rejected_and_accepted_requests(bool on, uint expected)
    {
        Assert.False(QuickControls.RequestAwake(on, flags => { Assert.Equal(expected, flags); return 0; }));
        Assert.True(QuickControls.RequestAwake(on, _ => 0x80000000u));
    }

    [Fact]
    public void Queued_clipboard_reads_require_the_same_active_session()
    {
        Assert.True(ClipboardHistory.CanRead(true, true, 4, 4));
        Assert.False(ClipboardHistory.CanRead(false, true, 4, 4));
        Assert.False(ClipboardHistory.CanRead(true, false, 4, 4));
        Assert.False(ClipboardHistory.CanRead(true, true, 4, 5));
    }
}
