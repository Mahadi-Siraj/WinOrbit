using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DayLine = WinOrbit.Day.DayLine;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The side bubble. When the capsule is busy (music, a call, a timer, a download) a short alert — a lock key, the
/// keyboard language, "copied", "microphone muted" — no longer replaces it: a small bubble of the same glass splits
/// off beside it along the edge, and the pair moves aside so it stays centred. While the two are close, a liquid neck
/// joins them, so the bubble looks like a drop pulling away. When the alert ends the bubble flows back in and the
/// capsule wobbles as it takes the drop back.
///
/// Everything is driven by one sprung number, <see cref="SplitGap"/>: the space between capsule and bubble along the
/// edge. At minus the bubble's size it is fully inside the capsule (invisible); at <see cref="GapAtRest"/> it rests
/// beside it. Reduced Motion snaps between the two, without the neck.
/// </summary>
public partial class IslandWindow
{
    // The neck lets go just before the bubble comes to rest, so it isn't tied to the capsule for good, nor again as the spring settles.
    internal const double GapAtRest = 8, NeckReach = 7;

    public static readonly DependencyProperty SplitGapProperty = DependencyProperty.Register(nameof(SplitGap), typeof(double), typeof(IslandWindow),
        new PropertyMetadata(-38.0, (d, _) => ((IslandWindow)d).LayoutSplit()));
    public double SplitGap { get => (double)GetValue(SplitGapProperty); set => SetValue(SplitGapProperty, value); }

    private DispatcherTimer? _satTimer;
    private bool _satLeaving;
    private ImageBrush? _neckBrush;

    private bool SatelliteShowing => Satellite.Visibility == Visibility.Visible;

    /// <summary>The capsule is showing a live activity that a short alert shouldn't push aside.</summary>
    private bool PillBusy => S.SplitAlerts && !_expanded && !_card && IsVisible && Pill.ActualWidth > 0
        && CNormal.Visibility == Visibility.Visible && CHud.Visibility != Visibility.Visible && CPeek.Visibility != Visibility.Visible
        && (CRec.Visibility == Visibility.Visible || CApp.Visibility == Visibility.Visible || CMedia.Visibility == Visibility.Visible || CCall.Visibility == Visibility.Visible || CLeave.Visibility == Visibility.Visible || CTimer.Visibility == Visibility.Visible || CDay.Visibility == Visibility.Visible || CDownload.Visibility == Visibility.Visible);

