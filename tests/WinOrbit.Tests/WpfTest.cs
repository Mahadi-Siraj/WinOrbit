using Xunit;

namespace WinOrbit.Tests;

/// <summary>Run a bounded WPF test on its own STA thread and preserve the original failure stack.</summary>
internal static class WpfTest
{
    internal static void Run(Action check)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { check(); }
            catch (Exception e) { error = e; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "WPF test timed out.");
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
