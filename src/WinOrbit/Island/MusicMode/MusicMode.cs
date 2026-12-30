using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using WinOrbit.WindowsIntegration;
using static WinOrbit.Island.MusicParts;

namespace WinOrbit.Island;

/// <summary>
/// Music Mode: the song fills the screen. Its words are drawn as they are sung, in the look the
/// user chose (<see cref="MusicLook"/>), over the cover's own light (<see cref="MusicBackdrop"/>). Opened from the island's media tab, the launcher ("now playing") or
/// <c>--demo music</c>. One at a time.
/// </summary>
public sealed partial class MusicMode : Window
{
    private static MusicMode? _open;

    /// <summary>
    /// Open Music Mode (or bring it forward). <paramref name="sample"/> plays a made-up song with its own lyrics
    /// instead, to try it without playing anything (Settings › Preview, or when nothing is playing).
    /// </summary>
    /// <param name="looks">Show the looks to choose from too.</param>
    public static void Open(bool sample = false, bool looks = false)
    {
        if (_open is { } v && (v._m is SamplePlayer) == sample)
        {
            if (looks) v.TogglePicker(true);
            if (v.WindowState == WindowState.Minimized) v.WindowState = WindowState.Normal;
            v.Activate();
            return;
        }
        _open?.Close();
        Skylight.Skylight.Shut();
        Day.Dashboard.Shut();
        _open = new MusicMode(sample ? new SamplePlayer() : Hub.Media);
        _open.Show();
        _open.Activate();
        if (looks) _open.TogglePicker(true);
    }

    /// <summary>Nobody is at the PC and music plays (<see cref="StepAway"/>): fill the screen until the first touch.</summary>
    internal static void OpenAway()
    {
        if (_open is not null) return;
        Skylight.Skylight.Shut();
        _open = new MusicMode(Hub.Media, away: true) { Topmost = true };
        _open.Show();
        _open.Activate();   // so the key that wakes it is taken here and not typed into a document
    }

    /// <summary>Music Mode was switched off.</summary>
    internal static void Shut() => _open?.Close();

    /// <summary>The keyboard shortcut.</summary>
    public static void Toggle() { if (_open is { } v) v.Close(); else Open(); }

    /// <summary>Something about it was changed on the settings page.</summary>
    internal static void SettingsChanged()
    {
        if (_open is not { } v) return;
        v.ShowBackdrop();
        v.ShowStage();
        v.ShowPanel();
        v.Refresh();
    }

    /// <summary>The real player when something is playing; the sample song otherwise.</summary>
    public static void Preview(bool looks = false) => Open(!Hub.Media.HasTrack, looks);

    public static bool IsOpen => _open is not null;

    /// <summary>The screen Music Mode fills, or null. The island there steps aside, as for a fullscreen app.</summary>
    internal static string? CoveredDevice { get; private set; }
    internal static event Action? CoveredChanged;

    private const double Jump = 5;

    private readonly IPlayer _m;
    private readonly MusicBackdrop _backdrop = new();
    private readonly MusicEdge _edge;
    private readonly SoundEdge _sound;
    private readonly MusicOpening _opening = new();
    private readonly Grid _stageHost = new(), _root = new(), _scene = new() { Background = Brushes.Black }, _hud = new(), _controls = new();
    /// <summary>The looks used so far; the scrolling one is always here, because words without times need it.</summary>
    private readonly Dictionary<string, LyricStage> _stages = new();
    private readonly LinesStage _column = new();
    private readonly StackPanel _clockBox, _quiet, _transport, _corner;
    private readonly TextBlock _time, _date, _title, _artist, _times, _note, _bigTitle, _bigArtist, _hint;
    private readonly Border _cover, _bigCover, _hintBox, _panel;
    private readonly Grid _card;
    private readonly Button _play, _shuffle, _repeat, _prev, _next, _ask, _size, _looks;
    private readonly Bar _seek, _volume;
    private readonly Choice _background, _sleep;
    private readonly StackPanel _sleepPart;
    private readonly TextBlock _sleepText;
    /// <summary>The lights going down with a sleep timer.</summary>
    private readonly Border _night = new() { Background = Brushes.Black, Opacity = 0, IsHitTestVisible = false }, _dusk = new() { Background = Brushes.Black, Opacity = 0, IsHitTestVisible = false };
    private readonly MusicPicker _picker;
    private readonly TextBlock _look;
    private readonly TextBlock _nudge, _estimated, _playerName;
    private readonly Button _ownFile, _picture, _others, _hide;
    private readonly StackPanel _wrong;

    private readonly DispatcherTimer _wake = new(DispatcherPriority.Send), _idle = new() { Interval = TimeSpan.FromSeconds(3) },
        _minute = new(), _slow = new() { Interval = TimeSpan.FromMilliseconds(500) }, _hintTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private SongClock _clock = new();
    private bool _framing, _seen, _closing, _controlsShown = true;
    private Point _pointer = new(double.NaN, double.NaN);
    private MonitorInfo _screen;

