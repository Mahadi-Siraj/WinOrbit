using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>
/// The line being sung, its words waiting as outlines and filling with the wallpaper's own ink as they are sung. It takes its words, their
/// timing and the song's clock from where Music Mode does, so both are on the same word. One timer sleeps until the next
/// word; paused, hidden or between songs nothing runs. A click opens Music Mode.
/// </summary>
internal sealed class WordsWidget : WidgetView
{
    private readonly SamplePlayer? _sample;
    private readonly Grid _words = new() { Opacity = 0 };
    private SungText _line = new(), _last = new() { Opacity = 0 };
    private readonly StackPanel _hint = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0, Visibility = Visibility.Collapsed };
    private readonly TextBlock _about = new() { FontSize = 15, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) };
    private readonly DispatcherTimer _next = new(DispatcherPriority.Send), _new = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private SongClock _clock = new();
    private bool _seen;

    private IReadOnlyList<SungLine> _lines = [];
    private LyricsService.Recording? _song;
    private Task<List<LyricLine>?>? _asked;
    private int _version;
    private string _key = "";

    /// <summary>What is on screen: the line (null for none) and how many of its words are lit.</summary>
    private (SungLine? Line, int Lit) _shown;

    /// <param name="sample">A made-up song to follow instead of the real player (<c>--demo words</c>).</param>
    public WordsWidget(WidgetInstance i, SamplePlayer? sample = null) : base(i)
    {
        _sample = sample;
        Background = Brushes.Transparent;   // one place to click, not only the letters
        _words.Children.Add(_last); _words.Children.Add(_line);
        _about.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        _hint.Children.Add(WidgetLook.Caps("Words").With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        _hint.Children.Add(_about);
        Children.Add(_hint); Children.Add(_words);
        _next.Tick += (_, _) => Follow();
        _new.Tick += (_, _) => { _new.Stop(); ShowHint(); };
    }

    private IPlayer Player => _sample ?? (IPlayer)Hub.Media;
    private static MusicModeSettings S => Hub.Settings.MusicMode;
    /// <summary>Lines change in place: Reduced Motion, and wherever small movements are saved on.</summary>
    private static bool Still => Motion.Intensity <= 0.01 || S.Lite || PcFit.Saving;

    // ------------------------------------------------------------------ which words

    /// <summary>A line is there this long before its first word, so it has arrived when the singing starts.</summary>
    internal const double Early = 0.2;

    /// <summary>The line to show at a moment (-1 for none), how many of its words are lit, and the seconds until that changes.</summary>
    internal static (int Line, int Lit, double Wait) At(IReadOnlyList<SungLine> lines, double at)
    {
        var i = LyricTiming.LineAt(lines, at);
        var next = double.PositiveInfinity;
        if (i + 1 < lines.Count)
        {
            var turn = lines[i + 1].At - Early;
            // Never before the line's own last word has had its moment.
            if (i >= 0) turn = Math.Min(lines[i + 1].At, Math.Max(turn, lines[i].Words[^1].At + LyricTiming.Quickest));
            if (at >= turn) return (i + 1, 0, lines[i + 1].At - at);
            next = turn - at;
        }
        if (i < 0) return (-1, 0, next);
        var words = lines[i].Words;
        // Nobody sings through a long break, so the line doesn't stand there either.
        var over = words[^1].End + 1;
        if (lines[i].End - over >= LyricTiming.Silence)
        {
            if (at >= over) return (-1, 0, next);
            next = Math.Min(next, over - at);
        }
        var lit = 0;
        while (lit < words.Count && words[lit].At <= at) lit++;
        return (i, lit, lit < words.Count ? Math.Min(next, words[lit].At - at) : next);
    }

    /// <summary>What it says where the words will be, while there are none.</summary>
    internal static string Hint(bool online, bool playing, bool looking, bool found) =>
        found || online && !playing ? Lang.T("The words of your song show here")
        : !online ? Lang.T("Synced lyrics are off (Settings › Privacy & network)")
        : looking ? Lang.T("Looking for the words…") : Lang.T("This song has no timed words");

    // ------------------------------------------------------------------ the song

    private void OnMedia() { _seen = Hub.Power.IsScreenShowing; Listen(); Follow(); }
    private void Reload() { _asked = null; _lines = []; OnMedia(); }
    private void OnScreen() => Dispatcher.BeginInvoke(() => { if (Running) OnMedia(); });

    private void Listen()
    {
        var m = Player;
        _key = m.HasTrack ? MusicModeSettings.SongKey(m.Title, m.Artist) : "";
        if (!m.HasTrack || m.IsPlaying && _seen) _ = LoadAsync();   // a paused song is looked up when it plays, and none with the screen off
    }

    private async Task LoadAsync()
    {
        var m = Player;
        LyricsService.Recording? heard = m.HasTrack ? LyricsService.Recording.From(m.Title, m.Artist, m.Album, m.Duration) : null;
        var asked = _sample?.Words ?? Hub.Lyrics.Follow(heard, _asked is null);
        var sameSong = _asked is not null && LyricsSong.Same(_song, heard);
        if (sameSong && asked == _asked) return;
        (_song, _asked) = (heard, asked);
        var version = ++_version;
        if (!sameSong) _lines = [];   // another recording of the same song keeps its words until the new ones are here
        var lines = await asked;
        if (version != _version) return;
        _lines = lines is { Count: > 0 } ? LyricTiming.Build(lines, m.Duration.TotalSeconds) : [];
        _clock = new SongClock();
        Follow();
    }

    /// <summary>Show this moment and sleep until the next one.</summary>
    private void Follow()
    {
        _next.Stop();
        if (!Running) return;
        var m = Player;
        if (!_seen || !m.HasTrack || !m.IsPlaying || _lines.Count == 0) { _clock = new SongClock(); Show(null, 0); return; }
        var at = _clock.Tick(m.Position.TotalSeconds - S.ShiftFor(_key), _watch.Elapsed.TotalSeconds, true, m.Rate);
        var (line, lit, wait) = At(_lines, at);
        Show(line < 0 ? null : _lines[line], lit);
        wait = m.Rate > 0 ? wait / m.Rate : double.PositiveInfinity;
        if (double.IsPositiveInfinity(wait)) return;
        // Not past 5 s: the timing may be moved in Music Mode meanwhile.
        _next.Interval = TimeSpan.FromSeconds(Math.Clamp(wait, 0.001, 5));
        _next.Start();
    }

    // ------------------------------------------------------------------ on screen

    private void Show(SungLine? line, int lit)
    {
        var from = _shown.Line;
        if (_shown == (line, lit)) { if (line is null) ShowHint(); return; }
        _shown = (line, lit);
        if (line is null) Motion.To(_words, OpacityProperty, 0, 400);
        else
        {
            if (line.At != from?.At) Turn(from is not null && !Still);
            _line.Show(line, lit, Host is null || Still ? 0 : Pour(line, lit));
            if (from is null) Motion.To(_words, OpacityProperty, 1, 250);
        }
        ShowHint();
    }

    /// <summary>How long the word that was just reached takes to fill: about as long as it is sung, and done before the next one.</summary>
    internal static double Pour(SungLine line, int lit)
    {
        if (lit <= 0 || lit > line.Words.Count) return 0;
        var word = line.Words[lit - 1];
        var free = lit < line.Words.Count ? line.Words[lit].At - word.At : 1;
        return Math.Clamp(Math.Min(free, word.End - word.At), 0, 0.5);
    }

    /// <summary>The next line rises into the place of the last one.</summary>
    private void Turn(bool move)
    {
        (_line, _last) = (_last, _line);
        Motion.To(_last, OpacityProperty, 0, move ? 160 : 0);
        Motion.To(_last.Rise, TranslateTransform.YProperty, move ? -8 : 0, move ? 250 : 0);
        Motion.To(_line, OpacityProperty, move ? 0 : 1, 0);
        Motion.To(_line.Rise, TranslateTransform.YProperty, move ? 10 : 0, 0);
        if (!move) return;
        Motion.To(_line, OpacityProperty, 1, 250);
        Motion.To(_line.Rise, TranslateTransform.YProperty, 0, 250);
    }

    private bool _hinted;

    /// <summary>
    /// Without words the widget is nothing at all, except where someone needs to find it: under the pointer, while the
    /// Widgets page is open, just after it was added, and on a glass card.
    /// </summary>
    private void ShowHint()
    {
        var quiet = _shown.Line is null;
        var on = quiet && Running && Host is not null && (!WidgetWindow.IsBare(Instance) || Host.Held || _new.IsEnabled || Hub.Widgets.Editing);
        // Nothing to see and nothing to move: clicks belong to what is behind it.
        if (Host is not null)
        {
            Host.LetsThrough = quiet && !on && (Instance.Pinned || Hub.Settings.Layout.Locked);
            Cursor = S.Enabled ? Cursors.Hand : null;
        }
        if (on) _about.Text = Hint(_sample is not null || Hub.Lyrics.Enabled, Player.HasTrack && Player.IsPlaying, _asked is { IsCompleted: false }, _lines.Count > 0);
        if (on != _hinted)
        {
            _hinted = on;
            if (on) _hint.Visibility = Visibility.Visible;
            Motion.To(_hint, OpacityProperty, on ? 1 : 0, on ? 250 : 160, null, () => { if (!_hinted) _hint.Visibility = Visibility.Collapsed; });
        }
        Say(_shown.Line?.Text ?? (on ? _about.Text : Lang.T("Words")));
    }

    protected internal override void HeldChanged() { if (Running) ShowHint(); }
    protected internal override void Added() { _new.Start(); if (Running) ShowHint(); }
    protected internal override void Click() { if (S.Enabled) MusicMode.Open(sample: _sample is not null); }

    protected override void OnStart()
    {
        // The settings' pictures of a desktop have a line of the made-up song, half sung.
        if (Host is null) { Show(LyricTiming.Build(SamplePlayer.SampleLyrics(), 120)[6], 4); return; }
        if (!Hub.Ready) return;
        Player.Changed += OnMedia;
        Hub.Lyrics.AccessChanged += Reload;
        Hub.Lyrics.WordsRenewed += OnMedia;
        Hub.Power.ScreenChanged += OnScreen;
        Hub.Widgets.Changed += ShowHint;
        _clock = new SongClock();
        OnMedia();
    }

    protected override void OnStop()
    {
        if (Host is null || !Hub.Ready) return;
        Player.Changed -= OnMedia;
        Hub.Lyrics.AccessChanged -= Reload;
        Hub.Lyrics.WordsRenewed -= OnMedia;
        Hub.Power.ScreenChanged -= OnScreen;
        Hub.Widgets.Changed -= ShowHint;
        _next.Stop(); _new.Stop();
        _version++;
        _asked = null;
        _lines = [];
        Show(null, 0);
        Motion.To(_words, OpacityProperty, 0, 0);   // nobody is looking, and an old line must not be there on the way back
    }

    // ------------------------------------------------------------------ for screen readers

    private string _said = Lang.T("Words");

    private void Say(string text)
    {
        if (_said == text) return;
        var old = _said;
        _said = text;
        UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, old, text);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new WordsPeer(this);

    private sealed class WordsPeer(WordsWidget words) : FrameworkElementAutomationPeer(words), IInvokeProvider
    {
        protected override string GetNameCore() => words._said;
        protected override string GetHelpTextCore() => S.Enabled ? Lang.T("Opens Music Mode") : "";
        protected override string GetClassNameCore() => "Words";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);
        public void Invoke() => words.Dispatcher.BeginInvoke(words.Click);
    }
}

