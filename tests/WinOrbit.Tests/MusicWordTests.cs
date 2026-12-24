using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>The looks whose words move on their own: springs, comic pages, the drive, messages and the storybook.</summary>
public class MusicWordTests
{
    private static IReadOnlyList<SungLine> Song(double apart, params string[] lines) =>
        LyricTiming.Build(lines.Select((l, i) => new LyricLine(TimeSpan.FromSeconds(1 + i * apart), l)).ToList(), 1 + lines.Length * apart + 5);

    private static readonly IReadOnlyList<SungLine> Sample = LyricTiming.Build(SamplePlayer.SampleLyrics(), 120);
    private static readonly IReadOnlyList<SungLine> Long = Song(6, string.Join(' ', Enumerable.Repeat("and on and on through the night", 5)), "One", "a a a a a a a a");

    [Theory]
    [InlineData(0.8)] [InlineData(1.1)] [InlineData(1.4)] [InlineData(3)]
    public void A_spring_starts_and_ends_exactly_where_it_should(double swings)
    {
        Assert.Equal(0, Swing.Settle(0, swings));
        Assert.Equal(1, Swing.Settle(1, swings));
        Assert.Equal(1, Swing.Settle(7, swings));
        Assert.True(Enumerable.Range(1, 99).Max(i => Swing.Settle(i / 100.0, swings)) > 1, "it goes past the end");
        var last = 0.0;
        for (var x = 0.0; x <= 1.001; x += 0.002)
        {
            var now = Swing.Settle(x, swings);
            Assert.InRange(now, -0.01, 1.7);
            Assert.True(Math.Abs(now - last) < 0.06, "without a jump");
            last = now;
        }
        Assert.Equal(0, Swing.Shake(0, swings));
        Assert.Equal(0, Swing.Shake(1, swings));
    }

    [Fact]
    public void A_rope_is_held_at_both_ends_and_deepest_where_it_is_pressed()
    {
        foreach (var at in new[] { 0.01, 0.2, 0.5, 0.99 })
        {
            Assert.InRange(Swing.Rope(at, at), 0.99, 1);
            for (var x = 0.0; x <= 1; x += 0.05) Assert.InRange(Swing.Rope(x, at), 0, 1);
        }
        Assert.Equal(0, Swing.Rope(0, 0.5));
        Assert.Equal(0, Swing.Rope(1, 0.5));
    }

    [Fact]
    public void The_orbit_has_turned_to_each_word_when_it_is_sung()
    {
        foreach (var line in Sample.Concat(Long))
            for (var i = 0; i < line.Words.Count; i++) Assert.InRange(Swing.Turned(line.Words, line.Words[i].At, 0.4), i - 0.001, line.Words.Count - 1);
        Assert.Equal(0, Swing.Turned([], 3, 0.4));
        // With Reduced Motion it is always at a word, never on the way.
        var words = Sample[0].Words;
        for (var i = 1; i < words.Count; i++)
        {
            Assert.Equal(i, Swing.Turned(words, words[i].At + 0.003, 0));
            Assert.Equal(i, Swing.Turned(words, words[i].At, 0));
            Assert.Equal(i - 1, Swing.Turned(words, words[i].At - 0.001, 0));
        }
    }

    // ------------------------------------------------------------------ comics

    [Fact]
    public void Every_word_is_in_one_panel_and_panels_never_flash()
    {
        foreach (var words in Sample.Concat(Long).Concat(Song(0.5, "Go go go go go go", "No no no no")).Select(l => l.Words))
        {
            var panels = MangaPage.Cut(words);
            Assert.InRange(panels.Length, 1, 4);
            Assert.Equal(0, panels[0].From);
            Assert.Equal(words.Count, panels[^1].To);
            for (var i = 0; i < panels.Length; i++)
            {
                Assert.True(panels[i].To > panels[i].From);
                if (i == 0) continue;
                Assert.Equal(panels[i - 1].To, panels[i].From);
                Assert.True(words[panels[i].From].At - words[panels[i - 1].From].At >= MangaPage.Fastest);
            }
        }
    }

    [Fact]
    public void Panels_fill_the_page_and_leave_room_for_words()
    {
        for (var n = 1; n <= 4; n++)
            foreach (var other in new[] { false, true })
            {
                var frames = MangaPage.Frames(n, other);
                Assert.Equal(n, frames.Length);
                foreach (var f in frames)
                {
                    var inner = MangaPage.Inset(f, 0.01);
                    Assert.All(inner, p => { Assert.InRange(p.X, 0, 1); Assert.InRange(p.Y, 0, 1); });
                    var room = MangaPage.Room(inner);
                    Assert.True(room.Width > 0.25 && room.Height > 0.25, $"{n} {other} {room}");
                }
            }
    }

