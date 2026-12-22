using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// The full music view: big artwork over the song's own colours drifting behind it, synced lyrics that follow the
/// song (click a line to jump there), shuffle, repeat, volume and a switcher between the apps that are playing.
/// Opened from the island's media tab, the launcher ("now playing") or <c>--demo music</c>. One at a time.
/// </summary>
public sealed class MusicView : Window
{
    private static MusicView? _open;

    /// <summary>
    /// Open the view (or bring the open one forward). <paramref name="sample"/> plays a made-up song with its own
    /// lyrics instead, to try the view without playing anything (Settings › Preview, or when nothing is playing).
    /// </summary>
    public static void Open(bool sample = false)
    {
        if (_open is { } v && (v._m is SamplePlayer) == sample) { v.Activate(); return; }
        _open?.Close();
        _open = new MusicView(sample ? new SamplePlayer() : Hub.Media);
        _open.Show();
        _open.Activate();
    }

    /// <summary>The real player when something is playing; the sample song otherwise.</summary>
    public static void Preview() => Open(sample: !Hub.Media.HasTrack);

    public static bool IsOpen => _open is not null;

    private static readonly Brush White = Frozen(Colors.White);
    private const double Lead = 0.15;   // lines light up a touch early, as the singer breathes in

    private readonly Grid _surface;
    private readonly Image _wash;
    private readonly Ellipse[] _blobs = new Ellipse[3];
    private readonly Border _art;
    private readonly ScaleTransform _artScale = new(1, 1);
    private readonly TextBlock _title, _artist, _source, _pos, _dur, _hint, _lyricsNote;
    private readonly Bar _seek, _volume;
    private readonly Button _play, _shuffle, _repeat, _prev, _next;
    private readonly Grid _lyricsHost;
    private readonly StackPanel _lines = new();
    private readonly TranslateTransform _scroll = new();
    private readonly StackPanel _noteBox;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _lineTimer = new();
    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    private List<LyricLine>? _lyrics;
    private LyricsService.Recording? _lyricsSong;
    private Task<List<LyricLine>?>? _lyricsWords;
    private int _lyricsVersion;
    private string _artKey = "";
    private int _active = -2;
    private DateTime _userScrolledUntil;
    private bool _drifting;

    private readonly IPlayer _m;

    private MusicView(IPlayer player)
    {
        _m = player;
        Title = "Now playing · WinOrbit";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;   // a layered window draws on every graphics driver
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;   // the screen with the pointer
        var work = SystemParameters.WorkArea;
        Width = Math.Min(980, work.Width * 0.92);
        Height = Math.Min(680, work.Height * 0.92);
        SetResourceReference(FontFamilyProperty, "F.Family");
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        // ---- the surface: rounded, with a soft shadow on a layer of its own (so the content isn't drawn through the effect)
        var shadow = new Border { Margin = new Thickness(22), CornerRadius = new CornerRadius(30), Background = Frozen(Color.FromRgb(0x0C, 0x0C, 0x10)), Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Opacity = 0.55, Color = Colors.Black } };
        _surface = new Grid { Margin = new Thickness(22) };
        _surface.SizeChanged += (_, e) => _surface.Clip = new RectangleGeometry(new Rect(e.NewSize), 30, 30);

