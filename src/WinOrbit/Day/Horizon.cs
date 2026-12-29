using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Day;

/// <summary>The sums of the horizon, without the drawing.</summary>
internal static class HorizonMath
{
    /// <summary>How full each part of a day was, from 0 to 1, smoothed so that blocks of time become hills.</summary>
    internal static double[] Ridge(IEnumerable<DayPiece> pieces, double firstHour, int parts)
    {
        var full = new double[parts];
        double part = (24 - firstHour) / parts;
        foreach (var p in pieces)
            for (int i = Math.Max(0, (int)((p.From.TotalHours - firstHour) / part)); i < parts && firstHour + i * part < p.To.TotalHours; i++)
            {
                double from = firstHour + i * part;
                full[i] = Math.Min(1, full[i] + Math.Max(0, Math.Min(from + part, p.To.TotalHours) - Math.Max(from, p.From.TotalHours)) / part);
            }
        var soft = new double[parts];
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 0; i < parts; i++)
            {
                double sum = 0;
                for (int k = -2; k <= 2; k++) sum += i + k >= 0 && i + k < parts ? full[i + k] : 0;
                soft[i] = sum / 5;
            }
            (full, soft) = (soft, full);
        }
        return full;
    }

    /// <summary>
    /// Where things of one width go so that each is as near as it can be to the middle it wants and none touch. <paramref name="want"/>
    /// goes from left to right; there must be room for all of them. Returns their left edges.
    /// </summary>
    internal static double[] Spread(IReadOnlyList<double> want, double size, double gap, double room)
    {
        // Without the widths in the way this is a rising line drawn through the points: neighbours that would swap share their mean.
        var runs = new List<(double Mean, int Count)>();
        for (int i = 0; i < want.Count; i++)
        {
            runs.Add((want[i] - size / 2 - i * (size + gap), 1));
            while (runs.Count > 1 && runs[^2].Mean > runs[^1].Mean)
            {
                var (a, b) = (runs[^2], runs[^1]);
                runs.RemoveRange(runs.Count - 2, 2);
                runs.Add(((a.Mean * a.Count + b.Mean * b.Count) / (a.Count + b.Count), a.Count + b.Count));
            }
        }
        double most = Math.Max(0, room - want.Count * (size + gap) + gap);
        return [.. runs.SelectMany(r => Enumerable.Repeat(Math.Clamp(r.Mean, 0, most), r.Count)).Select((x, i) => x + i * (size + gap))];
    }

    /// <summary>Which of the day's events hang: of what is over only the last few, and when not all fit the latest go too.</summary>
    internal const int Past = 2;
    internal static List<CalendarEvent> Hung(IEnumerable<CalendarEvent> events, DateTime now, int fit)
    {
        var all = events.Where(e => e.Start is not null).OrderBy(e => e.Start).ToList();
        while (all.Count(e => e.Start < now) is var over and > 0 && (over > Past || all.Count > fit)) all.RemoveAt(0);
        return all.Count > fit ? all[..Math.Max(0, fit)] : all;
    }

    /// <summary>The quarter of an hour at a place along the line, not before <paramref name="soonest"/>.</summary>
    internal static TimeSpan Quarter(double along, double firstHour, TimeSpan soonest)
    {
        double hours = firstHour + Math.Clamp(along, 0, 1) * (24 - firstHour);
        double least = Math.Ceiling(soonest.TotalHours * 4 - 1e-9), last = 24 * 4 - 1;
        return TimeSpan.FromMinutes(15 * Math.Min(last, Math.Max(least, Math.Round(hours * 4))));
    }

    /// <summary>The free time ahead that is long enough to be of use: from now (or the first hour) to the last thing planned.</summary>
    internal static List<(TimeSpan From, TimeSpan To)> Free(TimeSpan from, IEnumerable<TimeSpan> starts, TimeSpan least)
    {
        var gaps = new List<(TimeSpan, TimeSpan)>();
        foreach (var at in starts.Where(s => s > from).Order())
        {
            if (at - from >= least) gaps.Add((from, at));
            from = at;
        }
        return gaps;
    }

    /// <summary>The sun's height through the day as a part of its height at noon, for each step of <paramref name="hours"/>. 0 and less: under the horizon.</summary>
    internal static List<(double Hour, double Height)> Sun(DateTime day, double firstHour, double hours, double lat, double lon, TimeZoneInfo zone)
    {
        var way = new List<(double, double)>();
        for (double h = firstHour; h <= 24.0001; h += hours) way.Add((h, SunHeight(day.Date.AddHours(h), lat, lon, zone)));
        double noon = Math.Max(0.05, way.Max(w => w.Item2));
        return [.. way.Select(w => (w.Item1, w.Item2 / noon))];
    }

    private static double SunHeight(DateTime local, double lat, double lon, TimeZoneInfo zone) => Math.Sin(SunMath.Altitude(Utc(local, zone), lat, lon) * Math.PI / 180);

    /// <summary>Also right for the hour a clock skips in spring, which the framework refuses.</summary>
    internal static DateTime Utc(DateTime local, TimeZoneInfo zone) => DateTime.SpecifyKind(local, DateTimeKind.Utc) - zone.GetUtcOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified));
}

