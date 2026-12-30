using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Island;

public partial class IslandWindow
{
    // ------------------------------------------------------------------ pointer: click, drag, wheel
    internal enum PressTarget { Nothing, Card, Island }
    private int _pressedCard;

    /// <summary>
    /// What a press acts on once it turns into a drag or a click. It belongs to the card that was showing when it began
    /// (0: none), so it never reaches a card that replaced it. Only a plain capsule can still be dragged under a new card.
    /// </summary>
    internal static PressTarget PressOn(int pressed, int showing, bool drag, bool cardActs) =>
        pressed == showing ? (showing != 0 && cardActs ? PressTarget.Card : PressTarget.Island)
        : drag && pressed == 0 ? PressTarget.Island : PressTarget.Nothing;

    private void OnPillDown(object sender, MouseButtonEventArgs e)
    {
        if (_expanded) return;
        _pressedCard = CardShowing;
        Hold();
        Pill.CaptureMouse();
    }

    private void OnPillMove(object sender, MouseEventArgs e)
    {
        if (!_pressed) return;
        // A release that never reached the island (it went to another window) must not leave a drag armed.
        // (OnPillUp calls this too, with the button already released: that is the normal end, not a lost one.)
        if (e is not MouseButtonEventArgs && e.LeftButton != MouseButtonState.Pressed)
        {
            _pressed = false;
            if (_dragging) LetGo(); else GoOn();
            Mouse.Capture(null);
            return;
        }
        Native.GetCursorPos(out var p);
        double dx = p.X - _pressPoint.X, dy = p.Y - _pressPoint.Y;
        if (!_dragging && Math.Abs(dx) + Math.Abs(dy) < 7) return;
        if (!_dragging)
        {
            var files = _cardFiles?.Where(File.Exists).ToArray() ?? [];
            var target = PressOn(_pressedCard, CardShowing, true, files.Length > 0);
            if (target != PressTarget.Island)
            {
                // Dragging a file card carries the file, not the island.
                _pressed = false;
                GoOn();
                Pill.ReleaseMouseCapture();
                if (target == PressTarget.Card) DragCardFiles(files);
                return;
            }
        }
        PickUp();
    }

    /// <summary>The screen edge the pointer is pressed right up against (within <paramref name="reach"/> px), or null.</summary>
    internal static string? EdgeNear(Point p, Native.RECT b, double reach)
    {
        var d = new (string Edge, double Distance)[]
        {
            ("Top", p.Y - b.Top), ("Bottom", b.Bottom - p.Y), ("Left", p.X - b.Left), ("Right", b.Right - p.X),
        }.OrderBy(e => e.Distance).First();
        return d.Distance <= reach ? d.Edge : null;
    }

    /// <summary>How far the pointer is from one edge of the screen.</summary>
    internal static double EdgeDistance(Point p, Native.RECT b, string edge) => edge switch
    {
        "Bottom" => b.Bottom - p.Y,
        "Left" => p.X - b.Left,
        "Right" => b.Right - p.X,
        _ => p.Y - b.Top,
    };

