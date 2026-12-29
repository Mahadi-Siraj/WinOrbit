using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

// It turns animations up and down, which is one switch for the whole program: nothing else may run meanwhile.
[Collection(DataFolderTests.Name)]
public class DropTileTests
{
    private static string Offered(string[]? files, params string[] missing) =>
        string.Join(" ", DropTiles.For(files, f => !f.EndsWith('\\') && !missing.Contains(f), f => f.EndsWith('\\') && !missing.Contains(f)));

    // ------------------------------------------------------------------ which tiles

    [Fact]
    public void The_tiles_suit_what_is_dragged()
    {
        Assert.Equal("", Offered(null));                                        // text or a link
        Assert.Equal("", Offered([]));
        Assert.Equal("", Offered([@"C:\a.txt"]));                               // nothing worth doing: the shelf as always
        Assert.Equal("Smaller Text", Offered([@"C:\a.JPG"]));
        Assert.Equal("Zip Smaller", Offered([@"C:\a.jpg", @"C:\b.png"]));
        Assert.Equal("Zip", Offered([@"C:\a.jpg", @"C:\b.txt"]));
        Assert.Equal("Zip", Offered([@"C:\Photos\"]));
        Assert.Equal("Zip", Offered([@"C:\Photos\", @"C:\a.jpg"]));
        Assert.Equal("Zip", Offered([.. Enumerable.Range(0, 500).Select(i => $@"C:\{i}.txt")]));
    }

    [Fact]
    public void A_missing_file_offers_nothing()
    {
        Assert.Equal("", Offered([@"C:\a.jpg"], @"C:\a.jpg"));
        Assert.Equal("", Offered([@"C:\Photos\"], @"C:\Photos\"));
        Assert.Equal("", Offered([@"C:\a.txt", @"C:\b.txt"], @"C:\a.txt", @"C:\b.txt"));
        Assert.Equal("Zip", Offered([@"C:\a.txt", @"C:\b.txt", @"C:\c.txt"], @"C:\a.txt"));
    }

    [Fact]
    public void More_pictures_than_the_shelf_holds_are_only_zipped()
    {
        string[] Pictures(int n) => [.. Enumerable.Range(0, n).Select(i => $@"C:\{i}.jpg")];
        Assert.Equal("Zip Smaller", Offered(Pictures(FileShelf.MaxItems)));
        Assert.Equal("Zip", Offered(Pictures(FileShelf.MaxItems + 1)));   // copies past the shelf's end would be tidied away
        Assert.Equal([ShelfAction.Zip], DropTiles.For(Pictures(3), _ => true, _ => false, room: 2));   // the shelf is nearly full
    }

    [Fact]
    public void Only_as_many_files_are_looked_up_as_the_answer_needs()
    {
        var looked = 0;
        DropTiles.For([.. Enumerable.Range(0, 500).Select(i => $@"C:\{i}.txt")], _ => { looked++; return true; }, _ => false);
        Assert.Equal(2, looked);
    }

    // ------------------------------------------------------------------ where they are

    public static TheoryData<string, string, double, double, int> Everywhere()
    {
        var all = new TheoryData<string, string, double, double, int>();
        foreach (var edge in IslandWindow.Edges)
            foreach (var shape in IslandWindow.Shapes)
                foreach (var (w, h) in new[] { (IslandWindow.MinPanelWidth, IslandWindow.MinPanelHeight), (460, 290), (IslandWindow.MaxPanelWidth, IslandWindow.MaxPanelHeight) })
                    foreach (var count in new[] { 1, 2 })
                        all.Add(edge, shape, w, h, count);
        return all;
    }

    [Theory]
    [MemberData(nameof(Everywhere))]
    public void Hit_areas_are_big_apart_from_each_other_and_inside_the_glass(string edge, string shape, double width, double height, int count)
    {
        // The drop area inside the open island: 14 px of glass round it, the tab bar and the heading over it.
        var room = new Size(width - 28, height - 24 - 38 - 10 - 36);
        var (keep, tiles) = DropTiles.Layout(room, count, edge);
        var hits = DropTiles.Hits(room, tiles);
        Assert.Equal(count, tiles.Count);
        Assert.Equal(count, hits.Count);

        var kept = new Rect(keep.Left, keep.Top, room.Width - keep.Left - keep.Right, room.Height - keep.Top - keep.Bottom);
        Assert.True(kept.Width >= DropTiles.MinKeep && kept.Height >= 44, $"keep {kept}");
        for (var i = 0; i < count; i++)
        {
            Assert.True(tiles[i].Width >= 88 && tiles[i].Height >= 44, $"tile {tiles[i]}");
            Assert.True(hits[i].Contains(tiles[i]));
            Assert.False(hits[i].IntersectsWith(kept));
            for (var k = 0; k < i; k++) Assert.False(hits[i].IntersectsWith(hits[k]));
            // A tile that leans stays clear of what is beside it.
            Assert.True(Math.Min(Distance(tiles[i], kept), count == 2 ? Distance(tiles[0], tiles[1]) : 99) > DropTiles.LeanBy);
        }

        // In the island's own coordinates, and from there in its window.
        var glass = new Rect(0, 0, width, height);
        var (windowWidth, windowHeight) = IslandWindow.WindowSize(width, height);
        var m = shape == "Notch" ? 0 : 1;
        var at = edge switch
        {
            "Bottom" => new Vector((windowWidth - width) / 2, windowHeight - height - m),
            "Left" => new Vector(m, (windowHeight - height) / 2),
            "Right" => new Vector(windowWidth - width - m, (windowHeight - height) / 2),
            _ => new Vector((windowWidth - width) / 2, m),
        };
        var settings = new IslandSettings { Shape = shape, Edge = edge };
        var corners = IslandWindow.CornersFor(settings, IslandTuning.PanelRadius(settings), edge);
        foreach (var hit in hits)
        {
            var inPanel = Rect.Offset(hit, 14, height - 14 - room.Height);
            Assert.True(glass.Contains(inPanel), $"{inPanel} in {glass}");
            Assert.True(new Rect(0, 0, windowWidth, windowHeight).Contains(Rect.Offset(inPanel, at)));
        }
        foreach (var tile in tiles)
        {
            var inPanel = Rect.Offset(tile, 14, height - 14 - room.Height);
            foreach (var (corner, radius, centre) in new[]
            {
                (inPanel.BottomLeft, corners.BottomLeft, new Point(corners.BottomLeft, height - corners.BottomLeft)),
                (inPanel.BottomRight, corners.BottomRight, new Point(width - corners.BottomRight, height - corners.BottomRight)),
            })
            {
                var cut = (corner.X < radius || corner.X > width - radius) && corner.Y > height - radius;
                Assert.True(!cut || (corner - centre).Length <= radius + 14 * 0.42, $"{shape} {edge}: {corner} is off the glass");   // the tile's own corner is round too
            }
        }

        // At the island's own rim a tile still takes the drop, and where a drag comes in it is kept.
        Assert.Contains(hits, h => h.Bottom == room.Height + 14);
        Assert.Contains(hits, h => h.Left == -14 || h.Right == room.Width + 14);
        var arrives = edge switch { "Left" => new Point(-10, room.Height / 2), "Right" => new Point(room.Width + 10, room.Height / 2), _ => new Point(room.Width / 2, 10) };
        Assert.DoesNotContain(hits, h => h.Contains(arrives));
    }

    private static double Distance(Rect a, Rect b)
    {
        var x = Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right));
        var y = Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
        return Math.Sqrt(x * x + y * y);
    }

    /// <summary>The heading over the tiles changes with the one aimed at: on a second line, a long file name would push them down.</summary>
    [Fact]
    public void The_heading_over_the_tiles_never_takes_a_second_line()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "WinOrbit.sln"))) dir = dir.Parent;
        System.Xml.Linq.XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var heading = System.Xml.Linq.XDocument.Load(Path.Combine(dir.FullName, "src", "WinOrbit", "Island", "IslandWindow.xaml")).Descendants().Single(e => (string?)e.Attribute(x + "Name") == "ShelfHeader");
        Assert.Equal("NoWrap", (string?)heading.Attribute("TextWrapping"));
        Assert.Equal("28", (string?)heading.Parent!.Attribute("MinHeight"));   // as tall without the buttons beside it as with them
    }

    [Theory]
    [InlineData("Top", false)] [InlineData("Bottom", false)] [InlineData("Left", true)] [InlineData("Right", true)]
    public void Two_tiles_are_a_row_on_top_and_bottom_and_a_stack_on_the_sides(string edge, bool stack)
    {
        var (_, tiles) = DropTiles.Layout(new Size(432, 182), 2, edge);
        Assert.Equal(stack, tiles[0].X == tiles[1].X);
        Assert.Equal(!stack, tiles[0].Y == tiles[1].Y);
    }

    [Fact]
    public void The_tile_leans_at_most_four_pixels_towards_the_pointer()
    {
        var tile = new Rect(100, 0, 140, 180);
        Assert.Equal(default, DropTiles.Lean(tile, new Point(170, 90)));
        Assert.Equal(new Vector(4, 0), DropTiles.Lean(tile, new Point(240, 90)));
        Assert.Equal(new Vector(0, -4), DropTiles.Lean(tile, new Point(170, 0)));
        for (var x = 80; x < 260; x += 7)
            for (var y = -14; y < 200; y += 7)
            {
                var lean = DropTiles.Lean(tile, new Point(x, y));
                Assert.True(lean.Length <= DropTiles.LeanBy + 1e-9);
                Assert.True(lean.X * (x - 170) >= 0 && lean.Y * (y - 90) >= 0);
            }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void The_tiles_can_be_aimed_at_once_they_have_arrived_and_stay_where_they_are(double intensity) => WpfTest.Run(() =>
    {
        var before = Motion.Intensity;
        Motion.Intensity = intensity;
        try
        {
            var tiles = new DropTiles { Width = 432, Height = 182 };
            var keep = tiles.Show([ShelfAction.Zip, ShelfAction.Smaller], ["a.jpg", "b.jpg", "c.jpg"], new Size(432, 182), "Top", Colors.CadetBlue, wait: 10_000);
            tiles.Measure(new Size(432, 182));
            tiles.Arrange(new Rect(0, 0, 432, 182));
            Assert.True(tiles.Showing);
            Assert.True(keep.Left > 100 && keep.Right > 100);
            Assert.False(tiles.Follow(new Point(20, 90)));
            Assert.Null(tiles.Aimed);   // still arriving: letting go now keeps the file

            tiles.Show([ShelfAction.Zip, ShelfAction.Smaller], ["a.jpg", "b.jpg", "c.jpg"], new Size(432, 182), "Top", Colors.CadetBlue, wait: 0);
            var places = tiles.Children.Cast<FrameworkElement>().Select(t => (System.Windows.Controls.Canvas.GetLeft(t), t.Width)).ToList();
            Assert.True(tiles.Follow(new Point(440, 190)));
            Assert.Equal(ShelfAction.Smaller, tiles.Aimed);   // over the rim beside it
            Assert.True(tiles.Follow(new Point(20, 90)));
            Assert.Equal(ShelfAction.Zip, tiles.Aimed);
            Assert.False(tiles.Follow(new Point(24, 90)));                      // the same tile: nothing to say again
            Assert.True(tiles.Follow(new Point(216, 90)));
            Assert.Null(tiles.Aimed);
            Assert.Equal(places, tiles.Children.Cast<FrameworkElement>().Select(t => (System.Windows.Controls.Canvas.GetLeft(t), t.Width)));

            // Screen readers can name them.
            var peers = tiles.Children.Cast<UIElement>().Select(UIElementAutomationPeer.CreatePeerForElement).ToList();
            Assert.Equal(["Zip", "Smaller copy"], peers.Select(p => p.GetName()));
            Assert.Equal("3 files into one", peers[0].GetHelpText());

            tiles.Clear();
            Assert.False(tiles.Showing);
            Assert.Empty(tiles.Children);
            Assert.False(tiles.Follow(new Point(20, 90)));
            Assert.Null(tiles.Aimed);
        }
        finally { Motion.Intensity = before; }
    });

    // ------------------------------------------------------------------ the words

    [Fact]
    public void The_heading_says_what_letting_go_will_do()
    {
        Assert.Equal("Release to zip 3 files", DropWords.Release(ShelfAction.Zip, ["a", "b", "c"]));
        Assert.Equal(@"Release to zip D:\", DropWords.Release(ShelfAction.Zip, [@"D:\"]));
        Assert.Equal("Release to zip Photos", DropWords.Release(ShelfAction.Zip, [@"C:\Photos\"]));
        Assert.Equal("Release for a smaller copy · a.jpg", DropWords.Release(ShelfAction.Smaller, [@"C:\a.jpg"]));
        Assert.Equal("Release for 2 smaller copies", DropWords.Release(ShelfAction.Smaller, ["a.jpg", "b.jpg"]));
        Assert.Equal("Release to copy its text · a.jpg", DropWords.Release(ShelfAction.Text, [@"C:\a.jpg"]));
        Assert.Equal("Zipping 3 files", DropWords.Working(ShelfAction.Zip, ["a", "b", "c"]));
        Assert.Equal("Making a.jpg smaller", DropWords.Working(ShelfAction.Smaller, [@"C:\a.jpg"]));
        Assert.Equal("Making 2 pictures smaller", DropWords.Working(ShelfAction.Smaller, ["a.jpg", "b.jpg"]));
    }

    [Fact]
    public void The_result_says_the_sizes_or_plainly_that_there_is_no_copy()
    {
        const long mb = 1048576;
        (string, string) Of(ShelfAction what, string[] from, ShelfMade made) => DropWords.Result(what, from, made);
        string[] one = [@"C:\a.jpg"], three = ["a.jpg", "b.jpg", "c.jpg"];
        var was = (long)(4.1 * mb) + 1;

        Assert.Equal(("a (small).jpg", $"{Fmt.Size(was)} to 620 KB · on the shelf"), Of(ShelfAction.Smaller, one, new(ShelfEnd.Done, [@"X:\a (small).jpg"], was, 620 * 1024)));
        Assert.Equal(("3 files zipped", $"{Fmt.Size(was)} to 620 KB · on the shelf"), Of(ShelfAction.Zip, three, new(ShelfEnd.Done, ["x.zip"], was, 620 * 1024)));
        Assert.Equal(("1 smaller copy", "2 KB to 1 KB · 1 was small already · 1 couldn't be read"), Of(ShelfAction.Smaller, three, new(ShelfEnd.Done, ["a.jpg"], 2048, 1024, 1, 1)));
        Assert.Equal(("2 smaller copies", "2 KB to 1 KB · 1 was small already"), Of(ShelfAction.Smaller, three, new(ShelfEnd.Done, ["a.jpg", "b.jpg"], 2048, 1024, 1)));
        Assert.Equal(("Already small", "No copy made: it would not be smaller"), Of(ShelfAction.Smaller, one, new(ShelfEnd.NotSmaller, [])));
        Assert.Equal(("Already small", "No copies made: none would be smaller"), Of(ShelfAction.Smaller, three, new(ShelfEnd.NotSmaller, [])));
        Assert.Equal(("Already small", "No copies made: none would be smaller · 1 couldn't be read"), Of(ShelfAction.Smaller, three, new(ShelfEnd.NotSmaller, [], Already: 2, Unread: 1)));
        Assert.Equal(("2 files zipped", "2 KB to 1 KB · 1 couldn't be read"), Of(ShelfAction.Zip, three, new(ShelfEnd.Done, ["x.zip"], 2048, 1024, Unread: 1)));
        Assert.Equal(("3 files zipped", "2 KB · on the shelf"), Of(ShelfAction.Zip, three, new(ShelfEnd.Done, ["x.zip"], 2048, 2100)));
        Assert.Equal("Couldn't make the zip", Of(ShelfAction.Zip, three, new(ShelfEnd.Failed, [])).Item1);
        Assert.Equal("Couldn't read that picture", Of(ShelfAction.Smaller, one, new(ShelfEnd.Failed, [])).Item1);
        Assert.Equal("Couldn't read those pictures", Of(ShelfAction.Smaller, three, new(ShelfEnd.Failed, [])).Item1);
    }

    // ------------------------------------------------------------------ the work, on real files

    private static async Task OnShelf(Func<string, FileShelf, Task> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "wo-tiles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var data = new UserData();
            await check(root, new FileShelf(() => data, () => { }, Path.Combine(root, "shelf"), File.Delete));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    private static string[] Everything(FileShelf shelf) => Directory.Exists(shelf.Folder) ? Directory.GetFileSystemEntries(shelf.Folder, "*", SearchOption.AllDirectories).Where(p => p != shelf.ConvertedFolder).ToArray() : [];

    private static string Write(string path, byte[] bytes) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, bytes); return path; }

    private static byte[] Noise(int length) { var b = new byte[length]; new Random(7).NextBytes(b); return b; }

    [Fact]
    public Task A_zip_holds_only_what_was_dropped_and_same_names_both_fit() => OnShelf(async (root, shelf) =>
    {
        var a = Write(Path.Combine(root, "one", "a.txt"), "first"u8.ToArray());
        var b = Write(Path.Combine(root, "two", "a.txt"), "second"u8.ToArray());
        Write(Path.Combine(root, "pics", "deep", "c.txt"), "third"u8.ToArray());
        Directory.CreateDirectory(Path.Combine(root, "nothing in it"));
        var parked = Write(Path.Combine(root, "parked.txt"), [1]);
        shelf.AddPaths([parked]);
        var stamp = new DateTime(2020, 2, 3, 4, 5, 6);
        File.SetLastWriteTime(a, stamp);

        var made = await shelf.MakeAsync(ShelfAction.Zip, [a, b, Path.Combine(root, "pics"), Path.Combine(root, "nothing in it"), Path.Combine(root, "gone.txt")]);
        Assert.Equal(ShelfEnd.Done, made.End);
        var zip = Assert.Single(made.Files);
        Assert.True(FileShelf.OwnFile(zip));
        Assert.Equal(shelf.Folder, Path.GetDirectoryName(zip));
        Assert.Equal([zip, parked], shelf.Items.Select(i => i.Path));
        Assert.Equal(16, made.Before);
        Assert.Equal(1, made.Unread);   // the one that is gone is not passed over in silence
        Assert.Equal(new FileInfo(zip).Length, made.After);
        using (var z = ZipFile.OpenRead(zip))
        {
            Assert.Equal(["a (2).txt", "a.txt", "nothing in it/", "pics/deep/c.txt"], z.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));
            Assert.Equal(stamp, z.GetEntry("a.txt")!.LastWriteTime.DateTime);
            using var second = new StreamReader(z.GetEntry("a (2).txt")!.Open());
            Assert.Equal("second", second.ReadToEnd());
        }

        // Another within the same second gets a name of its own, and both stay.
        var again = await shelf.MakeAsync(ShelfAction.Zip, [a]);
        Assert.NotEqual(zip, again.Files[0]);
        Assert.True(File.Exists(zip) && File.Exists(again.Files[0]));
        Assert.Equal(2, Everything(shelf).Length);
    });

    [Fact]
    public Task Cancelling_leaves_nothing_behind() => OnShelf(async (root, shelf) =>
    {
        var files = Enumerable.Range(0, 40).Select(i => Write(Path.Combine(root, $"{i}.bin"), Noise(1 << 20))).ToArray();
        var seen = new List<double>();
        shelf.JobChanged += () =>
        {
            if (shelf.Job is not { } job) return;
            lock (seen) seen.Add(job.Done);
            if (job.Done > 0) job.Cancel();
        };
        var made = await shelf.MakeAsync(ShelfAction.Zip, files);
        Assert.Equal(ShelfEnd.Cancelled, made.End);
        Assert.Empty(made.Files);
        Assert.Null(shelf.Job);
        Assert.Empty(shelf.Items);
        Assert.Empty(Everything(shelf));
        Assert.All(files, f => Assert.Equal(1 << 20, new FileInfo(f).Length));
        Assert.Contains(seen, d => d > 0 && d < 1);   // it was really under way
    });

    [Fact]
    public Task A_file_that_cannot_be_read_ends_the_zip_without_half_a_file() => OnShelf(async (root, shelf) =>
    {
        var a = Write(Path.Combine(root, "a.bin"), Noise(200_000));
        var b = Write(Path.Combine(root, "b.bin"), Noise(200_000));
        using (new FileStream(b, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal(ShelfEnd.Failed, (await shelf.MakeAsync(ShelfAction.Zip, [a, b])).End);
        Assert.Empty(Everything(shelf));
        Assert.Empty(shelf.Items);
        Assert.Equal(ShelfEnd.Failed, (await shelf.MakeAsync(ShelfAction.Zip, [Path.Combine(root, "gone.txt")])).End);
        Assert.Empty(Everything(shelf));
        Assert.Equal(ShelfEnd.Done, (await shelf.MakeAsync(ShelfAction.Zip, [a, b])).End);   // and the next one works
    });

    [Fact]
    public Task Only_one_thing_is_made_at_a_time_and_a_shelf_that_changes_meanwhile_does_no_harm() => OnShelf(async (root, shelf) =>
    {
        var files = Enumerable.Range(0, 12).Select(i => Write(Path.Combine(root, $"{i}.bin"), Noise(1 << 20))).ToArray();
        var first = shelf.MakeAsync(ShelfAction.Zip, files);
        Assert.Equal(ShelfEnd.Busy, (await shelf.MakeAsync(ShelfAction.Zip, files)).End);
        shelf.AddText("this tidies the shelf's folder");
        var made = await first;
        Assert.Equal(ShelfEnd.Done, made.End);
        Assert.True(File.Exists(made.Files[0]));
        using var z = ZipFile.OpenRead(made.Files[0]);
        Assert.Equal(12, z.Entries.Count);
    });

    [Fact]
    public Task Something_left_half_made_by_a_crash_is_tidied_away() => OnShelf((root, shelf) =>
    {
        Write(Path.Combine(shelf.Folder, "making", "x", "half.zip"), [1, 2, 3]);
        var again = new FileShelf(() => new UserData(), () => { }, shelf.Folder);
        Assert.Empty(Everything(again));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Only_what_leaves_the_shelf_is_deleted() => OnShelf(async (root, shelf) =>
    {
        // After an older backup is restored, newer pictures are in the folder but not on the list.
        var pasted = Write(Path.Combine(shelf.Folder, "Pasted 1.png"), [1]);
        var copy = Write(Path.Combine(shelf.ConvertedFolder, "photo (small).jpg"), [2]);
        var mine = Write(Path.Combine(root, "Pasted 2.png"), [3]);
        shelf.AddPaths([mine]);
        var zip = Assert.Single((await shelf.MakeAsync(ShelfAction.Zip, [mine])).Files);
        shelf.AddText("any change");
        shelf.Prune();
        Assert.True(File.Exists(zip));
        shelf.Clear();
        Assert.False(File.Exists(zip));
        Assert.True(File.Exists(mine) && File.Exists(pasted) && File.Exists(copy));
    });

    [Fact]
    public Task A_zip_leaves_out_what_a_link_leads_to_and_keeps_empty_folders() => OnShelf(async (root, shelf) =>
    {
        var folder = Path.Combine(root, "trip");
        Write(Path.Combine(folder, "a.txt"), [1]);
        Directory.CreateDirectory(Path.Combine(folder, "raw", "later"));
        Write(Path.Combine(root, "private", "secret.txt"), [2]);
        foreach (var (link, to) in new[] { ("out", Path.Combine(root, "private")), ("round", folder) })
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(folder, link)}\" \"{to}\"") { CreateNoWindow = true })!;
            p.WaitForExit();
            Assert.Equal(0, p.ExitCode);
        }
        using var busy = new FileStream(Path.Combine(folder, "open.log"), FileMode.Create, FileAccess.ReadWrite, FileShare.Read);   // as an editor holds it
        var made = await shelf.MakeAsync(ShelfAction.Zip, [folder]);
        Assert.Equal(ShelfEnd.Done, made.End);
        using var zip = ZipFile.OpenRead(made.Files[0]);
        Assert.Equal(["trip/a.txt", "trip/open.log", "trip/raw/later/"], zip.Entries.Select(e => e.FullName).Order());
        foreach (var link in new[] { "out", "round" }) Directory.Delete(Path.Combine(folder, link));   // the links alone
    });

    private static string Picture(string path, int w, int h, bool noisy, int quality = 100)
    {
        var px = new byte[w * h * 4];
        if (noisy) new Random(3).NextBytes(px);
        for (var i = 3; i < px.Length; i += 4) px[i] = 255;
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        BitmapEncoder enc = path.EndsWith(".png") ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = File.Create(path);
        enc.Save(fs);
        return path;
    }

    [Fact]
    public Task A_smaller_copy_leaves_the_original_alone_and_is_not_kept_unless_it_is_smaller() => OnShelf(async (root, shelf) =>
    {
        var big = Picture(Path.Combine(root, "one", "big.jpg"), 2600, 1200, noisy: true);
        var twin = Picture(Path.Combine(root, "two", "big.jpg"), 2600, 1200, noisy: true);
        var small = Picture(Path.Combine(root, "small.jpg"), 300, 200, noisy: true, quality: 10);
        var fake = Write(Path.Combine(root, "fake.png"), "not a picture"u8.ToArray());
        var originals = new[] { big, twin, small, fake }.Select(f => (f, Bytes: File.ReadAllBytes(f), At: File.GetLastWriteTimeUtc(f))).ToList();

        var none = await shelf.MakeAsync(ShelfAction.Smaller, [small]);
        Assert.Equal(ShelfEnd.NotSmaller, none.End);
        Assert.Empty(none.Files);
        Assert.Empty(shelf.Items);
        Assert.Empty(Everything(shelf));

        Assert.Equal(ShelfEnd.Failed, (await shelf.MakeAsync(ShelfAction.Smaller, [fake])).End);
        Assert.Empty(Everything(shelf));

        var made = await shelf.MakeAsync(ShelfAction.Smaller, [big, small, fake, twin]);
        Assert.Equal(ShelfEnd.Done, made.End);
        Assert.Equal((1, 1), (made.Already, made.Unread));
        Assert.Equal(["big (small) (2).jpg", "big (small).jpg"], made.Files.Select(f => Path.GetFileName(f)).Order());
        Assert.All(made.Files, f => Assert.Equal(shelf.ConvertedFolder, Path.GetDirectoryName(f)));
        Assert.Equal(made.Files.Order(), shelf.Items.Select(i => i.Path).Order());
        Assert.Equal(new FileInfo(big).Length + new FileInfo(twin).Length, made.Before);
        Assert.Equal(made.Files.Sum(f => new FileInfo(f).Length), made.After);
        Assert.True(made.After < made.Before);
        foreach (var (f, bytes, at) in originals)
        {
            Assert.Equal(bytes, File.ReadAllBytes(f));
            Assert.Equal(at, File.GetLastWriteTimeUtc(f));
        }
        Assert.Equal(2, Everything(shelf).Length);
    });
}
