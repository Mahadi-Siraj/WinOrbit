using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public class RecordWidgetTests
{
    private sealed class Player : IPlayer
    {
        public bool HasTrack { get; set; } = true;
        public string Title { get; set; } = "Test Song";
        public string Artist { get; set; } = "Test Artist";
        public string Album => "";
        public string Source => "Test Player";
        public string DisplayTitle => Title;
        public bool IsPlaying { get; set; } = true;
        public ImageSource? Art => null;
        public TimeSpan Duration { get; set; } = TimeSpan.FromMinutes(4);
        public TimeSpan Position { get; set; } = TimeSpan.FromMinutes(1);
        public bool CanSeek { get; set; } = true;
        public bool CanShuffle => false;
        public bool CanRepeat => false;
        public bool? Shuffle => null;
        public MediaRepeat? Repeat => null;
        public event Action? Changed;
        public int Presses;
        public void PlayPause() => Presses++;
        public void Next() { }
        public void Previous() { }
        public Task<bool> SeekAsync(TimeSpan position) { Position = position; return Task.FromResult(true); }
        public Task<bool> ToggleShuffleAsync() => Task.FromResult(false);
        public Task<bool> CycleRepeatAsync() => Task.FromResult(false);
        public void Tell() => Changed?.Invoke();
    }

    [Theory]
    [InlineData(304, 128)]
    [InlineData(480, 128)]
    [InlineData(304, 304)]
    [InlineData(480, 304)]
    [InlineData(228, 80)]
    [InlineData(228, 128)]
    [InlineData(210, 480)]
    [InlineData(900, 100)]
    public void The_sleeve_the_record_and_the_words_fit_in_every_size(double width, double height)
    {
        var p = RecordWidget.Plan(width, height);
        Assert.InRange(p.Side, 40, height + 0.01);
        Assert.InRange(p.Out, p.Tucked, double.MaxValue);
        var right = p.Side * 0.5 + p.Side * 0.94 / 2 + p.Out;
        Assert.True(right <= width + 0.01, $"the record ends at {right:0} of {width}");
        if (p.Words.IsEmpty) return;
        Assert.True(p.Words.Width >= 85 && p.Words.Right <= width + 0.01 && p.Words.Bottom <= height + 0.01, p.Words.ToString());
        Assert.True(p.Words.X >= right || p.Words.Y >= p.Side, "the words lie on the record");
    }

    [Fact]
    public void Turning_clockwise_goes_on_and_the_very_middle_does_nothing()
    {
        var c = new Point(50, 50);
        Assert.Equal(90, RecordWidget.Swept(c, new Point(50, 10), new Point(90, 50)), 6);
        Assert.Equal(-90, RecordWidget.Swept(c, new Point(90, 50), new Point(50, 10)), 6);
        Assert.Equal(0, RecordWidget.Swept(c, new Point(51, 50), new Point(48, 50)));
    }

    [Theory]
    [InlineData(6, 5)]
    [InlineData(240, 40)]
    [InlineData(7200, 60)]
    [InlineData(0, 5)]
    public void A_turn_by_hand_is_worth(double song, double seconds) => Assert.Equal(seconds, RecordWidget.SecondsATurn(song));

    [Fact]
    public void The_needle_goes_from_the_edge_to_the_label()
    {
        Assert.InRange(RecordDisc.Radius(100, 0), 90, 99);
        Assert.InRange(RecordDisc.Radius(100, 1), 37, 45);   // the label ends at 36
    }

    private static void With(Player player, Action<RecordWidget> check) => SettingsDesk.Run(() =>
    {
        var w = new RecordWidget(new WidgetInstance { Kind = "media", Variant = "record" }, player);
        foreach (var key in new[] { "T.Text", "T.Text2", "T.Own.music" }) w.Resources[key] = Brushes.Gray;
        w.Measure(new Size(304, 128));
        w.Arrange(new Rect(0, 0, 304, 128));
        w.UpdateLayout();
        check(w);
    });

    [Fact]
    public void A_screen_reader_hears_the_song_and_whether_it_plays()
    {
        var p = new Player();
        With(p, w =>
        {
            w.Tuned();
            Assert.Equal("Record. Test Song, Test Artist. Playing", AutomationProperties.GetName(w));
            p.IsPlaying = false;
            w.Tuned();
            Assert.EndsWith("Paused", AutomationProperties.GetName(w));
            p.HasTrack = false;
            w.Tuned();
            Assert.Equal("Record. Nothing playing", AutomationProperties.GetName(w));
        });
    }

    [Fact]
    public void Turning_it_by_hand_moves_the_song_when_you_let_go()
    {
        var p = new Player();
        With(p, w =>
        {
            w.Tuned();
            w.Hold();
            w.TurnBy(180);                       // half a turn of a four-minute song: 20 seconds
            Assert.Equal(60, p.Position.TotalSeconds);
            w.Done(true);
            Assert.Equal(80, p.Position.TotalSeconds, 3);
            w.Hold();
            for (var i = 0; i < 40; i++) w.TurnBy(-170);
            w.Done(true);
            Assert.Equal(0, p.Position.TotalSeconds);
            w.Hold();
            for (var i = 0; i < 80; i++) w.TurnBy(170);
            w.Done(true);
            Assert.Equal(239, p.Position.TotalSeconds);   // never off the end, which would skip to the next song
            Assert.Equal(0, p.Presses);
        });
    }

    [Fact]
    public void A_press_without_a_turn_plays_or_pauses_and_a_lost_hold_does_nothing()
    {
        var p = new Player();
        With(p, w =>
        {
            w.Tuned();
            w.Hold(); w.TurnBy(1.5); w.Done(true);
            Assert.Equal((1, 60), (p.Presses, p.Position.TotalSeconds));
            w.Hold(); w.TurnBy(90); w.Done(false);
            Assert.Equal((1, 60), (p.Presses, p.Position.TotalSeconds));
        });
    }

    [Fact]
    public void A_song_that_comes_on_under_the_hand_is_not_moved()
    {
        var p = new Player();
        With(p, w =>
        {
            w.Tuned();
            w.Hold();
            w.TurnBy(120);
            (p.Title, p.Position) = ("The Next One", TimeSpan.Zero);
            w.Done(true);
            Assert.Equal(TimeSpan.Zero, p.Position);
        });
    }
}
