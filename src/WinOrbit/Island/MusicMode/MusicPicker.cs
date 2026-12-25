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
/// The looks of Music Mode side by side, each showing the current song in small. The chosen one plays, and so does the one
/// the pointer or the keyboard is on; the others hold still, so many looks cost no more than two.
/// </summary>
internal sealed class MusicPicker : Border
{
    /// <summary>The size each look is laid out at, before it is made small.</summary>
    private const double StageWidth = 600, StageHeight = 337.5;
    /// <summary>Silence longer than this shows other lines of the song, so a card is never empty.</summary>
    private const double Gap = 1.5;

    private const double Least = 128, Most = 264, Words = 66;
    private readonly List<(string Id, Button Button, Border Frame, LyricStage Stage, ScaleTransform Small, TextBlock Tick)> _cards = new();
    private readonly WrapPanel _row = new();
    private readonly ScrollViewer _scroll;
    private string _chosen = "";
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
        AutomationProperties.SetName(this, Lang.T("Looks"));
        foreach (var (id, name, about, make) in MusicLook.All)
        {
            var stage = make();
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
                    Label(about, 12, FontWeights.Normal, 0.78).With(t => { t.Margin = new Thickness(4, 1, 0, 0); t.TextTrimming = TextTrimming.CharacterEllipsis; }),
                },
            };
            var button = MusicParts.Button(content, name, () => { Pick(id); picked(id); }, double.NaN, tip: about, radius: 18);
            button.Padding = new Thickness(6, 6, 6, 8);
            stage.Redraw += () => { if (!_lively.Contains(id)) stage.Update(_picture); };   // it has only now got its size
            _cards.Add((id, button, frame, stage, small, tick));
            _row.Children.Add(button);
        }
        _note = Label("", 12, FontWeights.Normal, 0.78).With(t => { t.Margin = new Thickness(10, 8, 10, 0); t.TextWrapping = TextWrapping.Wrap; });
        _scroll = new ScrollViewer { Content = _row, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        Child = new StackPanel { Children = { _scroll, _note } };
        _loop = new FrameLoop(_ => Draw());
    }

    /// <summary>How many cards go next to each other and how wide a card's picture is: as large as fits both ways.</summary>
    internal static (int Columns, double Width) Grid(double room, double height, int cards)
    {
        var best = (Columns: 1, Width: 0.0);
        for (var columns = 1; columns <= cards; columns++)
        {
            var rows = (cards + columns - 1) / columns;
            var width = Math.Min((room - 30) / columns - 16, ((height - 60) / rows - Words) * StageWidth / StageHeight);
            if (width > best.Width + 0.5) best = (columns, width);
        }
        // Too small for all of them at a readable size: they keep it, and scroll.
        if (best.Width < Least) best = (Math.Max(1, (int)((room - 30) / (Least + 16))), Least);
        return (best.Columns, Math.Min(best.Width, Most));
    }

    internal void Fit(double room, double height)
    {
        (_columns, var w) = Grid(room, height, _cards.Count);
        _row.Width = _columns * (w + 16);
        _scroll.MaxHeight = Math.Max(120, height - 60);
        foreach (var c in _cards)
        {
            c.Small.ScaleX = c.Small.ScaleY = (w - 4) / StageWidth;
            // Pictures that fill the card keep its round corners, and a long line under it doesn't make it wider.
            c.Frame.Child.Clip = new RectangleGeometry(new Rect(0, 0, StageWidth, StageHeight), 12 / c.Small.ScaleX, 12 / c.Small.ScaleX);
            ((FrameworkElement)c.Button.Content).Width = w;
            (c.Frame.Width, c.Frame.Height) = (w, (w - 4) * StageHeight / StageWidth + 4);
        }
        _note.MaxWidth = _row.Width - 24;
    }
    private int _columns = 1;

    /// <summary>The song's words, or the sample's when it has none with times.</summary>
    /// <param name="looking">The words are still being looked up.</param>
    internal void Show(IReadOnlyList<SungLine> lines, Color glow, Color accent, ImageSource? art, bool still, bool looking)
    {
        if (ReferenceEquals(lines, _shown) && glow == _glow && accent == _accent && ReferenceEquals(art, _art) && still == _still && looking == _looking) return;   // only another look was chosen
        (_shown, _glow, _accent, _art, _still, _looking) = (lines, glow, accent, art, still, looking);
        var own = lines.Count > 0;
        if (!own) lines = LyricTiming.Build(SamplePlayer.SampleLyrics(), 120);
        _note.Text = own ? "" : looking ? Lang.T("Looking for this song’s words. Until they are here, a made-up song shows the looks.") : Lang.T("No timed words for this song, so these show a made-up one.");
        _note.Visibility = own ? Visibility.Collapsed : Visibility.Visible;
        _clock = new SongClock();
        _lines = lines;
        _own = own;
        _picture = Picture(lines);
        _lively.Clear();
        foreach (var c in _cards)
        {
            (c.Stage.Glow, c.Stage.Accent, c.Stage.Art, c.Stage.Still) = (glow, accent, art, still);
            c.Stage.Show(lines);
            c.Stage.Update(_picture);
        }
        Draw();
    }
    private IReadOnlyList<SungLine>? _shown;
    private Color _glow, _accent;
    private ImageSource? _art;
    private bool _own, _still, _looking;
    private double _picture;   // the moment the resting cards show
    private readonly HashSet<string> _lively = [];   // the ones that play

    /// <summary>A moment that shows a look well: near the end of the first line with a few words in it.</summary>
    internal static double Picture(IReadOnlyList<SungLine> lines)
    {
        if (lines.Count == 0) return 0;
        var line = lines.FirstOrDefault(l => l.Words.Count >= 4) ?? lines[0];
        if (line.Words.Count == 0) return line.At;
        return line.Words[^1].At + 0.6 * (line.Words[^1].End - line.Words[^1].At);
    }

    internal void Pick(string id)
    {
        _chosen = id = MusicLook.Find(id).Id;
        foreach (var c in _cards)
        {
            var on = c.Id == id;
            c.Frame.BorderBrush = on ? White : Edge;
            c.Tick.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetItemStatus(c.Button, on ? Lang.T("Selected") : "");
        }
    }

    internal void Run(bool on) => _loop.Run(on);
    /// <summary>The arrow keys go from one look to the next, and up and down by a row.</summary>
    internal void FocusNext(int by, bool row = false)
    {
        var to = _cards.FindIndex(c => c.Button.IsKeyboardFocused) + by * (row ? _columns : 1);
        if (to >= 0 && to < _cards.Count) _cards[to].Button.Focus();
    }
    /// <summary>In a small window the looks scroll, and the chosen one may be further down.</summary>
    internal void Reveal() => _cards.Find(c => c.Id == _chosen).Button?.BringIntoView();
    internal void FocusOn(string id) => _cards.Find(c => c.Id == MusicLook.Find(id).Id).Button?.Focus();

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
        foreach (var c in _cards)
        {
            if (c.Id == _chosen || c.Button.IsMouseOver || c.Button.IsKeyboardFocused) { _lively.Add(c.Id); c.Stage.Update(at); }
            else if (_lively.Remove(c.Id)) c.Stage.Update(_picture);
        }
    }
}
