using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using WinOrbit.Widgets;

namespace WinOrbit.Day;

/// <summary>Where a piece of the day sits in the picture.</summary>
internal readonly record struct Stretch(double From, double To, double Lane, DayPiece Piece);

/// <summary>The sums of the day line, without the drawing.</summary>
internal static class DayLineMath
{
    internal const double Narrowest = 3, Curve = 7;
    /// <summary>Closer together than this the line goes straight from one lane to the other.</summary>
    internal const double Touching = 4;

    /// <summary>The hours the line covers: six in the morning to midnight, sooner when something happened before that.</summary>
    internal static double FirstHour(IEnumerable<TimeSpan> starts, TimeSpan now) =>
        Math.Min(6, Math.Floor(Math.Min(now.TotalHours, starts.Select(s => s.TotalHours).DefaultIfEmpty(24).Min())));

    internal static double X(TimeSpan at, double firstHour, double width) =>
        Math.Clamp((at.TotalHours - firstHour) / (24 - firstHour), 0, 1) * width;

    /// <summary>
    /// The pieces from left to right. None is too thin to see and none covers the one before it; where two different
    /// kinds follow at once the line changes over halfway between them.
    /// </summary>
    internal static List<Stretch> Stretches(IReadOnlyList<DayPiece> pieces, Func<string, double> lane, double firstHour, double width)
    {
        var list = new List<Stretch>(pieces.Count);
        foreach (var p in pieces)
        {
            double a = X(p.From, firstHour, width), b = X(p.To, firstHour, width);
            if (list.Count > 0) a = Math.Max(a, list[^1].To);
            if (b - a < Narrowest) b = Math.Min(width, a + Narrowest);
            if (b - a < Narrowest) a = Math.Max(0, b - Narrowest);
            if (list.Count > 0 && list[^1] is var last && last.Piece.Kind == p.Kind && a - last.To < 1 && last.Piece.Span is null && p.Span is null)
                list[^1] = last with { To = b };
            else list.Add(new(a, b, lane(p.Kind), p));
        }
        return list;
    }

    /// <summary>Half the way a rise or fall takes: round, but never more than the piece has room for.</summary>
    internal static double Bend(double length) => Math.Min(Curve, Math.Max(0, length) / 2);

    /// <summary>Hour marks that do not crowd: every 3 hours, or every 6 on a narrow line. "12 PM" takes more room than "12".</summary>
    internal static IEnumerable<int> Hours(double firstHour, double width, bool h24 = true)
    {
        var step = width / (24 - firstHour) * 3 >= (h24 ? 34 : 44) ? 3 : 6;
        for (var h = (int)Math.Ceiling(firstHour / step) * step; h < 24; h += step) yield return h;
    }

    internal static string HourName(int hour, bool h24) => h24 ? hour.ToString(CultureInfo.InvariantCulture)
        : $"{(hour % 12 == 0 ? 12 : hour % 12)}{(hour < 12 ? " AM" : " PM")}";
}

