using System.Windows;
using System.Windows.Input;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// Moving the island by hand. It stays under the pointer and flows like a drop: longer the way it goes, its tail a little
/// behind. An outline marks the middle of the edge (<see cref="CentreSeat"/>) and draws the island in when it comes near.
/// Let go, it settles; thrown, it glides on. The place to go to is stored at once and the window springs there, so
/// whatever changes that place meanwhile (a slider in Settings, a reset) simply leads the glide somewhere else.
/// Under Reduced Motion it goes straight to its place and keeps its shape.
/// </summary>
public partial class IslandWindow
{
    internal const double MagnetHold = 14, MagnetReach = 64;
    private const double MaxAway = 120, PullBand = 14, MostFlow = 0.13;

    private FrameLoop? _carry;
    private CentreSeat? _seat;
    /// <summary>Where the window is while it glides to its stored place; null when it is there or in the hand.</summary>
    private (double Along, double Away)? _live;
    private double _alongSpeed, _awaySpeed;          // the island's own, for the glide and the flow
    private double _handAlong, _handAway, _handAlongSpeed, _handAwaySpeed;
    private double _flowAlong, _flowAlongSpeed, _flowAway, _flowAwaySpeed;
    private bool _announce, _glassPressed;
    private (double Along, double Away)? _onItsWay;   // where it was gliding to when it was pressed
    private double _pressHand;                        // where the hand has the island when it is pressed: the magnet holds it nearer the middle

    private (double Along, double Away) Where => _live ?? Offset();
    private bool OffCentre => Math.Abs(Offset().X) >= 1;

    /// <summary>How far from the middle of its edge the island can go, in its own pixels.</summary>
    internal static double AlongLimit(string edge, Native.RECT bounds, double scale)
    {
        var side = edge is "Left" or "Right";
        return Math.Max(0, ((side ? bounds.Height : bounds.Width) / scale - (side ? 160 : 120)) / 2);
    }

    /// <summary>The button went down on the island (or on the open panel's grab bar): from here a move carries it.</summary>
    private void Hold()
    {
        // Caught while it glides: carry on from where it is.
        _onItsWay = _live is null ? null : Offset();
        if (_live is { } at) { SetOffset(Math.Round(at.Along), Math.Clamp(at.Away, 0, MaxAway)); _live = null; }
        _announce = false;
        _alongSpeed = _awaySpeed = 0;
        _pressed = true;
        _dragging = false;
        Native.GetCursorPos(out var p);
        _pressPoint = new Point(p.X, p.Y);
        (_pressOffsetX, _pressOffsetY) = Offset();
        _pressHand = HandAt(_pressOffsetX);
        _edgeAtPress = Edge;
    }

    private static double HandAt(double along) => S.SnapToCentre ? Physics.Unmagnet(along, MagnetHold, MagnetReach) : along;

    /// <summary>The press was only a click: a glide it interrupted goes on.</summary>
    private void GoOn()
    {
        if (_onItsWay is not { } to || _dragging) return;
        _onItsWay = null;
        GlideTo(Offset(), to.Along, to.Away);
    }

    /// <summary>The press has become a drag.</summary>
    private void PickUp()
    {
        if (_dragging) return;
        _dragging = true;
        _onItsWay = null;
        _hoverIntent.Stop();
        _handAlong = _handAway = _handAlongSpeed = _handAwaySpeed = 0;
        if (_satClick is not null) EndSatellite();
        ShowSeat();
        (_carry ??= new FrameLoop(Carry, full: true)).Run(true);
    }

    private void ShowSeat()
    {
        if (!S.SnapToCentre || S.KeepCentred || Pill.ActualWidth < 1) return;
        _seat ??= new CentreSeat();
        var mon = Monitors.Find(Device);
        _seat.Show(Edge, S.Shape == "Notch", mon, Math.Clamp(S.Scale, 0.8, 1.4), new Size(Pill.ActualWidth, Pill.ActualHeight));
        LeadSeat();
    }