/// <summary>
/// The day as a landscape: the day's line is its horizon, the time you gave stands on it as hills with the days before
/// as ranges behind them, the real sun goes over, and what is planned hangs from the line at its hour.
/// </summary>
internal sealed class Horizon : Canvas
{
    internal const double Side = 72;
    private const double Zoom = 1.5, TagW = 176, TagH = 58, TagGap = 12, Under = 27 * Zoom, Fall = 70, Hang = Fall + TagH + 14;
    private const int Days = 6, Parts = 108;

    private static readonly TimeSpan Useful = TimeSpan.FromMinutes(40);

    /// <summary>A free time on the line was pressed.</summary>
    internal Action<DateTime>? Asked { get; init; }
    /// <summary>A ticket is being dragged.</summary>
    internal Action<CalendarEvent>? Carried { get; init; }
    /// <summary>The day after today that hangs at the edge was pressed.</summary>
    internal Action<DateTime>? Travel { get; init; }

    /// <summary>The day this shows.</summary>
    internal DateTime Day { get; private set; } = DateTime.Today;

    private readonly DayLine _line = new() { WhenEmpty = "", MenuFor = span => DayBoard.Menu(span) };
    private readonly Land _land;
    private readonly List<(Press Tag, RotateTransform Turn)> _tags = [];
    private List<(CalendarEvent Event, bool Later)> _hung = [];
    private double _first = 6;
    private Border? _ghost;
    private string? _landed;
    private (double Width, double First, DateTime Minute, string What) _tagged;

    /// <summary>The height of the line from the top of this element.</summary>
    internal double Ground => Math.Max(0, ActualHeight - Hang);

    internal Horizon()
    {
        _land = new Land(this);
        _line.LayoutTransform = new ScaleTransform(Zoom, Zoom);
        Children.Add(_land);
        Children.Add(_line);
        SetLeft(_line, Side);
        MouseMove += (_, e) => Point(e.GetPosition(this));
        MouseLeave += (_, _) => _land.Pointed = null;
        MouseLeftButtonUp += (_, e) => { if (!e.Handled && Slot(e.GetPosition(this)) is { } at) Asked?.Invoke(at); };
        SizeChanged += (_, _) => Place();
    }

    private void Place()
    {
        if (ActualWidth < 4 * Side) return;
        _land.Width = ActualWidth;
        _land.Height = ActualHeight;
        double high = Math.Min(230, Ground * 0.66);
        _line.Width = (ActualWidth - 2 * Side) / Zoom;
        _line.Height = Math.Max(40, (high + Under) / Zoom);
        SetTop(_line, Ground + Under - _line.Height * Zoom);
        Hangs(_now);
        _land.InvalidateVisual();
    }