    private void InitSplit()
    {
        _satTimer = new DispatcherTimer();
        _satTimer.Tick += (_, _) =>
        {
            _satTimer.Stop();
            if (Satellite.IsMouseOver) { _satTimer.Interval = TimeSpan.FromSeconds(1); _satTimer.Start(); }   // being read
            else if (_second is not null) { _alertInBubble = false; _satClick = null; ShowSecond(); PayOwedSoon(); }   // the alert hands the bubble back
            else { EndSatellite(); PayOwedSoon(); }
        };
        // Clicking the bubble opens the island, like clicking the capsule.
        Satellite.MouseLeftButtonDown += (_, e) => e.Handled = true;
        Satellite.MouseLeave += (_, _) => _leftAt = DateTime.UtcNow;
        Satellite.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_satClick is { } act) { EndSatellite(); act(); return; }
            // The second activity's bubble opens the island on its own tab (the music, the timer).
            var tab = !_alertInBubble ? SecondTab(_second, ActiveTabs()) : null;
            EndSatellite(true);
            Expand(false);
            if (tab is not null) ShowTab(tab);
        };
        Satellite.SizeChanged += (_, _) => LayoutSplit();
        Pill.SizeChanged += (_, _) => LayoutSplit();
        PillShift.Changed += (_, _) => LayoutSplit();
        PillScale.Changed += (_, _) => { if (SatelliteShowing) LayoutSplit(); };
        // A neck that is gone must not keep the live picture under it up to date.
        Bridge.IsVisibleChanged += (_, _) => { if (!Bridge.IsVisible) Hub.LiveGlass?.NotRead(Bridge); };
    }

    /// <summary>Match the capsule's edge, margin, shape and material.</summary>
    private void AlignSatellite()
    {
        Satellite.HorizontalAlignment = Pill.HorizontalAlignment;
        Satellite.VerticalAlignment = Pill.VerticalAlignment;
        Satellite.Margin = Pill.Margin;
        Satellite.RenderTransformOrigin = new Point(0.5, 0.5);
        MatchLook(Satellite);
        var h = CollapsedHeight;
        Satellite.Height = h;
        Satellite.CornerRadius = CornersFor(S, h / 2, Edge);
    }

    /// <summary>
    /// Show a short alert in the side bubble: a glyph (or a key cap with its light) and, when there's room, its words.
    /// A second alert while the bubble is out swaps its content in place.
    /// </summary>
    private void ShowSatellite(string? glyph, string? cap, bool ledOn, string text, Color? color, double seconds)
    {
        _alertInBubble = true;
        _satClick = null;
        SatActivity.Visibility = Visibility.Collapsed;
        AlignSatellite();
        SetAutoHidden(false);
        SatKey.Visibility = cap is null ? Visibility.Collapsed : Visibility.Visible;
        SatGlyph.Visibility = cap is null ? Visibility.Visible : Visibility.Collapsed;
        if (cap is not null)
        {
            SatKeyText.Text = cap;
            SatKeyLed.Fill = ledOn ? new SolidColorBrush(Color.FromRgb(0x30, 0xD1, 0x58)) : new SolidColorBrush(Color.FromArgb(0x50, 0x9A, 0x9A, 0x9A));
            SatKey.Opacity = ledOn ? 1 : 0.6;
        }
        else
        {
            SatGlyph.Text = glyph ?? Glyph.Info;
            if (color is { } c) SatGlyph.Foreground = new SolidColorBrush(c);
            else SatGlyph.SetResourceReference(TextBlock.ForegroundProperty, SubjectColours.KeyFor(glyph ?? ""));
        }
        Satellite.ToolTip = text;
        System.Windows.Automation.AutomationProperties.SetName(Satellite, text);

        // Words only when they fit beside the capsule (always on the side edges, where the pair stacks along the edge).
        var h = CollapsedHeight;
        SatText.Text = text;
        SatText.Visibility = Visibility.Visible;
        SatText.MaxWidth = 170;
        SatContent.Measure(new Size(double.PositiveInfinity, h));
        var room = SideEdge ? 300 : 540 - Pill.ActualWidth - GapAtRest;
        var width = SatelliteWidth(SatContent.DesiredSize.Width, h, room);
        if (width <= h) SatText.Visibility = Visibility.Collapsed;

        var fresh = !SatelliteShowing || _satLeaving;
        _satLeaving = false;
        if (!SatelliteShowing)
        {
            Satellite.Width = width;
            SplitGap = -AlongSize(width);   // starts fully inside the capsule
            Satellite.Visibility = Visibility.Visible;
            Springs.Stop(this, SplitGapProperty);
        }
        else Springs.To(Satellite, WidthProperty, width, 0.4, 0.78);

        if (fresh)
        {
            // Pulls out on a lively spring: a little overshoot, like a drop of liquid separating.
            Springs.To(this, SplitGapProperty, GapAtRest, 0.46, 0.72);
            Droplet(0.5);
        }
        else
        {
            Pop(SatContent, 0.8);
            Springs.KickScale(SatScale, 0.7, 1, 0.3, 0.6);
        }
        LayoutSplit();
        _satTimer!.Stop();
        _satTimer.Interval = TimeSpan.FromSeconds(Math.Max(1, seconds));
        _satTimer.Start();
    }

    /// <summary>The bubble flows back into the capsule, which wobbles as it takes the drop back.</summary>
    private void EndSatellite(bool immediate = false)
    {
        _alertInBubble = false;
        _satClick = null;
        if (!SatelliteShowing) return;
        _satTimer?.Stop();
        var inside = -AlongSize(Satellite.Width);
        if (immediate || Motion.Still || !IsVisible)
        {
            Springs.To(this, SplitGapProperty, inside, 0);
            HideSatellite();
            return;
        }
        _satLeaving = true;
        Springs.To(this, SplitGapProperty, inside, 0.42, 0.92, () =>
        {
            if (!_satLeaving) return;   // a new alert took it over on the way back
            HideSatellite();
            Droplet(0.55);
        });
    }

    private void HideSatellite()
    {
        _satLeaving = false;
        Satellite.Visibility = Visibility.Collapsed;
        Bridge.Visibility = Visibility.Collapsed;
        PillSplit.X = PillSplit.Y = 0;
        Pill.UpdateBackdrop();
    }

    /// <summary>The bubble's size along the edge (its width on the top and bottom, its height on the sides).</summary>
    private double AlongSize(double width) => SideEdge ? CollapsedHeight : width;

    /// <summary>Place the capsule and bubble for the current gap; called on every spring step while they move.</summary>
    private void LayoutSplit()
    {
        if (!SatelliteShowing) return;
        var along = AlongSize(Satellite.Width);
        var gap = SplitGap;
        var pillAlong = SideEdge ? Pill.ActualHeight : Pill.ActualWidth;
        var (pillShift, satCentre, grown) = SplitPlacement(gap, along, pillAlong);
        // The capsule bulges and squashes about its middle (taps, new activities); keep the gap from its visible end
        satCentre += Overhang(SideEdge ? PillScale.ScaleY * PillFlow.ScaleY : PillScale.ScaleX * PillFlow.ScaleX, pillAlong) + (SideEdge ? PillTail.Y : PillTail.X);
        if (SideEdge) { PillSplit.X = 0; PillSplit.Y = pillShift; SatShift.X = PillShift.X; SatShift.Y = satCentre + PillShift.Y; }
        else { PillSplit.X = pillShift; PillSplit.Y = 0; SatShift.X = satCentre + PillShift.X; SatShift.Y = PillShift.Y; }
        var scale = 0.55 + 0.45 * grown;
        if (!Springs.IsMoving(SatScale, ScaleTransform.ScaleXProperty)) { SatScale.ScaleX = scale; SatScale.ScaleY = scale; }
        Satellite.Opacity = Math.Clamp(grown * 2.2, 0, 1) * Math.Clamp(S.Opacity, 0.3, 1);
        Pill.UpdateBackdrop();
        Satellite.UpdateBackdrop();
        DrawNeck();
    }

    /// <summary>
    /// Where things go for a gap: how far the capsule moves aside (so the pair stays centred), where the bubble's centre
    /// sits (from the capsule's own centre line), and how far it has come out (0 inside, 1 once it has fully left).
    /// </summary>
    internal static (double PillShift, double SatCentre, double Grown) SplitPlacement(double gap, double along, double pillAlong)
    {
        var shift = -(gap + along) / 2;
        var centre = shift + pillAlong / 2 + gap + along / 2;
        var grown = along <= 0 ? 1 : Math.Clamp((gap + along) / along, 0, 1);
        return (shift, centre, grown);
    }

    /// <summary>How far a capsule scaled about its middle reaches past (or falls short of) its laid-out end.</summary>
    internal static double Overhang(double scale, double pillAlong) =>
        double.IsFinite(scale) && double.IsFinite(pillAlong) ? (scale - 1) * pillAlong / 2 : 0;

    /// <summary>The bubble's width: a circle (icon only) when the words don't fit in <paramref name="room"/>.</summary>
    internal static double SatelliteWidth(double content, double height, double room)
    {
        var withWords = Math.Round((content + height * 0.75) / 2) * 2;   // the icon sits as far from the end as in the capsule
        return withWords <= Math.Min(room, 230) ? Math.Max(height, withWords) : height;
    }

    /// <summary>Half the neck's thickness at its waist: full while they overlap, thinning to nothing at <see cref="NeckReach"/>.</summary>
    internal static double NeckWaist(double gap, double halfHeight)
    {
        if (gap >= NeckReach) return 0;
        var s = Math.Clamp(1 - gap / NeckReach, 0, 1);
        return halfHeight * 0.78 * Math.Pow(s, 0.7);
    }

    /// <summary>
    /// Where the neck meets one of the two pieces, across the edge: its middle and half its thickness there. On the left
    /// and right the pieces are far wider than they are deep and need not share a middle, so the neck is no thicker than
    /// a rounded end and sits where the two lie over each other.
    /// </summary>
    internal static (double Mid, double Half) NeckEnd(double from, double to, double otherFrom, double otherTo, double along)
    {
        var half = Math.Min(to - from, along) / 2;
        var shared = (Math.Max(from, otherFrom) + Math.Min(to, otherTo)) / 2;
        return (Math.Max(from + half, Math.Min(shared, to - half)), half);
    }

    private void DrawNeck()
    {
        var gap = SplitGap;
        if (!SatelliteShowing || Motion.Still || gap >= NeckReach || gap <= -AlongSize(Satellite.Width) * 0.7 || Satellite.ActualWidth < 1)
        {
            Bridge.Visibility = Visibility.Collapsed;
            return;
        }
        Rect pill, sat;
        try
        {
            pill = Pill.TransformToAncestor(Root).TransformBounds(new Rect(Pill.RenderSize));
            sat = Satellite.TransformToAncestor(Root).TransformBounds(new Rect(Satellite.RenderSize));
        }
        catch { return; }   // not in the tree yet

        // Work along the edge (a) and across it (c); the sides swap the two axes.
        var side = SideEdge;
        Point P(double a, double c) => side ? new Point(c, a) : new Point(a, c);
        double pEnd = side ? pill.Bottom : pill.Right, sStart = side ? sat.Top : sat.Left;
        var (pMid, pHalf) = side ? NeckEnd(pill.Left, pill.Right, sat.Left, sat.Right, pill.Height) : NeckEnd(pill.Top, pill.Bottom, sat.Top, sat.Bottom, pill.Width);
        var (sMid, sHalf) = side ? NeckEnd(sat.Left, sat.Right, pill.Left, pill.Right, sat.Height) : NeckEnd(sat.Top, sat.Bottom, pill.Top, pill.Bottom, sat.Width);
        var waist = NeckWaist(gap, Math.Min(pHalf, sHalf));
        if (waist < 0.5) { Bridge.Visibility = Visibility.Collapsed; return; }

        // Anchors sit just inside each rounded end, where the glass hides them; the waist is between the two.
        double ax = pEnd - pHalf * 0.55, ay = pHalf * 0.8, bx = sStart + sHalf * 0.55, by = sHalf * 0.8;
        double mx = (pEnd + sStart) / 2, mc = (pMid + sMid) / 2;
        double k = Math.Max(1, (mx - ax) * 0.55), k2 = Math.Max(1, (bx - mx) * 0.55);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(ax, pMid - ay), true, true);
            ctx.BezierTo(P(ax + k, pMid - ay), P(mx - k * 0.8, mc - waist), P(mx, mc - waist), true, false);
            ctx.BezierTo(P(mx + k2 * 0.8, mc - waist), P(bx - k2, sMid - by), P(bx, sMid - by), true, false);
            ctx.LineTo(P(bx, sMid + by), true, false);
            ctx.BezierTo(P(bx - k2, sMid + by), P(mx + k2 * 0.8, mc + waist), P(mx, mc + waist), true, false);
            ctx.BezierTo(P(mx - k * 0.8, mc + waist), P(ax + k, pMid + ay), P(ax, pMid + ay), true, false);
        }
        g.Freeze();
        BridgeBack.Data = g;
        BridgeTint.Data = g;
        BridgeTint.Fill = Pill.Tint;
        if (Pill.SampleWallpaper && GlassSurface.Slice(Bridge, g.Bounds, true) is { } slice)
        {
            if (_neckBrush is null || !ReferenceEquals(_neckBrush.ImageSource, slice.Image))
            {
                _neckBrush = new ImageBrush(slice.Image) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
                RenderOptions.SetBitmapScalingMode(_neckBrush, BitmapScalingMode.Linear);
            }
            _neckBrush.Viewbox = slice.Viewbox;
            BridgeBack.Fill = _neckBrush;
        }
        else BridgeBack.Fill = null;
        Bridge.Opacity = Math.Clamp(S.Opacity, 0.3, 1);
        Bridge.Visibility = Visibility.Visible;
    }

    /// <summary>Preview: makes the capsule busy (a pretend call) if nothing is showing, then splits off a Caps Lock bubble.</summary>
    private void DemoSplit()
    {
        if (!PillBusy) DemoCall();
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(900);
            if (PillBusy || SatelliteShowing) ShowSatellite(null, "A", true, Lang.T("Caps Lock on"), null, 2.6);
        });
    }

    // ------------------------------------------------------------------ two live activities
    private string? _second;
    private bool _alertInBubble;

    /// <summary>
    /// Which ongoing activities the capsule and the bubble show, most important first: a screen recording, a call, a
    /// leaving time, a timer, a download, activities from scripts and apps (<paramref name="apps"/> of them), then music and the
    /// day's running kind (<see cref="DayFirst"/> says which of the two is first). The capsule takes
    /// the first; the bubble the second (when two-activity mode is on).
    /// </summary>
    internal static (string? First, string? Second) Activities(bool rec, bool call, bool timer, bool download, int apps, bool media, bool leave = false, bool day = false, bool playing = true)
    {
        var list = new List<string>(8);
        if (rec) list.Add("rec");
        if (call) list.Add("call");
        if (leave) list.Add("leave");
        if (timer) list.Add("timer");
        if (download) list.Add("download");
        if (apps > 0) list.Add("app");
        if (apps > 1) list.Add("app2");
        if (DayFirst(day, media, playing)) { list.Add("day"); day = false; }
        if (media) list.Add("media");
        if (day) list.Add("day");
        return (list.Count > 0 ? list[0] : null, list.Count > 1 ? list[1] : null);
    }

    /// <summary>Opens on this tab, if you keep it; else where it would have opened.</summary>
    internal void ExpandOn(string tab, bool keyboard = false)
    {
        var kept = ActiveTabs().Contains(tab);
        if (kept && !_expanded) _tab = tab;
        Expand(keyboard);
        if (kept && _expanded && _tab != tab) ShowTab(tab);
    }

    /// <summary>The island tab a second activity's bubble opens: its own, if you keep that tab.</summary>
    internal static string? SecondTab(string? second, IReadOnlyCollection<string> tabs)
    {
        var tab = second switch { "media" => "media", "timer" => "focus", "leave" => "calendar", "day" => "day", _ => null };
        return tab is not null && tabs.Contains(tab) ? tab : null;
    }

    /// <summary>Called by RefreshCompact with the second activity (or none): show, update or put away its bubble.</summary>
    private void SetSecond(string? second)
    {
        _second = S.TwoActivities && !_expanded && !_card && IsVisible ? second : null;
        if (_second is null)
        {
            if (SatelliteShowing && !_alertInBubble) EndSatellite();
            return;
        }
        if (_alertInBubble) return;   // an alert has the bubble; it hands it back when it ends
        ShowSecond();
    }

    private string _secondShown = "";

    private void ShowSecond()
    {
        if (_second is not { } id) return;
        var timers = Hub.Timers;
        var media = Hub.Media;
        SatKey.Visibility = Visibility.Collapsed;
        SatGlyph.Visibility = Visibility.Collapsed;
        SatText.Visibility = Visibility.Collapsed;
        SatActivity.Visibility = Visibility.Visible;
        SatRing.Visibility = id is "timer" or "leave" or "day" ?   // a download's full size is not known, so it gets no ring
            Visibility.Visible : Visibility.Collapsed;
        SatRing.SetResourceReference(Ring.InkProperty, id == "leave" ? "T.Own.calendar" : id == "day" && Hub.Day.Run is { } on ? DayLine.ColourKey(on.Kind) : "T.Own.timer");
        string tip;
        switch (id)
        {
            case "media":
                if (media.Art is { } art) { SatArt.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill }; SatActGlyph.Visibility = Visibility.Collapsed; }
                else { SatArt.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft"); SatActGlyph.Text = Glyph.Music; SatActGlyph.Visibility = Visibility.Visible; }
                SatArt.Margin = new Thickness(0);
                tip = media.IsPlaying ? Lang.F($"Playing · {media.DisplayTitle}") : Lang.F($"Paused · {media.DisplayTitle}");
                break;
            case "timer":
                SatArt.Background = null;
                SatRing.Value = timers.Mode == TimerMode.Stopwatch ? 1 : 1 - timers.Progress;
                SatActGlyph.Text = Glyph.Stopwatch;
                SatActGlyph.Visibility = Visibility.Visible;
                tip = $"{timers.ModeLabel} · {timers.Display}{(timers.Running ? "" : Lang.T(" (paused)"))}";
                break;
            case "leave":
                SatArt.Background = null;
                SatRing.Value = (_leave?.Minutes ?? 0) / (double)LeaveBy.Ahead;
                SatActGlyph.Text = Glyph.Calendar;
                SatActGlyph.Visibility = Visibility.Visible;
                tip = LeaveTip();
                break;
            case "day":
                SatArt.Background = null;
                SatRing.Value = DayDone();
                SatActGlyph.Text = GlyphDay;
                SatActGlyph.Visibility = Visibility.Visible;
                tip = DayTip();
                break;
            case "download":
                SatArt.Background = null;
                SatActGlyph.Text = Glyph.Download;
                SatActGlyph.Visibility = Visibility.Visible;
                tip = Lang.F($"Downloading · {_downloads.Active}");
                break;
            case "app" or "app2":
                tip = ShowSecondActivity(id);
                break;
            default:
                SatArt.Background = null;
                SatActGlyph.Text = "\uE720";
                SatActGlyph.Visibility = Visibility.Visible;
                tip = Lang.T("Microphone in use");
                break;
        }
        if (id is not ("app" or "app2")) SatActGlyph.SetResourceReference(TextBlock.ForegroundProperty, id == "call" ? "T.Text" : id == "day" && Hub.Day.Run is { } runs ? DayLine.ColourKey(runs.Kind) : SubjectColours.KeyFor(SatActGlyph.Text));
        Satellite.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(Satellite, tip);

        var h = CollapsedHeight;
        AlignSatellite();
        var changed = _secondShown != id;
        _secondShown = id;
        if (!SatelliteShowing || _satLeaving)
        {
            var fresh = !SatelliteShowing;
            _satLeaving = false;
            if (fresh)
            {
                Satellite.Width = h;
                SplitGap = -AlongSize(h);
                Satellite.Visibility = Visibility.Visible;
                Springs.Stop(this, SplitGapProperty);
            }
            Springs.To(this, SplitGapProperty, GapAtRest, 0.46, 0.72);
            Droplet(0.5);
        }
        else
        {
            if (Math.Abs(Satellite.Width - h) > 0.5) Springs.To(Satellite, WidthProperty, h, 0.4, 0.82);
            if (changed) Pop(SatContent, 0.8);
        }
        _satTimer?.Stop();   // stays while the activity lasts
        LayoutSplit();
    }

    private static DispatcherTimer? _twoDemo;

    /// <summary>
    /// Preview (Island settings › Preview › Two activities): runs a 3-minute countdown for eight seconds, so with music
    /// playing you see the pair (the countdown in the capsule, the music in the bubble). An active timer is left alone;
    /// afterwards the timer goes back to how it was.
    /// </summary>
    private void DemoTwo()
    {
        var t = Hub.Timers;
        if (!Hub.Media.HasTrack) Peek(Glyph.Music, Lang.T("Play some music, then try again"), 2.4);
        if (t.IsActive || _twoDemo is not null) return;
        var (mode, total) = (t.Mode, t.Total);
        t.SetCountdown(TimeSpan.FromMinutes(3));
        t.Start();
        _twoDemo = new DispatcherTimer(TimeSpan.FromSeconds(8), DispatcherPriority.Normal, (_, _) =>
        {
            _twoDemo!.Stop();
            _twoDemo = null;
            // A timer you began in these seconds is yours.
            if (t is not { Mode: TimerMode.Countdown, Label: null } || t.Total != TimeSpan.FromMinutes(3) || t.Elapsed < TimeSpan.FromSeconds(7)) return;
            t.Stop(false);
            t.Reset();
            if (mode == TimerMode.Countdown) t.SetCountdown(total); else t.SetMode(mode);
        }, Dispatcher);
        _twoDemo.Start();
    }
}
