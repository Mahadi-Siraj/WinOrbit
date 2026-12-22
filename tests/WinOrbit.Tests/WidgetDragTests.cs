using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public sealed class WidgetDragTests : IDisposable
{
    private readonly string _original = Paths.Root;
    private readonly string _root = Directory.CreateTempSubdirectory("winorbit-test-").FullName;

    public WidgetDragTests() => Paths.OverrideRoot(_root);

    public void Dispose()
    {
        Paths.OverrideRoot(_original);
        Directory.Delete(_root, true);
    }

    [Fact]
    public void A_dragged_card_leans_with_speed_not_distance()
    {
        // A long steady drag leans by the same amount however far it has gone.
        double speed = 0, early = 0;
        for (var i = 0; i < 200; i++)
        {
            speed = WidgetWindow.DragSpeed(speed, 8, 0.016);
            if (i == 20) early = speed;
        }
        Assert.InRange(early, 499, 500.1);
        Assert.InRange(speed, 499, 500.1);
        Assert.InRange(WidgetWindow.DragTilt(speed), 0.1, 1.1);
        Assert.Equal(-WidgetWindow.DragTilt(speed), WidgetWindow.DragTilt(-speed), 6);
        Assert.InRange(WidgetWindow.DragTilt(1e6), 1, 1.1);

        // Holding still levels it, whether the pointer still reports moves or stops reporting them.
        for (var i = 0; i < 20; i++) speed = WidgetWindow.DragSpeed(speed, 0, 0.016);
        Assert.InRange(speed, 0, 1);
        Assert.InRange(WidgetWindow.DragSpeed(5000, 1, 1), 0, 1);
        Assert.Equal(0, WidgetWindow.DragTilt(0));
    }

    [Fact]
    public void Reduced_motion_neither_tilts_nor_lifts_a_dragged_card()
    {
        var old = Motion.Intensity;
        try
        {
            Motion.Intensity = 0;
            Assert.Equal(0, WidgetWindow.DragTilt(2000));
            Assert.Equal(1, WidgetWindow.LiftScale(true));
            Motion.Intensity = 1;
            Assert.True(WidgetWindow.LiftScale(true) > 1);
            Assert.Equal(1, WidgetWindow.LiftScale(false));
        }
        finally { Motion.Intensity = old; }
    }

    [Fact]
    public void Undo_button_leaves_after_its_time_but_the_menu_keeps_undo() => WpfTest.Run(() =>
    {
        var old = Hub.Store;
        Hub.Store = new Store();
        try
        {
            var i = new WidgetInstance { Kind = "tasks" };
            var task = new TaskItem { Text = "Water the plants" };
            Hub.Store.Data.Tasks[i.Id] = [task, new TaskItem { Text = "Read" }];
            var w = new TasksWidget(i);
            w.Start();
            Assert.Null(Button(w));
            Assert.Equal(10, TasksWidget.UndoTime.TotalSeconds);

            w.Remove(task);
            Assert.True(w.UndoOffered);
            Assert.NotNull(Button(w));
            w.Render();   // a tick or a task from the island redraws the list meanwhile
            Assert.NotNull(Button(w));

            w.EndUndoOffer();   // what the timer does
            Assert.Null(Button(w));
            w.Render();
            Assert.Null(Button(w));
            var menu = new ContextMenu();
            w.BuildMenu(menu.Items);
            var undo = menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "Undo task removal");
            undo.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(2, Hub.Store.Data.Tasks[i.Id].Count);

            w.Remove(task);
            w.Stop();   // closing or hiding the widget leaves no timer behind
            Assert.False(w.UndoOffered);
            Assert.Null(Button(w));
        }
        finally { Hub.Store = old; }

        static Button? Button(TasksWidget w) => w.Children.OfType<ScrollViewer>().Select(s => (StackPanel)s.Content).Single()
            .Children.OfType<Button>().SingleOrDefault();
    });
}
