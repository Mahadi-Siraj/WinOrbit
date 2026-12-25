using System.Globalization;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Day;

internal static class RunwayMath
{
    /// <summary>Further away than this nothing is counted down to.</summary>
    internal const int Far = 365;
    /// <summary>Dates this close to one another crowd each other.</summary>
    private const int Close = 3, Crowd = 3;

    /// <summary>
    /// The days worth counting down to, the soonest first: what you asked for, and of the rest what does not come round again
    /// and again. Tomorrow already hangs on the day's line, so it is here only when asked for. Several days of one thing count
    /// once, to the first of them: a holiday that has begun is nothing to count down to.
    /// </summary>
    internal static List<(CalendarEvent Event, int Days)> Dates(IEnumerable<CalendarEvent> events, DateTime today)
    {
        today = today.Date;
        int Until(CalendarEvent e) => (e.Date.Date - today).Days;
        var found = new List<CalendarEvent>();
        foreach (var same in events.Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Title)).GroupBy(e => e.Title.Trim(), StringComparer.CurrentCultureIgnoreCase))
        {
            if (same.All(e => Until(e) is < 1 or > Far)) continue;
            found.AddRange(Runs(same.Where(e => e.Countdown == true)).Select(r => r[0]));
            if (Rounds(same.Where(e => Until(e) is > 0 and <= Far))) continue;
            // Weeks of it at an hour are a habit; weeks of whole days are a holiday.
            if (Runs(same).FirstOrDefault(r => Until(r[0]) is > 1 and <= Far && r.All(e => e.Countdown is null && !e.AtTimeOnly) && (r.Count < 15 || r[0].Time is null)) is { } run) found.Add(run[0]);
        }
        return [.. found.Where(e => Until(e) is > 0 and <= Far).OrderBy(e => e.Date.Date).ThenBy(e => e.Time ?? TimeSpan.Zero).Select(e => (e, Until(e)))];
    }

    /// <summary>One thing that lasts for days is kept as one event a day: these are the stretches without a day between.</summary>
    private static List<List<CalendarEvent>> Runs(IEnumerable<CalendarEvent> same)
    {
        var runs = new List<List<CalendarEvent>>();
        foreach (var e in same.OrderBy(e => e.Date.Date).ThenBy(e => e.Time ?? TimeSpan.Zero))
            if (runs.Count > 0 && (e.Date.Date - runs[^1][^1].Date.Date).Days <= 1) runs[^1].Add(e); else runs.Add([e]);
        return runs;
    }

    /// <summary>All the days of the thing that <paramref name="e"/> is one day of.</summary>
    internal static List<CalendarEvent> Whole(IEnumerable<CalendarEvent> events, CalendarEvent e) =>
        Runs(events.Where(o => o is not null && string.Equals(o.Title?.Trim(), e.Title.Trim(), StringComparison.CurrentCultureIgnoreCase))).FirstOrDefault(r => r.Contains(e)) ?? [e];

    /// <summary>
    /// Turns the countdown on or off for all the days of a thing. What has begun already, or goes on at an hour for weeks, is
    /// counted down to on the one day that was chosen.
    /// </summary>
    internal static void Count(IEnumerable<CalendarEvent> events, CalendarEvent e, bool on, DateTime today)
    {
        var whole = Whole(events, e);
        var one = on && (whole[0].Date.Date <= today.Date || whole.Count > 14 && whole[0].Time is not null);
        foreach (var day in one ? [e] : whole) day.Countdown = on;
    }

    /// <summary>A lesson every week comes round, and so do five days of work at nine, twice. Three days of a fair in a row do not.</summary>
    private static bool Rounds(IEnumerable<CalendarEvent> same)
    {
        var runs = Runs(same);
        return runs.Count > 2 || runs.Count > 1 && runs.All(r => r.Count > 2 && r[0].Time is not null);
    }

    /// <summary>Which are shown when not all fit: those you asked for before the rest, then the soonest.</summary>
    internal static List<(CalendarEvent Event, int Days)> Shown(List<(CalendarEvent Event, int Days)> dates, int fit) =>
        [.. dates.OrderBy(d => d.Event.Countdown != true).ThenBy(d => d.Days).Take(Math.Max(0, fit)).OrderBy(d => d.Days)];

    /// <summary>Where a day lies between now (0) and the furthest (1): like a road seen from where you stand, what is near takes most of it.</summary>
    internal static double At(double days, int most) => most < 1 ? 0 : Math.Clamp(Math.Log(1 + Math.Max(0, days) / 3) / Math.Log(1 + most / 3.0), 0, 1);

    /// <summary>The stretches where at least three dates stand close together.</summary>
    internal static List<(int From, int To, int Count)> Crowded(IEnumerable<int> days)
    {
        var found = new List<(int From, int To, int Count)>();
        var run = new List<int>();
        void End() { if (run.Count >= Crowd) found.Add((run[0], run[^1], run.Count)); run.Clear(); }
        foreach (var d in days.Order())
        {
            if (run.Count > 0 && d - run[^1] > Close) End();
            run.Add(d);
        }
        End();
        return found;
    }

    /// <summary>The size of a figure: the nearer the day, the bigger it stands.</summary>
    internal static double Size(double at) => 44 - 18 * Math.Clamp(at, 0, 1);

    /// <summary>"in 12 days" as a figure and its word. Within a day and a half it says the hours.</summary>
    internal static (string Figure, string Word) Left(CalendarEvent e, int days, DateTime now)
    {
        if (e.Start is { } s && (s - now).TotalHours is > 0 and < 36 and var hours)
            return ($"{Math.Ceiling(hours):0}", Math.Ceiling(hours) <= 1 ? Lang.T("hour") : Lang.T("hours"));
        return days == 1 ? ("1", Lang.T("day")) : ($"{days}", Lang.T("days"));
    }
}

