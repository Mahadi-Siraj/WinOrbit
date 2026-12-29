using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.WindowsIntegration;
using Windows.Devices.Radios;

namespace WinOrbit.Island;

/// <summary>
/// The expanded pages: media, the Control Centre (volume, brightness and quick tiles), system monitor, focus timer, quick note, and the header buttons.
/// </summary>
public partial class IslandWindow
{
    // ----- media -----
    private void UpdateMedia()
    {
        var m = Hub.Media;
        var has = m.HasTrack;
        MediaEmpty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
        MediaBody.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        if (!has)
        {
            var hidden = m.HiddenAndOpen;
            MEmptyNote.Text = hidden is null ? Lang.T("Start music or a video in any app and it appears here.") : Lang.F($"You chose not to show {hidden} in WinOrbit.");
            MShowHidden.Content = Lang.F($"Show {hidden} again");
            MShowHidden.Visibility = hidden is null ? Visibility.Collapsed : Visibility.Visible;
            _mediaTick.Stop();
            return;
        }
        MTitle.Text = m.DisplayTitle;
        MArtist.Text = string.IsNullOrWhiteSpace(m.Album) ? m.Artist : $"{m.Artist} · {m.Album}";
        MSource.Text = m.Source.ToUpperInvariant();
        var full = Hub.Settings.MusicMode.Enabled;
        MMusicMode.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        MArt.Cursor = MLyric.Cursor = full ? Cursors.Hand : null;
        MArt.ToolTip = full ? Lang.T("Open Music Mode") : null;
        MPlay.Content = m.IsPlaying ? Glyph.Pause : Glyph.Play;
        if (m.Art is not null) { MArt.Background = new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill }.With(b => RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality)); MArtGlyph.Visibility = Visibility.Collapsed; }
        else { MArt.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft"); MArtGlyph.Visibility = Visibility.Visible; }
        UpdateMediaProgress();
        if (m.IsPlaying && _expanded) _mediaTick.Start(); else _mediaTick.Stop();
    }

    private bool _seekDragging;

    private void UpdateMediaProgress()
    {
        var m = Hub.Media;
        var known = m.Duration > TimeSpan.Zero;
        var canSeek = m.CanSeek;
        if (!_seekDragging)
        {
            _loadingUi = true;
            MSeek.Value = known ? Math.Clamp(m.Position.TotalSeconds / m.Duration.TotalSeconds, 0, 1) : 0;
            _loadingUi = false;
            MPos.Text = known ? Fmt.Clock(m.Position) : "";
        }
        var at = _seekDragging ? TimeSpan.FromSeconds(m.Duration.TotalSeconds * MSeek.Value) : m.Position;
        ShowEnd(at);
        MSeek.Visibility = MPos.Visibility = MDur.Visibility = known ? Visibility.Visible : Visibility.Hidden;   // nothing to show for players without a timeline
        MSeek.IsEnabled = canSeek;
        MSeek.Opacity = known ? 1 : 0.35;
        MSeek.ToolTip = canSeek ? null : known ? Lang.F($"{m.Source} doesn't let other apps change the position") : null;
        MBack.Visibility = MFwd.Visibility = canSeek ? Visibility.Visible : Visibility.Collapsed;
        ShowJumps(TrackMoves.Jump(m.Duration));
        MSpeed.Visibility = m.CanChangeSpeed ? Visibility.Visible : Visibility.Collapsed;
        var speed = TrackMoves.Speed(m.Rate);
        if (!Equals(MSpeed.Content, speed))
        {
            MSpeed.Content = speed;
            AutomationProperties.SetName(MSpeed, Lang.F($"Playback speed, {speed}"));
        }
    }

    private (int Back, int Ahead) _jumps;

    private void ShowJumps((int Back, int Ahead) jumps)
    {
        if (_jumps == jumps) return;
        _jumps = jumps;
        foreach (var (button, sign, name) in new[] { (MBack, "−" + jumps.Back, Lang.F($"Back {jumps.Back} seconds")), (MFwd, "+" + jumps.Ahead, Lang.F($"Forward {jumps.Ahead} seconds")) })
        {
            button.Content = sign;
            button.ToolTip = name;
            AutomationProperties.SetName(button, name);
        }
    }

    private void ShowEnd(TimeSpan at)
    {
        var length = Hub.Media.Duration;
        var end = length > TimeSpan.Zero ? TrackMoves.End(length, at, S.MediaTimeLeft) : "";
        if (Equals(MDur.Content, end)) return;
        MDur.Content = end;
        MDur.ToolTip = S.MediaTimeLeft ? Lang.T("Time left. Click for the whole length") : Lang.T("Whole length. Click for the time left");
        AutomationProperties.SetName(MDur, (S.MediaTimeLeft ? Lang.T("Time left, ") : Lang.T("Length, ")) + end.TrimStart('−'));
    }

    private void OnTimeLeft(object s, RoutedEventArgs e)
    {
        S.MediaTimeLeft = !S.MediaTimeLeft;
        Hub.Store.Save();
        UpdateMediaProgress();
    }

    private void OnSpeed(object s, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MSpeed, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
        foreach (var speed in TrackMoves.Speeds)
        {
            var row = new MenuItem { Header = speed == 1 ? Lang.F($"{TrackMoves.Speed(1)} (normal)") : TrackMoves.Speed(speed), IsChecked = Math.Abs(Hub.Media.Rate - speed) < 0.01 };
            row.Click += async (_, _) => { if (!await Hub.Media.SetSpeedAsync(speed)) Say(Glyph.Warning, Lang.F($"{Hub.Media.Source} didn't change its speed"), 4); };
            menu.Items.Add(row);
        }
        OpenHeld(menu);
    }

    // Clicking the bar jumps there; dragging previews the time and jumps when released.
    private void OnSeekChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingUi) return;
        var target = TimeSpan.FromSeconds(Hub.Media.Duration.TotalSeconds * e.NewValue);
        MPos.Text = Fmt.Clock(target);
        ShowEnd(target);
        if (!_seekDragging) _ = Hub.Media.SeekAsync(target);
    }

    private void OnSeekDragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e) => _seekDragging = true;

    private void OnSeekDragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        _seekDragging = false;
        _ = Hub.Media.SeekAsync(TimeSpan.FromSeconds(Hub.Media.Duration.TotalSeconds * MSeek.Value));
    }

    private void OnSkipBack(object s, RoutedEventArgs e) => _ = Hub.Media.SeekAsync(Hub.Media.Position - TimeSpan.FromSeconds(_jumps.Back));
    private void OnSkipForward(object s, RoutedEventArgs e) => _ = Hub.Media.SeekAsync(Hub.Media.Position + TimeSpan.FromSeconds(_jumps.Ahead));

    private void OnPrev(object s, RoutedEventArgs e) => Hub.Media.Previous();
    private void OnNext(object s, RoutedEventArgs e) => Hub.Media.Next();
    private void OnPlay(object s, RoutedEventArgs e) => Hub.Media.PlayPause();
    private void OnMusicView(object s, RoutedEventArgs e) { e.Handled = true; if (Hub.Settings.MusicMode.Enabled) MusicMode.Open(); }
    private void OnShowHidden(object s, RoutedEventArgs e) { if (Hub.Media.HiddenAndOpen is { } name) Hub.Media.Hide(name, false); }
    private void OnMediaSource() => MusicMode.ShowPlayers(MSourceBox);

    // ----- volume / brightness -----
    private void LoadVolume()
    {
        _loadingUi = true;
        var v = Audio.GetVolume();
        var pct = (v ?? 0) * 100;
        MVolume.Value = QVolume.Value = pct;
        MVolume.IsEnabled = QVolume.IsEnabled = QMute.IsEnabled = v is not null;
        QVolumeText.Text = v is null ? "n/a" : $"{pct:0}%";
        QMute.Content = Audio.GetMute() ? Glyph.Mute : Glyph.Volume;
        if (_volPill is not null) { _volPill.Value = pct; _volPill.IsEnabled = v is not null; _volPill.SetGlyph(Audio.GetMute() ? Glyph.Mute : Glyph.Volume); }
        _loadingUi = false;
    }

    private void OnVolumeSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingUi) return;
        Audio.SetVolume(e.NewValue / 100);
        QVolumeText.Text = $"{e.NewValue:0}%";
        _loadingUi = true;
        if (!ReferenceEquals(sender, MVolume)) MVolume.Value = e.NewValue;
        if (!ReferenceEquals(sender, QVolume)) QVolume.Value = e.NewValue;
        _loadingUi = false;
    }

    private void OnMute(object s, RoutedEventArgs e)
    {
        var mute = !Audio.GetMute();
        Audio.SetMute(mute);
        QMute.Content = mute ? Glyph.Mute : Glyph.Volume;
        _volPill?.SetGlyph(mute ? Glyph.Mute : Glyph.Volume);
        Peek(mute ? Glyph.Mute : Glyph.Volume, mute ? Lang.T("Sound off") : Lang.T("Sound on"), 1.2);
    }

    private async void LoadBrightness()
    {
        // DDC/CI calls can take ~50 ms, so they run off the UI thread.
        var value = await Task.Run(Brightness.Get);
        _loadingUi = true;
        QBrightnessRow.IsEnabled = value is not null;
        QBrightnessRow.Opacity = value is null ? 0.45 : 1;
        QBrightness.Value = value ?? 0;
        QBrightnessText.Text = value is null ? "n/a" : $"{value}%";
        QBrightnessRow.ToolTip = value is null ? Lang.T("This display does not expose brightness control (DDC/CI).") : null;
        if (_brightPill is not null)
        {
            _brightPill.Value = value ?? 0;
            _brightPill.IsEnabled = value is not null;
            if (value is null) _brightPill.ToolTip = Lang.T("Brightness · this display doesn't let apps change it (DDC/CI)");
        }
        _loadingUi = false;
    }

    private CancellationTokenSource? _brightnessCts;
    private async void OnBrightnessSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingUi) return;
        QBrightnessText.Text = $"{e.NewValue:0}%";
        _brightnessCts?.Cancel();
        var cts = _brightnessCts = new CancellationTokenSource();
        var target = (int)e.NewValue;
        try { await Task.Delay(120, cts.Token); await Task.Run(() => Brightness.Set(target)); } catch (TaskCanceledException) { }
    }

    // ----- quick tiles: each one switches the real setting; the chevron or right-click opens its settings page -----
    private readonly Dictionary<string, IQuickToggle> _quick = new();

    /// <summary>The space between any two pieces of glass, across and down.</summary>
    internal const double PieceGap = 8;

    /// <summary>
    /// The sizes of the Control Centre's upper half for an open island of this size: a slider's width (the two stand
    /// exactly over the last column of tiles), and the height of a wide pill, which is also a round button's width:
    /// three rows fill the height, three buttons the column.
    /// </summary>
    internal static (double Slider, double Row) DeckSizes(double panelWidth, double panelHeight)
    {
        var inside = panelWidth - 22;
        var tile = (inside - 3 * PieceGap) / 4;
        var slider = (tile - PieceGap) / 2;
        var column = (inside - tile - 2 * PieceGap) / 2;
        var top = (panelHeight - 24 - 38 - 10 - PieceGap) * 1.15 / 2.15;
        return (slider, Math.Floor(Math.Min((top - 2 * PieceGap) / 3, (column - 2 * PieceGap) / 3)));
    }

    /// <summary>The Control Centre assembles itself: switches, then the two pills, then the tiles, a beat apart.</summary>
    private void IntroQuick()
    {
        var i = 0;
        foreach (var t in _quick.Values) if (t is RoundToggle) t.Intro(i++);
        _volPill?.Intro(i++);
        _brightPill?.Intro(i++);
        foreach (var t in _quick.Values) if (t is not RoundToggle) t.Intro(i++);
    }
    private PillSlider? _volPill, _brightPill;
    private Press? _nowPlaying;
    private (double, double) _builtSize;
    private bool _quickHooked;
    private bool? _builtLabels;
    private List<string> _builtTiles = [];

    /// <summary>
    /// Control Centre, laid out like a phone's: Wi-Fi and Bluetooth as wide pills over round buttons, the music that's
    /// playing, tall volume and brightness sliders, and the other switches as tiles underneath. Each is its own piece of
    /// glass (see IslandWindow.Apart.cs) and stretches with the island's open size (Settings › Island layout).
    /// </summary>
    private void BuildShortcuts()
    {
        QShortcuts.Children.Clear();
        QShortcuts.RowDefinitions.Clear();
        _quick.Clear();
        _pieces.Clear();
        _builtSize = (ExpandedWidth, ControlsHeight);
        var labels = S.ControlLabels;
        _builtLabels = labels;
        _builtTiles = ControlTiles.Shown(S.ControlTiles);
        var (pillWidth, row) = DeckSizes(ExpandedWidth, ControlsHeight);
        QShortcuts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.15, GridUnitType.Star) });
        QShortcuts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(PieceGap) });
        QShortcuts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var top = Ui.Grid("*,8,*,8,auto", "*");
        // With names: two wide pills over a row of round buttons. Icons only: four round buttons, two by two.
        var connect = labels ? Ui.Grid("*", "*,8,*,8,*") : (Panel)new UniformGrid { Columns = 2, Rows = 2 };
        var round = Ui.Grid("auto,*,auto,*,auto", "*");
        if (labels) connect.Children.Add(round.At(4, 0));
        top.Children.Add(connect);
        var song = new GlassSurface { WidestBevel = 34, CornerRadius = new CornerRadius(22), Presence = 0, CastShadow = false };
        _pieces.Add(song);
        top.Children.Add(song.At(0, 2));
        _nowPlaying = new Press { CornerRadius = new CornerRadius(22) };
        System.Windows.Automation.AutomationProperties.SetName(_nowPlaying, Lang.T("Media"));
        _nowPlaying.Pressed += () => ShowTab("media");
        top.Children.Add(_nowPlaying.At(0, 2));
        var pills = new StackPanel { Orientation = Orientation.Horizontal };
        _volPill = new PillSlider(Glyph.Volume, Lang.T("Volume")) { Width = pillWidth, Margin = new Thickness(0, 0, PieceGap, 0) };
        _volPill.ValueChanged += v => { QVolume.Value = v; Poke(); };
        _volPill.Tapped += () => { OnMute(this, new RoutedEventArgs()); Poke(); };
        _volPill.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowMixer(true); };
        _volPill.ToolTip = Lang.T("Volume · tap to mute · right-click for volume by app");
        _brightPill = new PillSlider("\uE706", Lang.T("Brightness")) { Width = pillWidth };
        _brightPill.ValueChanged += v => { QBrightness.Value = v; Poke(); };
        pills.Children.Add(_volPill);
        pills.Children.Add(_brightPill);
        _pieces.Add(_volPill.Glass);
        _pieces.Add(_brightPill.Glass);
        top.Children.Add(pills.At(0, 4));
        QShortcuts.Children.Add(top);

        var tiles = new UniformGrid { Columns = 4, Rows = 2, Margin = new Thickness(-PieceGap / 2) };
        QShortcuts.Children.Add(tiles.At(2, 0));
        var made = new Dictionary<string, QuickTile>();
        // Without names two discs fill the height (or the width) of the block.
        var disc = Math.Min(3 * row + PieceGap, 2 * 96) / 2;

        void Add(string id, string glyph, string label, Action toggle, Action secondary)
        {
            IQuickToggle t;
            if (id is not ("wifi" or "bt" or "airplane" or "dnd") && !_builtTiles.Contains(id)) return;
            if (id is "wifi" or "bt" or "airplane" or "dnd")
            {
                var wide = labels && id is "wifi" or "bt";
                var r = new RoundToggle(glyph, label, labels ? row : disc, wide) { Status = "…", ShowLabel = wide };
                if (!labels) connect.Children.Add(r);
                else if (wide) connect.Children.Add(r.At(id == "wifi" ? 0 : 2, 0));
                else round.Children.Add(r.At(0, id == "airplane" ? 0 : 2));
                t = r;
            }
            else
            {
                var tile = new QuickTile { Glyph = glyph, Label = label, Status = "…", Compact = !labels };
                made[id] = tile;
                t = tile;
            }
            t.Toggled += toggle;
            t.Secondary += () => { secondary(); if (id is not ("focus" or "timer")) Collapse(); };
            _quick[id] = t;
            _pieces.Add(t.Glass);
        }
        Add("wifi", LineIcons.WiFi, Lang.T("Wi-Fi"), () => ToggleRadio("wifi", RadioKind.WiFi), () => OpenUri("ms-settings:network-wifi"));
        Add("bt", LineIcons.Bluetooth, Lang.T("Bluetooth"), () => ToggleRadio("bt", RadioKind.Bluetooth), () => OpenUri("ms-settings:bluetooth"));
        // Windows offers apps no way to switch these; the tile shows what it can and opens the right place.
        Add("airplane", LineIcons.Airplane, Lang.T("Airplane"), () => { OpenUri("ms-settings:network-airplanemode"); Collapse(); }, () => OpenUri("ms-settings:network-airplanemode"));
        Add("dnd", LineIcons.Moon, Lang.T("Don't disturb"), () => { OpenUri("ms-actioncenter:"); Collapse(); }, () => OpenUri("ms-settings:notifications"));
        Add("night", LineIcons.Sunset, Lang.T("Night light"), () =>
        {
            var on = !(_quick["night"].IsOn);
            if (QuickControls.SetNightLight(on)) SetTile("night", on, on ? Lang.T("On") : Lang.T("Off"));
            else OpenUri("ms-settings:nightlight");
        }, () => OpenUri("ms-settings:nightlight"));
        Add("dark", LineIcons.Contrast, Lang.T("Dark mode"), () =>
        {
            var dark = !QuickControls.WindowsDark;
            if (QuickControls.SetWindowsDark(dark)) SetTile("dark", dark, dark ? Lang.T("Dark") : Lang.T("Light"));
            else { OpenUri("ms-settings:colors"); Collapse(); }
        }, () => OpenUri("ms-settings:colors"));
        Add("saver", LineIcons.Leaf, Lang.T("Energy saver"), () => { OpenUri("ms-settings:batterysaver"); Collapse(); }, () => OpenUri("ms-settings:batterysaver"));
        Add("power", LineIcons.Bolt, Lang.T("Power mode"), () =>
        {
            // Balanced → Performance → Efficiency → Balanced
            var i = QuickControls.PowerModeIndex() ?? 1;
            var next = i == 1 ? 2 : i == 2 ? 0 : 1;
            if (QuickControls.SetPowerMode(next)) RefreshQuick(); else OpenUri("ms-settings:powersleep");
        }, () => OpenUri("ms-settings:powersleep"));
        Add("mic", LineIcons.Mic, Lang.T("Microphone"), () =>
        {
            var muted = Audio.GetMicMute();
            if (muted is null) { OpenUri("ms-settings:sound"); return; }
            Hub.Island.ToggleMic(shown: true);
            RefreshQuick();
        }, () => { if (AudioDevices.List(microphones: true).Count > 1) ShowMixer(true); else OpenUri("ms-settings:sound"); });
        Add("awake", LineIcons.Cup, Lang.T("Keep awake"), () =>
        {
            if (!QuickControls.SetKeepAwake(!QuickControls.KeepAwake)) Say(Glyph.Warning, Lang.T("Windows could not change Keep awake"), 4);
            RefreshQuick();
        }, () => OpenUri("ms-settings:powersleep"));
        Add("focus", LineIcons.Target, Lang.T("Focus"), () =>
        {
            var t = Hub.Timers;
            if (t.Running && t.Mode == TimerMode.Focus) t.Stop();
            else { t.SetMode(TimerMode.Focus); t.Start(); }
            RefreshQuick();
        }, () => ShowTab("focus"));
        Add("widgets", LineIcons.Grid, Lang.T("Widgets"), () =>
        {
            Hub.Settings.Layout.WidgetsVisible = !Hub.Settings.Layout.WidgetsVisible;
            Hub.Store.Save();
            Hub.Widgets.Apply();
            RefreshQuick();
        }, () => App.Current.ShowMain("widgets"));
        Add("timer", LineIcons.Clock, Lang.T("Timer"), () =>
        {
            // One that is set stops or goes on here; without one the tab opens to set it.
            var t = Hub.Timers;
            if (t.IsActive && t.Mode == TimerMode.Countdown) { t.Toggle(); return; }
            if (!t.IsActive) t.SetMode(TimerMode.Countdown);
            ShowTab("focus");
        }, () => { if (!Hub.Timers.IsActive) Hub.Timers.SetMode(TimerMode.Countdown); ShowTab("focus"); });
        AddAction("photo", LineIcons.Frame, Lang.T("Screenshot"), Lang.T("Pick an area"), () => Capture.ScreenCapture.StartSoon("photo"));
        AddAction("lock", LineIcons.Lock, Lang.T("Lock"), Lang.T("This PC"), () => Interop.Native.LockWorkStation());
        AddAction("screenoff", LineIcons.Screen, Lang.T("Screen off"), Lang.T("Until you move"), PowerMoves.ScreenOff);
        AddAction("music", LineIcons.Note, Lang.T("Music Mode"), Lang.T("Full screen"), () => MusicMode.Open());
        AddAction("skylight", LineIcons.Star, Lang.T("Skylight"), Lang.T("Full screen"), () => Skylight.Skylight.Open());
        AddAction("dashboard", LineIcons.Grid, Lang.T("Dashboard"), Lang.T("Full screen"), Day.Dashboard.Open);

        Add("profile", LineIcons.Layers, Lang.T("Profile"), ChooseProfile, () => App.Current.ShowMain("profiles"));
        SetTile("profile", false, Hub.Profiles.Find(Hub.Profiles.ActiveId)?.Name ?? Lang.T("Choose"));

        // Does something once, so it never lights up.
        void AddAction(string id, string glyph, string label, string about, Action run)
        {
            Add(id, glyph, label, () => { Collapse(); run(); }, run);
            SetTile(id, false, about);
        }

        foreach (var id in _builtTiles) tiles.Children.Add(made[id]);
        if (labels)
        {
            // Until now only a right-click on the volume slider led there.
            var mixer = new RoundToggle(LineIcons.Sliders, Lang.T("Volume by app"), row) { ShowLabel = false };
            mixer.Toggled += () => { ShowMixer(true); Poke(); };
            mixer.ToolTip = Lang.T("Volume by app");
            round.Children.Add(mixer.At(0, 4));
            _quick["mixer"] = mixer;
            _pieces.Add(mixer.Glass);
        }
        RetintQuick();
        DressPieces();
        ComeApart();
        if (!_quickHooked)
        {
            _quickHooked = true;
            QuickControls.RadiosChanged += OnRadios;
            Hub.Timers.Changed += OnFocusTile;
        }
    }

    private void OnRadios() => Dispatcher.BeginInvoke(RefreshQuick);
    private void OnFocusTile() { if (_expanded && _tab == "controls") UpdateFocusTile(); }

    /// <summary>
    /// What a lit switch looks like (Settings › Appearance › Accent colour): white with a coloured icon, or filled with
    /// its own colour or the accent. A colour chosen for the sound or the brightness in Master mode wins over the white.
    /// Runs again whenever the theme changes, since the accent decides whether coloured icons fit.
    /// </summary>
    private void RetintQuick()
    {
        var (white, colourful, accent) = (S.WhiteControls, S.ColourfulControls, Hub.Theme.Accent);
        foreach (var (id, t) in _quick)
        {
            var (fill, icon) = ControlTint.Look(id, white, colourful, t is RoundToggle, accent);
            t.Dress(fill, icon);
        }
        Slider(_volPill, "sound", ControlTint.Icon("sound"));
        Slider(_brightPill, "brightness", ControlTint.Sun);

        void Slider(PillSlider? slider, string subject, Color? icon)
        {
            var key = SubjectColours.ControlKey(Hub.Settings.General, subject);
            var plain = key == "T.Accent";
            slider?.Dress(key, white && plain ? ControlTint.Lit : null, plain && colourful && (white || ControlTint.TintIcons(accent, true)) ? icon : null);
        }
    }

    /// <summary>The Control Centre's music block: artwork, title and artist, and the three buttons; or a quiet "Not playing".</summary>
    private void UpdateNowPlaying()
    {
        if (_nowPlaying is null) return;
        var m = Hub.Media;
        // The playing song's colours, on its own piece of glass now that there is no pane for them.
        _nowPlaying.Background = S.AlbumTint && m.HasTrack && _artPalette is { } song ? WashBrush(song) : Brushes.Transparent;
        if (!m.HasTrack)
        {
            var idle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            idle.Children.Add(new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Child = Ui.Icon(Glyph.Music, 17, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }) }
                .With(b => b.SetResourceReference(Border.BackgroundProperty, "T.Input")));
            idle.Children.Add(Ui.Text(Lang.T("Not playing"), "Text.Body", 12.5, FontWeights.SemiBold).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); }));
            idle.Children.Add(Ui.Text(Lang.T("Music you play shows here"), "Text.Caption", 10.5).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; }));
            _nowPlaying.Child = idle;
            return;
        }
        // Artwork and the app on top, then the title (two lines) and artist across the whole block, then the buttons:
        // the title never has to squeeze in beside the artwork in a narrow block.
        var g = Ui.Grid("*", "auto,*,auto");
        g.Margin = new Thickness(12, 12, 12, 8);
        var head = Ui.Grid("auto,*", "auto");
        var artSize = Math.Clamp(ExpandedHeight * 0.15, 38, 64);
        var art = new Border { Width = artSize, Height = artSize, CornerRadius = new CornerRadius(artSize * 0.22) };
        if (m.Art is { } img) art.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }.With(b => RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality));
        else { art.SetResourceReference(Border.BackgroundProperty, "T.Input"); art.Child = Ui.Icon(Glyph.Music, artSize * 0.4, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }); }
        head.Children.Add(art);
        var playing = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right };
        if (m.IsPlaying) playing.Children.Add(new Equalizer().With(e => { e.Margin = new Thickness(0, 2, 0, 0); e.Look = S.SoundLook; e.Live = S.AudioReactive; e.Tint(_soundTints.First, _soundTints.Second); e.Set(true); }));
        head.Children.Add(playing.At(0, 1));
        g.Children.Add(head);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        words.Children.Add(Ui.Text(m.DisplayTitle, "Text.Body", 12.5, FontWeights.SemiBold).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.Wrap; t.MaxHeight = 34; t.LineHeight = 16; }));
        words.Children.Add(Ui.Text(m.Artist.Length > 0 ? m.Artist : m.Source, "Text.Caption", 11).With(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        g.Children.Add(words.At(1, 0));
        var buttons = new UniformGrid { Columns = 3, Rows = 1, Margin = new Thickness(-4, 0, -4, 0) };
        buttons.Children.Add(Ui.IconButton(Glyph.Previous, "Previous", () => { Hub.Media.Previous(); Poke(); }, 32));
        buttons.Children.Add(Ui.IconButton(m.IsPlaying ? Glyph.Pause : Glyph.Play, m.IsPlaying ? "Pause" : "Play", () => { Hub.Media.PlayPause(); Poke(); }, 36).With(b => b.FontSize = 16));
        buttons.Children.Add(Ui.IconButton(Glyph.Next, "Next", () => { Hub.Media.Next(); Poke(); }, 32));
        g.Children.Add(buttons.At(2, 0));
        _nowPlaying.Child = g;
    }

    private void SetTile(string id, bool on, string status, bool available = true)
    {
        if (!_quick.TryGetValue(id, out var t)) return;
        if (t.IsOn != on) t.IsOn = on;
        t.Status = status;
        t.IsAvailable = available;
    }

    private async void ToggleRadio(string id, RadioKind kind)
    {
        var tile = _quick[id];
        var want = !tile.IsOn;
        SetTile(id, want, "…");
        var result = await QuickControls.SetRadio(kind, want);
        if (result is null) { RefreshQuick(); Say(Glyph.Warning, Lang.T("Windows didn't allow that change"), 1.6); }
        else RefreshQuick();
    }

    private void UpdateFocusTile()
    {
        var t = Hub.Timers;
        var on = t.Running && t.Mode == TimerMode.Focus;
        SetTile("focus", on, on ? Lang.F($"{t.Display} left") : t.Running ? t.ModeLabel : Lang.F($"{t.FocusMinutes} min"));
        var set = t.IsActive && t.Mode == TimerMode.Countdown;
        SetTile("timer", set && t.Running, !set ? Lang.T("Set one") : t.Running ? Lang.F($"{t.Display} left") : Lang.F($"Paused · {t.Display}"));
    }

    private async void RefreshQuick()
    {
        if (_quick.Count == 0) return;
        var wifi = await QuickControls.FindRadio(RadioKind.WiFi);
        var bt = await QuickControls.FindRadio(RadioKind.Bluetooth);
        if (wifi is null) SetTile("wifi", false, Lang.T("Not available"), false);
        else
        {
            var on = wifi.State == RadioState.On;
            var connected = on && System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Any(n => n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211 && n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up);
            SetTile("wifi", on, !on ? Lang.T("Off") : connected ? Lang.T("Connected") : Lang.T("On"));
        }
        if (bt is null) SetTile("bt", false, Lang.T("Not available"), false);
        else SetTile("bt", bt.State == RadioState.On, bt.State == RadioState.On ? Lang.T("On") : Lang.T("Off"));

        var night = QuickControls.NightLightOn;
        if (night is null) SetTile("night", false, Lang.T("Open settings"), false);
        else SetTile("night", night.Value, night.Value ? Lang.T("On") : Lang.T("Off"));

        var dark = QuickControls.WindowsDark;
        SetTile("dark", dark, dark ? Lang.T("Dark") : Lang.T("Light"));

        var power = QuickControls.PowerModeIndex();
        if (power is null) SetTile("power", false, Lang.T("Custom plan"), false);
        else SetTile("power", power.Value == 2, QuickControls.PowerModes[power.Value].Name);

        SetTile("awake", QuickControls.KeepAwake, QuickControls.KeepAwake ? Lang.T("Screen stays on") : Lang.T("Off"));
        var mic = Audio.GetMicMute();
        if (mic is null) SetTile("mic", false, Lang.T("No microphone"), false);
        else SetTile("mic", !mic.Value, mic.Value ? Lang.T("Muted") : Lang.T("On"));
        var saver = Hub.Power.EnergySaver;
        SetTile("saver", saver > 0, saver switch { null => Lang.T("Settings"), 0 => Lang.T("Off"), 2 => Lang.T("Extra savings"), _ => Lang.T("On") });
        var radiosOff = (wifi is null || wifi.State != RadioState.On) && (bt is null || bt.State != RadioState.On);
        SetTile("airplane", false, radiosOff && (wifi is not null || bt is not null) ? Lang.T("Radios off") : Lang.T("Settings"));
        SetTile("dnd", false, Lang.T("Notifications"));
        UpdateFocusTile();
        var widgets = Hub.Settings.Layout.WidgetsVisible;
        SetTile("widgets", widgets, widgets ? Lang.T("Shown") : Lang.T("Hidden"));
    }

    /// <summary>The Profile tile's list, with the way back at the end.</summary>
    private void ChooseProfile()
    {
        var menu = new ContextMenu { PlacementTarget = _quick.GetValueOrDefault("profile") as UIElement, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Item(string header, Action run, bool on = false) =>
            menu.Items.Add(new MenuItem { Header = header, IsChecked = on }.With(m => m.Click += (_, _) => { Collapse(); Dispatcher.BeginInvoke(run); }));
        foreach (var p in Hub.Profiles.All) Item(p.Name, () => Hub.Profiles.Apply(p), p.Id == Hub.Profiles.ActiveId);
        if (Hub.Profiles.CanRestorePrevious)
        {
            menu.Items.Add(new Separator());
            Item(Lang.T("Restore previous desktop"), Hub.Profiles.RestorePrevious);
        }
        OpenHeld(menu);
    }

    public static void OpenUri(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn("Could not open a link: " + Log.Kind(ex)); }
    }

    // ----- system -----
    private void BuildSystemTiles()
    {
        TabSystem.Children.Clear();
        _tiles.Clear();
        foreach (var (id, label, spark) in new[] { ("cpu", "CPU", true), ("ram", Lang.T("MEMORY"), true), ("gpu", "GPU", true), ("net", Lang.T("NETWORK"), true), ("disk", Lang.T("DISK"), false), ("up", Lang.T("UPTIME"), false) })
        {
            var border = new Border { Margin = new Thickness(3) };
            border.SetResourceReference(StyleProperty, "Card.Inset");
            border.Padding = new Thickness(11, 9, 11, 9);
            var grid = Ui.Grid("*", "auto,auto,*");
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(Ui.LineIcon(Ui.MetricIcon(id), 13, Ui.MetricBrush(id), 1.8).With(v => { v.Margin = new Thickness(0, 0, 6, 0); v.VerticalAlignment = VerticalAlignment.Center; }));
            head.Children.Add(Ui.Text(label, "Text.Label", 10).With(t => t.VerticalAlignment = VerticalAlignment.Center));
            grid.Children.Add(head);
            var value = Ui.Text("—", "Text.Sub", 18).With(t => t.Margin = new Thickness(0, 2, 0, 0)).At(1, 0);
            grid.Children.Add(value);
            var bottom = new Grid { VerticalAlignment = VerticalAlignment.Bottom }.At(2, 0);
            var detail = Ui.Text("", "Text.Caption", 10.5).With(t => { t.TextWrapping = TextWrapping.NoWrap; t.VerticalAlignment = VerticalAlignment.Bottom; });
            Sparkline? sl = null; ProgressBar? bar = null;
            if (spark) { sl = new Sparkline { Height = 22, Opacity = 0.9 }; bottom.Children.Add(sl); detail.HorizontalAlignment = HorizontalAlignment.Right; detail.VerticalAlignment = VerticalAlignment.Top; detail.Margin = new Thickness(0, -20, 0, 0); }
            else { bar = new ProgressBar { Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) }; bottom.Children.Add(bar); detail.Margin = new Thickness(0, 0, 0, 10); }
            bottom.Children.Add(detail);
            grid.Children.Add(bottom);
            border.Child = grid;
            TabSystem.Children.Add(border);
            _tiles[id] = (value, detail, sl, bar);
        }
    }

    private void OnSample(SystemSample s)
    {
        if (CSys.Visibility == Visibility.Visible && !_expanded) { CSys.Text = Lang.F($"CPU {s.Cpu:0}%  ·  RAM {s.Ram:0}%"); FitCompact(); }
        if (!_expanded || _tab != "system") return;
        var mon = Hub.Monitor;
        _tiles["cpu"].Value.Text = $"{s.Cpu:0}%"; _tiles["cpu"].Spark!.Update(mon.CpuHistory);
        _tiles["ram"].Value.Text = $"{s.Ram:0}%"; _tiles["ram"].Detail.Text = $"{s.RamUsedGb:0.0}/{s.RamTotalGb:0} GB"; _tiles["ram"].Spark!.Update(mon.RamHistory);
        _tiles["gpu"].Value.Text = s.Gpu is { } g ? $"{g:0}%" : "n/a";
        _tiles["gpu"].Detail.Text = s.GpuTemp is { } t ? $"{t:0}°C" : "";
        _tiles["gpu"].Spark!.Update(mon.GpuHistory);
        _tiles["net"].Value.Text = Fmt.Rate(s.NetDown).Replace("/s", "");
        _tiles["net"].Detail.Text = "↑ " + Fmt.Rate(s.NetUp);
        _tiles["net"].Spark!.Update(mon.NetHistory, 0);
        _tiles["disk"].Value.Text = $"{s.DiskActive:0}%"; _tiles["disk"].Detail.Text = Fmt.Rate(s.DiskBytes); _tiles["disk"].Bar!.Value = s.DiskActive;
        _tiles["up"].Value.Text = Fmt.Uptime(s.Uptime);
        _tiles["up"].Detail.Text = s.Battery is { } b ? Lang.F($"Battery {b}%{(s.OnAc ? Lang.T(" · charging") : "")}") : Lang.T("On mains power");
        _tiles["up"].Bar!.Value = s.Battery ?? 100;
    }

    // ----- focus -----
    private void BuildFocusModes()
    {
        FModes.Children.Clear();
        foreach (var (mode, label) in new[] { (TimerMode.Focus, Lang.T("Focus")), (TimerMode.Countdown, Lang.T("Countdown")), (TimerMode.Stopwatch, Lang.T("Stopwatch")) })
        {
            var rb = new RadioButton { Content = label, GroupName = "IslandFocus" + GetHashCode(), Tag = mode, Padding = new Thickness(10, 5, 10, 5), FontSize = 12 };
            rb.SetResourceReference(StyleProperty, "Segment");
            rb.Checked += (_, _) => { if (!_loadingUi) Hub.Timers.SetMode((TimerMode)rb.Tag); };
            FModes.Children.Add(rb);
        }
        FSounds.Children.Clear();
        foreach (var kind in Ambience.Kinds.Prepend("Off"))
        {
            var rb = new RadioButton { Content = Lang.T(kind == "Off" ? "Quiet" : kind), GroupName = "IslandSound" + GetHashCode(), Tag = kind, Padding = new Thickness(9, 4, 9, 4), FontSize = 12 };
            rb.SetResourceReference(StyleProperty, "Segment");
            rb.Click += (_, _) => PickSound(kind);      // a click on the chosen one plays it again
            rb.Checked += (_, _) => { if (!_loadingUi && S.FocusSound != kind) PickSound(kind); };   // the arrow keys
            FSounds.Children.Add(rb);
        }
    }

    private static void PickSound(string kind)
    {
        if (S.FocusSound != kind) { S.FocusSound = kind; Hub.Store.Save(); }
        Hub.FocusSound.Preview(kind);
    }

    private void UpdateFocus()
    {
        var t = Hub.Timers;
        FTime.Text = t.Display;
        FMode.Text = t.ModeLabel;
        FMode.ToolTip = t.Mode == TimerMode.Countdown ? t.Label : null;
        FRing.Value = t.Mode == TimerMode.Stopwatch ? (t.Elapsed.TotalSeconds % 60) / 60.0 : 1 - t.Progress;
        FStart.Content = t.Running ? Lang.T("Pause") : t.IsActive ? Lang.T("Resume") : Lang.T("Start");
        var week = FocusBars.Count(Hub.Store.Data.Sessions, DateTime.Today);
        FWeek.Show(week, DateTime.Today);
        FWeek.Visibility = week.Any(m => m > 0) ? Visibility.Visible : Visibility.Collapsed;     // nothing to show yet: no empty bars
        FStats.Text = FocusWords(t.CompletedToday, week);
        _loadingUi = true;
        FLap.IsChecked = S.OneLap;
        var shown = t.Mode == TimerMode.Break ? TimerMode.Focus : t.Mode;
        foreach (var rb in FModes.Children.OfType<RadioButton>()) rb.IsChecked = (TimerMode)rb.Tag == shown;
        foreach (var rb in FSounds.Children.OfType<RadioButton>()) rb.IsChecked = (string)rb.Tag == S.FocusSound;
        _loadingUi = false;
    }

    internal static string FocusWords(int blocks, int[] week)
    {
        var all = week.Sum();
        var today = blocks == 0 ? Lang.T("No focus blocks completed today yet") : (blocks == 1 ? Lang.F($"{blocks} focus block · {Fmt.Length(week[^1])} today") : Lang.F($"{blocks} focus blocks · {Fmt.Length(week[^1])} today"));
        return all == week[^1] ? today : Lang.F($"{today}\n{Fmt.Length(all)} in seven days");
    }

    private void OnLapSwitch(object s, RoutedEventArgs e)
    {
        if (_loadingUi) return;
        S.OneLap = FLap.IsChecked == true;
        Hub.Store.Save();
        Hub.Island.Lap.Apply();
    }

    private void OnLapPreview(object s, RoutedEventArgs e) => Hub.Island.Demo("lap");
    private void OnFocusToggle(object s, RoutedEventArgs e) => Hub.Timers.Toggle();
    private void OnFocusReset(object s, RoutedEventArgs e) => Hub.Timers.Reset();
    private void OnFocusLess(object s, RoutedEventArgs e) => Adjust(-5);
    private void OnFocusMore(object s, RoutedEventArgs e) => Adjust(5);
    private static void Adjust(int delta) => Hub.Timers.Adjust(delta);

    // ----- notes -----
    private void OnNotesMouseDown(object sender, MouseButtonEventArgs e) => SetInteractive(true);

    private void OnNotesChanged(object sender, TextChangedEventArgs e)
    {
        NotesHint.Visibility = NotesBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_loadingUi) return;
        Hub.Store.Data.Notes[UserData.IslandNoteKey] = NotesBox.Text;
        Hub.Store.SaveData();
    }

    // ----- header buttons -----
    private void OnPin(object s, RoutedEventArgs e)
    {
        SetPinned(!_pinned);
        if (_pinned) _collapseTimer.Stop();
    }

    private void SetPinned(bool on)
    {
        _pinned = on;
        PinButton.SetResourceReference(ForegroundProperty, on ? "T.Accent" : "T.Text");
    }

    private void OnSettings(object s, RoutedEventArgs e) { Collapse(); App.Current.ShowMain("island"); }
    private void OnCollapseClick(object s, RoutedEventArgs e) => Collapse();
}
