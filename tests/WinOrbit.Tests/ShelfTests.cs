using System.IO;
using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class ShelfTests
{
    private static ShelfItem F(string path) => new() { Kind = ShelfKind.File, Path = path };
    private static ShelfItem T(string text) => new() { Kind = ShelfKind.Text, Text = text };

    [Fact]
    public void New_items_go_first_and_a_repeat_moves_to_the_front_instead_of_doubling()
    {
        var existing = new List<ShelfItem> { F(@"C:\a.txt"), F(@"C:\b.txt"), T("hello") };
        var merged = FileShelf.Merge(existing, new[] { F(@"c:\B.TXT"), F(@"C:\new.png") }, 40, out var added);
        Assert.Equal(1, added);
        Assert.Equal(new[] { @"c:\B.TXT", @"C:\new.png", @"C:\a.txt", "" }, merged.Select(m => m.Path));
        Assert.Equal(4, merged.Count);
    }

    [Fact]
    public void Same_text_is_kept_once_but_text_never_matches_a_file()
    {
        var merged = FileShelf.Merge(new List<ShelfItem> { T("x") }, new[] { T("x"), T("x"), F("x") }, 40, out var added);
        Assert.Equal(1, added);
        Assert.Equal(2, merged.Count);
        Assert.True(FileShelf.Same(F(@"C:\Folder\"), F(@"c:\folder")));
    }

    [Fact]
    public void The_oldest_fall_off_past_the_limit()
    {
        var existing = Enumerable.Range(0, 5).Select(i => F($@"C:\{i}")).ToList();
        var merged = FileShelf.Merge(existing, new[] { F(@"C:\new") }, 5, out var added);
        Assert.Equal(1, added);
        Assert.Equal(5, merged.Count);
        Assert.Equal(@"C:\new", merged[0].Path);
        Assert.DoesNotContain(merged, m => m.Path == @"C:\4");
    }

    [Fact]
    public void A_picture_only_the_shelf_has_outstays_files_that_exist_elsewhere()
    {
        var existing = Enumerable.Range(0, 5).Select(i => F($@"C:\{i}")).ToList();
        bool Precious(ShelfItem i) => i.Path is @"C:\3" or @"C:\4";
        Assert.Equal([@"C:\new", @"C:\0", @"C:\1", @"C:\3", @"C:\4"], FileShelf.Merge(existing, [F(@"C:\new")], 5, out _, Precious).Select(i => i.Path));
        // Forty photos dropped at once don't push it off either, but the first new one always gets a place.
        Assert.Equal([@"C:\new", @"C:\a", @"C:\3", @"C:\4"], FileShelf.Merge(existing, [F(@"C:\new"), F(@"C:\a"), F(@"C:\b"), F(@"C:\c")], 4, out var added, Precious).Select(i => i.Path));
        Assert.Equal(2, added);
        Assert.Equal([@"C:\a", @"C:\3"], FileShelf.Merge([F(@"C:\3"), F(@"C:\4")], [F(@"C:\a"), F(@"C:\b")], 2, out _, Precious).Select(i => i.Path));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   \n ", null)]
    [InlineData("  hi there \n", "hi there")]
    public void Blank_text_is_refused_and_the_rest_trimmed(string? input, string? expected) =>
        Assert.Equal(expected, FileShelf.CleanText(input));

    [Fact]
    public void Very_long_text_is_capped() =>
        Assert.Equal(FileShelf.MaxText, FileShelf.CleanText(new string('a', FileShelf.MaxText + 50))!.Length);

    [Fact]
    public void A_missing_file_is_gone_only_if_its_drive_is_there()
    {
        bool none(string _) => false;
        Assert.True(FileShelf.Gone(F(@"C:\deleted.txt"), none, d => d == @"C:\"));
        Assert.False(FileShelf.Gone(F(@"E:\usb.txt"), none, d => d == @"C:\"));        // stick unplugged: keep it
        Assert.False(FileShelf.Gone(F(@"C:\here.txt"), p => p == @"C:\here.txt", none));
        Assert.False(FileShelf.Gone(T("text never goes"), none, _ => true));
    }

    [Theory]
    [InlineData("https://example.com/a?b=1", true)]
    [InlineData("http://x.org", true)]
    [InlineData("ftp://x.org", false)]
    [InlineData("see https://x.org", false)]
    [InlineData("https://x.org and more", false)]
    [InlineData("https://a.com\nhttps://b.com", false)]
    public void Links_are_single_web_addresses(string text, bool link) => Assert.Equal(link, ClipboardHistory.IsLink(text));

    [Fact]
    public void Only_files_the_shelf_made_are_ever_tidied_away()
    {
        Assert.True(FileShelf.OwnFile(Path.Combine("x", FileShelf.ZipName(new DateTime(2026, 12, 3, 9, 5, 7)))));
        Assert.True(FileShelf.OwnFile(Path.Combine("x", FileShelf.ImageName(DateTime.Now))));
        Assert.False(FileShelf.OwnFile(@"x\Shelf notes.txt"));
        Assert.False(FileShelf.OwnFile(@"x\holiday.png"));
        Assert.Equal("Shelf 2026-12-03 090507.zip", FileShelf.ZipName(new DateTime(2026, 12, 3, 9, 5, 7)));
    }

    [Fact]
    public void Same_names_in_one_zip_get_a_number()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Assert.Equal("a.txt", FileShelf.UniqueEntry("a.txt", used));
        Assert.Equal("A (2).txt", FileShelf.UniqueEntry("A.txt", used));
        Assert.Equal("a (3).txt", FileShelf.UniqueEntry("a.txt", used));
        Assert.Equal("item", FileShelf.UniqueEntry("", used));
    }

    [Fact]
    public void Send_to_passes_every_path_after_the_switch()
    {
        Assert.Null(FileShelf.CommandLine(new[] { "--startup" }));
        Assert.Empty(FileShelf.CommandLine(new[] { "--shelf" })!);
        Assert.Equal(new[] { @"C:\a b.txt", @"D:\c" }, FileShelf.CommandLine(new[] { "--SHELF", @"C:\a b.txt", " ", @"D:\c" }));
    }

    [Theory]
    [InlineData(0, 0, "File shelf")]
    [InlineData(1, 0, "1 file")]
    [InlineData(3, 1, "3 files · 1 snippet")]
    [InlineData(0, 2, "2 snippets")]
    public void The_header_counts_files_and_snippets(int files, int texts, string expected) =>
        Assert.Equal(expected, FileShelf.Summary(files, texts));

    [Fact]
    public void Old_data_files_load_with_an_empty_shelf_and_the_shelf_round_trips()
    {
        var old = JsonSerializer.Deserialize<UserData>("""{"Notes":{"island":"hi"}}""", Json.Options)!;
        Assert.Empty(old.Shelf);

        var data = new UserData { Shelf = { F(@"C:\a.txt"), T("note") } };
        var back = JsonSerializer.Deserialize<UserData>(JsonSerializer.Serialize(data, Json.Options), Json.Options)!;
        Assert.Equal(ShelfKind.File, back.Shelf[0].Kind);
        Assert.Equal("note", back.Shelf[1].Text);
    }

    [Theory]
    [InlineData(@"C:\x\setup.exe", false)]
    [InlineData(@"C:\x\run.ps1", false)]
    [InlineData(@"C:\x\link.lnk", false)]
    [InlineData(@"C:\x\photo.png", true)]
    [InlineData(@"C:\x\report.pdf", true)]
    [InlineData(@"C:\x\letter.docx", true)]
    [InlineData(@"C:\x\letter.docm", false)]
    [InlineData(@"C:\x\run.pyw", false)]
    [InlineData(@"C:\x\help.chm", false)]
    [InlineData(@"C:\x\a.settingcontent-ms", false)]
    [InlineData(@"C:\x\setup.exe ", false)]
    public void A_double_click_on_the_shelf_never_starts_a_program(string path, bool opens) =>
        Assert.Equal(opens, IslandWindow.SafeToOpen(path));

    [Fact]
    public void A_folder_on_the_shelf_opens_and_never_the_program_beside_it()
    {
        var root = Path.Combine(Path.GetTempPath(), "wo-open-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "report");
        Directory.CreateDirectory(folder);
        try
        {
            var file = folder + ".exe";
            File.WriteAllText(file, "");
            Assert.Equal(folder + @"\", IslandWindow.OpenTarget(folder));
            Assert.Equal(folder + @"\", IslandWindow.OpenTarget(folder + @"\"));
            Assert.Equal(file, IslandWindow.OpenTarget(file));
            Assert.Null(IslandWindow.OpenTarget(Path.Combine(root, "gone")));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Shelf_add_remove_and_zip_work_on_real_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "wo-shelf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var data = new UserData();
            var saves = 0;
            var shelf = new FileShelf(() => data, () => saves++, Path.Combine(root, "shelf"), File.Delete);
            var a = Path.Combine(root, "a.txt"); File.WriteAllText(a, "aaa");
            var dir = Path.Combine(root, "pics"); Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "b.txt"), "bbb");
            var changes = 0;
            shelf.Changed += () => changes++;

            Assert.Equal(2, shelf.AddPaths(new[] { a, dir, Path.Combine(root, "missing.txt") }));
            Assert.Equal(0, shelf.AddPaths(new[] { a }));
            Assert.True(shelf.AddText(" hello "));
            Assert.Equal(ShelfKind.Folder, shelf.Items.Single(i => i.Path == dir).Kind);

            var zip = Assert.Single((await shelf.MakeAsync(ShelfAction.Zip, [.. shelf.FilePaths])).Files);
            Assert.True(File.Exists(zip));
            using (var z = System.IO.Compression.ZipFile.OpenRead(zip))
                Assert.Equal(new[] { "a.txt", "pics/b.txt" }, z.Entries.Select(e => e.FullName).OrderBy(n => n));
            Assert.Equal(zip, shelf.Items[0].Path);

            shelf.Remove(shelf.Items[0]);   // the zip leaves the shelf, so its file is tidied away
            Assert.False(File.Exists(zip), string.Join("|", shelf.Items.Select(i => i.Path)) + " // " + string.Join("|", Directory.GetFiles(shelf.Folder)));
            Assert.True(File.Exists(a));     // the user's own files are never touched

            File.Delete(a);
            shelf.Prune();
            Assert.DoesNotContain(shelf.Items, i => i.Path == a);
            shelf.Clear();
            Assert.Equal(0, shelf.Count);
            Assert.True(changes >= 5);
            Assert.Equal(changes, saves);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    [Fact]
    public void Use_once_keeps_the_shelfs_own_file_for_a_day_for_whoever_reads_it_late()
    {
        var root = Directory.CreateTempSubdirectory("wo-once-").FullName;
        try
        {
            var data = new UserData();
            var tidied = new List<string>();
            FileShelf Start() => new(() => data, () => { }, root, tidied.Add);
            var shelf = Start();
            var zip = Path.Combine(root, FileShelf.ZipName(DateTime.Now));
            var mine = Path.Combine(root, "mine.txt");
            File.WriteAllText(zip, ""); File.WriteAllText(mine, "");
            shelf.AddPaths([zip, mine]);

            shelf.Used([.. shelf.Items]);
            Assert.Empty(shelf.Items);
            Start();
            Assert.Empty(tidied);
            Assert.Equal([zip], data.ShelfUsed.Keys);          // your own file is never written down, let alone tidied
            shelf.TidyUsed(DateTime.UtcNow.AddHours(25));
            Assert.Equal([zip], tidied);
            Assert.Empty(data.ShelfUsed);

            // Put back on the shelf in the meantime: it stays.
            tidied.Clear();
            shelf.AddPaths([zip]);
            data.ShelfUsed[zip] = DateTime.UtcNow.AddDays(-2);
            Start();
            Assert.Empty(tidied);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(@"\\nas\photos\a.jpg", true)]
    [InlineData(@"\\?\C:\long\a.jpg", false)]
    [InlineData(@"C:\a.jpg", false)]
    [InlineData("", false)]
    [InlineData("?:x", false)]
    public void Only_what_is_on_another_computer_may_keep_you_waiting(string path, bool far) => Assert.Equal(far, FileShelf.Far(path));

    // ------------------------------------------------------------------ converting pictures

    [Theory]
    [InlineData(@"C:\p\IMG_0042.HEIC", "Save as JPG|Save as PNG|Smaller copy for sharing")]
    [InlineData(@"C:\p\shot.png", "Save as JPG|Smaller copy for sharing")]
    [InlineData(@"C:\p\photo.jpeg", "Save as PNG|Smaller copy for sharing")]
    public void A_picture_offers_the_other_format_and_a_smaller_copy(string path, string expected) =>
        Assert.Equal(expected, string.Join("|", FileShelf.ConvertChoices(path).Select(c => c.Label)));

    [Fact]
    public void Converted_copies_keep_the_name_and_never_overwrite()
    {
        Assert.Equal("IMG_0042.jpg", FileShelf.ConvertedName(@"C:\p\IMG_0042.HEIC", ".jpg", false));
        Assert.Equal("IMG_0042 (small).jpg", FileShelf.ConvertedName(@"C:\p\IMG_0042.HEIC", ".jpg", true));
        Assert.Equal("picture.png", FileShelf.ConvertedName(@"C:\p\.png", ".png", false));
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"D:\c\a.jpg", @"D:\c\a (2).jpg" };
        Assert.Equal(@"D:\c\a (3).jpg", FileShelf.UniqueFile(@"D:\c", "a.jpg", taken.Contains));
        Assert.Equal(@"D:\c\b.jpg", FileShelf.UniqueFile(@"D:\c", "b.jpg", taken.Contains));
    }

    [Theory]
    [InlineData(4000, 3000, 1920, 1920, 1440)]
    [InlineData(3000, 4000, 1920, 1440, 1920)]
    [InlineData(800, 600, 1920, 800, 600)]
    [InlineData(5000, 10, 1920, 1920, 4)]
    [InlineData(4000, 3000, 0, 4000, 3000)]
    public void Smaller_copies_fit_the_longest_side(int w, int h, int max, int ew, int eh) =>
        Assert.Equal((ew, eh), FileShelf.FitWithin(w, h, max));

    [Theory]
    [InlineData(1, 0, false)] [InlineData(2, 0, true)] [InlineData(3, 180, false)] [InlineData(4, 180, true)]
    [InlineData(5, 90, true)] [InlineData(6, 90, false)] [InlineData(7, 270, true)] [InlineData(8, 270, false)]
    [InlineData(0, 0, false)] [InlineData(42, 0, false)]
    public void Phone_photos_are_turned_upright(int orientation, int turn, bool mirror) =>
        Assert.Equal((turn, mirror), FileShelf.Upright(orientation));

    [Theory]
    [InlineData(1, 144, 96)]
    [InlineData(6, 64, 96)]    // held upright, stored sideways
    [InlineData(8, 64, 96)]
    public void Tiles_show_phone_photos_upright(int orientation, int w, int h)
    {
        var path = Path.Combine(Path.GetTempPath(), "wo-thumb-" + Guid.NewGuid().ToString("N") + ".jpg");
        try
        {
            SaveJpeg(path, 600, 400, orientation);
            var thumb = FileShelf.Thumb(path);
            Assert.Equal((w, h), (thumb.PixelWidth, thumb.PixelHeight));
            Assert.True(thumb.IsFrozen);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public void See_through_pixels_go_onto_white_for_jpg()
    {
        var px = new byte[] { 0, 0, 0, 0, /**/ 0, 0, 255, 255, /**/ 0, 0, 0, 128 };   // clear, opaque red, half-clear black
        FileShelf.OnWhite(px);
        Assert.Equal(new byte[] { 255, 255, 255, 255, /**/ 0, 0, 255, 255, /**/ 127, 127, 127, 255 }, px);
    }

    [Fact]
    public void Pictures_include_phone_formats()
    {
        Assert.True(FileShelf.IsImage(@"C:\p\IMG_1.HEIC"));
        Assert.True(FileShelf.IsImage(@"C:\p\scan.tiff"));
        Assert.False(FileShelf.IsImage(@"C:\p\notes.txt"));
    }

    [Fact]
    public async Task Converting_real_pictures_flattens_shrinks_and_turns_them_upright_and_tidies_the_copies()
    {
        var root = Path.Combine(Path.GetTempPath(), "wo-conv-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var data = new UserData();
            var shelf = new FileShelf(() => data, () => { }, Path.Combine(root, "shelf"), File.Delete);

            // A logo with a see-through corner, as PNG: to JPG it gets a white corner and stays the same size.
            var logo = Path.Combine(root, "logo.png");
            SavePng(logo, 64, 48, clearCorner: true);
            var jpg = (await shelf.ConvertAsync(logo, ShelfConvert.Jpg));
            Assert.Equal(Path.Combine(shelf.ConvertedFolder, "logo.jpg"), jpg);
            var (w, h, corner) = Read(jpg!);
            Assert.Equal((64, 48), (w, h));
            Assert.True(corner.R > 240 && corner.G > 240 && corner.B > 240, $"corner {corner}");
            Assert.Equal(jpg, shelf.Items[0].Path);   // the copy is on the shelf, first

            // A big opaque picture: the smaller copy is a JPG no wider than 1920; a see-through one stays PNG.
            var big = Path.Combine(root, "big.png");
            SavePng(big, 4000, 3000, clearCorner: false);
            var small = (await shelf.ConvertAsync(big, ShelfConvert.Smaller))!;
            Assert.Equal("big (small).jpg", Path.GetFileName(small));
            Assert.Equal((1920, 1440), (Read(small).W, Read(small).H));
            Assert.Equal("logo (small).png", Path.GetFileName((await shelf.ConvertAsync(logo, ShelfConvert.Smaller))));

            // A phone photo stored sideways (orientation 6): the PNG copy comes out upright, its sides swapped.
            var phone = Path.Combine(root, "phone.jpg");
            SaveJpeg(phone, 60, 40, orientation: 6);
            var upright = (await shelf.ConvertAsync(phone, ShelfConvert.Png))!;
            Assert.Equal((40, 60), (Read(upright).W, Read(upright).H));

            // Converting again never overwrites; taking a copy off the shelf deletes it; the originals stay.
            var again = (await shelf.ConvertAsync(logo, ShelfConvert.Jpg));
            Assert.Equal("logo (2).jpg", Path.GetFileName(again));
            shelf.Remove(shelf.Items.Single(i => i.Path == jpg));
            Assert.False(File.Exists(jpg));
            Assert.True(File.Exists(again));
            Assert.True(File.Exists(logo) && File.Exists(big) && File.Exists(phone));

            // Something that isn't a picture fails quietly.
            var bad = Path.Combine(root, "fake.png"); File.WriteAllText(bad, "not a picture");
            Assert.Null((await shelf.ConvertAsync(bad, ShelfConvert.Jpg)));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    // ------------------------------------------------------------------ copy text in picture

    [Fact]
    public void Read_text_is_one_line_per_line_without_blanks_or_spaces_inside_Chinese_and_Japanese()
    {
        Assert.Equal("Hello there" + Environment.NewLine + "second line", PictureText.Tidy(["  Hello there ", "", "   ", "second line"]));
        Assert.Equal("你好世界", PictureText.Tidy(["你 好 世 界"]));
        Assert.Equal("日本語です。", PictureText.Tidy(["日本 語 です 。"]));
        Assert.Equal("WinOrbit 你好 2026", PictureText.Tidy(["WinOrbit 你 好 2026"]));
        Assert.Equal("안녕 하세요", PictureText.Tidy(["안녕 하세요"]));   // Korean really has spaces
        Assert.Equal("", PictureText.Tidy([]));
    }

    [Theory]
    [InlineData(800, 600, 2600, 2)]       // a small screenshot is doubled
    [InlineData(1000, 10, 1500, 1.5)]     // ...but never past the recogniser's limit
    [InlineData(1300, 600, 2600, 1)]
    [InlineData(5200, 100, 2600, 0.5)]    // a huge photo is shrunk to fit
    [InlineData(0, 0, 2600, 1)]
    public void Pictures_are_scaled_to_a_size_the_recogniser_reads_well(int w, int h, int max, double expected) =>
        Assert.Equal(expected, PictureText.ReadingScale(w, h, max), 3);

    [Fact]
    public void The_copied_note_counts_lines()
    {
        Assert.Equal("Text copied — press Ctrl+V to paste", PictureText.CopiedNote("just one"));
        Assert.Equal("3 lines of text copied — press Ctrl+V to paste", PictureText.CopiedNote("a\r\nb\r\nc"));
    }

    [Fact]
    public async Task Text_is_read_from_a_real_picture_on_this_PC()
    {
        var root = Path.Combine(Path.GetTempPath(), "wo-ocr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // Black words on a see-through background (a typical copied snippet): read as text on white.
            var words = Path.Combine(root, "words.png");
            WpfTest.Run(() => SaveText(words, "Hello WinOrbit 2026"));
            var (outcome, text) = await PictureText.ReadAsync(words);
            if (outcome == PictureText.Outcome.NoLanguage) return;   // a Windows without any text-recognition language
            Assert.Equal(PictureText.Outcome.Read, outcome);
            Assert.Contains("WinOrbit", text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("2026", text);

            var blank = Path.Combine(root, "blank.png");
            SavePng(blank, 300, 200, clearCorner: false);
            Assert.Equal(PictureText.Outcome.NoText, (await PictureText.ReadAsync(blank)).Outcome);

            var fake = Path.Combine(root, "fake.png"); File.WriteAllText(fake, "not a picture");
            Assert.Equal(PictureText.Outcome.Failed, (await PictureText.ReadAsync(fake)).Outcome);
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    private static void SaveText(string path, string text)
    {
        var ft = new System.Windows.Media.FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
            new System.Windows.Media.Typeface("Segoe UI"), 28, System.Windows.Media.Brushes.Black, 1.0);
        var v = new System.Windows.Media.DrawingVisual();
        using (var dc = v.RenderOpen()) dc.DrawText(ft, new System.Windows.Point(20, 20));
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ft.Width + 40, (int)ft.Height + 40, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(v);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private static void SavePng(string path, int w, int h, bool clearCorner)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 200; px[i + 1] = 80; px[i + 2] = 30; px[i + 3] = 255; }
        if (clearCorner) for (var y = 0; y < 8; y++) for (var x = 0; x < 8; x++) px[(y * w + x) * 4 + 3] = 0;
        var src = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(src));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private static void SaveJpeg(string path, int w, int h, int orientation)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 30; px[i + 1] = 160; px[i + 2] = 90; px[i + 3] = 255; }
        var src = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, px, w * 4);
        var meta = new System.Windows.Media.Imaging.BitmapMetadata("jpg");
        meta.SetQuery("/app1/ifd/{ushort=274}", (ushort)orientation);
        var enc = new System.Windows.Media.Imaging.JpegBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(src, null, meta, null));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private static (int W, int H, (byte R, byte G, byte B) Corner) Read(string path)
    {
        using var fs = File.OpenRead(path);
        var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(fs, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
        var bgra = new System.Windows.Media.Imaging.FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var px = new byte[4];
        bgra.CopyPixels(new System.Windows.Int32Rect(1, 1, 1, 1), px, 4, 0);
        return (frame.PixelWidth, frame.PixelHeight, (px[2], px[1], px[0]));
    }

    [Fact]
    public void Two_pictures_pasted_in_one_second_are_two_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "wo-shelf-" + Guid.NewGuid().ToString("N"));
        try
        {
            var data = new UserData();
            var shelf = new FileShelf(() => data, () => { }, Path.Combine(root, "shelf"), File.Delete);
            var picture = System.Windows.Media.Imaging.BitmapSource.Create(1, 1, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[4], 4);
            Assert.True(shelf.AddImage(picture));
            Assert.True(shelf.AddImage(picture));
            Assert.Equal(2, shelf.FilePaths.Distinct().Count());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