    private void OnPillUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        var carried = _dragging;
        if (carried) LetGo(); else GoOn();
        Mouse.Capture(null);
        if (carried) return;
        var click = _cardClick;
        var target = PressOn(_pressedCard, CardShowing, false, click is not null);
        if (target == PressTarget.Card) { EndCard(); click!(); }
        else if (target == PressTarget.Island) Expand(false);
    }

    private void OnWheel(object sender, MouseWheelEventArgs e) { if (OnUpDownScroll(e.Delta)) e.Handled = true; }

    private readonly WheelGuard _wheelGuard = new();

    /// <summary>The volume after a turn of the wheel: a notch is two hundredths, and a touchpad's small steps their share of that.</summary>
    internal static double VolumeAfter(double volume, int delta) => Math.Clamp(volume + delta / 120.0 * 0.02, 0, 1);

    /// <summary>The middle button on the closed capsule plays or pauses.</summary>
    private void OnMiddle(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || _expanded || !Hub.Media.HasTrack) return;
        e.Handled = true;
        Peek(Hub.Media.IsPlaying ? Glyph.Pause : Glyph.Play, Hub.Media.IsPlaying ? Lang.T("Paused") : Lang.T("Playing"), 1.2);
        Hub.Media.PlayPause();
    }

    /// <summary>The wheel over the collapsed capsule changes the volume (see <see cref="WheelAim"/>). Returns true when it was used.</summary>
    private bool OnUpDownScroll(int delta)
    {
        if (_expanded || delta == 0 || _wheelGuard.Stray(Environment.TickCount64)) return false;
        if (Aim() is var aim && aim != WheelAim.Volume)
        {
            Dispatcher.BeginInvoke(() => { if (aim == WheelAim.App) TurnApp(delta); else TurnLight(delta); });   // the wheel itself must not wait for it
            return true;
        }
        var v = Audio.GetVolume();
        if (v is null) return false;
        var nv = VolumeAfter(v.Value, delta);
        Audio.SetVolume(nv);
        if (!S.VolumeHud) Peek(nv <= 0.001 ? Glyph.Mute : Glyph.Volume, Lang.F($"Volume {nv * 100:0}%"), 1.4);   // otherwise the HUD shows it
        return true;
    }

    private void ShowMenu()
    {
        var menu = new ContextMenu();
        void Add(string header, Action action, bool? check = null)
        {
            var item = new MenuItem { Header = header, IsChecked = check == true };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(Lang.T("Open WinOrbit"), () => App.Current.ShowMain("island"));
        Add(Lang.T("Choose tabs…"), EditTabs);
        if (ActiveTabs().Contains("controls")) Add(Lang.T("Edit the Control Centre…"), EditControls);
        menu.Items.Add(new Separator());
        Add(Lang.T("Expand on hover"), () => { S.ExpandOnHover = !S.ExpandOnHover; Hub.Store.Save(); }, S.ExpandOnHover);
        Add(Lang.T("Auto-hide"), () => { S.AutoHide = !S.AutoHide; Hub.Store.Save(); Hub.Island.Apply(); }, S.AutoHide);
        Add(Lang.T("Make way for windows"), () => { S.MakeWay = !S.MakeWay; Hub.Store.Save(); Hub.Island.Apply(); }, S.MakeWay);
        Add(Lang.T("Centre the island"), Centre);
        Add(Lang.T("Keep centred"), () => { S.KeepCentred = !S.KeepCentred; if (S.KeepCentred) Centre(); Hub.Store.Save(); }, S.KeepCentred);
        Add(Lang.T("Reset to top centre"), () => { S.MoveTo("Top"); S.OffsetY = 10; Hub.Store.Save(); Hub.Island.Apply(); });
        var edges = new MenuItem { Header = Lang.T("Screen edge") };
        foreach (var edge in Edges)
        {
            var item = new MenuItem { Header = Lang.T(edge), IsChecked = Edge == edge };
            item.Click += (_, _) => { S.MoveTo(edge); Hub.Store.Save(); Hub.Island.Apply(); };
            edges.Items.Add(item);
        }
        menu.Items.Add(edges);
        menu.Items.Add(new Separator());
        foreach (var item in Hub.Island.RestMenus(() => { S.Enabled = false; Hub.Store.Save(); Hub.Island.Apply(); })) menu.Items.Add(item);
        menu.PlacementTarget = Pill;
        menu.Placement = Edge switch
        {
            "Bottom" => System.Windows.Controls.Primitives.PlacementMode.Top,
            "Left" => System.Windows.Controls.Primitives.PlacementMode.Right,
            "Right" => System.Windows.Controls.Primitives.PlacementMode.Left,
            _ => System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };
        _menuOpen = true;
        menu.Closed += (_, _) => { _menuOpen = false; _leftAt = DateTime.UtcNow; };
        menu.IsOpen = true;
    }

    private bool _menuOpen;   // the island waits beside its own menu

    // ------------------------------------------------------------------ auto-hide
    private void PollAutoHide()
    {
        if (!(S.AutoHide || _inTheWay) || _expanded || _menuOpen || !IsVisible || CPeek.Visibility == Visibility.Visible || SatelliteShowing && _alertInBubble || _card || CHud.Visibility == Visibility.Visible) return;
        if (!Native.GetCursorPos(out var p) || !Native.GetWindowRect(_hwnd, out var r)) return;
        var mon = Monitors.Find(Device);
        int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
        var band = 190 * mon.Scale;
        var touch = 3 * mon.Scale;
        // The pointer pushed into the island's edge of the screen, near where it sits.
        var nearEdge = Edge switch
        {
            "Bottom" => p.Y >= r.Bottom - touch && p.Y <= mon.Bounds.Bottom && Math.Abs(p.X - cx) < band,
            "Left" => p.X <= r.Left + touch && p.X >= mon.Bounds.Left && Math.Abs(p.Y - cy) < band,
            "Right" => p.X >= r.Right - touch && p.X <= mon.Bounds.Right && Math.Abs(p.Y - cy) < band,
            _ => p.Y <= r.Top + touch && p.Y >= mon.Bounds.Top && Math.Abs(p.X - cx) < band,
        };
        if (_autoHidden && nearEdge) SetAutoHidden(false);
        else if (!_autoHidden && !Pill.IsMouseOver && !Satellite.IsMouseOver && !_pressed && (DateTime.UtcNow - _leftAt).TotalSeconds > 1.6) SetAutoHidden(true);
    }

    private bool _inTheWay;

    /// <summary>"Make way for windows": tucked away while a window covers the capsule's place, back as soon as it is free.</summary>
    private void LookForWindows()
    {
        var was = _inTheWay;
        if (!S.MakeWay || S.AutoHide || !IsVisible) _inTheWay = false;
        else if (!_expanded && !_dragging)
        {
            var mon = Monitors.Find(Device);
            var size = Math.Clamp(S.Scale, 0.8, 1.4) * mon.Scale;
            _inTheWay = WindowsInTheWay.Over(SpotOf(Edge, Offset(), S.Shape == "Notch", mon.Bounds, mon.Work, mon.Scale, (int)(Pill.ActualWidth * size), (int)(Pill.ActualHeight * size)));
        }
        if (_inTheWay != was) ArmAutoHide();
    }

    private void ArmAutoHide()
    {
        var on = S.AutoHide || _inTheWay;
        if (on && IsVisible && Hub.Power.IsScreenShowing) _hoverPoll.Start(); else _hoverPoll.Stop();   // nobody can call it out of a dark screen
        if (!on) SetAutoHidden(false);
    }

    /// <summary>Past its edge by its whole depth, which on the left and right is the capsule's width.</summary>
    private void Tuck(double width) => ShiftOut((SideEdge ? width : CollapsedHeight) + Offset().Y + 8, false);

    private void SetAutoHidden(bool hidden)
    {
        if (_autoHidden == hidden) return;
        _autoHidden = hidden;
        if (!hidden) _leftAt = DateTime.UtcNow;
        if (hidden) Tuck(Pill.ActualWidth);
        else ShiftOut(0, true);   // drops back in with a little bounce
        Pill.IsHitTestVisible = !hidden;
        UpdateGlanceLife();   // with the sky
        UpdateEqualizerDrive();
        UpdateCallDrive();
        UpdateLyric();
        UpdateMonitorSubscription();
        UpdateClocks();
    }

    /// <summary>The capsule's running times rest while nobody can see them, and are right again the moment somebody can.</summary>
    private void UpdateClocks()
    {
        UpdateRecDrive();
        UpdateAppClock(ShownActivity());
        if (_recTimer?.IsEnabled == true) TickRec();
        if (_appClock?.IsEnabled == true) TickAppClock();
    }
}
