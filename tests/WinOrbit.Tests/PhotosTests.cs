using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Services;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public class PhotosTests
{
    private static readonly DateTime Today = new(2026, 12, 25, 7, 30, 0);

    [Theory]
    [InlineData("IMG_20240612_101500.jpg", 2024, 6, 12)]
    [InlineData("2024-06-12.png", 2024, 6, 12)]
    [InlineData("PXL_20231225_080000123.jpg", 2023, 12, 25)]
    [InlineData("Screenshot 2025.01.31 at 9.png", 2025, 1, 31)]
    public void The_day_in_a_name(string name, int y, int m, int d) => Assert.Equal(new DateTime(y, m, d), PhotoPile.DayInName(@"C:\p\" + name));

    [Theory]
    [InlineData("holiday.jpg")]
    [InlineData("IMG_20241399.jpg")]           // no such month
    [InlineData("20240230.jpg")]               // no such day
    [InlineData("1720240612345678.jpg")]       // a long number that only holds one
    public void Not_a_day(string name) => Assert.Null(PhotoPile.DayInName(@"C:\20240612\" + name));

    [Fact]
    public void On_this_day()
    {
        Assert.Equal(3, PhotoPile.YearsAgoToday(new DateTime(2023, 12, 25, 23, 0, 0), Today));
        Assert.Equal(0, PhotoPile.YearsAgoToday(Today.AddHours(-2), Today));
        Assert.Equal(0, PhotoPile.YearsAgoToday(new DateTime(2023, 12, 24), Today));
        Assert.Equal(0, PhotoPile.YearsAgoToday(null, Today));
        Assert.Equal(2, PhotoPile.YearsAgoToday(new DateTime(2024, 2, 29), new DateTime(2026, 2, 28)));
        Assert.Equal(0, PhotoPile.YearsAgoToday(new DateTime(2024, 2, 29), new DateTime(2028, 2, 28)));
        Assert.Equal("A year ago today", PhotoPile.Caption(new DateTime(2025, 12, 25), Today));
        Assert.Equal("3 years ago today", PhotoPile.Caption(new DateTime(2023, 12, 25), Today));
        Assert.Equal("", PhotoPile.Caption(null, Today));
    }

    [Fact]
    public void The_order_starts_with_this_day_and_is_another_one_tomorrow()
    {
        var all = Enumerable.Range(0, 40).Select(i => $@"C:\p\{i}.jpg").ToList();
        var one = PhotoPile.Order(all, p => p.EndsWith(@"\7.jpg"), 100);
        Assert.Equal(@"C:\p\7.jpg", one[0]);
        Assert.Equal(all.Order(), one.Order());
        Assert.Equal(one, PhotoPile.Order(Enumerable.Reverse(all), p => p.EndsWith(@"\7.jpg"), 100));
        Assert.NotEqual(one, PhotoPile.Order(all, p => p.EndsWith(@"\7.jpg"), 101));
    }

    [Theory]
    [InlineData("", 5, "2026-12-25 07", true, 0)]
    [InlineData("2026-12-25 07", 5, "2026-12-25 07", true, 5)]
    [InlineData("2026-12-25 07", 5, "2026-12-25 08", true, 6)]
    [InlineData("2026-12-24 23", 5, "2026-12-25 08", true, 0)]    // reshuffled: from the start
    [InlineData("2026-12-24 23", 5, "2026-12-25 08", false, 6)]   // your own order goes on
    [InlineData("2026-12-25 07", 5, "", true, 5)]                 // only a click
    [InlineData("x", 5, "2026-12-25 08", true, 0)]
    public void It_moves_on_once_in_each_stretch(string seen, int at, string stretch, bool shuffled, int next) => Assert.Equal(next, PhotoPile.Turn(seen, at, stretch, shuffled));

    [Fact]
    public void A_turned_print_stays_inside_the_widget()
    {
        foreach (var (w, h) in new[] { (304.0, 304.0), (304, 128), (128, 128), (480, 128), (100, 90) })
            foreach (var aspect in new[] { 0.3, 0.75, 1, 1.5, 3.3 })
            {
                var p = PhotoPile.Fit(new Size(w, h), aspect, 6, 20, 4);
                double pw = p.Width + 12, ph = p.Height + 26, s = Math.Sin(4 * Math.PI / 180), c = Math.Cos(4 * Math.PI / 180);
                Assert.True(p.Height > 20);
                Assert.True(pw * c + ph * s <= w + 0.01 && pw * s + ph * c <= h + 0.01, $"{w}x{h} at {aspect}");
                foreach (var over in new[] { false, true }) Assert.True(PhotosWidget.Spread(w, pw, over) <= Math.Max(8, (w - pw) / 2));
            }
    }

    private static string Picture(string folder, string name, int w = 60, int h = 40)
    {
        var path = Path.Combine(folder, name);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, new byte[w * 3 * h], w * 3)));
        using var f = File.Create(path);
        png.Save(f);
        return path;
    }

    private static void Until(Func<bool> done)
    {
        var end = DateTime.UtcNow.AddSeconds(10);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < end, "waited too long");
            var frame = new DispatcherFrame();
            var t = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            t.Stop();
        }
    }

    [Fact]
    public void A_folder_is_dealt_clicked_through_and_survives_a_broken_file()
    {
        SettingsDesk.Run(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var folder = Directory.CreateTempSubdirectory("winorbit-photos-").FullName;
            try
            {
                var memory = Picture(folder, $"IMG_{DateTime.Today.AddYears(-4):yyyyMMdd}.png");   // on 29 February this is a leap year too
                Picture(folder, "a.png"); Picture(folder, "b.png");
                File.WriteAllText(Path.Combine(folder, "broken.jpg"), "no picture");
                File.WriteAllText(Path.Combine(folder, "notes.txt"), "x");
                var i = new WidgetInstance { Kind = "photos", Width = 336, Height = 336 };
                var w = new PhotosWidget(i);
                w.Measure(new Size(336, 336)); w.Arrange(new Rect(0, 0, 336, 336));
                w.Start();
                var pile = (Grid)w.Children[0];
                List<string> Prints() => [.. pile.Children.OfType<PhotoPrint>().OrderByDescending(Panel.GetZIndex).Select(p => p.Path)];
                Until(() => pile.Children.Count == 1);
                Assert.Equal("Drop pictures here", ((PhotoPrint)pile.Children[0]).Caption);
                Assert.Contains("Empty", AutomationProperties.GetName(w));

                w.Add([folder]);
                Until(() => Prints() is { Count: 3 } p && p.All(x => x.EndsWith(".png")));
                Assert.Equal(memory, Prints()[0]);
                Assert.Contains("4 years ago today. 1 of ", AutomationProperties.GetName(w));   // the broken one counts until its turn comes

                w.Click();
                Until(() => Prints() is { Count: 3 } p && p[0] != memory && p[2] == memory);
                Assert.Equal("1", i.Opt("at"));
                Assert.EndsWith("2 of 3", AutomationProperties.GetName(w));

                var own = Picture(folder, "own.png", 40, 60);
                w.Add([own]);
                Until(() => Prints() is { Count: 3 } p && p[0] == own);

                w.Stop();
                Assert.Empty(pile.Children);
            }
            finally { Directory.Delete(folder, true); }
        });
    }

    [Fact]
    public void A_folder_that_is_gone_says_so()
    {
        var (pictures, missing) = PhotosWidget.Look([], @"C:\no such folder\at all", Today, "");
        Assert.Empty(pictures);
        Assert.True(missing);
        Assert.False(PhotosWidget.Look([], "", Today, "").Missing);
    }

    [Fact]
    public void Your_pictures_never_go_into_a_shared_set() =>
        Assert.All(new[] { "items", "folder", "at", "seen" }, k => Assert.Contains(k, DesktopSets.PrivateOptions));
}
