using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class SwallowTests
{
    [Fact]
    public void The_glass_reaches_further_the_further_out_something_is_held()
    {
        Assert.Equal(0, IslandWindow.Reach(0));
        Assert.Equal(0, IslandWindow.Reach(0.25));
        Assert.Equal(1, IslandWindow.Reach(1));
        Assert.Equal(1, IslandWindow.Reach(3));    // held outside, on the glass that already reached out
        Assert.Equal(0, IslandWindow.Reach(-1));
        var steps = Enumerable.Range(0, 21).Select(i => IslandWindow.Reach(i / 20.0)).ToList();
        Assert.Equal(steps.Order(), steps);
    }

    [Fact]
    public void The_label_says_what_will_be_parked()
    {
        Assert.Equal("Release to park · report.pdf", IslandWindow.ReleaseLabel([@"C:\a\report.pdf"], null));
        Assert.Equal("Release to park · Photos", IslandWindow.ReleaseLabel([@"C:\a\Photos\"], null));
        Assert.Equal("Release to park 3 files", IslandWindow.ReleaseLabel(["a", "b", "c"], "text too"));
        Assert.Equal("Release to park the link", IslandWindow.ReleaseLabel(null, "https://example.com/a"));
        Assert.Equal("Release to park the text", IslandWindow.ReleaseLabel(null, "some words"));
        Assert.Equal("Release to park the text", IslandWindow.ReleaseLabel([], null));
    }
}