    private IReadOnlyList<SungLine> _lines = [];
    private IReadOnlyList<SongShape.Part> _chorus = [];
    private string? _plain;
    private LyricsService.Recording? _lyricsSong;
    private Task<List<LyricLine>?>? _lyricsWords;
    private int _lyricsVersion;
    private string _artKey = "\0", _songKey = "";
    private Color _glow = Colors.White, _accent = Color.FromRgb(0x9C, 0xAD, 0xFF);

    private static MusicModeSettings S => Hub.Settings.MusicMode;
    private LyricStage Stage
    {
        get
        {
            if (_plain is not null) return _column;
            var look = MusicLook.Find(S.Style);
            if (_stages.TryGetValue(look.Id, out var stage)) return stage;
            _stages[look.Id] = stage = look.Make();
            stage.Redraw += Frame;
            (stage.Card, stage.Floor) = (_cardSpace, _floor);
            Dress(stage);
            return stage;
        }
    }

    private void Dress(LyricStage s) { s.Still = Motion.Still; s.Lite = Lite; s.Glow = _glow; s.Accent = _accent; s.Art = _m.LargeArt ?? _m.Art; }
    private double Scale => Math.Clamp(ConstellationMap.Unit(ActualWidth, ActualHeight), 0.8, 2.2);

    // ---- opened by itself: where the pointer was and when the last input was, to notice a hand
    private readonly bool _away;
    private Native.POINT _rested;
    private uint _lastInput;
    private int _silent;
    private bool InWindow => S.Windowed && !_away;

    private MusicMode(IPlayer source, bool away = false)
    {
        _m = source;
        if (_away = away) { Native.GetCursorPos(out _rested); _lastInput = StepAway.LastInput(); }
        _screen = IslandScreen();
        Title = Lang.T("Music Mode · WinOrbit");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;   // layered windows draw reliably on every GPU driver, where an ordinary one can stay blank
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top, Width, Height) = (_screen.Bounds.Left / _screen.Scale, _screen.Bounds.Top / _screen.Scale, _screen.Bounds.Width / _screen.Scale, _screen.Bounds.Height / _screen.Scale);
        MinWidth = 640; MinHeight = 440;
        AllowDrop = true;
        SetResourceReference(FontFamilyProperty, "F.Family");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        AutomationProperties.SetName(this, Lang.T("Music Mode"));

        _edge = new MusicEdge(source is SamplePlayer ? () => 0.5 : () => Math.Sqrt(Hub.Audio.Peak()));   // the sample makes no sound
        _sound = new SoundEdge(source is SamplePlayer);
        _scene.Children.Add(_backdrop);
        _backdrop.Missed += () => { if (_closing) return; ShowPanel(); if (S.Picture.Length > 0) Hint(Lang.T("Your picture can’t be opened, so this is Aura. Choose another one in the options")); };
        _scene.Children.Add(_edge);
        _scene.Children.Add(_sound);
        _scene.Children.Add(_stageHost);
        _scene.Children.Add(_night);
        _scene.Children.Add(_hud);
        _scene.Children.Add(_dusk);
        _root.Children.Add(_scene);
        _root.Children.Add(_opening);
        Content = _root;

