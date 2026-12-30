using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Capture;
using Xunit;

namespace WinOrbit.Tests;

public class MarkupTests
{
    private static string Hidden(string text) => string.Join("|", PrivateBits.Spans(text).Select(s => text[s.Start..s.End]));

    [Theory]
    [InlineData("Email: sample.person@example.com", "sample.person@example.com")]
    [InlineData("write to a.b @ example . org today", "a.b @ example . org")]
    [InlineData("Phone +44 20 7946 0958", "+44 20 7946 0958")]
    [InlineData("Call (555) 010-4477 now", "(555) 010-4477")]
    [InlineData("Card 4242 4242 4242 4242, expires 04/28", "4242 4242 4242 4242")]
    [InlineData("IBAN GB29 NWBK 6016 1331 9268 19", "GB29 NWBK 6016 1331 9268 19")]
    [InlineData("from 203.0.113.42 at 09:41", "203.0.113.42")]
    [InlineData("key sk_test_9f8e7d6c5b4a39281706", "sk_test_9f8e7d6c5b4a39281706")]
    [InlineData("Password: two words", "two words")]
    [InlineData("Your code: 481 516", "481 516")]
    [InlineData("Your verification code is 481516", "481516")]
    [InlineData("481516 is your code", "481516")]
    [InlineData("Password hunter2", "hunter2")]
    [InlineData("PIN 4821", "4821")]
    [InlineData("12/25/2026 555-010-4477", "555-010-4477")]
    [InlineData("25.12.2026 07911 123456", "07911 123456")]
    [InlineData("2026-12-25 4242 4242 4242 4242", "4242 4242 4242 4242")]
    [InlineData("0475 12 34 56", "0475 12 34 56")]
    [InlineData("01.23.45.67.89", "01.23.45.67.89")]
    [InlineData("Mobile: 5512 3456", "5512 3456")]
    public void Private_details_are_found(string text, string hidden) => Assert.Equal(hidden, Hidden(text));

    [Theory]
    [InlineData("Member since 2024-03-18, 41 orders")]
    [InlineData("2026-12-25 09:41:07")]
    [InlineData("Total this year: 1,284.50")]
    [InlineData("Version 10.0.26300")]
    [InlineData("Error code 404")]
    [InlineData("2024-2025 season")]
    [InlineData("2026-12-25 2026-12-31")]
    [InlineData("25/12/2026 to 31/12/2026")]
    [InlineData("Next delivery on Friday")]
    [InlineData("Choose a password you remember")]
    [InlineData("internationalisationofeverything")]
    [InlineData("")]
    public void Ordinary_words_stay(string text) => Assert.Equal("", Hidden(text));

    [Theory]
    [InlineData("API key", true)]
    [InlineData("Password:", true)]
    [InlineData("Security code ", true)]
    [InlineData("Source code", false)]
    [InlineData("Spinning", false)]
    [InlineData("Password rules", false)]
    public void A_label_with_nothing_behind_it_is_noticed(string text, bool label) => Assert.Equal(label, PrivateBits.EndsWithLabel(text));

    [Fact]
    public void Only_the_words_that_matched_are_covered()
    {
        var line = new ReadLine([new ReadWord("Mail", new Rect(0, 0, 40, 20)), new ReadWord("a@b.com", new Rect(50, 0, 80, 20)), new ReadWord("today", new Rect(140, 0, 50, 20))]);
        var box = Assert.Single(PrivateBits.Find([line]));
        Assert.True(box.Contains(new Rect(50, 0, 80, 20)));
        Assert.True(box.Left > 40 && box.Right < 140);
    }

