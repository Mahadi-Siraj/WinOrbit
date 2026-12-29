using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Interop;
using Xunit;

namespace WinOrbit.Tests;

public class FirstPictureTests
{
    [Fact]
    public void A_window_is_hidden_until_its_first_picture_and_then_shown()
    {
        var hiddenAtFirst = false;
        var hiddenAfter = true;
        var thread = new Thread(() =>
        {
            var window = new Window { Width = 300, Height = 200, Left = -4000, Top = -4000, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            FirstPicture.Await(window, () =>
            {
                hiddenAfter = Native.IsCloaked(new WindowInteropHelper(window).Handle);
                window.Close();
                Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            });
            window.Show();
            hiddenAtFirst = Native.IsCloaked(new WindowInteropHelper(window).Handle);
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        Assert.True(hiddenAtFirst);
        Assert.False(hiddenAfter);
    }
}