        // ---- the clock and date at the top
        var warm = Paint(255, 0xFF, 0xE9, 0xDC);
        _date = Label("", 15, FontWeights.SemiBold, 0.8).With(t => { t.Foreground = warm; t.HorizontalAlignment = HorizontalAlignment.Center; });
        _time = Label("", 80, FontWeights.Normal, 0.96).With(t => { t.Foreground = warm; t.FontFamily = Serif; t.HorizontalAlignment = HorizontalAlignment.Center; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; });
        _clockBox = new StackPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false, Children = { _date, _time } };
        _hud.Children.Add(_clockBox);

        // ---- without words: the cover, large, and one quiet line
        _bigCover = new Border { Width = 260, Height = 260, CornerRadius = new CornerRadius(22), HorizontalAlignment = HorizontalAlignment.Center };
        _bigTitle = Label("", 30, FontWeights.Bold).With(t => { t.Margin = new Thickness(0, 26, 0, 0); t.TextAlignment = TextAlignment.Center; });
        _bigArtist = Label("", 17, FontWeights.Normal, 0.78).With(t => { t.Margin = new Thickness(0, 5, 0, 0); t.TextAlignment = TextAlignment.Center; });
        _note = Label("", 14, FontWeights.Normal, 0.72).With(t => { t.Margin = new Thickness(0, 20, 0, 0); t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; });
        _ask = Button(Lang.T("Show synced lyrics"), Lang.T("Show synced lyrics"), () => Hub.AcceptOnline(a => a.AcceptLyrics(true)), solid: true).With(b => { b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 16, 0, 0); });
        _quiet = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 560, Margin = new Thickness(0, 90, 0, 0), Children = { _bigCover, _bigTitle, _bigArtist, _note, _ask } };
        _hud.Children.Add(_quiet);

        // ---- the song, bottom left, always there
        _cover = new Border { Width = 74, Height = 74, CornerRadius = new CornerRadius(13) };
        _title = Label("", 17, FontWeights.SemiBold);
        _artist = Label("", 13, FontWeights.Normal, 0.78).With(t => t.Margin = new Thickness(0, 1, 0, 3));
        _times = Label("", 11.5, FontWeights.SemiBold, 0.8).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(10, 0, 0, 0); System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); });
        _seek = new Bar(Lang.T("Position in song"), 2) { Width = 150, OfSong = true };
        _seek.Dragging += v => { ShowTimes(TimeSpan.FromSeconds(_m.Duration.TotalSeconds * v)); Stir(); };
        _seek.Committed += v => Seek(_m.Duration.TotalSeconds * v);
        _card = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Height = 74,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(250) } },
            Children =
            {
                _cover,
                new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0),
                    Children = { _title, _artist, new StackPanel { Orientation = Orientation.Horizontal, Children = { _seek, _times } } } }.With(p => Grid.SetColumn(p, 1)),
            },
        };
        _hud.Children.Add(_card);
        _hud.Children.Add(_controls);

        // ---- the buttons, which show when the pointer moves
        _shuffle = Button(Icon("\uE8B1", 15), Lang.T("Shuffle"), () => Try(_m.ToggleShuffleAsync(), _m.CanShuffle, Lang.T("Shuffle didn't change"), Lang.F($"{_m.Source} doesn't let other apps change shuffle")), 40, 40, tip: Lang.T("Shuffle (S)"));
        _prev = Button(Icon(Glyph.Previous, 18), Lang.T("Previous song"), () => _m.Previous(), 46, 46);
        _play = Button(Icon(Glyph.Play, 22), Lang.T("Play or pause"), () => _m.PlayPause(), 60, 60, solid: true, tip: Lang.T("Play or pause (Space)")).With(b => b.Margin = new Thickness(8, 0, 8, 0));
        _next = Button(Icon(Glyph.Next, 18), Lang.T("Next song"), () => _m.Next(), 46, 46);
        _repeat = Button(Icon("\uE8EE", 15), Lang.T("Repeat"), () => Try(_m.CycleRepeatAsync(), _m.CanRepeat, Lang.T("Repeat didn't change"), Lang.F($"{_m.Source} doesn't let other apps change repeat")), 40, 40, tip: Lang.T("Repeat (R)"));
        _transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Children = { _shuffle, _prev, _play, _next, _repeat } };
        _controls.Children.Add(_transport);

        _look = Label("", 13, FontWeights.SemiBold);
        _looks = Button(new StackPanel { Orientation = Orientation.Horizontal, Children = { _look, Icon("\uE70E", 10).With(t => t.Margin = new Thickness(9, 1, 0, 0)) } }, Lang.T("Choose a look"), () => TogglePicker(!_picker!.IsVisible)).With(b => b.Background = Veil);
        _picker = new MusicPicker(PickStyle, () => (_m.Position.TotalSeconds - Shift, _m.Rate, _m.IsPlaying)) { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        _picker.MouseLeftButtonDown += (_, e) => e.Handled = true;
        var options = Button(Icon(Glyph.Settings, 16), Lang.T("Music Mode options"), TogglePanel, 40, 40).With(b => { b.Margin = new Thickness(8, 0, 0, 0); b.Background = Veil; });
        _controls.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Children = { _looks, options } });

        _size = Button(Icon("\uE73F", 14), Lang.T("Show in a window"), () => { S.Windowed = !S.Windowed; Hub.Store.Save(); Place(); }, 40, 40, tip: Lang.T("Window or full screen (F)"));
        var close = Button(Icon("\uE8BB", 13), Lang.T("Close Music Mode"), Close, 40, 40, tip: Lang.T("Close (Esc)"));
        _corner = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Children = { _size, close } };
        _controls.Children.Add(_corner);

        // ---- the options panel
        _background = new Choice(id =>
        {
            if (id == "picture" && S.Picture.Length == 0) { ChoosePicture(); return; }
            S.Background = id;
            Hub.Store.Save();
            ShowBackdrop();
            ShowPanel();
        }, ("aura", Lang.T("Aura")), ("cover", Lang.T("Cover")), ("spill", Lang.T("Spill")), ("picture", Lang.T("Picture")), ("black", Lang.T("Black")));
        _picture = Button("", Lang.T("Choose a picture"), ChoosePicture, 34).With(b => { b.Background = Veil; b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); });
        _nudge = Label("", 13, FontWeights.SemiBold).With(t => { t.MinWidth = 62; t.TextAlignment = TextAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
        _estimated = Label("", 12, FontWeights.Normal, 0.72).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 6, 0, 0); });
        _volume = new Bar(Lang.T("Volume")) { Margin = new Thickness(0, 4, 0, 0) };
        _volume.Dragging += v => { Audio.SetVolume(v, quiet: true); Stir(); };   // the bar shows the level; the island's meter stays away
        _volume.Committed += v => Audio.SetVolume(v, quiet: true);
        _sleep = new Choice(PickSleep, SleepChoices);
        _sleepText = Label("", 12, FontWeights.Normal, 0.72).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 6, 0, 0); });
        _sleepPart = new StackPanel { Visibility = _m is SamplePlayer ? Visibility.Collapsed : Visibility.Visible, Children = { Head(Lang.T("Fall asleep to it")), _sleep.With(b => b.HorizontalAlignment = HorizontalAlignment.Left), _sleepText } };
        _playerName = Label("", 13, FontWeights.SemiBold);
        var player = Button(_playerName, Lang.T("Choose which app to control"), () => { }, 34).With(b => { b.Background = Veil; b.HorizontalAlignment = HorizontalAlignment.Left; });
        player.Click += (_, _) => { if (_m is SamplePlayer) Hint(Lang.T("This is a preview: play music in any app and it shows here")); else ShowPlayers(player); };
        _ownFile = Button("", Lang.T("Lyrics file"), OwnFile, 34).With(b => { b.Background = Veil; b.HorizontalAlignment = HorizontalAlignment.Left; });
        _others = Button(Lang.T("Try others"), Lang.T("Try other words for this song"), TryOthers, 34, tip: Lang.T("Looks for another version of the words, and remembers it for this song")).With(b => { b.Background = Veil; b.Margin = new Thickness(0, 0, 8, 0); });
        _hide = Button("", Lang.T("Hide"), HideWords, 34).With(b => b.Background = Veil);
        _wrong = new StackPanel { Children = { Head(Lang.T("Not the right words?")), new StackPanel { Orientation = Orientation.Horizontal, Children = { _others, _hide } } } };
        static TextBlock Head(string text) => Label(text, 12, FontWeights.SemiBold, 0.72).With(t => t.Margin = new Thickness(0, 16, 0, 7));
        _panel = new Border
        {
            Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 54), Width = 392,
            Padding = new Thickness(18, 2, 18, 18), CornerRadius = new CornerRadius(20), Background = Sheet, BorderBrush = Edge, BorderThickness = new Thickness(1),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel
            {
                Children =
                {
                    Head(Lang.T("Background")), _background.With(b => b.HorizontalAlignment = HorizontalAlignment.Left), _picture,
                    Head(Lang.T("Word timing for this song")),
                    new StackPanel { Orientation = Orientation.Horizontal, Children =
                    {
                        Button(Lang.T("Sooner"), Lang.T("Show the words sooner"), () => Nudge(-0.1), 34, tip: Lang.T("Sooner ( [ )")).With(b => b.Background = Veil), _nudge,
                        Button(Lang.T("Later"), Lang.T("Show the words later"), () => Nudge(0.1), 34, tip: Lang.T("Later ( ] )")).With(b => b.Background = Veil),
                    } },
                    _estimated,
                    _wrong,
                    Head(Lang.T("Your own lyrics")), _ownFile,
                    Head(Lang.T("Volume")), _volume,
                    _sleepPart,
                    Head(Lang.T("Player")), player,
                },
            } },
        };
        _panel.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _controls.Children.Add(_panel);
        _controls.Children.Add(_picker);

        _hint = Label("", 13, FontWeights.SemiBold).With(t => t.TextWrapping = TextWrapping.Wrap);
        _hintBox = new Border { Child = _hint, Background = Sheet, CornerRadius = new CornerRadius(18), Padding = new Thickness(16, 8, 16, 9), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, MaxWidth = 460, Opacity = 0, IsHitTestVisible = false };
        AutomationProperties.SetLiveSetting(_hint, AutomationLiveSetting.Polite);
        _hud.Children.Add(_hintBox);

        _stages["lines"] = _column;
        _column.Redraw += Frame;
        _column.Picked += at => { if (_m.CanSeek) Seek(at + Shift); else Hint(Lang.F($"{_m.Source} doesn't let other apps jump to a line")); };

        _wake.Tick += (_, _) => { _wake.Stop(); Frame(); };
        _idle.Tick += (_, _) => { if (_panel.IsVisible || _picker.IsVisible || _controls.IsKeyboardFocusWithin && _showedByKey || _seek.IsDragging) return; _idle.Stop(); ShowControls(false); };
        _minute.Tick += (_, _) => UpdateClock();
        _slow.Tick += (_, _) => { if (_away && Back()) return; UpdateProgress(); if (!IsActive) Look(); };
        _hintTimer.Tick += (_, _) => { _hintTimer.Stop(); Motion.To(_hintBox, OpacityProperty, 0, 300); };

        if (_away) PreviewMouseDown += (_, e) => { e.Handled = true; Close(); };
        else MouseMove += (_, e) => { var p = e.GetPosition(this); if (p != _pointer) { if (!double.IsNaN(_pointer.X)) { _showedByKey = false; Stir(); } _pointer = p; } };
        MouseLeftButtonDown += (_, e) =>
        {
            // A lyric line under the pointer has taken hold of this click already: closing is all it may do.
            if (_panel.IsVisible) { _column.ReleaseMouseCapture(); TogglePanel(); }
            else if (_picker.IsVisible) { _column.ReleaseMouseCapture(); TogglePicker(false); }
            else if (InWindow && !(ReferenceEquals(Stage, _column) && _column.Pressing) && e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { }
        };
        SizeChanged += (_, _) => Arrange();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Refresh);   // cached pictures are made again for the new scaling
        SourceInitialized += (_, _) => Place();

        _m.Changed += OnMedia;
        Hub.Sleep.Changed += OnSleep;
        if (_m is not SamplePlayer) { Hub.Lyrics.AccessChanged += ReloadLyrics; Hub.Lyrics.WordsRenewed += OnWordsRenewed; }
        Hub.Theme.Applied += Refresh;
        Hub.Power.PowerSourceChanged += OnPower;
        Hub.Power.EnergySaverChanged += OnSaver;
        Hub.Power.ScreenChanged += OnScreen;
        Hub.Foreground.FullscreenChanged += OnFullscreen;
        Hub.Foreground.ForegroundChanged += Look;
        Hub.Shell.DisplayChanged += OnDisplay;
        StateChanged += (_, _) => Look();
        IsVisibleChanged += (_, _) => Look();
        Activated += (_, _) => Look();
        Deactivated += (_, _) => Look();
        _root.Opacity = 0;
        Loaded += (_, _) => { Place(); Refresh(); OnMedia(); if (_away) ShowControls(false); else Stir(); Arrive(); };
    }

    internal static MonitorInfo IslandScreen()
    {
        var wanted = Hub.Settings.Island.Monitor;
        if (wanted is not ("" or "all")) return Monitors.Find(wanted);
        Native.GetCursorPos(out var p);
        return Monitors.FromPoint(p.X, p.Y);
    }

    /// <summary>Opened by itself: a hand is back, or the music has been off for a minute. Then it goes.</summary>
    private bool Back()
    {
        Native.GetCursorPos(out var at);
        var last = StepAway.LastInput();
        _silent = _m.HasTrack && _m.IsPlaying ? 0 : _silent + 1;
        var back = StepAway.IsBack(at.X - _rested.X, at.Y - _rested.Y, last != _lastInput) || _silent > 120;
        (_rested, _lastInput) = (at, last);
        if (back) Close();
        return back;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _closing = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _m.Changed -= OnMedia;
        Hub.Sleep.Changed -= OnSleep;
        if (_m is not SamplePlayer) { Hub.Lyrics.AccessChanged -= ReloadLyrics; Hub.Lyrics.WordsRenewed -= OnWordsRenewed; }
        Hub.Theme.Applied -= Refresh;
        Hub.Power.PowerSourceChanged -= OnPower;
        Hub.Power.EnergySaverChanged -= OnSaver;
        Hub.Power.ScreenChanged -= OnScreen;
        Hub.Foreground.FullscreenChanged -= OnFullscreen;
        Hub.Foreground.ForegroundChanged -= Look;
        Hub.Shell.DisplayChanged -= OnDisplay;
        ++_lyricsVersion;
        foreach (var t in new[] { _wake, _idle, _minute, _slow, _hintTimer }) t.Stop();
        Animate(false);
        _opening.End();
        _edge.Move(false, seen: false);
        _sound.Move(false, seen: false);
        _picker.Run(false);
        _backdrop.End();
        QuickControls.HoldAwake(false);
        (_m as SamplePlayer)?.Dispose();
        if (ReferenceEquals(_open, this)) _open = null;
        Cover(null);
    }

    // ------------------------------------------------------------------ the window

    // From the start, so that the island is still there for the star to leave from.
    private bool _rising = true;

    /// <summary>The first second: a star flies out of the island and the colours follow it, or a plain fade.</summary>
    private void Arrive()
    {
        if (Motion.Still || Lite || InWindow || ActualWidth <= 0) { _rising = false; Motion.To(_root, OpacityProperty, 1, 360); Look(); return; }
        var from = MusicOpening.Edge(Hub.Settings.Island.Edge, ActualWidth, ActualHeight);
        if (Hub.Island.CapsuleOn(_screen.Device) is { } island) { from = PointFromScreen(island); Hub.Island.Nod(_screen.Device); }
        _hud.Opacity = 0;
        _root.Opacity = 1;
        _opening.Play(_scene, from, new Point(ActualWidth / 2, ActualHeight * 0.53), ActualWidth, ActualHeight, _glow, t =>
        {
            _hud.Opacity = Math.Clamp((t - MusicOpening.Lands) / (MusicOpening.Seconds - MusicOpening.Lands), 0, 1);
            if (_rising && t >= MusicOpening.Passed) { _rising = false; Look(); }
        });
    }

    private bool _placed;

    /// <summary>Fill the screen, or be an ordinary window with round corners.</summary>
    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || _closing) return;
        _opening.End();
        if (_placed) _screen = Monitors.FromWindow(hwnd);   // the user may have moved it to another screen
        _placed = true;
        var b = _screen.Bounds;
        if (InWindow)
        {
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            var work = _screen.Work;
            int w = Math.Min((int)(1080 * _screen.Scale), work.Width * 9 / 10), h = Math.Min((int)(680 * _screen.Scale), work.Height * 9 / 10);
            Native.SetWindowPos(hwnd, IntPtr.Zero, work.Left + (work.Width - w) / 2, work.Top + (work.Height - h) / 2, w, h, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }
        else
        {
            WindowChrome.SetWindowChrome(this, null);
            ResizeMode = ResizeMode.NoResize;
            Native.SetWindowPos(hwnd, IntPtr.Zero, b.Left, b.Top, b.Width, b.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }
        Round();
        ((TextBlock)_size.Content).Text = InWindow ? "\uE740" : "\uE73F";
        AutomationProperties.SetName(_size, InWindow ? Lang.T("Fill the screen") : Lang.T("Show in a window"));
        Look();
    }

    /// <summary>Round corners while it is a window.</summary>
    private void Round() => _root.Clip = InWindow ? new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), 14, 14) : null;

    private void OnDisplay() => Dispatcher.BeginInvoke(() =>
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || _closing) return;
        if (InWindow)
        {
            // A window stays where the user put it, unless its screen went away.
            var work = Monitors.FromWindow(hwnd).Work;
            if (Native.GetWindowRect(hwnd, out var r) && Math.Min(r.Right, work.Right) - Math.Max(r.Left, work.Left) > 120 && Math.Min(r.Bottom, work.Bottom) - Math.Max(r.Top, work.Top) > 120) { Look(); return; }
        }
        else { _screen = Monitors.Find(_screen.Device); _placed = false; }
        Place();
    });
    private void OnPower(bool _) => Dispatcher.BeginInvoke(Refresh);
    private void OnSaver(int _) => Dispatcher.BeginInvoke(Refresh);
    /// <summary>A game or film on another screen gets the graphics card to itself.</summary>
    private void OnFullscreen() { Look(); Refresh(); }
    private void OnScreen() => Dispatcher.BeginInvoke(Look);

    private void Arrange()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        Round();
        double scale = Scale, w = ActualWidth / scale, h = ActualHeight / scale;
        _hud.LayoutTransform = new ScaleTransform(scale, scale);
        double side = Math.Max(24, w * 0.034), bottom = Math.Max(20, h * 0.05);
        _card.Margin = new Thickness(side, 0, 0, bottom);
        _controls.Margin = new Thickness(side, 20, side, bottom);
        var narrow = w < 1040;
        _transport.Margin = new Thickness(0, 0, 0, narrow ? 92 : 7);
        _hintBox.Margin = new Thickness(0, 0, 0, bottom + (narrow ? 172 : 86));
        _time.FontSize = Math.Clamp(w * 0.063, 44, 92);
        _time.LineHeight = _time.FontSize * 1.05;
        _clockBox.Margin = new Thickness(0, h * 0.075, 0, 0);
        _picker.Margin = new Thickness(0, 0, 0, narrow ? 168 : 90);
        _picker.Fit(w - 2 * side, h - 20 - bottom - _picker.Margin.Bottom - 20);
        var big = Math.Clamp(h * 0.34, 120, 300);
        _bigCover.Width = _bigCover.Height = big;
        _cardSpace = new Rect(0, ActualHeight - (bottom + 74 + 14) * scale, (side + 74 + 14 + 250) * scale, (bottom + 74 + 14) * scale);
        // On top of the card and the buttons, which stand in one row, or in two when it is narrow.
        _floor = ActualHeight - (bottom + (narrow ? 162 : 80)) * scale;
        foreach (var s in _stages.Values) (s.Card, s.Floor) = (_cardSpace, _floor);
        _fall.Snap();
        Frame();
    }

    /// <summary>Whether anyone can see this: work stops while minimised, behind a full-screen or maximised app, or with the screen off.</summary>
    private void Look()
    {
        if (_closing) return;
        var mine = new WindowInteropHelper(this).Handle;
        if (InWindow && mine != IntPtr.Zero) _screen = Monitors.FromWindow(mine);
        _seen = IsVisible && WindowState != WindowState.Minimized && !ScreenWindow.Behind(this, _screen) && Hub.Power.IsScreenShowing;
        var full = IsVisible && WindowState != WindowState.Minimized && !InWindow;
        // The island comes back when another app is in front on this screen.
        Cover(full && !_rising && (IsActive || Hub.Foreground.ForegroundDevice != _screen.Device) ? _screen.Device : null);
        Wake();
    }

    internal static void Cover(string? device)
    {
        if (CoveredDevice == device) return;
        CoveredDevice = device;
        CoveredChanged?.Invoke();
    }

    /// <summary>Run only what is needed for what can be seen now.</summary>
    private void Wake()
    {
        var playing = _seen && _m.HasTrack && _m.IsPlaying;
        if (_seen) { if (!_minute.IsEnabled) UpdateClock(); } else _minute.Stop();
        // Out of sight, a slow look around stays on to notice when it can be seen again.
        if (playing || IsVisible && (!IsActive || _away)) _slow.Start(); else _slow.Stop();
        QuickControls.HoldAwake(playing && !_away && Hub.Power.OnAc != false);   // opened by itself, the screen still goes off when Windows is set to
        var moves = playing && !Motion.Still && !Lite;
        _backdrop.Move(moves);
        _edge.Visibility = S.EdgeLight ? Visibility.Visible : Visibility.Collapsed;
        if (Motion.Still || Lite || !S.EdgeLight) _edge.Rest(); else _edge.Move(moves, _seen);
        _sound.Look = Hub.Settings.Island.SoundLook;
        _sound.Move(moves && S.EdgeSound, _seen && S.EdgeSound && !Motion.Still && !Lite);
        _picker.Run(_seen && _picker.IsVisible);
        if (_seen) Frame(); else { Animate(false); _wake.Stop(); }
    }

    private static bool Lite => S.Lite || PcFit.Saving || Hub.Foreground.IsFullscreen || RenderCapability.Tier >> 16 < 2 || RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly;

    /// <summary>The theme, the motion setting or the power source changed.</summary>
    private void Refresh()
    {
        if (_closing) return;   // some callers queue this, and it would start the timers of a closed window again
        _fall.Snap();
        foreach (var s in _stages.Values) { Dress(s); s.Relayout(); }
        ShowPicker();
        Wake();
    }

    // ------------------------------------------------------------------ time

    /// <summary>
    /// Draw this moment. While something moves this runs on every frame; otherwise the window sleeps until the next
    /// word is due.
    /// </summary>
    private void Frame()
    {
        if (!_seen || _closing) return;
        var stage = Stage;
        if (_quietOnly) { ShowClock(true); Animate(false); _wake.Stop(); return; }
        var playing = _m.IsPlaying;
        var at = _clock.Tick(_m.Position.TotalSeconds - Shift, _watch.Elapsed.TotalSeconds, playing, _m.Rate);
        var moved = !playing && _fall.Away && Math.Abs(_m.Position.TotalSeconds - _fellAt) > 0.25;   // moved on while paused
        if (moved) _fall.Snap();
        var wait = stage.Update(at);
        // Some players say "paused" first and where a moment later: those are the words that should fall.
        if (moved && _watch.Elapsed.TotalSeconds - _fellWhen < 1) LetFall();
        ShowClock(!stage.Covers);
        if (Intro(at) is var until and > 0) wait = Math.Min(wait, until);
        Speak(at);
        wait = _m.Rate > 0 ? wait / _m.Rate : double.PositiveInfinity;   // song seconds to real ones
        if (!playing || double.IsPositiveInfinity(wait)) { Animate(false); _wake.Stop(); return; }
        // Timers are a little late, so the last moments before a word are watched frame by frame.
        if (wait < 0.05) { _wake.Stop(); Animate(true); return; }
        Animate(false);
        _wake.Interval = TimeSpan.FromSeconds(Math.Min(wait - 0.03, 5));
        _wake.Start();
    }

    /// <summary>Keep the line a screen reader finds here up to date.</summary>
    private void Speak(double at)
    {
        if (_plain is not null) { Stage.Spoken = _plain; return; }
        var line = LyricTiming.LineAt(_lines, at);
        if (line == _spokenLine) return;
        _spokenLine = line;
        Stage.Spoken = line < 0 ? "" : _lines[line].Text;
    }
    private int _spokenLine = -1;

    private void OnRendering(object? sender, EventArgs e) => Frame();

    private void Animate(bool on)
    {
        if (on == _framing) return;
        _framing = on;
        if (on) CompositionTarget.Rendering += OnRendering; else CompositionTarget.Rendering -= OnRendering;
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        _time.Text = Fmt.Time(now, Hub.Settings.General.Use24Hour);
        _date.Text = Fmt.On(now, "dddd d MMMM");
        _minute.Interval = TimeSpan.FromSeconds(60 - now.Second) + TimeSpan.FromMilliseconds(40);
        _minute.Start();
        // What never changes place can leave a mark on an OLED screen, so clock and song move a few pixels as the minute changes.
        _hud.RenderTransform = InWindow ? Transform.Identity : Wander(now.Hour * 60 + now.Minute);
    }

    internal static TranslateTransform Wander(int minute) => new(Math.Round(9 * Math.Sin(minute * Math.Tau / 17)), Math.Round(6 * Math.Sin(minute * Math.Tau / 11)));

    private void UpdateProgress()
    {
        var known = _m.HasTrack && _m.Duration > TimeSpan.Zero;
        _seek.Visibility = _times.Visibility = known ? Visibility.Visible : Visibility.Hidden;
        _seek.Interactive = _m.CanSeek;
        _seek.ToolTip = !_m.CanSeek ? Lang.F($"{_m.Source} doesn't let other apps change the position") : _chorus.Count > 0 ? Lang.T("C goes to the next chorus") : null;
        _seek.Marks = known ? SongShape.Marks(_chorus, Shift, _m.Duration.TotalSeconds) : [];
        if (!known || _seek.IsDragging) return;
        _seek.Value = _m.Position.TotalSeconds / _m.Duration.TotalSeconds;
        ShowTimes(_m.Position);
    }

    private void ShowTimes(TimeSpan at) => _times.Text = $"{Fmt.Clock(at)} / {Fmt.Clock(_m.Duration)}";

    private async void Seek(double seconds)
    {
        if (!_m.CanSeek) return;
        await _m.SeekAsync(TimeSpan.FromSeconds(Math.Clamp(seconds, 0, Math.Max(0, _m.Duration.TotalSeconds))));
        if (_closing) return;
        UpdateProgress();
        Frame();
    }

    // ------------------------------------------------------------------ the song

    private void OnMedia()
    {
        // Only when it begins to play: a player that refused to pause goes on reporting, and nobody is awake.
        if (_m.IsPlaying && !_played) Hub.Sleep.Wake();
        var m = _m;
        var artist = string.Join(" · ", new[] { m.Artist, m.Album }.Where(s => !string.IsNullOrWhiteSpace(s)));
        _title.Text = _bigTitle.Text = m.HasTrack ? m.DisplayTitle : Lang.T("Nothing is playing");
        _artist.Text = _bigArtist.Text = m.HasTrack ? artist : Lang.T("Start music or a video in any app");
        _playerName.Text = m.HasTrack && m.Source.Length > 0 ? m.Source : Lang.T("No player");
        ((TextBlock)_play.Content).Text = m.IsPlaying ? Glyph.Pause : Glyph.Play;
        AutomationProperties.SetName(_play, m.IsPlaying ? Lang.T("Pause") : Lang.T("Play"));
        _play.IsEnabled = _prev.IsEnabled = _next.IsEnabled = m.HasTrack;
        Toggle(_shuffle, Lang.T("Shuffle"), m.CanShuffle, m.Shuffle == true);
        Toggle(_repeat, Lang.T("Repeat"), m.CanRepeat, m.Repeat is MediaRepeat.List or MediaRepeat.Track);
        ((TextBlock)_repeat.Content).Text = m.Repeat == MediaRepeat.Track ? "\uE8ED" : "\uE8EE";
        _repeat.ToolTip = m.Repeat switch { MediaRepeat.List => Lang.T("Repeating all (R)"), MediaRepeat.Track => Lang.T("Repeating this song (R)"), _ => Lang.T("Repeat (R)") };
        Dim();
        var song = _songKey;
        _songKey = m.HasTrack ? MusicModeSettings.SongKey(m.Title, m.Artist) : "";
        if (song != _songKey) _fall.Snap();
        LetWordsGo();
        ShowArt();
        _ = LoadLyricsAsync();
        UpdateProgress();
        ShowPanel();
        Wake();
    }

    private static void Toggle(Button b, string name, bool allowed, bool on)
    {
        b.Opacity = allowed ? 1 : 0.35;
        b.Background = on && allowed ? VeilOver : Brushes.Transparent;
        AutomationProperties.SetItemStatus(b, on ? Lang.T("On") : Lang.T("Off"));
        AutomationProperties.SetName(b, on ? Lang.F($"{name}, on") : name);
    }

    private async void Try(Task<bool> change, bool allowed, string stuck, string refused)
    {
        if (!await change) Hint(allowed ? stuck : refused);
    }

    private void ShowArt()
    {
        var key = _m.Title + "|" + _m.Artist + "|" + (_m.Art?.GetHashCode() ?? 0);
        if (key == _artKey) return;
        _artKey = key;
        foreach (var (box, size, picture) in new[] { (_cover, 26.0, _m.Art), (_bigCover, 72.0, _m.LargeArt) })
        {
            box.Background = picture is BitmapSource art ? CoverBrush(art) : Veil;
            box.Child = picture is BitmapSource ? null : Icon(Glyph.Music, size, 0.7);
        }
        (_accent, var second) = ColoursOf(_m.Art as BitmapSource);
        _glow = ColorMath.Lerp(_accent, Colors.White, 0.45);
        _edge.Paint(_glow, second);
        _sound.Paint(_accent, second);
        ShowBackdrop();
        Refresh();
    }

    private static Brush CoverBrush(BitmapSource art)
    {
        var b = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
        if (b.CanFreeze) b.Freeze();
        return b;
    }

    /// <summary>The cover's two main colours.</summary>
    private static (Color First, Color Second) ColoursOf(BitmapSource? art)
    {
        if (art is null) return (Color.FromRgb(0x9C, 0xAD, 0xFF), Color.FromRgb(0xC8, 0x9C, 0xFF));
        try
        {
            var scale = Math.Min(1, 64.0 / Math.Max(art.PixelWidth, art.PixelHeight));
            var small = new FormatConvertedBitmap(new TransformedBitmap(art, new ScaleTransform(scale, scale)), PixelFormats.Bgra32, null, 0);
            var px = new byte[small.PixelWidth * small.PixelHeight * 4];
            small.CopyPixels(px, small.PixelWidth * 4, 0);
            var palette = Palette.FromPixels(px, small.PixelWidth, small.PixelHeight);
            return (palette.Accent, palette.Secondary);
        }
        catch (Exception ex) { Log.WarnOnce("Music glow", ex); return (Colors.White, Colors.White); }
    }

    private void ShowBackdrop() => _backdrop.Show(_m.Art as BitmapSource, S.Background, Motion.Still, S.Picture);

    private void ChoosePicture()
    {
        if (MusicBackdrop.Choose(this) is { } file) UsePicture(file); else ShowPanel();   // the choice goes back to what is shown
    }

    private void UsePicture(string file)
    {
        if (_closing) return;
        MusicBackdrop.Chosen++;
        (S.Background, S.Picture) = ("picture", file);
        Hub.Store.Save();
        ShowBackdrop();
        ShowPanel();
    }
}