    private DateTime _now = DateTime.Now;

    /// <summary>Shows a day as it is now: a day that is over with all its hills, one to come with what is planned.</summary>
    internal void Show(DateTime now, DateTime day)
    {
        (_now, Day) = (now, day.Date);
        var pieces = Hub.Day.Pieces(Day);
        var events = Island.IslandWindow.EventsOn(Hub.Store.Data.Events, Day);
        var sips = Hub.Day.Sips(Day);
        _first = DayLineMath.FirstHour(pieces.Select(p => p.From).Concat(events.Where(e => e.Time is not null).Select(e => e.Time!.Value)).Concat(sips.Select(m => TimeSpan.FromMinutes(m))), Day == now.Date ? now.TimeOfDay : TimeSpan.FromHours(6));
        _line.Elsewhere = Day != now.Date;
        _line.Show(pieces, events, sips, Reached);
        _land.Show();
        Hangs(now);
    }

    /// <summary>How far this day has come: all the way, not at all, or to now.</summary>
    private TimeSpan Reached => Day < _now.Date ? TimeSpan.FromHours(24) : Day > _now.Date ? TimeSpan.FromHours(_first) : _now.TimeOfDay;

    // ----- pointing, asking and carrying -----

    /// <summary>The time at a place, when something can still be planned there.</summary>
    private DateTime? Time(double x)
    {
        if (Day < _now.Date || ActualWidth <= 2 * Side) return null;
        var soonest = Day == _now.Date ? _now.TimeOfDay : TimeSpan.Zero;
        return soonest > TimeSpan.FromHours(23.75) ? null : Day + HorizonMath.Quarter((x - Side) / (ActualWidth - 2 * Side), _first, soonest);
    }

    /// <summary>A free place on the line to come, near enough to point at.</summary>
    private DateTime? Slot(Point p) =>
        p.Y > Ground - 130 && p.Y < Ground + Under && p.X >= X(Reached) + 8 && p.X <= ActualWidth - Side + 8 ? Time(p.X) : null;

    private void Point(Point p)
    {
        _land.Pointed = Asked is null || _ghost is not null ? null : Slot(p);
        Cursor = _land.Pointed is null ? null : System.Windows.Input.Cursors.Hand;
    }

    /// <summary>The time the box is asking about stays marked on the line.</summary>
    internal DateTime? Marked { set => _land.Marked = value; }

