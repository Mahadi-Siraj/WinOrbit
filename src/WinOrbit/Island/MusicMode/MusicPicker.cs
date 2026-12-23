using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using static WinOrbit.Island.MusicParts;

namespace WinOrbit.Island;

/// <summary>
/// The looks of Music Mode side by side, each one playing the current song in small. It draws only while it is open.
/// </summary>
internal sealed class MusicPicker : Border
{
    internal static readonly (string Id, string Name, string About)[] Looks =
    [
        ("constellation", "Constellation", "Each line is a map of stars"),
        ("word", "Big Word", "One word at a time"),
        ("lines", "Lines", "The words scroll by"),
    ];

    /// <summary>The size each look is laid out at, before it is made small.</summary>
    private const double StageWidth = 600, StageHeight = 337.5;
    /// <summary>Silence longer than this shows other lines of the song, so a card is never empty.</summary>
    private const double Gap = 1.5;

    private readonly ConstellationStage _constellation = new();
    private readonly BigWordStage _word = new();
    private readonly LinesStage _column = new();
    private readonly List<(string Id, Button Button, Border Frame, LyricStage Stage, ScaleTransform Small, TextBlock Tick)> _cards = new();
    private readonly TextBlock _note;
    private readonly FrameLoop _loop;
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private readonly Func<(double At, double Rate, bool Playing)> _song;
    private SongClock _clock = new();
    private IReadOnlyList<SungLine> _lines = [];

    /// <param name="song">Where the song is now, for the words.</param>
    internal MusicPicker(Action<string> picked, Func<(double At, double Rate, bool Playing)> song)
    {
        _song = song;
        Background = Paint(0xFA, 0x12, 0x12, 0x16);   // nothing of the words behind it shows through
        BorderBrush = Edge;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(24);
        Padding = new Thickness(14);
        AutomationProperties.SetName(this, "Looks");
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, name, about) in Looks)
        {
            LyricStage stage = id switch { "lines" => _column, "word" => _word, _ => _constellation };
            var small = new ScaleTransform();
            stage.Width = StageWidth;
            stage.Height = StageHeight;
            stage.IsHitTestVisible = false;
            stage.LayoutTransform = small;
            stage.Lite = true;
            var frame = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Background = Brushes.Black, ClipToBounds = true, Child = stage };
            var tick = Icon("\uE73E", 12);
            var content = new StackPanel
            {
                Children =
                {
                    frame,
                    new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 9, 0, 0), Children = { Label(name, 14, FontWeights.SemiBold), tick.With(t => t.Margin = new Thickness(7, 1, 0, 0)) } },
                    Label(about, 12, FontWeights.Normal, 0.78).With(t => t.Margin = new Thickness(4, 1, 0, 0)),
                },
            };
            var button = MusicParts.Button(content, name, () => { Pick(id); picked(id); }, double.NaN, tip: about, radius: 18);
            button.Padding = new Thickness(6, 6, 6, 8);
            _cards.Add((id, button, frame, stage, small, tick));
            row.Children.Add(button);
        }
        _note = Label("", 12, FontWeights.Normal, 0.78).With(t => { t.Margin = new Thickness(10, 8, 10, 0); t.TextWrapping = TextWrapping.Wrap; });
        Child = new StackPanel { Children = { row, _note } };
        _loop = new FrameLoop(_ => Draw());
    }

    /// <summary>How wide one card's picture is, so all three fit next to each other.</summary>
    internal static double CardWidth(double room) => Math.Clamp((room - 30 - Looks.Length * 16) / Looks.Length, 130, 264);

    internal void Fit(double room)
    {
        var w = CardWidth(room);
        foreach (var c in _cards)
        {
            c.Small.ScaleX = c.Small.ScaleY = (w - 4) / StageWidth;
            (c.Frame.Width, c.Frame.Height) = (w, (w - 4) * StageHeight / StageWidth + 4);
        }
        _note.MaxWidth = Looks.Length * (w + 16) - 24;
    }

    /// <summary>The song's words, or the sample's when it has none with times.</summary>
    /// <param name="looking">The words are still being looked up.</param>
    internal void Show(IReadOnlyList<SungLine> lines, Color glow, bool still, bool looking)
    {
        if (ReferenceEquals(lines, _shown) && glow == _glow && still == _still && looking == _looking) return;   // only another look was chosen
        (_shown, _glow, _still, _looking) = (lines, glow, still, looking);
        var own = lines.Count > 0;
        if (!own) lines = LyricTiming.Build(SamplePlayer.SampleLyrics(), 120);
        _note.Text = own ? "" : looking ? "Looking for this song’s words. Until they are here, a made-up song shows the looks." : "No timed words for this song, so these show a made-up one.";
        _note.Visibility = own ? Visibility.Collapsed : Visibility.Visible;
        _clock = new SongClock();
        _lines = lines;
        foreach (var c in _cards) (c.Stage.Glow, c.Stage.Still) = (glow, still);
        _constellation.Show(lines, default);
        _word.Show(lines);
        _column.Show(lines);
        _own = own;
        Draw();
    }
    private IReadOnlyList<SungLine>? _shown;
    private Color _glow;
    private bool _own, _still, _looking;

    internal void Pick(string id)
    {
        foreach (var c in _cards)
        {
            var on = c.Id == id;
            c.Frame.BorderBrush = on ? White : Edge;
            c.Tick.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetItemStatus(c.Button, on ? "Selected" : "");
        }
    }

    internal void Run(bool on) => _loop.Run(on);
    /// <summary>The arrow keys go from one look to the next.</summary>
    internal void FocusNext(int by) => _cards[Math.Clamp(_cards.FindIndex(c => c.Button.IsKeyboardFocused) + by, 0, _cards.Count - 1)].Button.Focus();
    internal void FocusOn(string id) => _cards.Find(c => c.Id == id).Button?.Focus();

    /// <summary>
    /// The moment to show: where the song is, or, before it starts, between verses and while it is paused, its first lines
    /// over and over.
    /// </summary>
    internal static double Moment(IReadOnlyList<SungLine> lines, double at, bool playing, double seconds)
    {
        if (lines.Count == 0) return 0;
        if (playing)
        {
            var now = LyricTiming.LineAt(lines, at);
            if (now >= 0 && at < lines[now].End + Gap || now + 1 < lines.Count && lines[now + 1].At - at < Gap) return at;
        }
        var first = lines[0].At - 0.5;
        var round = Math.Max(4, lines[Math.Min(3, lines.Count - 1)].End + 1 - first);
        return first + seconds % round;
    }

    private void Draw()
    {
        var (at, rate, playing) = _song();
        var seconds = _watch.Elapsed.TotalSeconds;
        at = _clock.Tick(at, seconds, playing, rate);
        at = Moment(_lines, at, playing && _own, seconds);
        foreach (var c in _cards) c.Stage.Update(at);
    }
}