        // The background: the artwork shrunk to a few pixels and stretched smooth (a blur for free), colour blobs
        // drifting slowly over it, and a shade that keeps white text readable on any cover.
        _surface.Children.Add(new Border { Background = Frozen(Color.FromRgb(0x14, 0x14, 0x1A)) });
        _wash = new Image { Stretch = Stretch.Fill, Opacity = 0 };
        RenderOptions.SetBitmapScalingMode(_wash, BitmapScalingMode.HighQuality);
        _surface.Children.Add(_wash);
        var blobLayer = new Canvas { IsHitTestVisible = false };
        for (var i = 0; i < 3; i++)
        {
            var brush = new RadialGradientBrush { GradientStops = { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, 1) } };
            _blobs[i] = new Ellipse { Width = 560, Height = 560, Fill = brush, RenderTransform = new TranslateTransform(), Opacity = 0.75 };
            blobLayer.Children.Add(_blobs[i]);
        }
        _surface.Children.Add(blobLayer);
        var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0, 0, 0), 0));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x8C, 0, 0, 0), 1));
        shade.Freeze();
        _surface.Children.Add(new Border { Background = shade });
        _surface.Children.Add(new Border { CornerRadius = new CornerRadius(30), BorderThickness = new Thickness(1), BorderBrush = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), IsHitTestVisible = false });

        // ---- content: player on the left, lyrics on the right
        var content = Ui.Grid("360,*", "*");
        content.Margin = new Thickness(36, 30, 30, 30);
        _surface.Children.Add(content);

        var left = new Grid();
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.Children.Add(left);

        // The player switcher: which app this is, and a menu of the others.
        _source = Label("", 12, FontWeights.SemiBold, 0.85);
        _source.Text = "";
        var switcher = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 6, 10, 6), Margin = new Thickness(0, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, Background = Frozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)) };
        var sw = new StackPanel { Orientation = Orientation.Horizontal };
        sw.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Frozen(Color.FromRgb(0x3D, 0xDC, 0x84)), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        sw.Children.Add(_source);
        sw.Children.Add(IconText("", 10, 0.7).With(t => t.Margin = new Thickness(8, 1, 0, 0)));
        switcher.Child = sw;
        switcher.ToolTip = "Choose which app to control";
        System.Windows.Automation.AutomationProperties.SetName(switcher, "Choose player");
        switcher.MouseEnter += (_, _) => switcher.Background = Frozen(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF));
        switcher.MouseLeave += (_, _) => switcher.Background = Frozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        switcher.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_m is SamplePlayer) Hint("This is a preview: play music in any app and it shows here"); else ShowPlayers(switcher); };
        left.Children.Add(switcher);

        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(middle, 1);
        left.Children.Add(middle);
        _art = new Border
        {
            Width = 300, Height = 300, CornerRadius = new CornerRadius(22), HorizontalAlignment = HorizontalAlignment.Left,
            Background = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            RenderTransform = _artScale, RenderTransformOrigin = new Point(0.5, 0.5),
            Effect = new DropShadowEffect { BlurRadius = 36, ShadowDepth = 12, Opacity = 0.45, Color = Colors.Black },
            Child = IconText(Glyph.Music, 64, 0.5).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }),
        };
        middle.Children.Add(_art);
        left.SizeChanged += (_, e) => { var s = ArtSize(e.NewSize.Height); _art.Width = _art.Height = s; };
        _title = Label("", 22, FontWeights.Bold, 1).With(t => { t.Margin = new Thickness(0, 22, 0, 0); t.TextTrimming = TextTrimming.CharacterEllipsis; });
        _artist = Label("", 15, FontWeights.Normal, 0.7).With(t => { t.Margin = new Thickness(0, 4, 0, 0); t.TextTrimming = TextTrimming.CharacterEllipsis; });
        middle.Children.Add(_title);
        middle.Children.Add(_artist);

        var times = Ui.Grid("*,*", "auto");
        _pos = Label("0:00", 11.5, FontWeights.SemiBold, 0.6);
        _dur = Label("0:00", 11.5, FontWeights.SemiBold, 0.6).With(t => { t.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(t, 1); });
        _seek = new Bar("Position in song") { Margin = new Thickness(0, 18, 0, 0) };
        _seek.Dragging += v => _pos.Text = Clock(TimeSpan.FromSeconds(_m.Duration.TotalSeconds * v));
        _seek.Committed += v => _ = _m.SeekAsync(TimeSpan.FromSeconds(_m.Duration.TotalSeconds * v));
        middle.Children.Add(_seek);
        System.Windows.Documents.Typography.SetNumeralAlignment(_pos, FontNumeralAlignment.Tabular);
        System.Windows.Documents.Typography.SetNumeralAlignment(_dur, FontNumeralAlignment.Tabular);
        times.Children.Add(_pos);
        times.Children.Add(_dur);
        middle.Children.Add(times);

        var controls = new Grid { Margin = new Thickness(0, 14, 0, 0), Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var w in new[] { 1.0, 1.4, 1.6, 1.4, 1.0 }) controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        _shuffle = Round("", 36, 15, "Shuffle (S)", async () => { if (!await _m.ToggleShuffleAsync()) Hint(_m.CanShuffle ? "Shuffle didn't change" : $"{_m.Source} doesn't let other apps change shuffle"); });
        _prev = Round(Glyph.Previous, 46, 20, "Previous", () => _m.Previous());
        _play = Round(Glyph.Play, 64, 24, "Play or pause (Space)", () => _m.PlayPause(), solid: true);
        _next = Round(Glyph.Next, 46, 20, "Next", () => _m.Next());
        _repeat = Round("", 36, 15, "Repeat (R)", async () => { if (!await _m.CycleRepeatAsync()) Hint(_m.CanRepeat ? "Repeat didn't change" : $"{_m.Source} doesn't let other apps change repeat"); });
        var col = 0;
        foreach (var b in new[] { _shuffle, _prev, _play, _next, _repeat }) { Grid.SetColumn(b, col++); controls.Children.Add(b); }
        middle.Children.Add(controls);

        var vol = new Grid { Margin = new Thickness(0, 16, 0, 0), Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
        vol.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        vol.ColumnDefinitions.Add(new ColumnDefinition());
        vol.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        vol.Children.Add(IconText("", 13, 0.6).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        _volume = new Bar("Volume") { Margin = new Thickness(10, 0, 10, 0) };
        Grid.SetColumn(_volume, 1);
        _volume.Dragging += v => Audio.SetVolume(v, quiet: true);   // the bar shows the level; keep the island's meter hidden
        _volume.Committed += v => Audio.SetVolume(v, quiet: true);
        vol.Children.Add(_volume);
        vol.Children.Add(IconText("", 13, 0.6).With(t => { t.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(t, 2); }));
        middle.Children.Add(vol);

        _hint = Label("", 12, FontWeights.SemiBold, 0.85).With(t => { t.Opacity = 0; t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 10, 0, 0); });
        Grid.SetRow(_hint, 2);
        left.Children.Add(_hint);
        _hintTimer.Tick += (_, _) => { _hintTimer.Stop(); Motion.To(_hint, OpacityProperty, 0, 300); };

        // Lyrics: a column that slides so the line being sung stays a third of the way down, fading out at both ends.
        _lyricsHost = new Grid { ClipToBounds = true, Margin = new Thickness(36, 0, 0, 0), Background = Brushes.Transparent };
        Grid.SetColumn(_lyricsHost, 1);
        var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fade.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
        fade.GradientStops.Add(new GradientStop(Colors.Black, 0.12));
        fade.GradientStops.Add(new GradientStop(Colors.Black, 0.82));
        fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        fade.Freeze();
        _lyricsHost.OpacityMask = fade;
        var canvas = new Canvas();
        _lines.RenderTransform = _scroll;
        canvas.Children.Add(_lines);
        canvas.SizeChanged += (_, e) => _lines.Width = e.NewSize.Width;
        _lyricsHost.Children.Add(canvas);
        _lyricsHost.MouseWheel += OnWheel;
        _noteBox = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(36, 0, 20, 0) };
        _lyricsNote = Label("", 15, FontWeights.SemiBold, 0.75).With(t => t.TextWrapping = TextWrapping.Wrap);
        _noteBox.Children.Add(IconText(Glyph.Music, 40, 0.35).With(t => { t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(0, 0, 0, 14); }));
        _noteBox.Children.Add(_lyricsNote);
        Grid.SetColumn(_noteBox, 1);
        content.Children.Add(_lyricsHost);
        content.Children.Add(_noteBox);

        // Close, top right.
        var close = Round("", 34, 11, "Close (Esc)", Close);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Margin = new Thickness(0, 14, 14, 0);
        _surface.Children.Add(close);

        var root = new Grid();
        root.Children.Add(shadow);
        root.Children.Add(_surface);
        Content = root;

        _surface.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not TextBlock) try { DragMove(); } catch { } };
        _tick.Tick += (_, _) => UpdateProgress();
        _lineTimer.Tick += (_, _) => { _lineTimer.Stop(); UpdateLine(); };

        _m.Changed += OnMedia;
        if (_m is not SamplePlayer) { Hub.Lyrics.AccessChanged += ReloadLyrics; Hub.Lyrics.WordsRenewed += OnWordsRenewed; }
        Hub.Theme.Applied += OnMotionChanged;
        StateChanged += (_, _) => Wake();
        IsVisibleChanged += (_, _) => Wake();
        Closed += (_, _) =>
        {
            _m.Changed -= OnMedia;
            if (_m is not SamplePlayer) { Hub.Lyrics.AccessChanged -= ReloadLyrics; Hub.Lyrics.WordsRenewed -= OnWordsRenewed; }
            ++_lyricsVersion;
            Hub.Theme.Applied -= OnMotionChanged;
            _tick.Stop(); _lineTimer.Stop(); _hintTimer.Stop();
            Drift(false);
            (_m as SamplePlayer)?.Dispose();
            if (ReferenceEquals(_open, this)) _open = null;
        };
        Loaded += (_, _) =>
        {
            if (Motion.Intensity > 0.01)
            {
                _surface.Opacity = 0;
                var s = new ScaleTransform(0.96, 0.96);
                _surface.RenderTransform = s;
                _surface.RenderTransformOrigin = new Point(0.5, 0.5);
                Motion.To(_surface, OpacityProperty, 1, 220);
                Springs.To(s, ScaleTransform.ScaleXProperty, 1, 0.42, Springs.Smooth);
                Springs.To(s, ScaleTransform.ScaleYProperty, 1, 0.42, Springs.Smooth);
            }
            OnMedia();
        };
    }

    // ------------------------------------------------------------------ media

    private void OnMedia()
    {
        var m = _m;
        _title.Text = m.HasTrack ? m.DisplayTitle : "Nothing is playing";
        _artist.Text = m.HasTrack ? string.Join(" · ", new[] { m.Artist, m.Album }.Where(s => !string.IsNullOrWhiteSpace(s))) : "Start music or a video in any app";
        _source.Text = m.HasTrack && m.Source.Length > 0 ? m.Source : "No player";
        _play.Content = m.IsPlaying ? Glyph.Pause : Glyph.Play;
        _play.IsEnabled = _prev.IsEnabled = _next.IsEnabled = m.HasTrack;
        SetToggle(_shuffle, m.CanShuffle, m.Shuffle == true);
        SetToggle(_repeat, m.CanRepeat, m.Repeat is MediaRepeat.List or MediaRepeat.Track);
        _repeat.Content = m.Repeat == MediaRepeat.Track ? "" : "";
        _repeat.ToolTip = m.Repeat switch { MediaRepeat.List => "Repeating all (R)", MediaRepeat.Track => "Repeating this song (R)", _ => "Repeat (R)" };
        _volume.Value = Audio.GetVolume() ?? 0;
        // A playing cover sits full size; paused, it sinks back a little.
        var scale = m.IsPlaying || !m.HasTrack ? 1 : 0.9;
        if (Motion.Intensity > 0.01) { Springs.To(_artScale, ScaleTransform.ScaleXProperty, scale, 0.5, Springs.Smooth); Springs.To(_artScale, ScaleTransform.ScaleYProperty, scale, 0.5, Springs.Smooth); }
        else _artScale.ScaleX = _artScale.ScaleY = scale;
        UpdateArt();
        _ = LoadLyricsAsync();
        UpdateProgress();
        UpdateLine();
        Wake();
    }

    private void UpdateArt()
    {
        var m = _m;
        var key = m.Title + "|" + m.Artist + "|" + (m.Art?.GetHashCode() ?? 0);
        if (key == _artKey) return;
        _artKey = key;
        if (m.Art is BitmapSource art)
        {
            _art.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
            _art.Child = null;
            Palette? palette = null;
            BitmapSource? tiny = null;
            try
            {
                var conv = new FormatConvertedBitmap(art, PixelFormats.Bgra32, null, 0);
                var px = new byte[conv.PixelWidth * conv.PixelHeight * 4];
                conv.CopyPixels(px, conv.PixelWidth * 4, 0);
                palette = Palette.FromPixels(px, conv.PixelWidth, conv.PixelHeight);
                var t = new TransformedBitmap(conv, new ScaleTransform(5.0 / conv.PixelWidth, 5.0 / conv.PixelHeight));
                tiny = new WriteableBitmap(t);
                tiny.Freeze();
            }
            catch { }
            SetColours(palette, tiny);
        }
        else
        {
            _art.Background = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
            _art.Child = IconText(Glyph.Music, 64, 0.5).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
            SetColours(null, null);
        }
    }

    /// <summary>Cross-fade the background to a new cover's colours.</summary>
    private void SetColours(Palette? p, BitmapSource? tiny)
    {
        var colours = p is null
            ? new[] { Color.FromRgb(0x5B, 0x6C, 0xFF), Color.FromRgb(0xB0, 0x5B, 0xFF), Color.FromRgb(0x2E, 0xC4, 0xB6) }
            : new[] { p.Accent, p.Secondary, p.Complement };
        for (var i = 0; i < 3; i++)
        {
            var stops = ((RadialGradientBrush)_blobs[i].Fill).GradientStops;
            var to = colours[i];
            Fade(stops[0], Color.FromArgb(0xB0, to.R, to.G, to.B));
            Fade(stops[1], Color.FromArgb(0, to.R, to.G, to.B));
        }
        _wash.Source = tiny;
        Motion.To(_wash, OpacityProperty, tiny is null ? 0 : 0.85, 700, Motion.EaseInOut);
    }

    private static void Fade(GradientStop stop, Color to)
    {
        if (Motion.Intensity <= 0.01) { stop.BeginAnimation(GradientStop.ColorProperty, null); stop.Color = to; return; }
        stop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(900)) { EasingFunction = Motion.EaseInOut });
    }

    private void UpdateProgress()
    {
        var m = _m;
        var known = m.HasTrack && m.Duration > TimeSpan.Zero;
        _seek.Visibility = _pos.Visibility = _dur.Visibility = known ? Visibility.Visible : Visibility.Hidden;
        _seek.Interactive = m.CanSeek;
        _seek.ToolTip = m.CanSeek ? null : $"{m.Source} doesn't let other apps change the position";
        if (!known) return;
        if (!_seek.IsDragging)
        {
            _seek.Value = Math.Clamp(m.Position.TotalSeconds / m.Duration.TotalSeconds, 0, 1);
            _pos.Text = Clock(m.Position);
        }
        _dur.Text = "-" + Clock(m.Duration - m.Position);
    }

    /// <summary>Run the clock and the drifting colours only while the view can be seen and something plays.</summary>
    private void Wake()
    {
        var seen = IsVisible && WindowState != WindowState.Minimized;
        if (seen && _m.IsPlaying) _tick.Start(); else _tick.Stop();
        if (!seen) _lineTimer.Stop();
        Drift(seen && _m.HasTrack && Motion.Intensity > 0.01);
    }

    private void OnMotionChanged() { Drift(false); Wake(); }

    /// <summary>Three soft lights wander slowly across the background (none with Reduced Motion).</summary>
    private void Drift(bool on)
    {
        if (on == _drifting) return;
        _drifting = on;
        double w = Math.Max(400, _surface.ActualWidth), h = Math.Max(300, _surface.ActualHeight);
        (double X, double Y)[][] paths =
        {
            new[] { (-0.15 * w, -0.25 * h), (0.15 * w, 0.05 * h) },
            new[] { (0.55 * w, -0.2 * h), (0.35 * w, 0.25 * h) },
            new[] { (0.2 * w, 0.45 * h), (0.6 * w, 0.35 * h) },
        };
        double[] seconds = { 23, 29, 19 };
        for (var i = 0; i < 3; i++)
        {
            var tt = (TranslateTransform)_blobs[i].RenderTransform;
            var (a, b) = (paths[i][0], paths[i][1]);
            if (!on)
            {
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                tt.X = (a.X + b.X) / 2; tt.Y = (a.Y + b.Y) / 2;
                continue;
            }
            var d = new Duration(TimeSpan.FromSeconds(seconds[i]));
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(a.X, b.X, d) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.EaseInOut });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(a.Y, b.Y, new Duration(TimeSpan.FromSeconds(seconds[i] * 0.8))) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.EaseInOut });
        }
    }

    // ------------------------------------------------------------------ lyrics

    private void ReloadLyrics()
    {
        _lyricsWords = null;
        _ = LoadLyricsAsync();
    }

    private void OnWordsRenewed() => _ = LoadLyricsAsync();

    private void ClearLines()
    {
        _lineTimer.Stop();
        _lyrics = null;
        _active = -2;
        _lines.Children.Clear();
    }

    private async Task LoadLyricsAsync()
    {
        var m = _m;
        LyricsService.Recording? heard = m.HasTrack ? LyricsService.Recording.From(m.Title, m.Artist, m.Album, m.Duration) : null;
        var words = m is SamplePlayer ? LyricsService.Nothing : Hub.Lyrics.Follow(heard, _lyricsWords is null);
        var sameSong = _lyricsWords is not null && LyricsSong.Same(_lyricsSong, heard);
        if (sameSong && words == _lyricsWords) return;
        _lyricsSong = heard;
        _lyricsWords = words;
        var version = ++_lyricsVersion;
        if (!sameSong) ClearLines();   // another recording of the same song keeps its words until the new ones are here
        if (!m.HasTrack) { Note(""); return; }
        if (m is SamplePlayer sample)
        {
            _lyrics = sample.Lyrics;
            Note(null);
            foreach (var l in sample.Lyrics) _lines.Children.Add(LineFor(l));
            _ = Dispatcher.BeginInvoke(() => { _active = -2; UpdateLine(instant: true); }, DispatcherPriority.Loaded);
            return;
        }
        if (!Hub.Lyrics.Enabled) { Note("Lyrics are off.\nTurn on Lyrics in Settings › Privacy to see the words here, in time with the song.", true); return; }
        if (_lines.Children.Count == 0) Note("Looking for the lyrics…");
        var lines = await words;
        if (version != _lyricsVersion) return;
        ClearLines();
        if (lines is { Count: > 0 })
        {
            _lyrics = lines;
            Note(null);
            foreach (var l in lines) _lines.Children.Add(LineFor(l));
            _ = Dispatcher.BeginInvoke(() => { _active = -2; UpdateLine(instant: true); }, DispatcherPriority.Loaded);
            return;
        }
        if (Hub.Lyrics.Plain is { } plain)
        {
            Note(null);
            _lines.Children.Add(Label("Not time-synced", 12, FontWeights.SemiBold, 0.55).With(t => t.Margin = new Thickness(0, 40, 0, 14)));
            foreach (var text in plain.Split('\n'))
                _lines.Children.Add(Label(text.Trim(), 20, FontWeights.SemiBold, 0.85).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, text.Trim().Length == 0 ? 10 : 6); }));
            _scroll.Y = 0;
            return;
        }
        Note("No lyrics found for this song.");
    }

    private void Note(string? text, bool settingsButton = false)
    {
        _noteBox.Visibility = text is null || text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _lyricsHost.Visibility = text is null ? Visibility.Visible : Visibility.Collapsed;
        _lyricsNote.Text = text ?? "";
        while (_noteBox.Children.Count > 2) _noteBox.Children.RemoveAt(2);
        if (settingsButton)
            _noteBox.Children.Add(Pill("Open privacy settings", () => App.Current.ShowMain("settings")).With(b => b.Margin = new Thickness(0, 18, 0, 0)));
    }

    private FrameworkElement LineFor(LyricLine line)
    {
        var empty = string.IsNullOrWhiteSpace(line.Text);
        var t = Label(empty ? "♪" : line.Text, empty ? 22 : 27, FontWeights.Bold, 1);
        t.TextWrapping = TextWrapping.Wrap;
        t.Opacity = 0.35;
        t.Padding = new Thickness(10, 8, 10, 8);
        t.Margin = new Thickness(-10, 0, 0, 4);
        t.Cursor = _m.CanSeek ? Cursors.Hand : Cursors.Arrow;
        t.RenderTransformOrigin = new Point(0, 0.5);
        t.RenderTransform = new ScaleTransform(0.96, 0.96);
        t.Tag = line;
        t.MouseEnter += (_, _) => { if (!IsLit(t)) Motion.To(t, OpacityProperty, 0.7, 140); };
        t.MouseLeave += (_, _) => { if (!IsLit(t)) Motion.To(t, OpacityProperty, Dim(t), 200); };
        t.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            if (!_m.CanSeek) { Hint($"{_m.Source} doesn't let other apps jump to a line"); return; }
            _userScrolledUntil = default;
            if (await _m.SeekAsync(line.At)) { _active = -2; UpdateLine(); }
        };
        return t;
    }

    private bool IsLit(FrameworkElement t) => _lyrics is not null && _active >= 0 && _active < _lines.Children.Count && ReferenceEquals(_lines.Children[_active], t);
    private double Dim(FrameworkElement t) => _lines.Children.IndexOf(t) < _active ? 0.28 : 0.38;

    /// <summary>Light the line being sung, slide it into place and wake again exactly when the next one starts (no polling).</summary>
    private void UpdateLine(bool instant = false)
    {
        _lineTimer.Stop();
        if (_lyrics is not { Count: > 0 } lines || _lines.Children.Count != lines.Count) return;
        var m = _m;
        var pos = m.Position + TimeSpan.FromSeconds(Lead);
        var i = LyricsService.IndexAt(lines, pos);
        if (i != _active)
        {
            _active = i;
            for (var k = 0; k < _lines.Children.Count; k++)
            {
                var el = (FrameworkElement)_lines.Children[k];
                var on = k == i;
                var o = on ? 1 : k < i ? 0.28 : 0.38;
                var s = on ? 1 : 0.96;
                if (instant || Motion.Intensity <= 0.01) { el.BeginAnimation(OpacityProperty, null); el.Opacity = o; ((ScaleTransform)el.RenderTransform).ScaleX = ((ScaleTransform)el.RenderTransform).ScaleY = s; }
                else
                {
                    Motion.To(el, OpacityProperty, o, on ? 260 : 400);
                    Springs.To(el.RenderTransform, ScaleTransform.ScaleXProperty, s, 0.5, Springs.Smooth);
                    Springs.To(el.RenderTransform, ScaleTransform.ScaleYProperty, s, 0.5, Springs.Smooth);
                }
            }
            Follow(instant);
        }
        if (m.IsPlaying && i + 1 < lines.Count && IsVisible)
        {
            var wait = lines[i + 1].At - pos;
            _lineTimer.Interval = wait < TimeSpan.FromMilliseconds(30) ? TimeSpan.FromMilliseconds(30) : wait;
            _lineTimer.Start();
        }
    }

    /// <summary>Slide so the current line sits a third of the way down (unless you scrolled yourself a moment ago).</summary>
    private void Follow(bool instant)
    {
        if (DateTime.UtcNow < _userScrolledUntil) return;
        var y = ScrollFor(_active);
        if (instant || Motion.Intensity <= 0.01) { Springs.Stop(_scroll, TranslateTransform.YProperty); _scroll.Y = y; }
        else Springs.To(_scroll, TranslateTransform.YProperty, y, 0.6, Springs.Smooth);
    }

    private double ScrollFor(int index)
    {
        if (index < 0 || index >= _lines.Children.Count) return _lyricsHost.ActualHeight * 0.33;
        var el = (FrameworkElement)_lines.Children[index];
        var top = el.TranslatePoint(new Point(0, 0), _lines).Y;
        return LyricOffset(top, el.ActualHeight, _lyricsHost.ActualHeight);
    }

    /// <summary>The cover's size: as big as the column's height leaves room for (the player chip, title, bar, buttons and volume take ~290), 140 to 300.</summary>
    internal static double ArtSize(double columnHeight) => Math.Round(Math.Clamp(columnHeight - 290, 140, 300));

    /// <summary>Where the column goes so a line of this height, this far down it, sits a third of the way down the view.</summary>
    internal static double LyricOffset(double lineTop, double lineHeight, double viewHeight) =>
        Math.Round(viewHeight * 0.33 - lineTop - lineHeight / 2);

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (_lines.Children.Count == 0) return;
        Springs.Stop(_scroll, TranslateTransform.YProperty);
        var min = Math.Min(0, _lyricsHost.ActualHeight * 0.5 - _lines.ActualHeight);
        _scroll.Y = Math.Clamp(_scroll.Y + e.Delta * 0.6, min, _lyricsHost.ActualHeight * 0.33);
        _userScrolledUntil = DateTime.UtcNow.AddSeconds(4);
        _lineTimer.Stop();
        // Back to the song after a few quiet seconds.
        var back = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
        back.Tick += (_, _) => { back.Stop(); if (DateTime.UtcNow >= _userScrolledUntil) { Follow(false); UpdateLine(); } };
        back.Start();
    }

    // ------------------------------------------------------------------ players

    /// <summary>The player switcher: follow whichever app plays, or stick with one (also used by the island's media tab).</summary>
    internal static async void ShowPlayers(FrameworkElement anchor)
    {
        var players = await Hub.Media.PlayersAsync();
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        var auto = new MenuItem { Header = "Follow whatever is playing", IsChecked = Hub.Media.Pinned is null };
        auto.Click += (_, _) => Hub.Media.Follow(null);
        menu.Items.Add(auto);
        if (players.Count > 0) menu.Items.Add(new Separator());
        foreach (var p in players)
        {
            var what = p.Title.Length > 0 ? (p.Artist.Length > 0 ? $"{p.Title} · {p.Artist}" : p.Title) : p.Playing ? "Playing" : "Paused";
            var item = new MenuItem { Header = $"{p.Name}  —  {Trim(what, 46)}", IsChecked = Hub.Media.Pinned == p.Id || (Hub.Media.Pinned is null && p.Shown), ToolTip = p.Playing ? "Playing" : "Paused" };
            item.Click += (_, _) => Hub.Media.Follow(p.Id);
            menu.Items.Add(item);
        }
        if (players.Count == 0) menu.Items.Add(new MenuItem { Header = "No other apps are playing", IsEnabled = false });
        menu.IsOpen = true;
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

    // ------------------------------------------------------------------ keys and hints

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var m = _m;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Space: m.PlayPause(); break;
            case Key.Left when m.CanSeek: _ = m.SeekAsync(m.Position - TimeSpan.FromSeconds(10)); break;
            case Key.Right when m.CanSeek: _ = m.SeekAsync(m.Position + TimeSpan.FromSeconds(10)); break;
            case Key.S: _shuffle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); break;
            case Key.R: _repeat.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Hint(string text)
    {
        _hint.Text = text;
        Motion.To(_hint, OpacityProperty, 1, 160);
        _hintTimer.Stop();
        _hintTimer.Start();
    }

    // ------------------------------------------------------------------ pieces

    internal static string Clock(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    private static TextBlock Label(string text, double size, FontWeight weight, double opacity) => new()
    {
        Text = text, FontSize = size, FontWeight = weight, Foreground = White, Opacity = opacity, TextWrapping = TextWrapping.NoWrap,
    };

    private static TextBlock IconText(string glyph, double size, double opacity)
    {
        var t = new TextBlock { Text = glyph, FontSize = size, Foreground = White, Opacity = opacity };
        t.SetResourceReference(FontFamilyProperty, "F.Icons");
        return t;
    }

    private static void SetToggle(Button b, bool allowed, bool on)
    {
        b.Opacity = allowed ? (on ? 1 : 0.7) : 0.3;
        b.Background = on && allowed ? Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent;
        b.Foreground = White;
    }

    /// <summary>A round glass button: transparent until hovered, or solid white with a dark glyph for play.</summary>
    private static Button Round(string glyph, double size, double glyphSize, string name, Action click, bool solid = false)
    {
        var b = new Button { Width = size, Height = size, Content = glyph, Cursor = Cursors.Hand, Focusable = false, ToolTip = name, Foreground = solid ? Frozen(Color.FromRgb(0x10, 0x10, 0x14)) : White, Background = solid ? White : Brushes.Transparent };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(size / 2));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var glyphText = new FrameworkElementFactory(typeof(TextBlock));
        glyphText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Content") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        glyphText.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        glyphText.SetValue(TextBlock.FontSizeProperty, glyphSize);
        glyphText.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        glyphText.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        glyphText.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(glyphText);
        template.VisualTree = border;
        b.Template = template;
        var scale = new ScaleTransform(1, 1);
        b.RenderTransform = scale;
        b.RenderTransformOrigin = new Point(0.5, 0.5);
        Brush? rest = null;
        b.MouseEnter += (_, _) => { if (!solid && b.IsEnabled) { rest = b.Background; if (ReferenceEquals(rest, Brushes.Transparent)) b.Background = Frozen(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)); } };
        b.MouseLeave += (_, _) => { if (!solid && rest is not null && ReferenceEquals(rest, Brushes.Transparent)) b.Background = Brushes.Transparent; rest = null; Springs.To(scale, ScaleTransform.ScaleXProperty, 1, 0.34, 0.55); Springs.To(scale, ScaleTransform.ScaleYProperty, 1, 0.34, 0.55); };
        b.PreviewMouseLeftButtonDown += (_, _) => { Springs.To(scale, ScaleTransform.ScaleXProperty, 0.9, 0.16, 1); Springs.To(scale, ScaleTransform.ScaleYProperty, 0.9, 0.16, 1); };
        b.PreviewMouseLeftButtonUp += (_, _) => { Springs.To(scale, ScaleTransform.ScaleXProperty, 1, 0.34, 0.55); Springs.To(scale, ScaleTransform.ScaleYProperty, 1, 0.34, 0.55); };
        b.IsEnabledChanged += (_, _) => b.Opacity = b.IsEnabled ? 1 : 0.35;
        b.Click += (_, _) => click();
        return b;
    }

    private static Border Pill(string text, Action click)
    {
        var b = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 8, 16, 8), Background = White, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left };
        b.Child = new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Frozen(Color.FromRgb(0x10, 0x10, 0x14)) };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        return b;
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// <summary>
    /// A made-up song for the preview: a sunset cover, two minutes long, with its own lyrics, a clock that runs while
    /// it "plays", and shuffle and repeat that switch. Nothing makes a sound.
    /// </summary>
    private sealed class SamplePlayer : IPlayer, IDisposable
    {
        private readonly System.Diagnostics.Stopwatch _clock = new();
        private readonly DispatcherTimer _loop = new() { Interval = TimeSpan.FromSeconds(1) };
        private TimeSpan _from = TimeSpan.FromSeconds(1);

        public SamplePlayer()
        {
            Art = SampleArt();
            _clock.Start();
            _loop.Tick += (_, _) => { if (Position >= Duration) { _from = TimeSpan.Zero; _clock.Restart(); Changed?.Invoke(); } };
            _loop.Start();
        }

        public List<LyricLine> Lyrics { get; } = SampleLyrics();
        public bool HasTrack => true;
        public string Title => "Golden Hour";
        public string Artist => "Sample artist";
        public string Album => "Preview";
        public string Source => "Preview";
        public string DisplayTitle => Title;
        public bool IsPlaying => _clock.IsRunning;
        public ImageSource? Art { get; }
        public TimeSpan Duration => TimeSpan.FromMinutes(2);
        public TimeSpan Position { get { var p = _from + _clock.Elapsed; return p > Duration ? Duration : p; } }
        public bool CanSeek => true;
        public bool CanShuffle => true;
        public bool CanRepeat => true;
        public bool? Shuffle { get; private set; } = false;
        public MediaRepeat? Repeat { get; private set; } = MediaRepeat.Off;
        public event Action? Changed;

        public void PlayPause()
        {
            if (_clock.IsRunning) { _from = Position; _clock.Reset(); } else _clock.Start();
            Changed?.Invoke();
        }

        public void Next() { _from = TimeSpan.Zero; _clock.Restart(); Changed?.Invoke(); }
        public void Previous() => Next();

        public Task<bool> SeekAsync(TimeSpan position)
        {
            _from = position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position;
            if (_clock.IsRunning) _clock.Restart(); else _clock.Reset();
            Changed?.Invoke();
            return Task.FromResult(true);
        }

        public Task<bool> ToggleShuffleAsync() { Shuffle = !(Shuffle ?? false); Changed?.Invoke(); return Task.FromResult(true); }
        public Task<bool> CycleRepeatAsync() { Repeat = MediaService.NextRepeat(Repeat); Changed?.Invoke(); return Task.FromResult(true); }
        public void Dispose() { _loop.Stop(); _clock.Stop(); }

        /// <summary>Original words written for the preview.</summary>
        private static List<LyricLine> SampleLyrics()
        {
            string[] words =
            {
                "", "Streetlights waking one by one", "The city hums a softer tune", "We left the noise an hour ago",
                "And followed roads we didn't know", "", "Hold the light, don't let it fade", "Paint the sky in every shade",
                "Stay right here, the night can wait", "We're living in the golden hour", "", "Windows down and music loud",
                "Your laughter drifting through the crowd", "The sun is slipping, taking time", "To leave a little gold behind", "",
                "Hold the light, don't let it fade", "Paint the sky in every shade", "Stay right here, the night can wait",
                "We're living in the golden hour", "We're living in the golden hour", "",
            };
            var lines = new List<LyricLine>();
            for (var i = 0; i < words.Length; i++) lines.Add(new LyricLine(TimeSpan.FromSeconds(2 + i * 5.2), words[i]));
            return lines;
        }

        /// <summary>A sunset gradient with a soft sun, drawn here (no file).</summary>
        private static BitmapSource SampleArt()
        {
            const int size = 256;
            var px = new byte[size * size * 4];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var t = y / (double)(size - 1);
                    var c = t < 0.55 ? ColorMath.Lerp(Color.FromRgb(0x5B, 0x2A, 0xC9), Color.FromRgb(0xE9, 0x2F, 0x6B), t / 0.55)
                                     : ColorMath.Lerp(Color.FromRgb(0xE9, 0x2F, 0x6B), Color.FromRgb(0xFF, 0xA0, 0x3D), (t - 0.55) / 0.45);
                    var d = Math.Sqrt(Math.Pow(x - size * 0.5, 2) + Math.Pow(y - size * 0.62, 2)) / (size * 0.2);
                    if (d < 1.4) c = ColorMath.Lerp(Color.FromRgb(0xFF, 0xE2, 0x9A), c, Math.Clamp((d - 0.85) / 0.55, 0, 1));
                    var i = (y * size + x) * 4;
                    px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; px[i + 3] = 255;
                }
            var art = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4);
            art.Freeze();
            return art;
        }
    }

    /// <summary>A slim white bar you can click or drag: the song's position, or the volume.</summary>
    private sealed class Bar : Grid
    {
        private readonly Border _track, _fill;
        private double _value;
        public bool IsDragging { get; private set; }
        public bool Interactive { get; set; } = true;
        public event Action<double>? Dragging;
        public event Action<double>? Committed;

        public Bar(string name)
        {
            Height = 18;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            System.Windows.Automation.AutomationProperties.SetName(this, name);
            _track = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), VerticalAlignment = VerticalAlignment.Center, Background = Frozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)) };
            _fill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Background = Frozen(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)) };
            Children.Add(_track);
            Children.Add(_fill);
            SizeChanged += (_, _) => Layout();
            MouseEnter += (_, _) => { if (Interactive) _track.Height = _fill.Height = 8; };
            MouseLeave += (_, _) => { if (!IsDragging) _track.Height = _fill.Height = 5; };
            MouseLeftButtonDown += (_, e) =>
            {
                if (!Interactive) return;
                e.Handled = true;
                IsDragging = true;
                CaptureMouse();
                Set(e.GetPosition(this).X);
            };
            MouseMove += (_, e) => { if (IsDragging) Set(e.GetPosition(this).X); };
            MouseLeftButtonUp += (_, e) =>
            {
                if (!IsDragging) return;
                e.Handled = true;
                IsDragging = false;
                ReleaseMouseCapture();
                if (!IsMouseOver) _track.Height = _fill.Height = 5;
                Committed?.Invoke(_value);
            };
        }

        public double Value
        {
            get => _value;
            set { if (IsDragging) return; _value = Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1); Layout(); }
        }

        private void Set(double x)
        {
            _value = ActualWidth > 0 ? Math.Clamp(x / ActualWidth, 0, 1) : 0;
            Layout();
            Dragging?.Invoke(_value);
        }

        private void Layout() => _fill.Width = Math.Max(_fill.Height, ActualWidth * _value);
    }
}
