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
    private readonly Dictionary<string, QuickSwitch> _quick = new();

    /// <summary>The Control Centre assembles itself from the top left to the bottom right, a beat apart.</summary>
    private void IntroQuick()
    {
        if (_editingControls) return;
        var i = 0;
        foreach (var p in _layout.OrderBy(p => p.Row).ThenBy(p => p.Column)) _boxes[p.Id].Intro(i++);
    }

    private PillSlider? _volPill, _brightPill;
    private Press? _nowPlaying;      // the song as a block
    private QuickSwitch? _songSwitch;   // the song as a dot or a pill
    private (double, double) _builtSize;
    private bool _quickHooked;
    private bool? _builtLabels;
    private List<Placed> _layout = [];
    private readonly Dictionary<string, ControlBox> _boxes = new();

    /// <summary>
    /// The Control Centre on one pane, as laid out by the user (<see cref="ControlLayout"/>), on one grid that stretches
    /// with the island's open size (Settings › Island layout).
    /// </summary>
    private void BuildShortcuts()
    {
        QShortcuts.Children.Clear();
        QShortcuts.ColumnDefinitions.Clear();
        _quick.Clear();
        _boxes.Clear();
        _before = null;
        (_volPill, _brightPill, _nowPlaying, _songSwitch) = (null, null, null, null);
        _builtSize = (ExpandedWidth, ControlsHeight);
        _builtLabels = S.ControlLabels;
        _layout = ControlLayout.Read(S.ControlLayout, S.ControlTiles);
        for (var c = 0; c < ControlLayout.Columns * 2 - 1; c++)
            QShortcuts.ColumnDefinitions.Add(new ColumnDefinition { Width = c % 2 == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(ControlGrid.Gap) });
        SetControlRows();
        if (_editingControls) AddFreeUnits();
        foreach (var p in _layout) AddBox(p);
        UpdateEditBar();
        RetintQuick();
        if (_quickHooked) return;
        _quickHooked = true;
        QuickControls.RadiosChanged += OnRadios;
        Hub.Timers.Changed += OnFocusTile;
        HookControlEdit();
    }

    private ControlBox AddBox(Placed p)
    {
        var box = _boxes[p.Id] = new ControlBox(p.Id);
        Fill(box, p.Size);
        box.Put(p);
        if (_editingControls) Cover(box);
        QShortcuts.Children.Add(box);
        return box;
    }

    private void Fill(ControlBox box, ControlSize size) => box.Fill(box.Id switch
    {
        "media" => size == ControlSize.Large ? SongBlock() : SongSwitch(size),
        "brightness" => BrightnessPill(size),
        "volume" => VolumePill(size),
        _ => Switch(box.Id, size),
    });

    /// <summary>Everything in the Control Centre shows what is true now.</summary>
    private void RefreshControls() { LoadVolume(); LoadBrightness(); RefreshQuick(); UpdateNowPlaying(); UpdateCaptureTile(); }

    private Grid SongBlock()
    {
        _songSwitch = null;
        _nowPlaying = new Press();
        var song = new Grid { Children = { ControlGrid.Cell(), _nowPlaying } };
        song.SizeChanged += (_, e) =>
        {
            var corners = new CornerRadius(ControlGrid.Radius(Math.Min(e.NewSize.Width, e.NewSize.Height), 2));
            foreach (var b in song.Children.OfType<Border>()) b.CornerRadius = corners;
        };
        System.Windows.Automation.AutomationProperties.SetName(_nowPlaying, Lang.T("Media"));
        _nowPlaying.Pressed += () => ShowTab("media");
        return song;
    }

    /// <summary>The song as a dot or a pill: its cover plays and pauses; a right-click opens the player.</summary>
    private QuickSwitch SongSwitch(ControlSize size)
    {
        _nowPlaying = null;
        var song = _songSwitch = new QuickSwitch(Glyph.Music, Lang.T("Media"), size, S.ControlLabels) { Cuts = true };
        song.Toggled += () => { if (Hub.Media.HasTrack) { Hub.Media.PlayPause(); Poke(); } else ShowTab("media"); };
        song.Secondary += () => ShowTab("media");
        return song;
    }

    private PillSlider BrightnessPill(ControlSize size)
    {
        var pill = _brightPill = new PillSlider(Glyph.Brightness, Lang.T("Brightness"), size == ControlSize.Tall, S.ControlLabels, size == ControlSize.Small ? null : QuickSwitch.Icon(Glyph.Brightness, 19));
        pill.ValueChanged += v => { QBrightness.Value = v; Poke(); };
        return pill;
    }

    private PillSlider VolumePill(ControlSize size)
    {
        QuickSwitch? mixer = null;
        _quick.Remove("mixer");
        if (S.ControlLabels && size is ControlSize.Medium or ControlSize.Large)
        {
            mixer = _quick["mixer"] = new QuickSwitch(LineIcons.Sliders, Lang.T("Volume by app")) { ToolTip = Lang.T("Volume by app") };
            mixer.Toggled += () => { ShowMixer(true); Poke(); };
        }
        var pill = _volPill = new PillSlider(Glyph.Volume, Lang.T("Volume"), size == ControlSize.Tall, S.ControlLabels, mixer) { Hint = Lang.T("Tap to mute · right-click for volume by app") };
        pill.ValueChanged += v => { QVolume.Value = v; Poke(); };
        pill.Tapped += () => { OnMute(this, new RoutedEventArgs()); Poke(); };
        pill.Secondary += () => { ShowMixer(true); Poke(); };
        return pill;
    }

    private QuickSwitch Switch(string id, ControlSize size)
    {
        var (_, glyph, label) = ControlLayout.Of(id);
        var t = _quick[id] = new QuickSwitch(glyph, label, size, S.ControlLabels) { Status = "…", TellsState = id is "focus" or "timer" or "power" };
        var (toggle, secondary) = Work(id);
        t.Toggled += toggle;
        t.Secondary += () => { secondary(); if (id is not ("focus" or "timer")) Collapse(); };
        if (Does(id) is { } about) SetTile(id, false, about);
        return t;
    }

    /// <summary>What the ones say that do something once, so they never light up.</summary>
    private static string? Does(string id) => id switch
    {
        "photo" => Lang.T("Pick an area"), "lock" => Lang.T("This PC"), "screenoff" => Lang.T("Until you move"),
        "music" or "skylight" or "dashboard" => Lang.T("Full screen"), _ => null,
    };

    /// <summary>What a click and a right-click on a switch do.</summary>
    private (Action Toggle, Action Secondary) Work(string id)
    {
        return id switch
        {
            "wifi" => (() => ToggleRadio("wifi", RadioKind.WiFi), Open("ms-settings:network-wifi")),
            "bt" => (() => ToggleRadio("bt", RadioKind.Bluetooth), Open("ms-settings:bluetooth")),
            // Windows offers apps no way to switch these; they show what they can and open the right place.
            "airplane" => (() => { OpenUri("ms-settings:network-airplanemode"); Collapse(); }, Open("ms-settings:network-airplanemode")),
            "dnd" => (() => { OpenUri("ms-actioncenter:"); Collapse(); }, Open("ms-settings:notifications")),
            "saver" => (() => { OpenUri("ms-settings:batterysaver"); Collapse(); }, Open("ms-settings:batterysaver")),
            "night" => (() =>
            {
                var on = !_quick["night"].IsOn;
                if (QuickControls.SetNightLight(on)) SetTile("night", on, on ? Lang.T("On") : Lang.T("Off"));
                else OpenUri("ms-settings:nightlight");
            }, Open("ms-settings:nightlight")),
            "dark" => (() =>
            {
                var dark = !QuickControls.WindowsDark;
                if (QuickControls.SetWindowsDark(dark)) SetTile("dark", dark, dark ? Lang.T("Dark") : Lang.T("Light"));
                else { OpenUri("ms-settings:colors"); Collapse(); }
            }, Open("ms-settings:colors")),
            "power" => (() =>
            {
                // Balanced → Performance → Efficiency → Balanced
                var i = QuickControls.PowerModeIndex() ?? 1;
                var next = i == 1 ? 2 : i == 2 ? 0 : 1;
                if (QuickControls.SetPowerMode(next)) RefreshQuick(); else OpenUri("ms-settings:powersleep");
            }, Open("ms-settings:powersleep")),
            "mic" => (() =>
            {
                if (Audio.GetMicMute() is null) { OpenUri("ms-settings:sound"); return; }
                Hub.Island.ToggleMic(shown: true);
                RefreshQuick();
            }, () => { if (AudioDevices.List(microphones: true).Count > 1) ShowMixer(true); else OpenUri("ms-settings:sound"); }),
            "awake" => (() =>
            {
                if (!QuickControls.SetKeepAwake(!QuickControls.KeepAwake)) Say(Glyph.Warning, Lang.T("Windows could not change Keep awake"), 4);
                RefreshQuick();
            }, Open("ms-settings:powersleep")),
            "focus" => (() =>
            {
                var t = Hub.Timers;
                if (t.Running && t.Mode == TimerMode.Focus) t.Stop();
                else { t.SetMode(TimerMode.Focus); t.Start(); }
                RefreshQuick();
            }, () => ShowTab("focus")),
            "widgets" => (() =>
            {
                Hub.Settings.Layout.WidgetsVisible = !Hub.Settings.Layout.WidgetsVisible;
                Hub.Store.Save();
                Hub.Widgets.Apply();
                RefreshQuick();
            }, () => App.Current.ShowMain("widgets")),
            "timer" => (() =>
            {
                // One that is set stops or goes on here; without one the tab opens to set it.
                var t = Hub.Timers;
                if (t.IsActive && t.Mode == TimerMode.Countdown) { t.Toggle(); return; }
                if (!t.IsActive) t.SetMode(TimerMode.Countdown);
                ShowTab("focus");
            }, () => { if (!Hub.Timers.IsActive) Hub.Timers.SetMode(TimerMode.Countdown); ShowTab("focus"); }),
            "photo" => Once(CaptureTile),
            "lock" => Once(() => Interop.Native.LockWorkStation()),
            "screenoff" => Once(PowerMoves.ScreenOff),
            "music" => Once(() => MusicMode.Open()),
            "skylight" => Once(() => Skylight.Skylight.Open()),
            "dashboard" => Once(Day.Dashboard.Open),
            _ => (ChooseProfile, () => App.Current.ShowMain("profiles")),
        };

        static Action Open(string uri) => () => OpenUri(uri);
        (Action, Action) Once(Action run) => (() => { Collapse(); run(); }, run);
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
            var (fill, icon) = ControlTint.Look(id, white, colourful, accent);
            t.Dress(fill, icon);
        }
        var dark = Hub.Theme.IsDark || GlassSurface.Material(S.Material) == "Black";   // black glass is dark in light mode too
        Slider(_volPill, "sound");
        Slider(_brightPill, "brightness");

        void Slider(PillSlider? slider, string subject)
        {
            var key = SubjectColours.ControlKey(Hub.Settings.General, subject);
            slider?.Dress(key, white && key == "T.Accent" ? ControlTint.Level(colourful, dark) : null);
        }
    }

    /// <summary>The Control Centre's music block: artwork, title and artist, and the three buttons; or a quiet "Not playing".</summary>
    private void UpdateNowPlaying()
    {
        var m = Hub.Media;
        if (_songSwitch is { } small)
        {
            small.Label = m.HasTrack ? m.DisplayTitle : Lang.T("Media");
            small.Status = !m.HasTrack ? Lang.T("Not playing") : m.Artist.Length > 0 ? m.Artist : m.Source;
            small.Glyph = !m.HasTrack ? Glyph.Music : m.IsPlaying ? Glyph.Pause : Glyph.Play;
            small.Show(m.HasTrack ? m.Art : null);
        }
        if (_nowPlaying is null) return;
        _nowPlaying.Background = S.AlbumTint && m.HasTrack && _artPalette is { } song ? WashBrush(song) : Brushes.Transparent;
        if (!m.HasTrack)
        {
            var idle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            idle.Children.Add(new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Child = Ui.Icon(Glyph.Music, 17, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }) }
                .With(b => b.SetResourceReference(Border.BackgroundProperty, "T.Input")));
            _nowPlaying.Child = idle;
            if (!S.ControlLabels) return;
            idle.Children.Add(Ui.Text(Lang.T("Not playing"), "Text.Body", 12.5, FontWeights.SemiBold).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); }));
            idle.Children.Add(Ui.Text(Lang.T("Music you play shows here"), "Text.Caption", 10.5).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; t.SetResourceReference(TextBlock.ForegroundProperty, "T.CellText2"); }));
            return;
        }
        // Artwork on top, then the title and artist across the whole block, then the buttons.
        var g = Ui.Grid("*", "auto,*,auto");
        g.Margin = new Thickness(14, 14, 14, 8);
        var head = Ui.Grid("auto,*", "auto");
        var artSize = Math.Clamp(ExpandedHeight * 0.15, 38, 72);
        var art = new Border { Width = artSize, Height = artSize, CornerRadius = new CornerRadius(artSize * 0.24) };
        if (m.Art is { } img) art.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }.With(b => RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality));
        else { art.SetResourceReference(Border.BackgroundProperty, "T.Input"); art.Child = Ui.Icon(Glyph.Music, artSize * 0.4, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }); }
        head.Children.Add(art);
        var playing = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right };
        if (m.IsPlaying) playing.Children.Add(new Equalizer().With(e => { e.Margin = new Thickness(0, 2, 0, 0); e.Look = S.SoundLook; e.Live = S.AudioReactive; e.Tint(_soundTints.First, _soundTints.Second); e.Set(true); }));
        head.Children.Add(playing.At(0, 1));
        g.Children.Add(head);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
        words.Children.Add(Ui.Text(m.DisplayTitle, "Text.Body", 12.5, FontWeights.SemiBold).With(t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
        words.Children.Add(Ui.Text(m.Artist.Length > 0 ? m.Artist : m.Source, "Text.Caption", 11).With(t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.SetResourceReference(TextBlock.ForegroundProperty, "T.CellText2"); }));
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
        RefreshQuick();
        if (result is null) Say(Glyph.Warning, Lang.T("Windows didn't allow that change"), 1.6);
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
        // Before the radios are asked for, so it is right as soon as the tab opens.
        SetTile("profile", false, Hub.Profiles.Find(Hub.Profiles.ActiveId)?.Name ?? Lang.T("Choose"));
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

    /// <summary>On the Control Centre the same button edits it; what else there is to set is in the island's menu.</summary>
    private void OnSettings(object s, RoutedEventArgs e)
    {
        if (_tab == "controls") { EditControls(); return; }
        Collapse();
        App.Current.ShowMain("island");
    }
    private void OnCollapseClick(object s, RoutedEventArgs e) => Collapse();
}
