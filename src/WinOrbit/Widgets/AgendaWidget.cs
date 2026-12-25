using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>What is next in the island's calendar, each event a ticket. The stub with the time tears off when it starts; a quarter of an hour later the ticket goes.</summary>
internal sealed class AgendaWidget : WidgetView
{
    /// <summary>How long a ticket stays once its event has started.</summary>
    internal static readonly TimeSpan Stay = TimeSpan.FromMinutes(15);
    private const double Gap = 7, Notch = 5, Round = 10;

    private readonly DayPulse _pulse;
    private readonly Grid _body = new();
    private readonly Dictionary<string, FrameworkElement> _stubs = [];
    private List<Ticket> _shown = [];
    private Size _size;

    /// <summary>One event as it is shown. <paramref name="Stub"/> is the big line of the stub, <paramref name="Under"/> the small one.</summary>
    internal sealed record Ticket(string Id, string Title, string Stub, string Under, string When, bool Now, bool Next);

    public AgendaWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_body);
        _pulse = new DayPulse(Dispatcher, Look);
        SizeChanged += (_, _) => { if (Running) Build(); };
        Build();
    }

    protected override void OnStart() => _pulse.Start();
    protected override void OnStop() => _pulse.Stop();
    protected internal override void Click() => Hub.Island.OpenTab("calendar");

    /// <summary>The events to come, soonest first, with what started a moment ago before them.</summary>
    internal static List<Ticket> Coming(IEnumerable<CalendarEvent> all, DateTime now, bool h24)
    {
        var left = all.Where(e => e.Start is { } s ? s + Stay > now : e.Date.Date >= now.Date)
            .OrderBy(e => e.Date.Date).ThenBy(e => e.Time ?? TimeSpan.MinValue).ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        // What to be on time for: the first with a time today, else simply the first that has not started.
        var next = left.Find(e => e.Start is { } s && s > now && s.Date == now.Date) ?? left.Find(e => e.Start is not { } s || s > now);
        return [.. left.Select(e => Of(e, now, h24, e == next))];
    }

    private static Ticket Of(CalendarEvent e, DateTime now, bool h24, bool next)
    {
        int days = (e.Date.Date - now.Date).Days;
        var day = days switch { 0 => Lang.T("Today"), 1 => Lang.T("Tomorrow"), < 7 => Fmt.On(e.Date, "dddd"), _ => Fmt.On(e.Date, "ddd d MMM") };
        if (e.Start is not { } start)
            return new(e.Id, e.Title, Fmt.On(e.Date, "d MMM"), days < 7 ? day : Fmt.On(e.Date, "dddd"), days < 2 ? Lang.T("All day") : Lang.F($"in {days} days"), false, next);
        var time = Fmt.Said(start, h24);
        if (start <= now) return new(e.Id, e.Title, Lang.T("Now"), time, (int)(now - start).TotalMinutes is var gone and > 0 ? Lang.F($"{gone} min ago") : Lang.T("Just started"), true, false);
        var wait = (int)Math.Ceiling((start - now).TotalMinutes);
        var when = e.TravelMinutes > 0 && days == 0 && start.AddMinutes(-e.TravelMinutes) is var leave && leave > now ? Lang.F($"Leave by {Fmt.Said(leave, h24)}")
            : wait < 60 ? Lang.F($"in {wait} min")
            : days == 0 ? wait % 60 == 0 ? Lang.F($"in {wait / 60} h") : Lang.F($"in {wait / 60} h {wait % 60} min")
            : days == 1 ? Lang.F($"in {(wait + 30) / 60} h") : Lang.F($"in {days} days");
        return new(e.Id, e.Title, time, day, when, false, next);
    }

    /// <summary>How many tickets fit in <paramref name="height"/>, and how high each is.</summary>
    internal static (int Count, double Height) Fit(double height, int waiting)
    {
        int room = Math.Max(1, (int)((height + Gap) / (44 + Gap)));
        int n = Math.Clamp(waiting, 1, room);
        return (n, Math.Clamp((height + Gap) / Math.Max(n, Math.Min(room, 2)) - Gap, 30, 58));
    }

    private void Look()
    {
        var now = Coming(Hub.Store.Data.Events, DateTime.Now, Hub.Settings.General.Use24Hour);
        if (_size == RenderSize && now.SequenceEqual(_shown)) return;
        var torn = now.Where(t => t.Now && _shown.Exists(o => o.Id == t.Id && !o.Now) && _stubs.ContainsKey(t.Id)).Select(t => _stubs[t.Id]).ToList();
        if (torn.Count == 0 || Motion.Intensity <= 0.01) { Build(); return; }
        int falling = torn.Count;
        foreach (var stub in torn) Tear(stub, () => { if (--falling == 0) Build(); });
    }

    /// <summary>The stub comes off at the bottom first, swings and drops.</summary>
    private static void Tear(FrameworkElement stub, Action done)
    {
        var turn = new RotateTransform();
        var fall = new TranslateTransform();
        stub.RenderTransformOrigin = new Point(1, 0);
        stub.RenderTransform = new TransformGroup { Children = { turn, fall } };
        Motion.To(turn, RotateTransform.AngleProperty, 16, 260, Motion.EaseOut, () =>
        {
            Motion.To(fall, TranslateTransform.XProperty, -14, 420, Motion.EaseOut);
            Motion.To(fall, TranslateTransform.YProperty, 46, 420, Motion.EaseInOut);
            Motion.To(stub, OpacityProperty, 0, 420, Motion.EaseInOut, done);
        });
    }

    private void Build()
    {
        var before = _shown;
        _shown = Coming(Hub.Store.Data.Events, DateTime.Now, Hub.Settings.General.Use24Hour);
        _size = RenderSize;
        _stubs.Clear();
        _body.Children.Clear();
        double width = ActualWidth > 0 ? ActualWidth : Instance.Width - 2 * Inset, height = ActualHeight > 0 ? ActualHeight : Instance.Height - 2 * Inset;
        var more = WidgetLook.Data("", 11);
        var head = WidgetLook.Head("Agenda", more);
        head.VerticalAlignment = VerticalAlignment.Top;
        _body.Children.Add(head);
        const double top = 24;
        height = Math.Max(30, height - top);
        width = Math.Max(60, width);
        bool upright = width < 200 && height >= 84;
        var (count, each) = upright ? (1, Math.Min(height, 150)) : Fit(height, _shown.Count);
        if (_shown.Count > count) more.Text = $"+{_shown.Count - count}";

        if (_shown.Count == 0) _body.Children.Add(Blank(width, each, top));
        // The first one has gone: the rest move up into its place.
        bool up = before.Count > 0 && _shown.Count > 0 && before[0].Id != _shown[0].Id && before.Exists(b => b.Id == _shown[0].Id) && Motion.Intensity > 0.01;
        for (int i = 0; i < Math.Min(count, _shown.Count); i++)
        {
            var row = Draw(_shown[i], width, each, upright);
            row.Margin = new Thickness(0, top + i * (each + Gap), 0, 0);
            _body.Children.Add(row);
            if (!up) continue;
            var move = new TranslateTransform(0, each + Gap);
            row.RenderTransform = move;
            Motion.To(move, TranslateTransform.YProperty, 0, 420 + 60 * i, Motion.Settle);
        }
        AutomationProperties.SetName(this, _shown.Count == 0 ? Lang.T("Agenda. Nothing planned")
            : Lang.F($"Agenda. {string.Join("; ", _shown.Take(count).Select(t => $"{t.Title}, {t.Under} {t.Stub}"))}"));
    }

    private Canvas Draw(Ticket t, double w, double h, bool upright)
    {
        string ink = t.Next ? "T.OnAccent" : "T.Text", soft = t.Next ? "T.OnAccent" : "T.Text2";
        double cut = upright ? 50 : Math.Min(92, w * 0.34);   // how much of the ticket is the stub
        double bodyW = upright ? w : w - cut, bodyH = upright ? h - cut : h, stubW = upright ? w : cut, stubH = upright ? cut : h;
        var row = new Canvas { Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };

        var title = Ui.Text(t.Title, "Text.Body", 13, FontWeights.SemiBold, ink);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = upright && bodyH > 66 ? TextWrapping.Wrap : TextWrapping.NoWrap;
        title.MaxHeight = upright ? Math.Max(18, bodyH - 34) : 20;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 10, 0), Children = { title } };
        if (h >= 38) words.Children.Add(WidgetLook.Data(t.When, 10.5, soft));
        var body = Piece(words, bodyW, bodyH, t.Next, upright, after: !upright);
        Canvas.SetLeft(body, upright ? 0 : cut);
        row.Children.Add(body);

        var big = WidgetLook.Data(t.Stub, t.Stub.Length > 8 ? 12 : 13.5, t.Now ? "T.Accent" : ink);
        big.FontWeight = FontWeights.SemiBold;
        var figures = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { big } };
        if (stubH >= 38) figures.Children.Add(WidgetLook.Data(t.Under, 10, t.Now ? "T.Text2" : soft).With(x => x.HorizontalAlignment = HorizontalAlignment.Center));
        big.HorizontalAlignment = HorizontalAlignment.Center;
        var fit = new Viewbox { StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(6, 0, 6, 0), Child = figures };
        // Torn off: its place says so in plain letters.
        FrameworkElement stub = t.Now ? new Grid { Width = stubW, Height = stubH, Children = { fit } } : Piece(fit, stubW, stubH, t.Next, upright, after: upright);
        if (upright) Canvas.SetTop(stub, bodyH);
        row.Children.Add(stub);
        if (t.Now) return row;
        _stubs[t.Id] = stub;

        var holes = new Line { StrokeThickness = 1.6, StrokeDashArray = [0.1, 2.6], StrokeDashCap = PenLineCap.Round, Opacity = t.Next ? 0.65 : 1 };
        (holes.X1, holes.Y1, holes.X2, holes.Y2) = upright ? (Notch + 5, bodyH, w - Notch - 5, bodyH) : (cut, Notch + 5, cut, h - Notch - 4);
        holes.SetResourceReference(Shape.StrokeProperty, t.Next ? "T.OnAccent" : "T.Text3");
        row.Children.Add(holes);
        return row;
    }

    /// <summary>One half of a ticket with its words. <paramref name="after"/>: the half that follows the perforation.</summary>
    private static Grid Piece(FrameworkElement words, double w, double h, bool lit, bool upright, bool after)
    {
        var paper = new Path { Data = Paper(w, h, upright, after) };
        paper.SetResourceReference(Shape.FillProperty, lit ? "T.Accent" : "T.Input");
        if (!lit) { paper.StrokeThickness = 1; paper.SetResourceReference(Shape.StrokeProperty, "T.Stroke"); }
        return new Grid { Width = w, Height = h, Children = { paper, words } };
    }

    /// <summary>Two rounded corners, and two bitten off by the punch where the halves meet.</summary>
    internal static Geometry Paper(double w, double h, bool upright, bool after)
    {
        double a = upright ? h : w, b = upright ? w : h, r = Math.Min(Round, Math.Min(a, b) / 2), n = Math.Min(Notch, Math.Min(a, b) / 4);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(r, 0), true, true);
            c.LineTo(new Point(a - n, 0), true, false);
            c.ArcTo(new Point(a, n), new Size(n, n), 0, false, SweepDirection.Counterclockwise, true, false);
            c.LineTo(new Point(a, b - n), true, false);
            c.ArcTo(new Point(a - n, b), new Size(n, n), 0, false, SweepDirection.Counterclockwise, true, false);
            c.LineTo(new Point(r, b), true, false);
            c.ArcTo(new Point(0, b - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(0, r), true, false);
            c.ArcTo(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
        }
        var m = after ? new Matrix(-1, 0, 0, 1, a, 0) : Matrix.Identity;
        if (upright) m.Append(new Matrix(0, 1, 1, 0, 0, 0));
        g.Transform = new MatrixTransform(m);
        g.Freeze();
        return g;
    }

    /// <summary>An empty roll: one ticket in outline.</summary>
    private static Grid Blank(double w, double h, double top)
    {
        var edge = new Rectangle { RadiusX = Round, RadiusY = Round, StrokeThickness = 1, StrokeDashArray = [3, 3] };
        edge.SetResourceReference(Shape.StrokeProperty, "T.Text3");
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 10, 0) };
        words.Children.Add(Ui.Text(Lang.T("Nothing planned"), "Text.Body", 13, FontWeights.SemiBold, "T.Text"));
        words.Children.Add(Ui.Text(Lang.T("Click to add something"), "Text.Caption", 11.5).With(t => t.TextWrapping = TextWrapping.Wrap));
        return new Grid { Width = w, Height = Math.Max(h, 46), Margin = new Thickness(0, top, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Children = { edge, words } };
    }
}