/// <summary>
/// The day as one line. It runs level through free time and lifts to a lane of its own for study, work and business,
/// like a route on a transit map; events are stations on it, glasses of water hang beneath, and a dot is now. What is
/// still to come is dotted. Each piece can be reached with the mouse or the arrow keys, for its times and its menu.
/// </summary>
internal sealed class DayLine : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(DayLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));   // a new theme draws the line anew
    private static readonly DependencyProperty DrawnProperty = Anim("Drawn", 1);
    private static readonly DependencyProperty LiftProperty = Anim("Lift", 1);

    private static DependencyProperty Anim(string name, double start) => DependencyProperty.Register(name, typeof(double), typeof(DayLine),
        new FrameworkPropertyMetadata(start, FrameworkPropertyMetadataOptions.AffectsRender));

    private double Drawn => (double)GetValue(DrawnProperty);
    private double Lift => (double)GetValue(LiftProperty);

    // The whole line is one element to WPF, which would show its tooltip once per visit, so the line opens it itself.
    private readonly ToolTip _tip = new() { IsHitTestVisible = false };
    private readonly DispatcherTimer _tipSoon;
    // Only these two move while the dot breathes; the line itself is not drawn again.
    private readonly SolidColorBrush _halo = new();
    private readonly ScaleTransform _swell = new(1, 1);
    private IReadOnlyList<DayPiece> _pieces = [];
    private IReadOnlyList<CalendarEvent> _events = [];
    private IReadOnlyList<int> _sips = [];
    private List<Stretch> _stretches = [];
    private TimeSpan _now;
    private string? _live;
    private int _chosen = -1;
    private bool _over;

    /// <summary>The dot breathes while something runs. Only where the line is looked at for a moment (the island), not on the desktop all day.</summary>
    internal bool Breathes { get; init; }

    /// <summary>What stands over a line with nothing on it.</summary>
    internal string WhenEmpty { get; init; } = Lang.T("Press play and the line lifts");

    /// <summary>Another day than today: nothing is now.</summary>
    internal bool Elsewhere { get; set; }

    /// <summary>The menu of a piece (right-click, or Enter on the chosen one).</summary>
    internal Func<DaySpan, ContextMenu>? MenuFor { get; init; }

    internal DayLine()
    {
        Focusable = true;
        FocusVisualStyle = null;   // the chosen piece shows where the focus is
        SnapsToDevicePixels = false;
        SetResourceReference(InkProperty, "T.Text");
        _tip.PlacementTarget = this;
        _tipSoon = new DispatcherTimer(DispatcherPriority.Input, Dispatcher) { Interval = TimeSpan.FromMilliseconds(150) };
        _tipSoon.Tick += (_, _) => { _tipSoon.Stop(); if (_hover is { } p && IsMouseOver) Tip(p, PlacementMode.Mouse); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) Hush(); };
        Unloaded += (_, _) => Hush();
    }

    internal void Show(IReadOnlyList<DayPiece> pieces, IReadOnlyList<CalendarEvent> events, IReadOnlyList<int> sips, TimeSpan now)
    {
        var live = pieces.LastOrDefault(p => p.Live)?.Kind;
        var lifts = live is not null && live != _live && IsVisible;
        (_pieces, _events, _sips, _now, _live) = (pieces, events, sips, now, live);
        if (_chosen >= pieces.Count) _chosen = -1;
        if (lifts && Motion.Intensity > 0.01)
        {
            // The line leaves the ground and settles in its lane.
            SetValue(LiftProperty, 0.0);
            Springs.To(this, LiftProperty, 1, 0.5, 0.6);
        }
        Breathe();
        InvalidateVisual();
    }

    /// <summary>The line runs in from the morning up to now.</summary>
    internal void DrawIn()
    {
        if (Motion.Intensity <= 0.01) return;
        SetValue(DrawnProperty, 0.0);
        Springs.To(this, DrawnProperty, 1, 0.75, Springs.Smooth);
        Breathe();
    }

    internal void Rest()
    {
        Springs.Stop(this, DrawnProperty);
        Springs.Stop(this, LiftProperty);
        Hush();
        Breathe(false);
        SetValue(DrawnProperty, 1.0);
        SetValue(LiftProperty, 1.0);
    }

    private bool _breathing;

    private void Breathe() => Breathe(Breathes && _live is not null && IsVisible && Motion.Intensity > 0.01);

    private void Breathe(bool want)
    {
        if (want == _breathing) return;
        _breathing = want;
        DoubleAnimation? To(double to)
        {
            if (!want) return null;
            var a = new DoubleAnimation(to, TimeSpan.FromSeconds(1.6 * Motion.TimeScale)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.EaseInOut };
            Timeline.SetDesiredFrameRate(a, 30);
            a.Freeze();
            return a;
        }
        _halo.BeginAnimation(Brush.OpacityProperty, To(0.45));
        _swell.BeginAnimation(ScaleTransform.ScaleXProperty, To(1.4));
        _swell.BeginAnimation(ScaleTransform.ScaleYProperty, To(1.4));
    }

    // ----- drawing -----

    /// <summary>The first of your list stands highest.</summary>
    private static double Lane(string kind)
    {
        var ids = Hub.Day.KindIds;
        return Trackers.Lane(ids.IndexOf(kind), ids.Count);
    }

    internal static string ColourKey(string kind) => "T.Own." + (kind == DayMath.Focus ? "timer" : Trackers.ColourOf(Hub.Store?.Settings.Day.Kinds, kind));

    private double Base => ActualHeight - 27;
    private double LaneY(double lane) => Base - lane * (Base - 6) / 3;

    private Brush Find(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
    private static Color Colour(Brush b) => (b as SolidColorBrush)?.Color ?? Colors.Gray;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 40 || h < 40) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // the whole area takes the mouse

        var first = DayLineMath.FirstHour(_pieces.Select(p => p.From).Concat(_events.Where(e => e.Time is not null).Select(e => e.Time!.Value)).Concat(_sips.Select(m => TimeSpan.FromMinutes(m))), _now);
        _stretches = DayLineMath.Stretches(_pieces, Lane, first, w);
        double y0 = Base, now = DayLineMath.X(_now, first, w), end = now * Drawn;
        Brush faint = Find("T.Text3"), quiet = Find("T.Text2"), track = Find("T.StrokeStrong");
        var ground = Colour(quiet);

        // Hours.
        var pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface(WidgetLook.Current.Data, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        foreach (var hour in DayLineMath.Hours(first, w, Hub.Settings.General.Use24Hour))
        {
            var x = DayLineMath.X(TimeSpan.FromHours(hour), first, w);
            var name = new FormattedText(DayLineMath.HourName(hour, Hub.Settings.General.Use24Hour), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 9.5, quiet, pixels);
            dc.DrawText(name, new Point(Math.Clamp(x - name.Width / 2, 0, w - name.Width), h - name.Height));
        }

        if (_pieces.Count == 0)
        {
            var how = new FormattedText(WhenEmpty, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(WidgetLook.Current.Text ?? new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, quiet, pixels) { MaxTextWidth = w, MaxLineCount = 1 };
            if (y0 > 30) dc.DrawText(how, new Point(0, (y0 - how.Height) / 2));
        }

        // Still to come: dots along the ground, with room for the stations.
        var stations = _events.Where(e => e.Time is not null).Select(e => DayLineMath.X(e.Time!.Value, first, w)).ToList();
        for (var x = now + 11; x < w - 1; x += 7)
            if (!stations.Any(s => Math.Abs(s - x) < 7)) dc.DrawEllipse(faint, null, new Point(x, y0), 1.1, 1.1);

        dc.PushClip(new RectangleGeometry(new Rect(-4, -4, Math.Max(0, end + 4), h + 8)));
        DrawPast(dc, now, y0, ground);
        foreach (var m in _sips) DrawDrop(dc, DayLineMath.X(TimeSpan.FromMinutes(m), first, w), y0 + 5);
        dc.Pop();

        for (var i = 0; i < stations.Count; i++)
        {
            // Been: filled. To come: a ring.
            var red = Find("T.Own.calendar");
            var past = stations[i] <= now;
            if (past && stations[i] > end) continue;
            dc.DrawEllipse(past ? red : null, past ? null : Pen(red, 1.8), new Point(stations[i], y0), 3.6, 3.6);
        }

        if (Elsewhere) return;
        // Now.
        var tip = _stretches.Count > 0 && _stretches[^1].Piece.Live ? LaneY(_stretches[^1].Lane * Lift) : y0;
        if (Drawn < 0.995) tip = y0 + (tip - y0) * Math.Clamp((Drawn - 0.9) * 10, 0, 1);
        var dot = _live is null ? Find("T.Text") : Find(ColourKey(_live));
        var halo = Colour(dot);
        halo.A = 70;
        if (_halo.Color != halo) _halo.Color = halo;
        var at = new Point(Math.Min(end, w - 5), tip);
        dc.PushTransform(new TranslateTransform(at.X, at.Y));
        dc.PushTransform(_swell);
        dc.DrawEllipse(_halo, null, new Point(), 7.5, 7.5);
        dc.Pop();
        dc.Pop();
        dc.DrawEllipse(dot, null, at, 4, 4);
    }

    private void DrawPast(DrawingContext dc, double now, double y0, Color ground)
    {
        var free = new SolidColorBrush(ground); free.Freeze();
        var x = 0.0;
        for (var i = 0; i < _stretches.Count; i++)
        {
            var s = _stretches[i];
            var live = s.Piece.Live;
            double top = LaneY(live ? s.Lane * Lift : s.Lane), bend = DayLineMath.Bend(s.To - s.From);
            var next = i + 1 < _stretches.Count ? _stretches[i + 1] : (Stretch?)null;
            var before = i > 0 ? _stretches[i - 1] : (Stretch?)null;
            // Right after another piece the line goes from lane to lane, not down to the ground between.
            var joins = before is { } b && s.From - b.To < DayLineMath.Touching;
            var joined = next is { } n && n.From - s.To < DayLineMath.Touching;
            // Outside the piece the curve may use half the free time beside it, so two neighbours still meet on the ground.
            double rise = joins ? bend * 0.4 : Math.Min(DayLineMath.Curve, before is { } p ? (s.From - p.To) / 2 : s.From), fall = Math.Min(DayLineMath.Curve, next is { } q ? (q.From - s.To) / 2 : Math.Max(0, now - s.To));
            if (!joins && s.From - rise > x) dc.DrawLine(Pen(free, 2), new Point(x, y0), new Point(s.From - rise, y0));

            var colour = Colour(Find(ColourKey(s.Piece.Kind)));
            var chosen = i < _pieces.Count && ReferenceEquals(s.Piece, Chosen);
            var line = new StreamGeometry();
            var area = new StreamGeometry();
            using (var c = line.Open())
            using (var a = area.Open())
            {
                var from = joins ? LaneY(before!.Value.Lane) : y0;
                var start = new Point(s.From - rise, from);
                var up = new Point(s.From + bend, top);
                var mid = (start.X + up.X) / 2;
                c.BeginFigure(start, false, false);
                c.BezierTo(new Point(mid, start.Y), new Point(mid, up.Y), up, true, true);
                a.BeginFigure(new Point(start.X, y0), true, true);
                a.LineTo(start, false, false);
                a.BezierTo(new Point(mid, start.Y), new Point(mid, up.Y), up, false, true);
                if (live || joined)
                {
                    var to = new Point(joined ? Math.Max(up.X, next!.Value.From - DayLineMath.Bend(next.Value.To - next.Value.From) * 0.4) : Math.Max(up.X, s.To), top);
                    c.LineTo(to, true, true);
                    a.LineTo(to, false, true);
                    a.LineTo(new Point(to.X, y0), false, false);
                }
                else
                {
                    Point over = new(Math.Max(up.X, s.To - bend), top), down = new(s.To + fall, y0);
                    var half = (over.X + down.X) / 2;
                    c.LineTo(over, true, true);
                    c.BezierTo(new Point(half, over.Y), new Point(half, down.Y), down, true, true);
                    a.LineTo(over, false, true);
                    a.BezierTo(new Point(half, over.Y), new Point(half, down.Y), down, false, true);
                }
            }
            line.Freeze(); area.Freeze();
            if (y0 - top > 1)
            {
                dc.DrawGeometry(Fade(colour, chosen || _over && s.Piece == _hover ? 0.42 : 0.22, 0.02, top, y0), null, area);
                dc.DrawGeometry(null, Pen(joins ? Solid(colour) : Rise(colour, ground, top, y0), chosen ? 4 : 3), line);
            }
            else dc.DrawGeometry(null, Pen(Solid(colour), 3), line);
            x = live || joined ? s.To : s.To + fall;
        }
        if (_live is null && now > x) dc.DrawLine(Pen(free, 2), new Point(x, y0), new Point(now, y0));
    }

    private static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private static Pen Pen(Brush b, double width)
    {
        var p = new Pen(b, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    /// <summary>The colour of the lane at the top, the colour of free time on the ground.</summary>
    private static Brush Rise(Color lane, Color ground, double top, double bottom)
    {
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, top), EndPoint = new Point(0, bottom) };
        b.GradientStops.Add(new GradientStop(lane, 0));
        b.GradientStops.Add(new GradientStop(lane, 0.55));
        b.GradientStops.Add(new GradientStop(ground, 1));
        b.Freeze();
        return b;
    }

    private static Brush Fade(Color c, double from, double to, double top, double bottom)
    {
        var b = new LinearGradientBrush(c.Alpha(from), c.Alpha(to), 90) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, top), EndPoint = new Point(0, bottom) };
        b.Freeze();
        return b;
    }

    private void DrawDrop(DrawingContext dc, double x, double top)
    {
        x = Math.Clamp(x, 3, ActualWidth - 3);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, top), true, true);
            c.BezierTo(new Point(x + 1, top + 2), new Point(x + 2.6, top + 3.4), new Point(x + 2.6, top + 5.2), false, true);
            c.ArcTo(new Point(x - 2.6, top + 5.2), new Size(2.6, 2.6), 0, false, SweepDirection.Clockwise, false, true);
            c.BezierTo(new Point(x - 2.6, top + 3.4), new Point(x - 1, top + 2), new Point(x, top), false, true);
        }
        g.Freeze();
        dc.DrawGeometry(Find("T.Own.water"), null, g);
    }

    // ----- reaching a piece -----

    private DayPiece? _hover;
    private DayPiece? Chosen => IsKeyboardFocused && _chosen >= 0 && _chosen < _pieces.Count ? _pieces[_chosen] : null;

    private Stretch? At(Point p)
    {
        foreach (var s in _stretches)
            if (p.X >= s.From - 3 && p.X <= s.To + 3 && p.Y < Base + 4) return s;
        return null;
    }

    internal static string Words(DayPiece p)
    {
        var h24 = Hub.Settings.General.Use24Hour;
        string Time(TimeSpan t) => Fmt.Said(DateTime.Today + (t >= TimeSpan.FromHours(24) ? TimeSpan.Zero : t), h24);
        var name = p.Kind == DayMath.Focus ? DaySettings.Shown(p.Kind, null) : Hub.Day.Name(p.Kind);
        return Lang.F($"{name} · {Time(p.From)} to {(p.Live ? Lang.T("now") : Time(p.To))} · {DayMath.Long(p.Length)}");
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hover = At(e.GetPosition(this))?.Piece;
        if (hover == _hover && _over) return;
        (_hover, _over) = (hover, true);
        Hush();
        if (hover is not null) _tipSoon.Start();
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        (_hover, _over) = (null, false);
        Hush();
        InvalidateVisual();
    }

    private void Tip(DayPiece piece, PlacementMode place)
    {
        _tip.Content = Words(piece);
        _tip.Placement = place;
        if (place != PlacementMode.Mouse && _stretches.FirstOrDefault(s => ReferenceEquals(s.Piece, piece)) is { Piece: not null } s)
            _tip.PlacementRectangle = new Rect(s.From, 0, Math.Max(1, s.To - s.From), ActualHeight);
        else _tip.PlacementRectangle = Rect.Empty;
        _tip.IsOpen = true;
    }

    private void Hush() { _tipSoon.Stop(); _tip.IsOpen = false; }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        if (At(e.GetPosition(this)) is not { Piece.Span: { } span }) return;
        e.Handled = true;
        Open(span, PlacementMode.MousePoint);
    }

    private void Open(DaySpan span, PlacementMode place)
    {
        if (MenuFor?.Invoke(span) is not { } menu) return;
        Hush();
        menu.PlacementTarget = this;
        menu.Placement = place;
        menu.IsOpen = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { if (_chosen < 0) _chosen = _pieces.Count - 1; Tell(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { Hush(); InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right && _pieces.Count > 0)
        {
            _chosen = Math.Clamp(_chosen + (e.Key == Key.Left ? -1 : 1), 0, _pieces.Count - 1);
            Tell();
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Apps && Chosen?.Span is { } span)
        {
            Open(span, PlacementMode.Bottom);
            e.Handled = true;
        }
    }

    private void Tell()
    {
        InvalidateVisual();
        if (Chosen is { } p)
        {
            System.Windows.Automation.AutomationProperties.SetHelpText(this, Words(p));
            _tip.IsOpen = false;   // it does not follow by itself
            Tip(p, PlacementMode.Bottom);
        }
        UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(DayLine owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(DayLine);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string GetLocalizedControlTypeCore() => Lang.T("day line");
        protected override string GetNameCore()
        {
            var line = (DayLine)Owner;
            if (line._pieces.Count == 0) return Lang.T("Your day: nothing tracked yet");
            return Lang.F($"Your day: {string.Join("; ", line._pieces.TakeLast(12).Select(Words))}");
        }
    }
}
