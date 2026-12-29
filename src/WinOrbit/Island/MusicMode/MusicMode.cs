using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
public sealed class MusicMode : Window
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
        var serif = new FontFamily("Sitka Display, Constantia, Georgia");
        var warm = Paint(255, 0xFF, 0xE9, 0xDC);
        _date = Label("", 15, FontWeights.SemiBold, 0.8).With(t => { t.Foreground = warm; t.HorizontalAlignment = HorizontalAlignment.Center; });
        _time = Label("", 80, FontWeights.Normal, 0.96).With(t => { t.Foreground = warm; t.FontFamily = serif; t.HorizontalAlignment = HorizontalAlignment.Center; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; });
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
            if (_panel.IsVisible) TogglePanel();
            else if (_picker.IsVisible) TogglePicker(false);
            else if (InWindow && !(ReferenceEquals(Stage, _column) && _column.Pressing) && e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { }
        };
        SizeChanged += (_, _) => Arrange();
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
        var hidden = false;
        if (!IsActive && Native.GetForegroundWindow() is var front && front != IntPtr.Zero && !Hub.Foreground.DesktopForeground)
        {
            Native.GetWindowThreadProcessId(front, out var pid);
            hidden = pid != (uint)Environment.ProcessId && Native.GetWindowRect(front, out var f) && Native.GetWindowRect(mine, out var r)
                && f.Left <= Math.Max(r.Left, _screen.Work.Left) && f.Top <= Math.Max(r.Top, _screen.Work.Top) && f.Right >= Math.Min(r.Right, _screen.Work.Right) && f.Bottom >= Math.Min(r.Bottom, _screen.Work.Bottom);
        }
        _seen = IsVisible && WindowState != WindowState.Minimized && !hidden && Hub.Power.IsScreenShowing;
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
        if (_m.IsPlaying) Hub.Sleep.Wake();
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

    // ------------------------------------------------------------------ the words

    private double CurrentNudge => S.NudgeFor(_songKey);
    private double Shift => S.ShiftFor(_songKey);
    private bool _quietOnly = true, _introShown = true;

    private void ReloadLyrics() { _lyricsWords = null; _ = LoadLyricsAsync(); }
    private void OnWordsRenewed() => _ = LoadLyricsAsync();

    private async Task LoadLyricsAsync()
    {
        var m = _m;
        LyricsService.Recording? heard = m.HasTrack ? LyricsService.Recording.From(m.Title, m.Artist, m.Album, m.Duration) : null;
        var words = m is SamplePlayer sample ? sample.Words : Hub.Lyrics.Follow(heard, _lyricsWords is null);
        var sameSong = _lyricsWords is not null && LyricsSong.Same(_lyricsSong, heard);
        if (sameSong && words == _lyricsWords) return;
        _lyricsSong = heard;
        _lyricsWords = words;
        var version = ++_lyricsVersion;
        if (!sameSong) SetWords([], null);   // another recording of the same song keeps its words until the new ones are here
        if (!m.HasTrack) { Note(""); return; }
        if (!words.IsCompleted && _quietOnly) Note(Lang.T("Looking for the words…"));
        var lines = await words;
        if (version != _lyricsVersion) return;
        var sung = lines is { Count: > 0 } ? LyricTiming.Build(lines, m.Duration.TotalSeconds) : [];
        var plain = sung.Count == 0 && m is not SamplePlayer ? Hub.Lyrics.Plain : null;
        SetWords(sung, plain);
        if (sung.Count > 0 || plain is not null) return;
        if (Hub.Lyrics.Enabled) Note(CanOwn && Hub.Lyrics.TurnedDown(_m.Title, _m.Artist) ? Lang.T("You turned the words off for this song. The options bring them back.") : Lang.T("No words found for this song."));
        else Note(Lang.T("See the words in time with the song? WinOrbit looks them up at lrclib.net, a free lyrics site. It sends the song’s title, artist, album and length, and nothing about you."), ask: true);
    }

    private void SetWords(IReadOnlyList<SungLine> lines, string? plain)
    {
        _lines = lines;
        _chorus = SongShape.Chorus(lines);
        _plain = plain;
        _clock = new SongClock();
        _quietOnly = lines.Count == 0 && plain is null;
        ShowStage();
        ShowPanel();
        if (plain is not null) Hint(Hub.Lyrics.Placing ? Lang.T("These words were timed to another version. WinOrbit is listening for where they go.")
            : Lang.T("These words have no times, so they don’t follow the song. Scroll to read them."));
    }

    private void Note(string text, bool ask = false)
    {
        _note.Text = text;
        _note.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _ask.Visibility = ask ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowStage()
    {
        var stage = Stage;
        _spokenLine = -2;   // say it again: another song or look
        _fall.Snap();
        foreach (var s in _stages.Values) if (!ReferenceEquals(s, stage)) s.Show([]);
        if (_plain is not null) _column.ShowPlain(_plain); else stage.Show(_lines);
        if (_stageHost.Children.Count == 0 || !ReferenceEquals(_stageHost.Children[0], stage)) { _stageHost.Children.Clear(); _stageHost.Children.Add(stage); }
        _look.Text = MusicLook.Find(S.Style).Name;
        _picker.Pick(S.Style);
        ShowPicker();
        ShowIntro(_quietOnly);
        if (_quietOnly) stage.Spoken = ""; else Note("");
        Frame();
    }

    private Rect _cardSpace;

    /// <summary>Before the first word is due, the cover and title have the screen.</summary>
    /// <returns>Song seconds until they leave, or 0 when they are not up.</returns>
    private double Intro(double at)
    {
        var until = !ReferenceEquals(Stage, _column) && _lines.Count > 0 ? Math.Max(0, _lines[0].At - 1.2 - at) : 0;
        ShowIntro(until > 0);
        return until;
    }

    private void ShowIntro(bool on)
    {
        if (on == _introShown) return;
        _introShown = on;
        _quiet.IsHitTestVisible = on;
        Motion.To(_quiet, OpacityProperty, on ? 1 : 0, on ? 400 : 700);
    }

    /// <summary>The clock makes room for looks that fill the screen, and comes back in long pauses.</summary>
    private void ShowClock(bool on)
    {
        if (on == _clockShown) return;
        _clockShown = on;
        Motion.To(_clockBox, OpacityProperty, on ? 1 : 0, on ? 500 : 250);
    }
    private bool _clockShown = true;

    private void PickStyle(string style)
    {
        S.Style = style;
        Hub.Store.Save();
        if (_plain is not null && style != "lines") Hint(Lang.T("This song’s words have no times, so they can only be shown as lines"));
        ShowStage();
    }

    private void Nudge(double by)
    {
        if (_songKey.Length == 0 || _lines.Count == 0) return;
        S.SetNudge(_songKey, CurrentNudge + by);
        Hub.Store.Save();
        ShowPanel();
        Hint(Lang.F($"Words {NudgeText(CurrentNudge)}"));
        _fall.Snap();   // other words may be due now
        Frame();
    }

    internal static string NudgeText(double seconds) => Math.Abs(seconds) < 0.05 ? Lang.T("on time") : $"{Math.Abs(seconds):0.0} s {(seconds < 0 ? Lang.T("sooner") : Lang.T("later"))}";

    private bool _trying;
    private async void TryOthers()
    {
        if (_trying) return;
        _trying = true;
        try
        {
            Hint(Lang.T("Looking for other words…"));
            var answer = await Hub.Lyrics.TryOthersAsync();
            if (_closing) return;
            if (answer is LyricsService.Others.Found) Hint(_plain is null ? Lang.T("Are these better? They are kept for this song") : Lang.T("Other words, but without times. They are kept for this song"));
            else if (answer is LyricsService.Others.Timing) Hint(Lang.T("The same words with other times. They are kept for this song"));
            else if (answer is LyricsService.Others.First) Hint(Lang.T("That was the last one, so here is the first again"));
            else if (answer is LyricsService.Others.None) Hint(Lang.T("There are no other words for this song. You can add a lyrics file, or hide these"));
            else if (answer is LyricsService.Others.NoAnswer) Hint(Lang.T("The lyrics site didn’t answer. Try again in a moment"));
        }
        catch (Exception ex) { Log.WarnOnce("Other lyrics", ex); }
        finally { _trying = false; }
    }

    private void HideWords()
    {
        if (!CanOwn) return;
        var hide = _lines.Count > 0 || _plain is not null;
        if (!hide && !Hub.Lyrics.TurnedDown(_m.Title, _m.Artist)) return;   // a second press, while they are being looked up
        Hub.Lyrics.Hide(_m.Title, _m.Artist, hide);
        Hint(hide ? Lang.T("No words for this song from now on") : Lang.T("Looking for the words…"));
        ShowPanel();
    }

    // ------------------------------------------------------------------ your own lyrics

    /// <summary>Lyrics are kept by title, which some players (a video in a browser, now and then) don't tell.</summary>
    private bool CanOwn => _m is not SamplePlayer && _m.HasTrack && !string.IsNullOrWhiteSpace(_m.Title);
    private bool HasOwn => CanOwn && Hub.Lyrics.Own?.For(_m.Title, _m.Artist) is not null;

    private void OwnFile()
    {
        if (!CanOwn) { HintNoSong(); return; }
        if (HasOwn)
        {
            if (Hub.Lyrics.Own!.Remove(_m.Title, _m.Artist)) { Hint(Lang.T("Your lyrics file was removed from this song")); Hub.Lyrics.OwnChanged(); ShowPanel(); }
            else Hint(Lang.T("The lyrics file couldn’t be removed"));
            return;
        }
        // The next song may start while the user is still choosing.
        var (title, artist, name) = (_m.Title, _m.Artist, _m.DisplayTitle);
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Lang.F($"Choose a lyrics file for {name}"), Filter = Lang.T("Synced lyrics") + " (*.lrc)|*.lrc|" + Lang.T("Text files") + " (*.txt)|*.txt" };
        if (dialog.ShowDialog(this) == true) AddOwn(title, artist, name, dialog.FileName);
    }

    private void HintNoSong() => Hint(_m is SamplePlayer || !_m.HasTrack ? Lang.T("Play a song first, then add its lyrics") : Lang.F($"{_m.Source} doesn’t say which song this is, so its lyrics can’t be kept"));

    private void AddOwn(string title, string artist, string name, string file)
    {
        if (_closing) return;
        if (Hub.Lyrics.Own?.Add(title, artist, file) is { } problem) { Hint(problem); return; }
        Hint(Lang.F($"Lyrics added to {name}"));
        Hub.Lyrics.OwnChanged();
        ShowPanel();
    }

    /// <summary>The one lyrics file or picture being dragged in, if that is what it is.</summary>
    private static string? Dropped(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && (System.IO.Path.GetExtension(files[0]).ToLowerInvariant() is ".lrc" or ".txt" || MusicBackdrop.IsPicture(files[0])) ? files[0] : null;

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effects = Dropped(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Handled = true;
        if (Dropped(e) is not { } file) return;
        if (MusicBackdrop.IsPicture(file)) UsePicture(file);
        else if (CanOwn) AddOwn(_m.Title, _m.Artist, _m.DisplayTitle, file); else HintNoSong();
    }

    // ------------------------------------------------------------------ buttons, keys and hints

    private bool _showedByKey;

    /// <summary>The pointer moved or a key was pressed: show the buttons for a few seconds.</summary>
    private void Stir()
    {
        Hub.Sleep.Wake();
        ShowControls(true);
        _idle.Stop();
        _idle.Start();
    }

    private void ShowControls(bool on)
    {
        if (on == _controlsShown) return;
        _controlsShown = on;
        _controls.IsHitTestVisible = _seek.IsHitTestVisible = on;
        _sound.Tuck(on);
        Cursor = on ? null : Cursors.None;
        ForceCursor = !on;   // also over a line that shows a hand
        Motion.To(_controls, OpacityProperty, on ? 1 : 0, on ? 160 : 420);
        if (Hub.Sleep.Down > 0) Lights();
        Motion.To(_times, OpacityProperty, on ? 0.8 : 0, on ? 160 : 420);
    }

    private void TogglePanel()
    {
        var open = !_panel.IsVisible;
        _panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) return;
        TogglePicker(false);
        ShowPanel();
        Stir();
        Motion.Enter(_panel, 10, 220);
    }

    /// <summary>Paused, the words stay and step back a little; behind the looks to choose from they step back further.</summary>
    private void Dim() => Motion.To(_stageHost, OpacityProperty, _picker.IsVisible ? 0.25 : _m.IsPlaying ? 1 : 0.72, 300);

    private readonly WordFall _fall = new();
    private double _floor, _fellAt, _fellWhen;
    private bool _played;

    /// <summary>Paused, the words of some looks fall and pile up; playing lifts them back. With Reduced Motion or Lite they only dim.</summary>
    private void LetWordsGo()
    {
        var played = _played;
        _played = _m.IsPlaying;
        if (_played) _fall.Lift();
        // Some players say "paused" for a moment between two songs.
        else if (played && _m.HasTrack && _seen && !Motion.Still && !Lite && !_picker.IsVisible && (_m.Duration <= TimeSpan.Zero || _m.Duration - _m.Position > TimeSpan.FromSeconds(2)))
        {
            _fellWhen = _watch.Elapsed.TotalSeconds;
            LetFall();
        }
    }

    private void LetFall()
    {
        _fellAt = _m.Position.TotalSeconds;
        _fall.Release(Stage, _floor);
    }

    private static readonly (string Id, string Name)[] SleepChoices = [("off", Lang.T("Off")), ("15", Lang.T("15 min")), ("30", Lang.T("30 min")), ("60", Lang.T("1 hour")), ("song", Lang.T("This song"))];

    private void PickSleep(string id)
    {
        if (id == "off") Hub.Sleep.Cancel();
        else if (id != "song") Hub.Sleep.Start(TimeSpan.FromMinutes(int.Parse(id)));
        else if (!Hub.Sleep.StartAfterSong()) Hint(Lang.T("Nothing is playing"));
        ShowSleep();
    }

    private void ShowSleep()
    {
        _sleep.Pick(!Hub.Sleep.Active ? "off" : Hub.Sleep.AfterSong ? "song" : Hub.Sleep.Length is { } l ? $"{l.TotalMinutes:0.##}" : "");
        _sleepText.Text = Hub.Sleep.Active ? Lang.F($"{Launcher.SleepCommand.Words(Hub.Sleep)}. The sound and the light fade first.") : Lang.T("The music fades out and pauses by itself.");
    }

    private void OnSleep()
    {
        if (_panel.IsVisible) ShowSleep();
        if (_m is SamplePlayer) return;
        Lights();
    }

    /// <summary>The words go dark, the time stays as a faint bedside clock. Buttons that are showing stay as bright as ever.</summary>
    private void Lights()
    {
        var ms = Hub.Sleep.Active ? 200 : 900;   // small steps while it fades; a second to come back when someone moves
        Motion.To(_night, OpacityProperty, Hub.Sleep.Down * 0.96, ms);
        Motion.To(_dusk, OpacityProperty, _controls.IsHitTestVisible ? 0 : Hub.Sleep.Down * 0.55, ms);
    }

    private void ShowPicker() { if (_picker.IsVisible) _picker.Show(_lines, _glow, _accent, _m.Art, Motion.Still, _lyricsWords is { IsCompleted: false }); }

    private void TogglePicker(bool open)
    {
        if (open == _picker.IsVisible) return;
        if (open && _panel.IsVisible) TogglePanel();
        if (!open && _picker.IsKeyboardFocusWithin) _looks.Focus();
        _picker.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open) _fall.Snap();
        if (open)
        {
            ShowPicker();
            Stir();
            Motion.Enter(_picker, 10, 220);
            Dispatcher.BeginInvoke(_picker.Reveal, DispatcherPriority.Loaded);
            if (InputManager.Current.MostRecentInputDevice is not (MouseDevice or StylusDevice)) Dispatcher.BeginInvoke(() => _picker.FocusOn(S.Style), DispatcherPriority.Input);
        }
        Dim();
        Wake();
    }

    private void ShowPanel()
    {
        if (!_panel.IsVisible) return;
        _background.Pick(S.Background);
        _picture.Visibility = S.Background == "picture" ? Visibility.Visible : Visibility.Collapsed;
        _picture.Content = _backdrop.Failed ? Lang.T("Can’t open it. Choose another…") : Lang.T("Choose another picture…");
        AutomationProperties.SetName(_picture, (string)_picture.Content);
        _nudge.Text = NudgeText(CurrentNudge);
        _estimated.Text = _lines.Count == 0 ? "" : _lines.Count(l => l.Exact) * 2 > _lines.Count ? Lang.T("This song’s lyrics say when each word is sung.") : Lang.T("Word timing is estimated: these lyrics only say when each line starts.");
        _estimated.Visibility = _lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        _ownFile.Content = HasOwn ? Lang.T("Remove your lyrics file") : Lang.T("Add a lyrics file (.lrc)…");
        AutomationProperties.SetName(_ownFile, (string)_ownFile.Content);
        var words = _lines.Count > 0 || _plain is not null;
        var off = !words && CanOwn && Hub.Lyrics.TurnedDown(_m.Title, _m.Artist);
        _wrong.Visibility = CanOwn && Hub.Lyrics.Enabled && !HasOwn && (words || off) ? Visibility.Visible : Visibility.Collapsed;
        _others.Visibility = words ? Visibility.Visible : Visibility.Collapsed;
        _hide.Content = off ? Lang.T("Show the words again") : Lang.T("Hide for this song");
        AutomationProperties.SetName(_hide, (string)_hide.Content);
        _volume.Value = Audio.GetVolume() ?? 0;
        ShowSleep();
    }

    private void Hint(string text)
    {
        _hint.Text = text;
        (UIElementAutomationPeer.FromElement(_hint) ?? UIElementAutomationPeer.CreatePeerForElement(_hint))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        Motion.To(_hintBox, OpacityProperty, 1, 160);
        _hintTimer.Stop();
        _hintTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(text.Length * 0.07, 2, 6));
        _hintTimer.Start();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_away) { e.Handled = true; Close(); return; }
        if (Keyboard.Modifiers != ModifierKeys.None && e.Key != Key.Tab) return;
        if (Keyboard.FocusedElement is Bar bar && (e.Key is Key.Left or Key.Right))
        {
            bar.Step(e.Key == Key.Left ? -0.05 : 0.05);
            e.Handled = true;
            return;
        }
        // Reached with Tab, a button is pressed with Space like anywhere else.
        if (_picker.IsKeyboardFocusWithin && e.Key is (Key.Left or Key.Right or Key.Up or Key.Down)) { _picker.FocusNext(e.Key is Key.Left or Key.Up ? -1 : 1, e.Key is Key.Up or Key.Down); Stir(); e.Handled = true; return; }
        if (e.Key == Key.Space && (_showedByKey || _picker.IsKeyboardFocusWithin) && Keyboard.FocusedElement is ButtonBase) { Stir(); return; }
        // Held down, these would switch back and forth many times a second.
        if (e.IsRepeat && e.Key is (Key.Escape or Key.Space or Key.S or Key.R or Key.F)) { e.Handled = true; return; }
        switch (e.Key)
        {
            case Key.Escape: if (_panel.IsVisible) TogglePanel(); else if (_picker.IsVisible) TogglePicker(false); else Close(); break;
            case Key.Space: _m.PlayPause(); break;
            case Key.Left: Seek(_m.Position.TotalSeconds - Jump); break;
            case Key.Right: Seek(_m.Position.TotalSeconds + Jump); break;
            case Key.Up: Line(-1); break;
            case Key.Down: Line(1); break;
            case Key.C: Chorus(); break;
            case Key.S: _shuffle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); break;
            case Key.R: _repeat.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); break;
            case Key.F: _size.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); break;
            case Key.OemOpenBrackets: Nudge(-0.1); break;
            case Key.OemCloseBrackets: Nudge(0.1); break;
            case Key.Tab: _showedByKey = true; Stir(); return;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>Jump to the line before or after the one being sung.</summary>
    private void Line(int by)
    {
        if (_lines.Count == 0) return;
        var now = LyricTiming.LineAt(_lines, _m.Position.TotalSeconds - Shift);
        Seek(_lines[Math.Clamp(now + by, 0, _lines.Count - 1)].At + Shift);
    }

    /// <summary>Skip to the good part.</summary>
    private void Chorus()
    {
        if (!_m.CanSeek) { if (_m.HasTrack) Hint(Lang.F($"{_m.Source} doesn't let other apps change the position")); return; }
        if (SongShape.Next(_chorus, _m.Position.TotalSeconds - Shift) is { } at) Seek(at + Shift);
        else Hint(_lines.Count > 0 ? Lang.T("No part of this song clearly comes back") : Lang.T("The chorus is found from the song’s timed words, and there are none"));
    }

    /// <summary>The player switcher: follow whichever app plays, or stick with one (also used by the island's media tab).</summary>
    internal static async void ShowPlayers(FrameworkElement anchor)
    {
        var players = await Hub.Media.PlayersAsync();
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        var auto = new MenuItem { Header = Lang.T("Follow whatever is playing"), IsChecked = Hub.Media.Pinned is null };
        auto.Click += (_, _) => Hub.Media.Follow(null);
        menu.Items.Add(auto);
        if (players.Count > 0) menu.Items.Add(new Separator());
        foreach (var p in players)
        {
            var what = p.Title.Length > 0 ? (p.Artist.Length > 0 ? $"{p.Title} · {p.Artist}" : p.Title) : p.Playing ? Lang.T("Playing") : Lang.T("Paused");
            var item = new MenuItem { Header = $"{p.Name}  —  {(what.Length <= 46 ? what : what[..45].TrimEnd() + "…")}", IsChecked = Hub.Media.Pinned == p.Id || (Hub.Media.Pinned is null && p.Shown), ToolTip = p.Playing ? Lang.T("Playing") : Lang.T("Paused") };
            item.Click += (_, _) => Hub.Media.Follow(p.Id);
            menu.Items.Add(item);
        }
        if (players.Count == 0) menu.Items.Add(new MenuItem { Header = Lang.T("No other apps are playing"), IsEnabled = false });
        var hidden = Hub.Settings.Island.HiddenPlayers.ToList();
        var shown = Hub.Media.HasSession ? Hub.Media.Source : "";
        if (shown.Length > 0 || hidden.Count > 0) menu.Items.Add(new Separator());
        if (shown.Length > 0) Choice(Lang.F($"Don’t show {shown} in WinOrbit"), shown, true);
        foreach (var name in hidden) Choice(Lang.F($"Show {name} again"), name, false);
        void Choice(string text, string name, bool hide)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => Hub.Media.Hide(name, hide);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
