using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>The mouse wheel's gliding pages.</summary>
// It turns animations up and down, which is one switch for the whole program: nothing else may run meanwhile.
[Collection(DataFolderTests.Name)]
public class GlideTests
{
    [Fact]
    public void A_notch_follows_Windows_setting_and_never_passes_a_screen()
    {
        Assert.Equal(3 * Glide.Line, Glide.Distance(-120, 3, 700));
        Assert.Equal(-3 * Glide.Line, Glide.Distance(120, 3, 700));
        Assert.Equal(Glide.Line / 2, Glide.Distance(-20, 3, 700));       // a touchpad's small turn
        Assert.Equal(595, Glide.Distance(-120, -1, 700), 6);             // a page at a time
        Assert.Equal(595, Glide.Distance(-120, 100, 700), 6);
        Assert.Equal(85, Glide.Distance(-120, 3, 100), 6);               // a small list
        Assert.Equal(0, Glide.Distance(-120, 0, 700));
    }

    [Fact]
    public void Cards_trail_more_the_further_they_are_from_the_pointer()
    {
        Assert.Equal(0, Glide.Lag(100, 80, 150, 700));
        Assert.InRange(Glide.Lag(200, 80, 150, 700), 0.05, 0.1);
        Assert.InRange(Glide.Lag(0, 80, 150, 700), 0.05, 0.15);
        Assert.Equal(1, Glide.Lag(5000, 80, 150, 700));
        Assert.Equal(0, Glide.Trail(0));
        Assert.InRange(Glide.Trail(900), 5, Glide.MostTrail);
        Assert.InRange(Glide.Trail(-1e6), -Glide.MostTrail, -Glide.MostTrail + 0.01);
        // Neighbours never close up by more than the space between them.
        Assert.True(Glide.MostTrail * (Glide.Lag(0, 80, 400, 700) - Glide.Lag(94, 80, 400, 700)) < 8);
    }

    [Fact]
    public void The_wheel_glides_the_page_and_an_inner_list_hands_it_on() => WpfTest.Run(() =>
    {
        Glide.Install();
        var cards = new StackPanel();
        var inner = new ScrollViewer { Height = 100, CanContentScroll = false, Content = new Border { Height = 150 } };
        var still = new ScrollViewer { Height = 60, CanContentScroll = false, Content = new Border { Height = 20 } };
        cards.Children.Add(inner);
        cards.Children.Add(still);
        for (var i = 0; i < 20; i++) cards.Children.Add(new Border { Height = 80, Margin = new Thickness(0, 0, 0, 12) });
        var page = new ScrollViewer { CanContentScroll = false, Content = new ContentControl { Content = cards } };
        var window = new Window
        {
            Content = page, Width = 400, Height = 500, Left = -4000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None
        };
        var motion = Motion.Intensity;
        window.Show();
        try
        {
            Motion.Intensity = 1;
            var step = Glide.Distance(-120, SystemParameters.WheelScrollLines, page.ViewportHeight);

            // It sets off gently, its cards trail, and it ends exactly there with nothing left on the cards.
            Turn(cards, -120);
            Wait(() => page.VerticalOffset > 1);
            Assert.InRange(page.VerticalOffset, 1, step - 1);
            Assert.Contains(cards.Children.Cast<UIElement>(), c => c.RenderTransform is TranslateTransform { Y: > 0 });
            Wait(() => Done(cards) && Math.Abs(page.VerticalOffset - step) < 0.5);

            // Two turns add up.
            Turn(cards, -120);
            Turn(cards, -120);
            Wait(() => Done(cards) && Math.Abs(page.VerticalOffset - 3 * step) < 0.5);

            // Something that can't scroll passes the wheel on, up to and past the start.
            for (var i = 0; i < 5; i++) Turn(still, 120);
            Wait(() => Done(cards) && page.VerticalOffset == 0);

            // A list inside scrolls itself first. At its end the page takes over, but not within the same movement.
            Turn(inner, -120);
            Turn(inner, -120);
            Wait(() => inner.VerticalOffset == inner.ScrollableHeight);
            Assert.Equal(0, page.VerticalOffset);
            Thread.Sleep(450);
            Turn(inner, -120);
            Wait(() => Math.Abs(page.VerticalOffset - step) < 0.5);

            // The bar or a key takes over at once.
            Turn(cards, -120);
            Wait(() => page.VerticalOffset > step + 1);
            page.ScrollToVerticalOffset(700);
            Wait(() => Done(cards));
            Assert.Equal(700, page.VerticalOffset);

            // Reduced Motion: straight there.
            Motion.Intensity = 0;
            Turn(cards, -120);
            page.UpdateLayout();
            Assert.Equal(700 + step, page.VerticalOffset, 3);
            Assert.True(Done(cards));
        }
        finally { Motion.Intensity = motion; window.Close(); }
    });

    private static bool Done(Panel cards) => cards.Children.Cast<UIElement>().All(c => c.RenderTransform == Transform.Identity);

    private static void Turn(UIElement over, int delta) =>
        over.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.MouseWheelEvent });

    private static void Wait(Func<bool> until)
    {
        var clock = Stopwatch.StartNew();
        while (!until())
        {
            Assert.True(clock.ElapsedMilliseconds < 4000, "It never got there.");
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(1);
        }
    }
}
