using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using WinOrbit.Design;
using Xunit;

namespace WinOrbit.Tests;

public class PressTests
{
    private static MouseButtonEventArgs Down() => new(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent };
    private static MouseButtonEventArgs Up() => new(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent };

    [Fact]
    public void A_click_presses_it_but_not_one_on_a_button_inside() => WpfTest.Run(() =>
    {
        var pressed = 0;
        var text = new TextBlock();
        var inside = new Button();
        var press = new Press { Child = new StackPanel { Children = { text, inside } } };
        press.Pressed += () => pressed++;
        text.RaiseEvent(Down());
        text.RaiseEvent(Up());
        Assert.Equal(1, pressed);
        inside.RaiseEvent(Down());
        inside.RaiseEvent(Up());
        Assert.Equal(1, pressed);
    });

    [Fact]
    public void A_screen_reader_finds_a_button_and_can_press_it() => WpfTest.Run(() =>
    {
        var pressed = 0;
        var press = new Press();
        press.Pressed += () => pressed++;
        Assert.True(press.Focusable);
        var peer = UIElementAutomationPeer.CreatePeerForElement(press);
        Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Assert.Equal(1, pressed);
    });
}
