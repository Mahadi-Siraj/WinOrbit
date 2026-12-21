using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;
using Xunit;

namespace WinOrbit.Tests;

public class WelcomeGalleryTests
{
    [Fact]
    public void Gallery_reflows_and_announces_one_selection_without_rebuilding_the_active_preview()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var sets = DesktopSets.Starters.Append(new DesktopSet { Id = "", Name = "Keep it simple" }).ToList();
                var created = new List<string>();
                var gallery = WelcomeFlow.CreateGallery(sets, "", set =>
                {
                    created.Add(set.Id);
                    return new Border { Width = 760, Height = 428, Background = Brushes.SlateBlue };
                });
                var choices = Assert.Single(gallery.Children.OfType<UniformGrid>());
                var buttons = choices.Children.Cast<Button>().ToList();
                Assert.Equal(4, buttons.Count);
                Assert.Equal([""], created);
                var frame = Assert.Single(gallery.Children.OfType<Border>());
                foreach (var width in new[] { 840, 420, 640, 639, 1000 })
                {
                    // SizeChanged repositions the choice grid after the first layout pass.
                    for (var pass = 0; pass < 2; pass++)
                    {
                        gallery.Measure(new Size(width, double.PositiveInfinity));
                        gallery.Arrange(new Rect(0, 0, width, gallery.DesiredSize.Height));
                        gallery.UpdateLayout();
                    }
                    Assert.Equal(width < 640 ? 2 : 1, choices.Columns);
                    var bounds = frame.TransformToAncestor(gallery).TransformBounds(new Rect(frame.RenderSize));
                    Assert.True(bounds.Width > 250 && bounds.Height > 100);
                    foreach (var button in buttons)
                    {
                        var rect = button.TransformToAncestor(gallery).TransformBounds(new Rect(button.RenderSize));
                        Assert.False(bounds.IntersectsWith(rect));
                        Assert.InRange(rect.Left, -1, width);
                        Assert.InRange(rect.Right, 0, width + 1);
                        Assert.True(rect.Height > 30);
                    }
                    var bitmap = new RenderTargetBitmap(width, (int)Math.Ceiling(gallery.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(gallery);
                }
                foreach (var button in buttons)
                {
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var selected = Assert.Single(buttons, b => AutomationProperties.GetName(b).EndsWith(", selected"));
                    Assert.Same(button, selected);
                }
                Assert.Equal(["", "set-orbit", "set-poster", "set-terminal", ""], created);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