/// <summary>
/// The road ahead: a dotted line from today to the furthest date, a dot for a day, with what is coming standing on it.
/// What is near is big and has room, what is far is small, and where dates crowd the line glows.
/// </summary>
internal sealed class Runway : Canvas
{
    private const double Wide = 138, Gap = 14, Line = 28, Fall = 24, Tall = 142;
    private const int Most = 6;

    /// <summary>A date was pressed.</summary>
    internal required Action<DateTime> Travel { get; init; }

    private readonly Road _road = new();
    private string _drawn = "-";
    private List<CalendarEvent> _events = [];
    private bool _still = true;

    internal Runway()
    {
        Height = Tall;
        Children.Add(_road);
        AutomationProperties.SetName(this, Lang.T("Coming up"));
        SizeChanged += (_, e) => { if (e.WidthChanged) Draw(DateTime.Now); };
    }

    internal void Show(IEnumerable<CalendarEvent> events, DateTime now)
    {
        _events = [.. events];
        Draw(now);
    }

    private void Draw(DateTime now)
    {
        var all = RunwayMath.Dates(_events, now);
        var shown = RunwayMath.Shown(all, Math.Min(Most, (int)((ActualWidth + Gap) / (Wide + Gap))));
        // Drawn anew only when it would look different, so the focus stays where it is.
        var says = shown.Select(d => (d.Event, d.Days, Left: RunwayMath.Left(d.Event, d.Days, now))).ToList();
        var crowds = RunwayMath.Crowded(all.Select(d => d.Days));
        var what = $"{ActualWidth} {now:d} " + string.Join('\n', says.Select(d => $"{d.Event.Id} {d.Event.Title} {d.Event.Date:d} {d.Event.Time} {d.Left}")) + string.Join(' ', crowds);
        if (what == _drawn) return;
        _drawn = what;
        var focus = Children.OfType<Press>().FirstOrDefault(p => p.IsKeyboardFocusWithin)?.Tag as string;
        foreach (var old in Children.OfType<Press>().ToList()) Children.Remove(old);
        _road.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (shown.Count == 0) return;

        int far = shown[^1].Days;
        double way = ActualWidth - Wide / 2;   // the furthest stands with all of its label on the page
        double X(double days) => RunwayMath.At(days, far) * way;
        var left = HorizonMath.Spread([.. shown.Select(d => X(d.Days))], Wide, Gap, ActualWidth);
        for (int i = 0; i < shown.Count; i++)
        {
            var post = Post(says[i].Event, says[i].Left, RunwayMath.At(shown[i].Days, far), now);
            SetLeft(post, left[i]);
            SetTop(post, Line + Fall);
            Children.Add(post);
            if (_still) Motion.Enter(post, 8, 260 + 60 * i);
            if (says[i].Event.Id == focus) post.Focus();
        }
        _still = false;
        (_road.Width, _road.Height) = (ActualWidth, Tall);
        _road.Show(way, far, [.. shown.Select((d, i) => (X(d.Days), left[i] + Wide / 2))], [.. crowds.Where(c => c.From <= far).Select(c => (X(c.From), X(Math.Min(c.To, far)), Lang.F($"{c.Count} dates in {c.To - c.From + 1} days")))], X);
    }