/// <summary>
/// One line of a song, centred, as large as fits in two rows. Words still to come are thin outlines; the one being sung
/// fills with ink from its first letter to its last. Drawn again only while a word fills.
/// </summary>
internal sealed class SungText : FrameworkElement
{
    /// <summary>Below this size an outline closes up, so waiting words are dim instead.</summary>
    private const double Hollow = 22;
    private const double Smallest = 13, Leading = 1.28;
    private static readonly FontFamily Usual = SystemFonts.MessageFontFamily;

    /// <summary>How far the last lit word is filled, 0 to 1.</summary>
    public static readonly DependencyProperty FilledProperty = DependencyProperty.Register("Filled", typeof(double), typeof(SungText),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty InkProperty = Ink("Ink"), WaitingProperty = Ink("Waiting");
    private static DependencyProperty Ink(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(SungText),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(SungText),
        new FrameworkPropertyMetadata(Usual, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((SungText)d)._text = null));

    internal readonly TranslateTransform Rise = new();
    private SungLine? _line;
    private int _lit;
    private FormattedText? _text;
    private (ImageSource Picture, Brush Ink)? _hollow;
    private double _size;

    internal SungText()
    {
        IsHitTestVisible = false;
        RenderTransform = Rise;
        SetResourceReference(InkProperty, "T.Text");
        SetResourceReference(WaitingProperty, "T.Text3");
        SizeChanged += (_, _) => { _text = null; InvalidateVisual(); };
    }

    /// <param name="pour">Seconds for the last lit word to fill; 0 fills it at once.</param>
    internal void Show(SungLine line, int lit, double pour = 0)
    {
        var next = ReferenceEquals(line, _line) ? lit > _lit : lit > 0;
        if (!ReferenceEquals(line, _line)) _text = null;
        (_line, _lit) = (line, lit);
        var fills = next && pour > 0.05;
        Motion.To(this, FilledProperty, fills ? 0 : 1, 0);
        if (fills) Motion.To(this, FilledProperty, 1, (int)(pour * 1000));
        InvalidateVisual();
    }

    /// <summary>How many letters of the line are lit when <paramref name="lit"/> of its words are.</summary>
    internal static int Reach(string text, IReadOnlyList<SungWord> words, int lit)
    {
        if (lit >= words.Count) return text.Length;
        var reach = 0;
        for (var i = 0; i < lit; i++)
            if (text.IndexOf(words[i].Text, reach, StringComparison.Ordinal) is >= 0 and var at) reach = at + words[i].Text.Length;
        return reach;
    }

    /// <summary>The letters' usual size in a widget this high.</summary>
    internal static double Usually(double height) => Math.Clamp(height * 0.25, Smallest, 64);

    /// <summary>The largest size that fits, from <paramref name="usual"/> down.</summary>
    internal static double Fit(double usual, Func<double, bool> fits)
    {
        for (var size = usual; size > Smallest; size *= 0.94) if (fits(size)) return size;
        return Smallest;
    }

    private FormattedText Lay(string text)
    {
        var laid = new FormattedText(text, CultureInfo.CurrentUICulture, LyricStage.RightToLeft(text) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            new Typeface((FontFamily)GetValue(FontFamilyProperty), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Smallest, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { TextAlignment = TextAlignment.Center, MaxTextWidth = ActualWidth };
        var rows = 0;
        bool Fits(double size)
        {
            laid.SetFontSize(_size = size);
            laid.LineHeight = size * Leading;
            rows = (int)Math.Round(laid.Height / laid.LineHeight);
            return rows <= 2 && laid.Height <= ActualHeight && laid.MinWidth <= ActualWidth;
        }
        if (!Fits(Fit(Usually(ActualHeight), Fits))) laid.MaxLineCount = Math.Max(1, Math.Min(2, (int)(ActualHeight / laid.LineHeight)));   // too long for any size: it ends in dots
        else if (rows == 2)
        {
            // Two rows of about the same length, rather than a full one and a last word.
            double narrow = Math.Max(laid.MinWidth, ActualWidth / 3), wide = ActualWidth;
            while (wide - narrow > 4)
            {
                var width = laid.MaxTextWidth = (narrow + wide) / 2;
                if (laid.Height > laid.LineHeight * 2.5) narrow = width; else wide = width;
            }
            laid.MaxTextWidth = wide;
        }
        return laid;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _text = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_line is null || ActualWidth < 8 || ActualHeight < 8) return;
        var words = _line.Text;
        if (_text is null) (_text, _hollow) = (Lay(words), null);
        var at = new Point((ActualWidth - _text.MaxTextWidth) / 2, (ActualHeight - _text.Height) / 2);
        Brush ink = (Brush)GetValue(InkProperty), waiting = (Brush)GetValue(WaitingProperty);
        var lit = Reach(words, _line.Words, _lit);
        if (_size < Hollow || SystemParameters.HighContrast)
        {
            _text.SetForegroundBrush(waiting);
            if (lit > 0) _text.SetForegroundBrush(ink, 0, lit);
            dc.DrawText(_text, at);
            return;
        }

        // The whole line hollow, then the sung letters over it. The outline stays, so a full line isn't suddenly thinner.
        if (_hollow?.Ink != ink) _hollow = (Outline(_text.BuildGeometry(at), ink), ink);
        dc.DrawImage(_hollow!.Value.Picture, new Rect(RenderSize));
        if (lit == 0) return;
        var before = Filled < 1 ? Reach(words, _line.Words, _lit - 1) : lit;
        _text.SetForegroundBrush(Brushes.Transparent);
        if (before > 0) _text.SetForegroundBrush(ink, 0, before);
        dc.DrawText(_text, at);
        if (before == lit || _text.BuildHighlightGeometry(at, before, lit - before) is not { } word) return;
        var box = word.Bounds;
        double soft = Math.Min(box.Width, _size * 0.5), edge = Filled * (box.Width + soft);
        var back = _text.FlowDirection == FlowDirection.RightToLeft;
        var from = new Point(back ? box.Right - edge + soft : box.Left + edge - soft, 0);
        var mask = new LinearGradientBrush(Colors.Black, Colors.Transparent, from, new Point(from.X + (back ? -soft : soft), 0)) { MappingMode = BrushMappingMode.Absolute };
        dc.PushOpacityMask(mask);
        _text.SetForegroundBrush(Brushes.Transparent);
        _text.SetForegroundBrush(ink, before, lit - before);
        dc.DrawText(_text, at);
        dc.Pop();
    }

    /// <summary>The hollow line as a picture: tracing every letter again for each step of a filling word would cost far more.</summary>
    private ImageSource Outline(Geometry letters, Brush ink)
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen()) dc.DrawGeometry(null, new Pen(ink, Math.Max(1, _size / 36)) { LineJoin = PenLineJoin.Round }, letters);
        var picture = new RenderTargetBitmap((int)Math.Ceiling(ActualWidth * scale), (int)Math.Ceiling(ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(drawing);
        picture.Freeze();
        return picture;
    }

    private double Filled => (double)GetValue(FilledProperty);
}