    /// <summary>Paper with bars of ink on it, standing in for words.</summary>
    private static BitmapSource Paper(int w, int h, byte paper, byte ink, params Int32Rect[] bars)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var on = bars.Any(b => x >= b.X && x < b.X + b.Width && y >= b.Y && y < b.Y + b.Height);
                var p = (y * w + x) * 4;
                px[p] = px[p + 1] = px[p + 2] = on ? ink : paper;
                px[p + 3] = 255;
            }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        b.Freeze();
        return b;
    }

    [Theory]
    [InlineData(250, 20)]
    [InlineData(20, 240)]
    public void What_Windows_could_not_read_after_a_label_is_hidden_too(byte paper, byte ink)
    {
        // "API key", two bars close together, and something else far to the right.
        var pic = Paper(800, 60, paper, ink, new Int32Rect(10, 20, 60, 16), new Int32Rect(90, 20, 100, 16), new Int32Rect(200, 20, 80, 16), new Int32Rect(600, 20, 50, 16));
        var line = new ReadLine([new ReadWord("API", new Rect(10, 20, 26, 16)), new ReadWord("key", new Rect(42, 20, 28, 16))]);
        var box = Assert.Single(PrivateBits.Find([line], pic));
        Assert.True(box.Contains(new Rect(90, 20, 190, 16)));
        Assert.True(box.Left > 70 && box.Right < 600);
        // On a form the answer is often under its label.
        var under = new ReadLine([new ReadWord("hunter-two", new Rect(12, 50, 90, 16))]);
        Assert.True(Assert.Single(PrivateBits.Find([new ReadLine([new ReadWord("Password", new Rect(10, 20, 60, 16))]), under])).Contains(under.Box));
        var help = new ReadLine([new ReadWord("Use", new Rect(12, 50, 30, 16)), new ReadWord("a", new Rect(46, 50, 8, 16)), new ReadWord("long", new Rect(58, 50, 30, 16)), new ReadWord("one", new Rect(92, 50, 30, 16))]);
        Assert.Empty(PrivateBits.Find([new ReadLine([new ReadWord("Password", new Rect(10, 20, 60, 16))]), help]));
        var below = Paper(300, 90, paper, ink, new Int32Rect(10, 10, 60, 16), new Int32Rect(12, 44, 120, 16));
        Assert.True(Assert.Single(PrivateBits.Find([new ReadLine([new ReadWord("Token", new Rect(10, 10, 60, 16))])], below)).Contains(new Rect(12, 44, 120, 16)));
        Assert.Null(PrivateBits.Beside(Paper(200, 60, paper, ink), new Rect(10, 20, 60, 16)));
        Assert.Null(PrivateBits.Beside(pic, new Rect(700, 20, 100, 16)));   // the label ends at the picture's edge
    }

    [Fact]
    public void Glass_keeps_nothing_of_the_letters()
    {
        // Fine stripes, like letters: under the glass neighbouring pixels are nearly the same.
        var stripes = Enumerable.Range(0, 50).Select(i => new Int32Rect(i * 4, 0, 2, 40)).ToArray();
        var pic = Paper(200, 40, 255, 0, stripes);
        var frost = Markup.Frost(pic, new Int32Rect(0, 0, 200, 40), new Random(1));
        Assert.Equal((200, 40), (frost.PixelWidth, frost.PixelHeight));
        var px = new byte[200 * 40 * 4];
        frost.CopyPixels(px, 800, 0);
        for (var y = 0; y < 40; y++)
            for (var x = 1; x < 200; x++)
                Assert.InRange(Math.Abs(px[(y * 200 + x) * 4] - px[(y * 200 + x - 1) * 4]), 0, 6);
    }

    [Fact]
    public void Glass_over_large_digits_is_the_same_whatever_they_were()
    {
        // Two different large "digits": with the same chance, exactly the same glass.
        static byte[] Glass(params Int32Rect[] ink)
        {
            var px = new byte[400 * 160 * 4];
            Markup.Frost(Paper(400, 160, 250, 10, ink), new Int32Rect(0, 0, 400, 160), new Random(7)).CopyPixels(px, 1600, 0);
            return px;
        }
        Assert.Equal(Glass(new Int32Rect(40, 20, 30, 120)), Glass(new Int32Rect(200, 20, 90, 30), new Int32Rect(260, 50, 30, 90)));
    }

    [Fact]
    public void Glass_differs_each_time_so_it_cannot_be_matched_to_a_guess()
    {
        var pic = Paper(60, 20, 255, 0, new Int32Rect(10, 5, 20, 10));
        static byte[] Bytes(BitmapSource b) { var px = new byte[60 * 20 * 4]; b.CopyPixels(px, 240, 0); return px; }
        Assert.NotEqual(Bytes(Markup.Frost(pic, new Int32Rect(0, 0, 60, 20), new Random(1))), Bytes(Markup.Frost(pic, new Int32Rect(0, 0, 60, 20), new Random(2))));
    }

    [Fact]
    public void The_finished_picture_has_the_glass_and_not_what_was_under_it() => WpfTest.Run(() =>
    {
        var pic = Paper(120, 60, 255, 0, new Int32Rect(20, 20, 60, 16));
        var mark = MarkupWindow.Hidden(pic, new Rect(10.4, 10.4, 90, 40))!;
        Assert.Equal(new Rect(10, 10, 91, 41), mark.Area);
        var done = Markup.Render(pic, [mark]);
        Assert.Equal((120, 60), (done.PixelWidth, done.PixelHeight));
        byte[] a = new byte[91 * 41 * 4], b = new byte[91 * 41 * 4];
        new FormatConvertedBitmap(done, PixelFormats.Bgr32, null, 0).CopyPixels(new Int32Rect(10, 10, 91, 41), a, 364, 0);
        mark.Frost!.CopyPixels(b, 364, 0);
        for (var i = 0; i < a.Length; i++) if (i % 4 != 3) Assert.InRange(a[i] - b[i], -1, 1);
    });

    [Fact]
    public void Every_kind_of_mark_draws_and_a_tap_does_too() => WpfTest.Run(() =>
    {
        var pic = Paper(400, 200, 200, 0);
        foreach (var kind in Enum.GetValues<MarkKind>())
            foreach (var points in new Point[][] { [new(50, 50), new(200, 120)], [new(50, 50)] })
                Assert.Equal(400, Markup.Render(pic, [new Mark(kind, Colors.Red, points, "Words")]).PixelWidth);
    });

    [Fact]
    public void A_shape_keeps_two_ends_and_a_line_keeps_them_all()
    {
        List<Point> box = [new(0, 0)], pen = [new(0, 0)], arrow = [new(0, 0)];
        foreach (var p in new Point[] { new(10, 2), new(30, 5), new(60, 9) })
        {
            MarkupWindow.Drag(box, MarkKind.Box, p, false, 3);
            MarkupWindow.Drag(pen, MarkKind.Pen, p, false, 3);
            MarkupWindow.Drag(arrow, MarkKind.Arrow, p, true, 3);
        }
        Assert.Equal([new Point(0, 0), new Point(60, 9)], box);
        Assert.Equal(4, pen.Count);
        Assert.Equal([new Point(0, 0), new Point(60, 0)], arrow);   // Shift keeps it straight
    }

    [Fact]
    public void A_slip_of_the_hand_leaves_nothing()
    {
        var pic = Paper(100, 100, 255, 0);
        foreach (var kind in new[] { MarkKind.Hide, MarkKind.Box, MarkKind.Arrow })
        {
            Assert.Null(MarkupWindow.Finished(pic, kind, Colors.Red, [new Point(5, 5)], 3));
            Assert.Null(MarkupWindow.Finished(pic, kind, Colors.Red, [new Point(5, 5), new Point(7, 6)], 3));
        }
        Assert.NotNull(MarkupWindow.Finished(pic, MarkKind.Pen, Colors.Red, [new Point(5, 5)], 3));
    }

    [Fact]
    public void A_click_with_the_marker_leaves_nothing_unseen()
    {
        var pic = Paper(100, 100, 255, 0);
        Assert.Null(MarkupWindow.Finished(pic, MarkKind.Marker, Colors.Red, [new Point(5, 5)], 3));
        Assert.Null(MarkupWindow.Finished(pic, MarkKind.Marker, Colors.Red, [new Point(5, 5), new Point(5, 5)], 3));   // a Shift-click
        Assert.NotNull(MarkupWindow.Finished(pic, MarkKind.Marker, Colors.Red, [new Point(5, 5), new Point(40, 5)], 3));
    }

    [Fact]
    public void A_box_past_the_edge_is_not_hidden_twice()
    {
        var pic = Paper(100, 100, 255, 0);
        Rect[] found = [new(-3, -3, 40, 12), new(80, 90, 25, 13)];
        var first = MarkupWindow.NotYetHidden(found, [], 100, 100);
        Assert.Equal(2, first.Count);
        var marks = first.Select(b => MarkupWindow.Hidden(pic, b)!).ToList();
        Assert.Empty(MarkupWindow.NotYetHidden(found, marks, 100, 100));
    }

    [Theory]
    [InlineData(1920, 1080, 1.0, 0.75)]   // shrinks to the room there is
    [InlineData(800, 400, 1.0, 1.0)]      // its own size
    [InlineData(800, 400, 2.0, 0.5)]      // its own size on a 200 % screen
    [InlineData(200, 100, 1.0, 2.0)]      // a tiny cut-out is made easier to draw on
    public void The_picture_is_shown_at_a_size_that_suits_it(double w, double h, double dpi, double fit) =>
        Assert.Equal(fit, MarkupWindow.Fit(w, h, 1440, 810, dpi), 3);
}
