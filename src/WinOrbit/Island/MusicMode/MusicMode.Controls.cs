using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using static WinOrbit.Island.MusicParts;

namespace WinOrbit.Island;

// The buttons, the keys, the hints, the sleep timer and the choice of player.
public sealed partial class MusicMode
{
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
        var now = LineNow(_lines, _m.Position.TotalSeconds, Shift);
        Seek(_lines[Math.Clamp(now + by, 0, _lines.Count - 1)].At + Shift);
    }

    /// <summary>The line being sung. A jump to a line can land a hair before it, so that counts as the line too.</summary>
    internal static int LineNow(IReadOnlyList<SungLine> lines, double position, double shift) => LyricTiming.LineAt(lines, position - shift + 0.05);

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
        foreach (var name in hidden) Choice(Lang.F($"Show {(name == "Media Player" ? Lang.T("Media Player") : name)} again"), name, false);
        void Choice(string text, string name, bool hide)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => Hub.Media.Hide(name, hide);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
