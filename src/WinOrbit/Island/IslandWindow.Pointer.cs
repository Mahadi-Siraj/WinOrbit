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
        StopSettling();   // caught while springing back from a pull: carry on from where it is
        _pressed = true;
        _dragging = false;
        _pressedCard = CardShowing;
        Native.GetCursorPos(out var p);
        _pressPoint = new Point(p.X, p.Y);
        (_pressOffsetX, _pressOffsetY) = Offset();
        _edgeAtPress = Edge;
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
            if (_dragging) { _dragging = false; SettleAway(); Hub.Store.Save(); }
            Pill.ReleaseMouseCapture();
            return;
        }
        Native.GetCursorPos(out var p);
        double dx = p.X - _pressPoint.X, dy = p.Y - _pressPoint.Y;
        if (!_dragging && Math.Abs(dx) + Math.Abs(dy) < 7) return;
        if (!_dragging)
        {
            var file = _cardFile is { } f && File.Exists(f) ? f : null;
            var target = PressOn(_pressedCard, CardShowing, true, file is not null);
            if (target != PressTarget.Island)
            {
                // Dragging a file card carries the file, not the island.
                _pressed = false;
                Pill.ReleaseMouseCapture();
                if (target == PressTarget.Card) DragCardFile(file!);
                return;
            }
        }
        _dragging = true;
        (_carry ??= new FrameLoop(_ => Carry())).Run(true);
    }

    private FrameLoop? _carry;

    /// <summary>
    /// Takes the island to the pointer, once for every frame the screen shows. Windows holds the program up for as long as
    /// a frame whenever this window moves, and a mouse reports hundreds of times a second: moved on every report, the
    /// island fell further and further behind the hand.
    /// </summary>
    private void Carry()
    {
        if (!_dragging || _closing) { _carry?.Run(false); return; }
        if (!Native.GetCursorPos(out var p)) return;
        double dx = p.X - _pressPoint.X, dy = p.Y - _pressPoint.Y;
        var mon = Monitors.Find(Device);
        var scale = mon.Scale;

        // Carried right up to a different edge of the screen: the island moves to that edge and the drag carries on.
        // It has to leave its own edge first, so a corner doesn't flip it back and forth between two edges.
        if (EdgeNear(new Point(p.X, p.Y), mon.Bounds, 70 * scale) is { } edge && edge != Edge && EdgeDistance(new Point(p.X, p.Y), mon.Bounds, Edge) > 110 * scale)
        {
            S.Edge = edge;
            var along = edge is "Left" or "Right" ? p.Y - (mon.Bounds.Top + mon.Bounds.Height / 2.0) : p.X - (mon.Bounds.Left + mon.Bounds.Width / 2.0);
            SetOffset(S.KeepCentred ? 0 : Math.Round(along / scale), 10);
            _pressPoint = new Point(p.X, p.Y);
            (_pressOffsetX, _pressOffsetY) = Offset();
            Radius = CollapsedRadius;
            ApplyShape();
            Place();
            Droplet(0.6);
            return;
        }

        // Along the edge and away from it, whichever edge that is.
        var (dAlong, dAway) = Edge switch
        {
            "Bottom" => (dx, -dy),
            "Left" => (dy, dx),
            "Right" => (dy, -dx),
            _ => (dx, dy),
        };
        var x = S.KeepCentred ? 0 : Math.Round(_pressOffsetX + dAlong / scale);
        // Magnetic centre: within 18 px of the middle it clicks to exactly centred, with a small tap of the glass
        // as it catches so you feel it lock.
        if (S.SnapToCentre && Math.Abs(x) <= 18) x = 0;
        var (wasX, _) = Offset();
        if (x == 0 && wasX != 0 && !S.KeepCentred) Droplet(0.3);
        // Away from the edge it moves freely from 0 to 120 px and stretches past either end with rubber-band
        // resistance (into the edge, or too far out); it springs back when let go.
        var away = S.Shape == "Notch" ? Math.Clamp(_pressOffsetY + dAway / scale, 0, 120) : Physics.Resist(_pressOffsetY + dAway / scale, 0, MaxAway, PullBand);
        if (Offset() == (x, away)) return;   // the hand is still
        SetOffset(x, away);
        Place();
    }

    private const double MaxAway = 120, PullBand = 14;

    private static readonly DependencyProperty SettleAwayProperty = DependencyProperty.Register("SettleAway", typeof(double), typeof(IslandWindow),
        new PropertyMetadata(0.0, (d, e) => ((IslandWindow)d).OnSettleAway((double)e.NewValue)));
    private bool _settling, _glassPressed;

    /// <summary>
    /// Let go after pulling past either end: the stored distance becomes the nearest allowed one at once (that is
    /// what gets saved), and the window springs there from where it was released, overshooting a touch.
    /// </summary>
    private void SettleAway()
    {
        var (x, y) = Offset();
        var home = Math.Clamp(Math.Round(y), 0, MaxAway);
        SetOffset(x, home);
        if (Math.Abs(y - home) < 0.5) { Place(); return; }
        _settling = true;
        SetValue(SettleAwayProperty, y);
        OnSettleAway(y);
        Springs.To(this, SettleAwayProperty, home, 0.38, Feel.TapDamping + 0.1, () => { if (_settling) { _settling = false; SetOffset(Offset().X, home); Place(); } });
    }

    private void OnSettleAway(double away)
    {
        if (!_settling) return;
        SetOffset(Offset().X, away);
        Place();
    }

    private void StopSettling()
    {
        if (!_settling) return;
        _settling = false;
        Springs.Stop(this, SettleAwayProperty);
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

    /// <summary>Put the island back in the exact horizontal centre (keeps its height from the top).</summary>
    public void Centre()
    {
        var (_, y) = Offset();
        SetOffset(0, y);
        Hub.Store.Save();
        Place();
        Peek(Glyph.Check, "Centred", 1.2);
    }

    private void OnPillUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pressed) return;
        if (_dragging) Carry();
        _carry?.Run(false);
        _pressed = false;
        Pill.ReleaseMouseCapture();
        if (_dragging)
        {
            _dragging = false;
            SettleAway();
            Hub.Store.Save();
            if (Edge != _edgeAtPress) Hub.Island.Apply();   // islands on other displays follow to the new edge
            else if (Offset().X == 0 && _pressOffsetX != 0) Peek(Glyph.Check, "Centred", 1.0);
        }
        else
        {
            var click = _cardClick;
            var target = PressOn(_pressedCard, CardShowing, false, click is not null);
            if (target == PressTarget.Card) { EndCard(); click!(); }
            else if (target == PressTarget.Island) Expand(false);
        }
    }

    private void OnWheel(object sender, MouseWheelEventArgs e) { if (OnUpDownScroll(e.Delta)) e.Handled = true; }

    /// <summary>The wheel over the collapsed capsule changes the volume. Returns true when it was used.</summary>
    private bool OnUpDownScroll(int delta)
    {
        if (_expanded || delta == 0) return false;
        var v = Audio.GetVolume();
        if (v is null) return false;
        var nv = Math.Clamp(v.Value + (delta > 0 ? 0.02 : -0.02), 0, 1);
        Audio.SetVolume(nv);
        if (!S.VolumeHud) Peek(nv <= 0.001 ? Glyph.Mute : Glyph.Volume, $"Volume {nv * 100:0}%", 1.4);   // otherwise the HUD shows it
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
        Add("Open WinOrbit", () => App.Current.ShowMain("island"));
        Add("Choose tabs…", EditTabs);
        menu.Items.Add(new Separator());
        Add("Expand on hover", () => { S.ExpandOnHover = !S.ExpandOnHover; Hub.Store.Save(); }, S.ExpandOnHover);
        Add("Auto-hide", () => { S.AutoHide = !S.AutoHide; Hub.Store.Save(); Hub.Island.Apply(); }, S.AutoHide);
        Add("Centre the island", Centre);
        Add("Keep centred", () => { S.KeepCentred = !S.KeepCentred; if (S.KeepCentred) Centre(); Hub.Store.Save(); }, S.KeepCentred);
        Add("Reset to top centre", () => { S.Edge = "Top"; S.OffsetX = 0; S.OffsetY = 10; S.PerMonitorOffset.Clear(); Hub.Store.Save(); Hub.Island.Apply(); });
        var edges = new MenuItem { Header = "Screen edge" };
        foreach (var edge in Edges)
        {
            var item = new MenuItem { Header = edge, IsChecked = Edge == edge };
            item.Click += (_, _) => { S.Edge = edge; S.OffsetX = 0; S.PerMonitorOffset.Clear(); Hub.Store.Save(); Hub.Island.Apply(); };
            edges.Items.Add(item);
        }
        menu.Items.Add(edges);
        menu.Items.Add(new Separator());
        Add("Hide the island", () => { S.Enabled = false; Hub.Store.Save(); Hub.Island.Apply(); });
        menu.PlacementTarget = Pill;
        menu.Placement = Edge switch
        {
            "Bottom" => System.Windows.Controls.Primitives.PlacementMode.Top,
            "Left" => System.Windows.Controls.Primitives.PlacementMode.Right,
            "Right" => System.Windows.Controls.Primitives.PlacementMode.Left,
            _ => System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };
        menu.IsOpen = true;
    }

    // ------------------------------------------------------------------ auto-hide
    private void PollAutoHide()
    {
        if (!S.AutoHide || _expanded || !IsVisible || CPeek.Visibility == Visibility.Visible || SatelliteShowing) return;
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
        else if (!_autoHidden && !Pill.IsMouseOver && !_pressed && (DateTime.UtcNow - _leftAt).TotalSeconds > 1.6) SetAutoHidden(true);
    }

    private void SetAutoHidden(bool hidden)
    {
        if (_autoHidden == hidden) return;
        _autoHidden = hidden;
        if (!hidden) _leftAt = DateTime.UtcNow;
        var (_, oy) = Offset();
        var depth = SideEdge ? Pill.ActualWidth : CollapsedHeight;
        if (hidden) ShiftOut(depth + oy + 8, false);
        else ShiftOut(0, true);   // drops back in with a little bounce
        Pill.IsHitTestVisible = !hidden;
    }
}