    private Press Post(CalendarEvent e, (string Figure, string Word) left, double at, DateTime now)
    {
        var size = RunwayMath.Size(at);
        var figure = WidgetLook.Big(size).With(t => t.Text = left.Figure);
        var word = Ui.Text(left.Word, "Text.Caption", 13, null, "T.Text2");
        word.VerticalAlignment = VerticalAlignment.Bottom;
        word.Margin = new Thickness(5, 0, 0, size * 0.17);
        var title = Ui.Text(e.Title.Trim(), "Text.Body", 14, FontWeights.SemiBold);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextAlignment = TextAlignment.Center;
        var date = Lang.Capital(Fmt.On(e.Date, "ddd d MMM"));
        var post = new Press
        {
            Width = Wide, CornerRadius = new CornerRadius(10), Tag = e.Id, ToolTip = Lang.F($"{e.Title.Trim()}\n{date}. Press to go to that day"),
            Child = new StackPanel { Children = { new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 46, Children = { figure.With(f => f.VerticalAlignment = VerticalAlignment.Bottom), word } }, title } }
        };
        AutomationProperties.SetName(post, Lang.F($"{e.Title.Trim()}, {left.Figure} {left.Word} left, {date}"));
        post.Pressed += () => Travel(e.Date.Date);
        post.ContextMenu = Horizon.Menu(e);
        return post;
    }

    /// <summary>The line itself.</summary>
    private sealed class Road : FrameworkElement
    {
        private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Road), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        private static readonly DependencyProperty HotProperty = DependencyProperty.Register("Hot", typeof(Brush), typeof(Road), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        private double _way;
        private int _far;
        private List<(double At, double Label)> _posts = [];
        private List<(double From, double To, string Says)> _crowds = [];
        private Func<double, double> _x = d => d;

        internal Road()
        {
            IsHitTestVisible = false;
            SetResourceReference(InkProperty, "T.Text");
            SetResourceReference(HotProperty, "T.Own.calendar");
        }

        internal void Show(double way, int far, List<(double, double)> posts, List<(double, double, string)> crowds, Func<double, double> x)
        {
            (_way, _far, _posts, _crowds, _x) = (way, far, posts, crowds, x);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (GetValue(InkProperty) is not Brush ink || GetValue(HotProperty) is not Brush hot) return;
            dc.PushOpacity(0.5);
            double last = -9;
            for (int d = 1; d <= _far; d++)
            {
                var x = _x(d);
                if (x - last < 4.5) continue;
                last = x;
                dc.DrawEllipse(ink, null, new Point(x, Line), 1.1, 1.1);
            }
            var thread = new Pen(ink, 1);
            foreach (var (at, label) in _posts)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(at, Line + 5), false, false);
                    c.BezierTo(new Point(at, Line + 20), new Point(label, Line + 8), new Point(label, Line + Fall + 3), true, false);
                }
                dc.DrawGeometry(null, thread, g);
            }
            dc.Pop();
            var face = new Typeface((FontFamily)GetValue(TextBlock.FontFamilyProperty), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            foreach (var (from, to, says) in _crowds)
            {
                dc.PushOpacity(0.35);
                dc.DrawRoundedRectangle(hot, null, new Rect(from - 7, Line - 7, to - from + 14, 14), 7, 7);
                dc.Pop();
                var words = new FormattedText(says, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, 12, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(words, new Point(Math.Clamp((from + to - words.Width) / 2, 0, Math.Max(0, ActualWidth - words.Width)), Line - 11 - words.Height));
            }
            dc.DrawEllipse(ink, null, new Point(3, Line), 3, 3);   // today
            foreach (var (at, _) in _posts) dc.DrawEllipse(null, new Pen(hot, 2.5), new Point(at, Line), 4.5, 4.5);
        }
    }
}