    private void LeadSeat() => _seat?.Follow(Where.Along, S.Shape == "Notch" ? 0 : Where.Away, Pill.ActualWidth, Pill.ActualHeight, Pill.CornerRadius);

    /// <summary>
    /// One frame of a drag, a glide or the shape settling. A frame and not a mouse report, because Windows holds the
    /// program up for as long as a frame whenever this window moves and a mouse reports hundreds of times a second.
    /// </summary>
    private void Carry(double dt)
    {
        if (_closing) { _carry?.Run(false); return; }
        var before = Where;
        if (_dragging) Follow(dt); else if (_live is not null) Coast(dt);
        else _alongSpeed = _awaySpeed = 0;
        var moved = before != Where;
        var (vx, vy) = OnScreen(Edge, _alongSpeed, _awaySpeed);
        PillWeather.Carried(vx, vy);
        Flow(dt);
        if (moved) { Place(); LeadSeat(); }
        else if (_flowAlong != 0 || _flowAway != 0) { Pill.UpdateBackdrop(); MovePieces(); }
        if (!_dragging && _live is null && _flowAlong == 0 && _flowAway == 0) _carry?.Run(false);
    }

    /// <summary>Takes the island to the pointer.</summary>
    private void Follow(double dt)
    {
        if (!Native.GetCursorPos(out var p)) return;
        double dx = p.X - _pressPoint.X, dy = p.Y - _pressPoint.Y;
        var mon = Monitors.Find(Device);
        var scale = mon.Scale;

        // Carried right up to a different edge of the screen: the island moves to that edge and the drag carries on.
        // It has to leave its own edge first, so a corner doesn't flip it back and forth between two edges.
        // The open panel stays on its edge.
        if (!_expanded && EdgeNear(new Point(p.X, p.Y), mon.Bounds, 70 * scale) is { } edge && edge != Edge && EdgeDistance(new Point(p.X, p.Y), mon.Bounds, Edge) > 110 * scale)
        {
            S.MoveTo(edge);   // the islands on other displays too: their places were meant for the old edge
            var along = edge is "Left" or "Right" ? p.Y - (mon.Bounds.Top + mon.Bounds.Height / 2.0) : p.X - (mon.Bounds.Left + mon.Bounds.Width / 2.0);
            SetOffset(S.KeepCentred ? 0 : Math.Round(along / scale), 10);
            _pressPoint = new Point(p.X, p.Y);
            (_pressOffsetX, _pressOffsetY) = Offset();
            _pressHand = _pressOffsetX;
            _handAlong = _handAway = _handAlongSpeed = _handAwaySpeed = _alongSpeed = _awaySpeed = 0;
            if (!_card) Radius = CollapsedRadius;   // a card keeps its own corners
            ApplyShape();
            Place();
            ShowSeat();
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
        dAlong /= scale; dAway /= scale;
        _handAlongSpeed = Physics.Velocity(_handAlongSpeed, dAlong - _handAlong, dt);
        _handAwaySpeed = Physics.Velocity(_handAwaySpeed, dAway - _handAway, dt);
        (_handAlong, _handAway) = (dAlong, dAway);

        var limit = AlongLimit(Edge, mon.Bounds, scale);
        var x = S.KeepCentred ? 0 : Math.Clamp(_pressHand + dAlong, -limit, limit);
        if (S.SnapToCentre) x = Physics.Magnet(x, MagnetHold, MagnetReach);
        x = Math.Round(x);
        // Away from the edge it moves freely from 0 to 120 px and stretches past either end with rubber-band
        // resistance (into the edge, or too far out); it springs back when let go.
        var away = S.Shape == "Notch" ? Math.Clamp(_pressOffsetY + dAway, 0, MaxAway) : Physics.Resist(_pressOffsetY + dAway, 0, MaxAway, PullBand);
        var (wasX, wasAway) = Offset();
        _alongSpeed = Physics.Velocity(_alongSpeed, x - wasX, dt);
        _awaySpeed = Physics.Velocity(_awaySpeed, away - wasAway, dt);
        if ((wasX, wasAway) == (x, away)) return;   // the hand is still
        SetOffset(x, away);
        if (x == 0 && wasX != 0 && !S.KeepCentred) Caught();
    }

    /// <summary>It has found the middle: a small tap of the glass, and a ring that runs outwards.</summary>
    private void Caught()
    {
        Droplet(0.3);
        _seat?.Ring();
    }

    /// <summary>The hand opens: the nearest place it may rest, or where a throw carries it, is stored at once and it goes there.</summary>
    private void LetGo()
    {
        Follow(0);
        _dragging = false;
        var from = Offset();
        var mon = Monitors.Find(Device);
        var limit = AlongLimit(Edge, mon.Bounds, mon.Scale);
        var (along, away) = Motion.Still ? (0.0, 0.0) : Math.Abs(_handAlongSpeed) >= Math.Abs(_handAwaySpeed) ? (_handAlongSpeed, 0.0) : (0.0, _handAwaySpeed);
        var x = S.KeepCentred ? 0 : from.X == 0 && Math.Abs(along) < 900 ? 0 : Math.Round(Physics.Throw(from.X, along, -limit, limit, S.SnapToCentre && along != 0 ? MagnetReach : 0));
        var y = S.Shape == "Notch" ? Math.Round(from.Y) : Math.Round(Physics.Throw(Math.Clamp(from.Y, 0, MaxAway), away, 0, MaxAway, 0));
        (_alongSpeed, _awaySpeed) = (along, away);
        if (x != 0) _seat?.Leave(false);
        GlideTo(from, x, y);
        Hub.Store.Save();
        if (Edge != _edgeAtPress) Hub.Island.Apply();   // islands on other displays follow to the new edge
    }

    private void GlideTo((double Along, double Away) from, double along, double away)
    {
        SetOffset(along, away);
        Hub.Island.Lap.Apply();
        _announce = true;
        if (Motion.Still || !IsVisible || from == (along, away)) { _live = null; Place(); Landed(false); return; }
        _live = from;
        (_carry ??= new FrameLoop(Carry, full: true)).Run(true);
    }

    private void Coast(double dt)
    {
        var (along, away) = _live!.Value;
        var (toAlong, toAway) = Offset();
        var wasOff = along != toAlong;
        var damping = Feel.IsCalm ? 0.92 : 0.8;
        // Along the edge it is a journey, away from it only the small spring back of a pull.
        Springs.Advance(ref along, ref _alongSpeed, toAlong, 2 * Math.PI / (0.5 * Motion.TimeScale), damping, dt);
        Springs.Advance(ref away, ref _awaySpeed, toAway, 2 * Math.PI / (0.38 * Motion.TimeScale), Math.Min(1, Feel.TapDamping + 0.1), dt);
        if (Math.Abs(along - toAlong) < 0.5 && Math.Abs(away - toAway) < 0.5 && Math.Abs(_alongSpeed) < 12 && Math.Abs(_awaySpeed) < 12)
        {
            _live = null;
            _alongSpeed = _awaySpeed = 0;
            Landed(wasOff);
        }
        else _live = (along, away);
    }

    /// <summary>The island has come to rest where it will stay.</summary>
    private void Landed(bool glided)
    {
        if (!_announce) return;
        _announce = false;
        if (OffCentre == (CentreButton.Visibility != Visibility.Visible)) BuildTabs();
        var centred = !OffCentre && _pressOffsetX != 0 && !S.KeepCentred;
        if (centred && glided) Caught();
        _seat?.Leave(centred);
        if (centred && !_card) Peek(Glyph.Check, Lang.T("Centred"), 1.0);   // a note would close the card
        else if (OffCentre && !_expanded && !_card && Math.Abs(Offset().X - _pressOffsetX) >= 1) OfferCentre();
    }

    /// <summary>After it was put down somewhere else, a bubble beside the island offers the way back to the middle.</summary>
    private void OfferCentre()
    {
        if (!IsVisible || !S.SplitAlerts || SatelliteShowing && _alertInBubble) return;
        ShowSatellite(GlyphCentre, null, false, Lang.T("Centre"), null, 4);
        Satellite.ToolTip = Lang.T("Put the island back in the middle");
        System.Windows.Automation.AutomationProperties.SetName(Satellite, Lang.T("Centre the island"));
        _satClick = Centre;
    }

    internal const string GlyphCentre = "\uE81D";
    private Action? _satClick;

    /// <summary>Glide back to the exact middle of the edge (keeps its distance from the edge).</summary>
    public void Centre()
    {
        var from = Where;
        var y = Math.Clamp(Offset().Y, 0, MaxAway);
        _pressOffsetX = from.Along;
        _alongSpeed = _awaySpeed = 0;
        if (!Motion.Still && IsVisible && from.Along != 0) ShowSeat();
        GlideTo(from, 0, y);
        Hub.Store.Save();
    }

    private void OnCentre(object sender, RoutedEventArgs e) => Centre();

    private void OnGrabDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_expanded) return;
        if (e.ClickCount == 2) { Centre(); return; }
        _pressedCard = 0;
        Hold();
        Grab.CaptureMouse();
    }

    private void OnGrabHover(object sender, MouseEventArgs e)
    {
        Springs.To(GrabBar, WidthProperty, Grab.IsMouseOver ? 58 : 38, 0.3, 0.7);
        Motion.To(GrabBar, OpacityProperty, Grab.IsMouseOver ? 0.95 : 0.45, 160);
    }

    /// <summary>A press or drag whose release never came (another window took the mouse, the panel closed) ends here.</summary>
    private void OnHoldLost(object sender, MouseEventArgs e)
    {
        _pressed = false;
        if (_dragging) LetGo(); else GoOn();
    }

    /// <summary>
    /// The drop's shape follows its speed on a soft spring of its own, so it lengthens as it sets off and wobbles back
    /// when it stops. Its leading end stays where the hand has it; what grows is the tail.
    /// </summary>
    private void Flow(double dt)
    {
        var most = Motion.Still || _expanded ? 0 : MostFlow * (0.4 + 0.6 * Math.Min(1.5, Feel.Droplet));
        double omega = 2 * Math.PI / 0.3, damping = Feel.IsCalm ? 0.85 : 0.6;
        double along = Physics.Flow(_alongSpeed, most), away = Physics.Flow(_awaySpeed, most);
        Springs.Advance(ref _flowAlong, ref _flowAlongSpeed, along, omega, damping, dt);
        Springs.Advance(ref _flowAway, ref _flowAwaySpeed, away, omega, damping, dt);
        if (most == 0 || along == 0 && away == 0 && Math.Abs(_flowAlong) + Math.Abs(_flowAway) < 0.0008 && Math.Abs(_flowAlongSpeed) + Math.Abs(_flowAwaySpeed) < 0.02)
            _flowAlong = _flowAlongSpeed = _flowAway = _flowAwaySpeed = 0;
        var (longer, wider) = (1 + Math.Abs(_flowAlong) - Math.Abs(_flowAway) / 2, 1 + Math.Abs(_flowAway) - Math.Abs(_flowAlong) / 2);
        var tail = -_flowAlong * (SideEdge ? Pill.ActualHeight : Pill.ActualWidth) / 2;
        (PillFlow.ScaleX, PillFlow.ScaleY) = SideEdge ? (wider, longer) : (longer, wider);
        (PillTail.X, PillTail.Y) = SideEdge ? (0.0, tail) : (tail, 0.0);
        if (SatelliteShowing) LayoutSplit();
    }
}