    /// <summary>What is carried follows the pointer, and the line says which time it would get. Returns that time.</summary>
    internal DateTime? Carry(string title, CalendarEvent? from, Point p)
    {
        if (_ghost is null)
        {
            _land.Pointed = null;
            _ghost = new Border { Width = TagW, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1.5), Padding = new Thickness(13, 10, 13, 11), IsHitTestVisible = false,
                Child = Ui.Text(title, "Text.Body", 14, FontWeights.SemiBold, "T.Text").With(t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }) };
            _ghost.SetResourceReference(Border.BackgroundProperty, "T.Popup");
            _ghost.SetResourceReference(Border.BorderBrushProperty, "T.Accent");
            SetZIndex(_ghost, 2);
            Children.Add(_ghost);
            foreach (var (tag, _) in _tags) if (ReferenceEquals(tag.Tag, from) && from is not null) tag.Opacity = 0.3;
        }
        SetLeft(_ghost, p.X - TagW / 2);
        SetTop(_ghost, p.Y - 8);
        var time = p.Y > 0 && p.Y < ActualHeight + 30 ? Time(p.X) : null;
        _ghost.Opacity = time is null ? 0.6 : 1;
        _land.Aim = time is { } t ? (t, p) : null;
        return time;
    }

    internal void PutDown(CalendarEvent? landed)
    {
        if (_ghost is null) return;
        Children.Remove(_ghost);
        _ghost = null;
        _land.Aim = null;
        foreach (var (tag, _) in _tags) tag.Opacity = 1;
        _landed = landed?.Id;
    }

    /// <summary>The line runs in from the morning, and the tickets drop as it passes them.</summary>
    internal void Arrive()
    {
        _line.DrawIn();
        if (Motion.Still) return;
        for (int i = 0; i < _tags.Count; i++)
        {
            var (tag, turn) = _tags[i];
            int wait = 200 + 70 * i;
            tag.Opacity = 0;
            turn.Angle = i % 2 == 0 ? 7 : -7;
            Springs.To(tag, OpacityProperty, 1, 0.28, Springs.Smooth, null, wait);
            Springs.To(turn, RotateTransform.AngleProperty, 0, 0.75, 0.3, null, wait);
        }
    }

    internal void Rest()
    {
        _line.Rest();
        foreach (var (tag, turn) in _tags)
        {
            Springs.Stop(tag, OpacityProperty);
            Springs.Stop(turn, RotateTransform.AngleProperty);
            (tag.Opacity, turn.Angle) = (1, 0);
        }
    }

    private double X(TimeSpan at) => Side + DayLineMath.X(at, _first, ActualWidth - 2 * Side);

    // ----- the tickets -----

    private void Hangs(DateTime now)
    {
        double room = ActualWidth - 2 * Side;
        if (room < TagW) return;
        var today = Island.IslandWindow.EventsOn(Hub.Store.Data.Events, Day);
        var later = Hub.Store.Data.Events.Where(e => e.Date.Date > Day && e.Date.Date > now.Date && !string.IsNullOrWhiteSpace(e.Title)).OrderBy(e => e.Date.Date).ThenBy(e => e.Time ?? TimeSpan.Zero).FirstOrDefault();
        int fit = (int)((room + TagGap) / (TagW + TagGap));
        _hung = [.. HorizonMath.Hung(today, Day < now.Date ? Day : now, later is null ? fit : fit - 1).Select(e => (e, false))];
        if (later is not null) _hung.Add((later, true));
        // Built anew only when something a ticket says has changed, so the focus stays where it is.
        var is24 = Hub.Settings.General.Use24Hour;
        (double, double, DateTime, string) what = (room + Ground, _first, new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0), $"{Day:d} " + string.Join('\n', _hung.Select(h => $"{h.Event.Id} {h.Event.Title} {h.Event.Date:d} {h.Event.Time}")) + is24);
        if (what == _tagged || _ghost is not null) return;
        _tagged = what;
        int focused = _tags.FindIndex(t => t.Tag.IsKeyboardFocused);
        foreach (var (tag, _) in _tags) Children.Remove(tag);
        _tags.Clear();
        var next = _hung.Where(h => h.Event.Start is { } s && s > now).Select(h => h.Event).FirstOrDefault();
        var left = HorizonMath.Spread([.. _hung.Select(h => h.Later ? room : X(h.Event.Time!.Value) - Side)], TagW, TagGap, room);
        var threads = new List<(double From, double To, bool Lit, bool Gone)>();
        for (int i = 0; i < _hung.Count; i++)
        {
            var (e, isLater) = _hung[i];
            bool gone = !isLater && e.Start is { } s && s.AddMinutes(5) < now, lit = ReferenceEquals(e, next) && !isLater;
            var turn = new RotateTransform();
            var tag = Ticket(e, now, is24, lit, gone, isLater);
            tag.Tag = e;
            tag.RenderTransformOrigin = new Point(0.5, 0);
            tag.RenderTransform = turn;
            SetLeft(tag, Side + left[i]);
            SetTop(tag, Ground + Fall);
            Children.Add(tag);
            _tags.Add((tag, turn));
            if (e.Id == _landed && !Motion.Still) Springs.Kick(turn, RotateTransform.AngleProperty, 90, 0, 0.7, 0.28);
            threads.Add((isLater ? ActualWidth - Side : X(e.Time!.Value), Side + left[i] + TagW / 2, lit, gone));
        }
        _landed = null;
        if (focused >= 0 && focused < _tags.Count) _tags[focused].Tag.Focus();
        _land.Threads = threads;
    }

    private Press Ticket(CalendarEvent e, DateTime now, bool h24, bool lit, bool gone, bool later)
    {
        string ink = lit ? "T.OnAccent" : gone ? "T.Text2" : "T.Text", soft = lit ? "T.OnAccent" : "T.Text2";
        var when = DayNow.When(e, now, h24);
        var time = later ? when : Fmt.Said(e.Start!.Value, h24);
        var top = Ui.Grid("*,auto");
        top.Children.Add(WidgetLook.Data(time, 12, soft));
        if (!later && !gone && e.Start < now.AddHours(3)) top.Children.Add(WidgetLook.Data(when, 12, soft).At(0, 1));
        var title = Ui.Text(e.Title, "Text.Body", 14, FontWeights.SemiBold, ink);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.Margin = new Thickness(0, 2, 0, 0);
        var paper = new Border { CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1) };
        paper.SetResourceReference(Border.BackgroundProperty, lit ? "T.Accent" : gone ? "T.Input" : "T.Popup");
        paper.SetResourceReference(Border.BorderBrushProperty, lit ? "T.Accent" : "T.StrokeStrong");
        var hole = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        hole.SetResourceReference(Shape.FillProperty, lit ? "T.OnAccent" : "T.Text2");
        var words = new StackPanel { Margin = new Thickness(13, 12, 13, 0), Children = { top, title } };
        var tag = new Press { Width = TagW, Height = TagH, Child = new Grid { Children = { paper, hole, words } }, ToolTip = e.Title };
        AutomationProperties.SetName(tag, $"{e.Title}, {when}");
        if (later && Travel is not null)
        {
            tag.Pressed += () => Travel(e.Date.Date);
            tag.ToolTip = Lang.F($"{e.Title}\nPress to go to that day");
            return tag;
        }
        tag.ContextMenu = Menu(e);
        tag.Pressed += () => { tag.ContextMenu.PlacementTarget = tag; tag.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; tag.ContextMenu.IsOpen = true; };
        if (Carried is null || Day < now.Date) return tag;
        tag.ToolTip = Lang.F($"{e.Title}\nDrag it to another time");
        Pull.On(tag, () => Carried(e));
        return tag;
    }

    /// <summary>What can be done with an event. It is worked out anew each time it opens: a ticket may hang for hours.</summary>
    /// <param name="whole">It stands for all the days of a thing, not for the one.</param>
    internal static ContextMenu Menu(CalendarEvent e, bool whole = false)
    {
        var menu = new ContextMenu();
        Fill(menu, e, DateTime.Now, whole);
        menu.Opened += (_, _) => Fill(menu, e, DateTime.Now, whole);
        return menu;
    }

    private static void Fill(ContextMenu menu, CalendarEvent e, DateTime now, bool all)
    {
        menu.Items.Clear();
        e = DayBoard.Now(e);
        void Item(string text, Action act)
        {
            var i = new MenuItem { Header = text };
            i.Click += (_, _) => act();
            menu.Items.Add(i);
        }
        if (e.Start is { } s)
        {
            void Move(string text, DateTime to) { if (to > now && to.Date == s.Date || to.Date == s.Date.AddDays(1) && to.TimeOfDay == s.TimeOfDay) Item(text, () => DayBoard.Plan(e.Title, to, e)); }
            Move(Lang.T("15 minutes earlier"), s.AddMinutes(-15));
            Move(Lang.T("15 minutes later"), s.AddMinutes(15));
            Move(Lang.T("An hour later"), s.AddHours(1));
            Move(Lang.T("A day later"), s.AddDays(1));
        }
        if (Hub.Settings.Island is { Enabled: true } i && i.Modules.Contains("calendar")) Item(Lang.T("Open the calendar"), () => Hub.Island.OpenTab("calendar"));
        if (e.Date.Date > now.Date)
        {
            var whole = RunwayMath.Whole(Hub.Store.Data.Events, e);
            var counted = RunwayMath.Dates(Hub.Store.Data.Events, now).Any(d => whole.Contains(d.Event));
            Item(counted ? Lang.T("Don't count down to it") : Lang.T("Count down to it"), () => { RunwayMath.Count(Hub.Store.Data.Events, e, !counted, DateTime.Today); Hub.Store.SaveData(); });
        }
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        var days = all ? RunwayMath.Whole(Hub.Store.Data.Events, e) : [e];
        Item(days.Count > 1 ? Lang.F($"Remove all {days.Count} days") : Lang.T("Remove"), () => DayBoard.Remove(days));
    }

    /// <summary>What does not move: the ranges of the days before, the sun's way and the sun, and the threads.</summary>
    private sealed class Land : FrameworkElement
    {
        private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Land), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        // The sun looks the same in every theme.
        private static readonly Color SunLight = Color.FromRgb(0xFF, 0xC9, 0x66);
        private readonly Horizon _of;
        private readonly int[] _moonInts = new int[MoonFace.Side * MoonFace.Side];
        private readonly WriteableBitmap _moon = new(MoonFace.Side, MoonFace.Side, 96, 96, PixelFormats.Pbgra32, null);
        private List<(DateTime Day, double[] Ridge)> _ranges = [];
        private List<(double Hour, double Height)> _way = [];
        private double _sun, _moonUp;
        private bool _moonDrawn;
        private List<(TimeSpan From, TimeSpan To)> _free = [];
        private List<(double Hour, int Chance)> _rain = [];

        /// <summary>The free time under the pointer.</summary>
        internal DateTime? Pointed { get; set { if (field == value) return; field = value; InvalidateVisual(); } }
        internal DateTime? Marked { get; set { if (field == value) return; field = value; InvalidateVisual(); } }
        /// <summary>Where what is carried would hang, and where it is.</summary>
        internal (DateTime Time, Point At)? Aim { get; set { field = value; InvalidateVisual(); } }

        internal List<(double From, double To, bool Lit, bool Gone)> Threads { private get; set { field = value; InvalidateVisual(); } } = [];

        internal Land(Horizon of)
        {
            _of = of;
            IsHitTestVisible = false;
            SetResourceReference(InkProperty, "T.Text");
        }

        internal void Show()
        {
            var (day, first, now) = (_of.Day, _of._first, _of._now);
            var plans = Island.IslandWindow.EventsOn(Hub.Store.Data.Events, day).Where(e => e.Time is not null).Select(e => e.Time!.Value);
            _free = day < now.Date ? [] : HorizonMath.Free(_of.Reached, plans, Useful);
            _rain = !Hub.Weather.Enabled || Hub.Weather.Last is not { } sky ? [] :
                [.. sky.Hours.Where(h => h.Time.Date == day && h.Time > now.AddHours(-1) && h.RainChance >= 40).Select(h => (h.Time.TimeOfDay.TotalHours, h.RainChance))];
            _ranges = [.. Enumerable.Range(1, Days).Select(i => day.AddDays(-i)).Select(d => (d, HorizonMath.Ridge(Hub.Day.Pieces(d), first, Parts))).Where(r => r.Item2.Max() > 0.01)];
            var zone = TimeZoneInfo.Local;
            var (lat, lon) = Skylight.Skylight.Over(Here.Place is { } p ? (p.Lat, p.Lon) : null, zone);
            _way = HorizonMath.Sun(day, first, 0.25, lat, lon, zone);
            _sun = day == now.Date ? Between(_way, now.TimeOfDay.TotalHours) : -1;
            _moonUp = 0;
            if (_sun <= 0 && day == now.Date)
            {
                var night = new Skylight.SkyMath(DateTime.UtcNow, lat, lon);
                _moonUp = Math.Sin(night.Moon.Height * Math.PI / 180);
                if (_moonUp > 0 && MoonFace.Ready(() => Dispatcher.BeginInvoke(Show)))
                {
                    MoonFace.Light(_moonInts, night.Ahead, night.South);
                    _moon.WritePixels(new Int32Rect(0, 0, MoonFace.Side, MoonFace.Side), _moonInts, MoonFace.Side * 4, 0);
                    _moonDrawn = true;
                }
            }
            InvalidateVisual();
        }

        private static double Between(List<(double Hour, double Height)> way, double hour)
        {
            int i = way.FindIndex(w => w.Hour >= hour);
            if (i <= 0) return way[Math.Max(i, 0)].Height;
            var (a, b) = (way[i - 1], way[i]);
            return a.Height + (b.Height - a.Height) * (hour - a.Hour) / (b.Hour - a.Hour);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, ground = _of.Ground, sky = ground - 26;
            if (w < 4 * Side || sky < 60 || _way.Count == 0) return;
            var ink = (GetValue(InkProperty) as SolidColorBrush)?.Color ?? Colors.Gray;
            Brush Ink(double alpha) { var b = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), ink.R, ink.G, ink.B)); b.Freeze(); return b; }
            double Hour(double h) => _of.X(TimeSpan.FromHours(h));

            // The sun's way over the land, and the sun where it is now.
            dc.PushClip(new RectangleGeometry(new Rect(0, -200, w, ground + 200)));
            foreach (var (h, up) in _way)
                if (up > 0.03) dc.DrawEllipse(Ink(h <= _of.Reached.TotalHours ? 0.5 : 0.26), null, new Point(Hour(h), ground - up * sky), 1.4, 1.4);
            double x = Hour(_of.Reached.TotalHours);
            if (_sun > -0.08)
            {
                var at = new Point(x, ground - _sun * sky);
                var glow = new RadialGradientBrush { GradientStops = { new(Color.FromArgb(0x90, SunLight.R, SunLight.G, SunLight.B), 0), new(Color.FromArgb(0x2C, SunLight.R, SunLight.G, SunLight.B), 0.4), new(Color.FromArgb(0, SunLight.R, SunLight.G, SunLight.B), 1) } };
                glow.Freeze();
                dc.DrawEllipse(glow, null, at, 110, 110);
                var body = new SolidColorBrush(SunLight); body.Freeze();
                dc.DrawEllipse(body, null, at, 17, 17);
            }
            else if (_moonUp > 0 && _moonDrawn) dc.DrawImage(_moon, new Rect(x - 21, ground - _moonUp * sky * 0.8 - 21, 42, 42));

            // Hours when rain is likely, denser the likelier.
            if (_rain.Count > 0 && TryFindResource("T.Own.water") is Brush water)
            {
                var drop = new Pen(water, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                drop.Freeze();
                double hour = Hour(_of._first + 1) - Hour(_of._first);
                dc.PushOpacity(0.7);
                foreach (var (at, chance) in _rain)
                    for (int k = 0; k < chance / 12; k++)
                    {
                        // Spread evenly without a grid, and the same each time it is drawn.
                        double u = (k * 0.618 + at * 0.37) % 1, v = (k * 0.414 + at * 0.73) % 1;
                        Point top = new(Hour(at) + u * hour, ground - sky * (0.9 - v * 0.42));
                        dc.DrawLine(drop, top, top + new Vector(-4, 13));
                    }
                dc.Pop();
            }

            // The days before, the oldest farthest away.
            double tall = Math.Min(130, sky * 0.42);
            for (int i = _ranges.Count - 1; i >= 0; i--)
            {
                var ridge = _ranges[i].Ridge;
                double back = 5 + i * 9, step = (w - 2 * Side) / Parts;
                var range = new StreamGeometry();
                using (var c = range.Open())
                {
                    c.BeginFigure(new Point(0, ground), true, true);
                    c.LineTo(new Point(0, ground - back * 0.4), false, false);
                    var points = new List<Point>(Parts);
                    for (int k = 0; k < Parts; k++) points.Add(new Point(Side + (k + 0.5) * step, ground - back * 0.4 - ridge[k] * (tall + back)));
                    c.PolyLineTo(points, false, true);
                    c.LineTo(new Point(w, ground - back * 0.4), false, true);
                    c.LineTo(new Point(w, ground), false, false);
                }
                range.Freeze();
                dc.DrawGeometry(Ink(0.075 - i * 0.008), null, range);
            }
            dc.Pop();

            // The line goes on to the edge of the screen on the side of the morning.
            var fade = new LinearGradientBrush(Color.FromArgb(0, ink.R, ink.G, ink.B), Color.FromArgb(0xB3, ink.R, ink.G, ink.B), 0);
            fade.Freeze();
            dc.DrawRectangle(fade, null, new Rect(0, ground - 1.5, Side, 3));

            // How long each free time is.
            var face = new Typeface(WidgetLook.Current.Data, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            FormattedText Words(string text, double size, Brush brush) => new(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, pixels);
            var second = TryFindResource("T.Text2") as Brush ?? Ink(0.7);
            foreach (var (from, to) in _free)
            {
                double a = _of.X(from), b = _of.X(to);
                var words = Words(Lang.F($"{Fmt.Length((int)(to - from).TotalMinutes)} free"), 12, second);
                if (words.Width + 26 < b - a) dc.DrawText(words, new Point((a + b - words.Width) / 2, ground - 28));
            }

            // The time under the pointer, the one that is asked about, and the one that what is carried would get.
            var accent = TryFindResource("T.Accent") as Brush ?? Brushes.Gray;
            if ((Aim?.Time ?? Marked ?? Pointed) is { } point && point.Date == _of.Day)
            {
                bool sure = Aim is not null || Marked is not null;
                double at = _of.X(point.TimeOfDay);
                var time = Words((sure ? "" : "+ ") + Fmt.Said(point, Hub.Settings.General.Use24Hour), 15, TryFindResource("T.Text") as Brush ?? second);
                double pole = 64, left = Math.Clamp(at - time.Width / 2, Side, w - Side - time.Width);
                var pen = new Pen(accent, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                pen.Freeze();
                dc.DrawLine(pen, new Point(at, ground), new Point(at, ground - pole));
                dc.DrawEllipse(accent, null, new Point(at, ground), 5, 5);
                var back = TryFindResource("T.Popup") as Brush ?? Brushes.Black;
                dc.DrawRoundedRectangle(back, null, new Rect(left - 11, ground - pole - 28, time.Width + 22, 28), 14, 14);
                dc.DrawText(time, new Point(left, ground - pole - 14 - time.Height / 2));
                if (Aim is { } aim)
                {
                    var thread = new StreamGeometry();
                    using (var c = thread.Open())
                    {
                        Point a = new(at, ground + 7), b = new(aim.At.X, aim.At.Y - 8);
                        double bend = Math.Abs(b.Y - a.Y) / 2;
                        c.BeginFigure(a, false, false);
                        c.BezierTo(new Point(a.X, a.Y + bend), new Point(b.X, b.Y - bend), b, true, true);
                    }
                    thread.Freeze();
                    dc.DrawGeometry(null, pen, thread);
                }
            }

            foreach (var (from, to, lit, gone) in Threads)
            {
                var thread = new StreamGeometry();
                using (var c = thread.Open())
                {
                    Point a = new(from, ground + 7), b = new(to, ground + Fall + 8);
                    c.BeginFigure(a, false, false);
                    c.BezierTo(new Point(a.X, a.Y + 34), new Point(b.X, b.Y - 34), b, true, true);
                }
                thread.Freeze();
                var pen = new Pen(lit ? accent : Ink(gone ? 0.25 : 0.5), 1.4);
                pen.Freeze();
                dc.DrawGeometry(null, pen, thread);
            }
        }
    }
}