    // ------------------------------------------------------------------ the drive

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void The_road_reaches_a_new_corner_with_every_word(bool fromRight)
    {
        var words = Sample.SelectMany(l => l.Words.Select((w, i) => (Width: w.Text.Length * 0.25, w.At, First: i == 0, fromRight))).ToArray();
        var corners = MapRoute.Plan(words);
        var times = words.Select(w => w.At).ToArray();
        for (var i = 0; i < corners.Length; i++)
        {
            Assert.True((MapRoute.At(corners, times, times[i]) - corners[i]).Length < 1e-6 || i + 1 < times.Length && times[i + 1] == times[i]);
            var seen = MapRoute.Seen(corners[i].X, corners[i].Y);
            Assert.True(Math.Abs(seen.Y) < 12, $"strays to {seen.Y}");
            if (i == 0) continue;
            var before = MapRoute.Seen(corners[i - 1].X, corners[i - 1].Y);
            Assert.True(fromRight ? seen.X < before.X : seen.X > before.X, "it always drives on");
            Assert.True(Math.Abs(seen.X - before.X) >= (words[i].Width + words[i - 1].Width) / 2, "and two signs never overlap");
        }
        Assert.Equal(default, MapRoute.At([], [], 3));
        Assert.Equal((-1, -1, 0, 1, 2), (MapRoute.Passed([], 3), MapRoute.Passed([1, 2, 3], 0.9), MapRoute.Passed([1, 2, 3], 1), MapRoute.Passed([1, 2, 3], 2.5), MapRoute.Passed([1, 2, 3], 9)));
    }

    // ------------------------------------------------------------------ messages

    [Fact]
    public void The_chorus_is_what_you_say()
    {
        var yours = Texting.Yours(Song(4, "One", "Two", "Sing it", "Three", "Four", "sing IT!", "Five"));
        Assert.Equal([false, false, true, false, false, true, false], yours);
        Assert.Equal([false, false, true, true, false], Texting.Yours(Song(4, "One", "Two", "Three", "Four", "Five")));
        Assert.Contains(false, Texting.Yours(Song(4, "Hey", "Hey", "Hey", "Hey")));
        Assert.Contains(true, Texting.Yours(Song(4, "Hey", "Hey", "Hey", "Hey")));
        Assert.Empty(Texting.Yours([]));
    }

    [Fact]
    public void Dots_show_before_a_line_and_after_the_one_before()
    {
        foreach (var lines in new[] { Sample, Long, Song(0.3, "Quick", "Quicker", "Quickest") })
            for (var i = 0; i < lines.Count; i++)
            {
                Assert.True(Texting.Types(lines, i) < lines[i].At);
                if (i > 0) Assert.True(Texting.Types(lines, i) > lines[i - 1].At);
            }
    }

    // ------------------------------------------------------------------ the storybook

    [Fact]
    public void The_picture_belongs_to_the_line()
    {
        Assert.Equal((Tale.Place.City, Tale.Hour.Night), Tale.Of("Streetlights waking one by one"));
        Assert.Equal(Tale.Place.Rain, Tale.Of("Crying in the Rain").Place);
        Assert.Equal(Tale.Place.Heart, Tale.Of("LOVE, me by the river").Place);
        Assert.Equal(Tale.Place.Sea, Tale.Of("Down by the ocean-side").Place);
        Assert.Equal(Tale.Place.Home, Tale.Of("Take me home").Place);
        Assert.Equal(Tale.Hour.Sunset, Tale.Of("a golden goodbye").Hour);
        Assert.NotEqual(Tale.Place.Heart, Tale.Of("wearing gloves").Place);
        foreach (var odd in new[] { "", "   ", "♪", "夜に駆ける", "أنا أغني لك", "la la la" })
        {
            Assert.Equal(Tale.Of(odd), Tale.Of(odd));
            Assert.True(Enum.IsDefined(Tale.Of(odd).Place) && Enum.IsDefined(Tale.Of(odd).Hour));
        }
        Assert.True(Enumerable.Range(0, 60).Select(i => Tale.Of("la " + i * 7).Place).Distinct().Count() > 2, "lines without a place don't all look the same");
    }

    [Theory]
    [InlineData(0xF0, 0x8A, 0x5B)] [InlineData(0x10, 0x20, 0xFF)] [InlineData(0xFF, 0xFF, 0x00)] [InlineData(0x90, 0x90, 0x90)] [InlineData(0, 0, 0)]
    public void The_light_of_a_room_is_the_same_each_time(byte r, byte g, byte b)
    {
        var accent = Color.FromRgb(r, g, b);
        Assert.Equal(RoomStage.Shade(accent, "Hold the light"), RoomStage.Shade(accent, "Hold the light"));
        foreach (var light in new[] { accent, Colors.White, Colors.Yellow })
            Assert.True(ColorMath.Contrast(Colors.White, ColorMath.Lerp(RoomStage.Edge(light), Colors.Black, 0.43)) >= 6, "the song's card can be read on it");
        Assert.Equal(Colors.Navy, RoomStage.Edge(Colors.Navy));
    }
}

/// <summary>Your own picture behind the words.</summary>
public class MusicPictureTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("winorbit-picture").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private string Save(int width, int height, Func<int, int, Color> colour, BitmapEncoder encoder, string name, ushort? way = null)
    {
        var px = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++) { var c = colour(x, y); var i = (y * width + x) * 4; (px[i], px[i + 1], px[i + 2], px[i + 3]) = (c.B, c.G, c.R, c.A); }
        BitmapMetadata? about = null;
        if (way is { } w) { about = new BitmapMetadata("jpg"); about.SetQuery("System.Photo.Orientation", w); }
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, px, width * 4), null, about, null));
        var file = Path.Combine(_folder, name);
        using var stream = File.Create(file);
        encoder.Save(stream);
        return file;
    }

    private static Color At(BitmapSource s, int x, int y)
    {
        var px = new byte[4];
        s.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
        return Color.FromRgb(px[2], px[1], px[0]);
    }

    [Fact]
    public void White_words_stand_out_on_any_picture_and_it_keeps_its_steps()
    {
        var made = MusicBackdrop.Own(Save(256, 8, (x, _) => Color.FromRgb((byte)x, (byte)x, (byte)x), new PngBitmapEncoder(), "steps.png"));
        for (var x = 0; x < 256; x += 5) Assert.True(ColorMath.Contrast(Colors.White, At(made, x, 4)) >= 7);
        Assert.True(At(made, 250, 4).R > At(made, 180, 4).R + 4 && At(made, 180, 4).R > At(made, 100, 4).R + 4, "light and dark stay apart");
        Assert.True(made.IsFrozen);
    }

    [Fact]
    public void Large_pictures_are_made_smaller_and_keep_their_shape()
    {
        var wide = MusicBackdrop.Own(Save(4000, 1000, (_, _) => Colors.Red, new PngBitmapEncoder(), "wide.png"));
        Assert.Equal((4000, 1000), (wide.PixelWidth, wide.PixelHeight));   // it is only as high as the screen
        var tall = MusicBackdrop.Own(Save(1500, 3000, (_, _) => Colors.Red, new PngBitmapEncoder(), "tall.png"), 1000, 600);
        Assert.Equal((1100, 2200), (tall.PixelWidth, tall.PixelHeight));
        Assert.True(12000 * 9000 * Math.Pow(MusicBackdrop.Shrunk(12000, 9000, 7680, 4320), 2) <= 12_000_001);
        var small = MusicBackdrop.Own(Save(30, 20, (_, _) => Colors.Red, new PngBitmapEncoder(), "small.png"));
        Assert.Equal((30, 20), (small.PixelWidth, small.PixelHeight));
    }

    [Fact]
    public void A_phone_picture_is_the_right_way_up()
    {
        // Saved lying down: its left side is the top when it is turned a quarter to the right... or the other way round.
        Color Half(int x, int y) => x < 32 ? Colors.White : Colors.Black;
        var right = MusicBackdrop.Own(Save(64, 32, Half, new JpegBitmapEncoder { QualityLevel = 100 }, "right.jpg", 6));
        Assert.Equal((32, 64), (right.PixelWidth, right.PixelHeight));
        Assert.True(At(right, 16, 8).R > At(right, 16, 56).R);
        var left = MusicBackdrop.Own(Save(64, 32, Half, new JpegBitmapEncoder { QualityLevel = 100 }, "left.jpg", 8));
        Assert.True(At(left, 16, 8).R < At(left, 16, 56).R);
    }

    [Fact]
    public void See_through_parts_are_black()
    {
        var made = MusicBackdrop.Own(Save(8, 8, (_, _) => Color.FromArgb(0, 255, 255, 255), new PngBitmapEncoder(), "clear.png"));
        Assert.Equal(Colors.Black, At(made, 3, 3));
    }

    [Fact]
    public void Something_that_is_no_picture_is_refused()
    {
        var file = Path.Combine(_folder, "fake.png");
        File.WriteAllText(file, "not a picture");
        Assert.ThrowsAny<Exception>(() => MusicBackdrop.Own(file));
        Assert.ThrowsAny<Exception>(() => MusicBackdrop.Own(Path.Combine(_folder, "missing.png")));
    }

    [Theory]
    [InlineData(@"C:\a\b.JPG", true)] [InlineData("b.png", true)] [InlineData("b.jfif", true)] [InlineData("b.webp", true)]
    [InlineData("b.lrc", false)] [InlineData("b.pn", false)] [InlineData("png", false)] [InlineData("b.", false)] [InlineData("", false)]
    public void Knows_a_picture_by_its_name(string file, bool picture) => Assert.Equal(picture, MusicBackdrop.IsPicture(file));

    [Fact]
    public void Older_settings_have_no_picture()
    {
        var s = JsonSerializer.Deserialize<AppSettings>("""{"MusicMode":{"Background":"cover"}}""")!;
        Assert.Equal(("cover", ""), (s.MusicMode.Background, s.MusicMode.Picture));
    }
}
