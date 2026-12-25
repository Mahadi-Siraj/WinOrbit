using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Launcher;

namespace WinOrbit.Widgets;

/// <summary>The days until something as a field of lights, one a day. Every midnight one goes out; the last one is the day itself.</summary>
internal sealed class CountdownWidget : WidgetView
{
    private readonly DispatcherTimer _midnight = new(DispatcherPriority.Background);
    private readonly Grid _body = new();
    private readonly DayField _field = new();
    private TextBlock? _under;
    private string _date = "";
    private DateTime _built;

    public CountdownWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_body);
        _midnight.Tick += (_, _) => { if (_built != DateTime.Today) Build(); Arm(); };
        SizeChanged += (_, _) => { if (Running) Build(); };
        _field.Looking += day => { if (_under is not null) _under.Text = day is { } d ? Day(d) : _date; };
        Build();
    }

    protected override void OnStart() { Build(); Arm(); }
    protected override void OnStop() => _midnight.Stop();

    private void Arm()
    {
        var now = DateTime.Now;
        // An hour at most: on the night the clocks change, midnight is not as far away as it looks.
        var left = now.Date.AddDays(1) - now + TimeSpan.FromSeconds(1);
        _midnight.Interval = left < TimeSpan.FromHours(1) ? left : TimeSpan.FromHours(1);
        _midnight.Start();
    }

    internal static (DateTime From, DateTime To)? Span(IDictionary<string, string> options, DateTime today)
    {
        string Opt(string key) => options.TryGetValue(key, out var v) ? v : "";
        return Span(Opt("date"), Opt("from"), Opt("yearly") == "1", today, Opt("title"));
    }

    /// <summary>
    /// The day counted to and the day it started from, as kept in the options. A yearly one moves on when its day is over:
    /// to the same date, or for Ramadan and the Eids to where the moon's calendar puts them.
    /// </summary>
    internal static (DateTime From, DateTime To)? Span(string date, string from, bool yearly, DateTime today, string title = "")
    {
        if (!Read(date, out var to)) return null;
        var kept = Read(from, out var start) ? start : DateTime.MinValue;
        if (kept == DateTime.MinValue || start > to) start = today < to ? today : to;
        if (!yearly || to >= today) return (start, to);
        var next = to;
        for (var y = today.Year; next < today; y++) next = new DateTime(y, to.Month, Math.Min(to.Day, DateTime.DaysInMonth(y, to.Month)));
        if (PlanCommand.Feast(title, to)?.Date == to && PlanCommand.Feast(title, today) is { } feast) next = feast.Date;
        var last = next.AddYears(-1);
        return (kept > last && kept <= today ? kept : last, next);   // lit again since the last one, or a whole year

        static bool Read(string s, out DateTime d) => DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
    }

    /// <summary>The big figure and the word beside it.</summary>
    internal static (string Figure, string Word) Say(int left) => left switch
    {
        0 => (Lang.T("Today"), ""), 1 => ("1", Lang.T("day")), -1 => ("1", Lang.T("day ago")), < 0 => ($"{-left}", Lang.T("days ago")), _ => ($"{left}", Lang.T("days"))
    };

    private static string Day(DateTime d) => Services.Fmt.On(d, d.Year == DateTime.Today.Year ? "ddd d MMM" : "ddd d MMM yyyy");

    private void Build()
    {
        _body.Children.Clear();
        _body.RowDefinitions.Clear();
        _body.ColumnDefinitions.Clear();
        var today = _built = DateTime.Today;
        var title = Instance.Opt("title");
        if (Span(Instance.Options, today) is not { } span)
        {
            _under = null;
            var ask = Ui.Text(Lang.T("Click to choose what you are waiting for."), "Text.Caption", 12.5).With(t => t.VerticalAlignment = VerticalAlignment.Center);
            Row(WidgetLook.Head("Countdown"), GridLength.Auto);
            Row(ask, new GridLength(1, GridUnitType.Star));
            AutomationProperties.SetName(this, Lang.F($"Countdown. {ask.Text}"));
            return;
        }

        var left = (span.To - today).Days;
        var (figure, word) = Say(left);
        _date = Day(span.To);
        double across = ActualWidth > 0 ? ActualWidth + 2 * Inset : Instance.Width, down = ActualHeight > 0 ? ActualHeight + 2 * Inset : Instance.Height;
        bool wide = across >= 280 && down < 230, tall = down >= 230;
        var name = WidgetLook.Caps(title.Length > 0 ? title : "Countdown", 10.5, "T.Text");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var big = WidgetLook.Big(left == 0 ? wide || tall ? 34 : 26 : wide ? 46 : tall ? 54 : 34);
        big.Text = figure;
        var unit = WidgetLook.Data(word, 12);
        unit.Margin = new Thickness(6, 0, 0, wide || tall ? 7 : 4);
        unit.VerticalAlignment = VerticalAlignment.Bottom;
        var count = new StackPanel { Orientation = Orientation.Horizontal, Children = { big, unit } };
        _under = WidgetLook.Data(_date, 11);
        _field.Set(span.From, span.To, today, centred: wide);
        if (wide)
        {
            _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
            _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            count.Margin = new Thickness(0, 6, 0, 4);
            foreach (var e in new UIElement[] { name, count, _under }) words.Children.Add(e);
            _body.Children.Add(words);
            _field.Margin = new Thickness(0);
            _body.Children.Add(_field.At(0, 1));
        }
        else
        {
            Row(name, GridLength.Auto);
            _field.Margin = new Thickness(0, 10, 0, tall ? 12 : 6);
            Row(_field, new GridLength(1, GridUnitType.Star));
            if (tall)
            {
                var foot = new Grid { Children = { count, _under } };
                _under.HorizontalAlignment = HorizontalAlignment.Right;
                _under.VerticalAlignment = VerticalAlignment.Bottom;
                _under.Margin = new Thickness(0, 0, 0, 7);
                Row(foot, GridLength.Auto);
            }
            else Row(count, GridLength.Auto);
        }
        ToolTip = null;
        AutomationProperties.SetName(this, Lang.F($"Countdown. {(title.Length > 0 ? title + ", " : "")}{figure}{(word.Length > 0 ? " " + word : "")}, {_date}"));
    }

    private void Row(UIElement e, GridLength height)
    {
        _body.RowDefinitions.Add(new RowDefinition { Height = height });
        Grid.SetRow(e, _body.RowDefinitions.Count - 1);
        _body.Children.Add(e);
    }

    /// <summary>What a countdown keeps for a name and a day.</summary>
    internal static void Keep(IDictionary<string, string> options, string title, DateTime day, DateTime today)
    {
        string Text(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        // Only a new day starts the field again; a new name leaves the lights that have gone out.
        if (Span(options, today)?.To != day) options["from"] = Text(today);
        options["title"] = title;
        if (Span(options, today)?.To != day) options["date"] = Text(day);
    }

    private void Ask()
    {
        var has = Span(Instance.Options, DateTime.Today);
        var was = has is { } h ? $"{Instance.Opt("title")} {h.To.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}".Trim() : "";
        if (Dialogs.Prompt("Countdown", "What and when, for example “Physics exam 12 June”", was, "Count down") is not { Length: > 0 } typed) return;
        if (PlanCommand.NamedDay(typed, DateTime.Now) is not { } found)
        {
            Dialogs.Message("No day found", "Write a name and a day, like “Trip 3 March”, “Exam next friday” or “Birthday 2027-05-09”.");
            return;
        }
        Keep(Instance.Options, found.Title, found.Date, DateTime.Today);
        Save();
        Build();
    }

    protected internal override void Click() { if (Instance.Opt("date").Length == 0) Ask(); }

    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Item("What and when…", Ask));
        if (Instance.Opt("date").Length == 0) return;
        var yearly = Instance.Opt("yearly") == "1";
        items.Add(Item("Every year", () => { Instance.Options["yearly"] = yearly ? "" : "1"; Save(); Build(); }, yearly));
        items.Add(Item("Light all the days again", () => { Instance.Options["from"] = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); Save(); Build(); }));
    }
}

/// <summary>One light for every day of a span: out when it has passed, today's in the accent colour, the last one a ring around the day itself.</summary>
internal sealed class DayField : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(DayField), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty AccentProperty = DependencyProperty.Register("Accent", typeof(Brush), typeof(DayField), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private const double Least = 7.5, Most = 24;
    private DateTime _from, _to, _today;
    private int _pointed = -1;
    private bool _centred;

    /// <summary>The day under the pointer, or null when it has left.</summary>
    internal event Action<DateTime?>? Looking;

    public DayField()
    {
        SetResourceReference(InkProperty, "T.Text");
        SetResourceReference(AccentProperty, "T.Accent");
    }

    internal void Set(DateTime from, DateTime to, DateTime today, bool centred) { (_from, _to, _today, _centred, _pointed) = (from, to, today, centred, -1); InvalidateVisual(); }

    /// <summary>
    /// How the lights lie in a space: how many days each stands for (one, or whole weeks when there are too many), how many
    /// there are, in how many columns, and how far apart.
    /// </summary>
    internal static (int Each, int Lights, int Columns, double Step) Lay(int days, double width, double height)
    {
        days = Math.Max(1, days);
        var room = Math.Max(1, (int)(width / Least) * (int)(height / Least));
        var each = 1;
        while ((days + each - 1) / each > room) each = each == 1 ? 7 : each + 7;
        var lights = (days + each - 1) / each;
        var (columns, step) = (1, 0.0);
        for (var c = 1; c <= lights; c++)
        {
            var s = Math.Min(width / c, height / ((lights + c - 1) / c));
            if (s > step) (columns, step) = (c, s);
        }
        return (each, lights, columns, Math.Min(step, Most));
    }

    private (int Each, int Lights, int Columns, double Step, double Left, double Top) Placed()
    {
        var (each, lights, columns, step) = Lay((_to - _from).Days + 1, ActualWidth, ActualHeight);
        var rows = (lights + columns - 1) / columns;
        return (each, lights, columns, step, _centred ? (ActualWidth - columns * step) / 2 : -step * 0.19, (ActualHeight - rows * step) / 2);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed || ActualWidth < 10) return;
        var (each, lights, columns, step, left, top) = Placed();
        var at = e.GetPosition(this);
        int x = (int)Math.Floor((at.X - left) / step), y = (int)Math.Floor((at.Y - top) / step), i = y * columns + x;
        Point(x < 0 || y < 0 || x >= columns || i >= lights ? -1 : i, each);
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Point(-1, 1);

    private void Point(int light, int each)
    {
        if (light == _pointed) return;
        _pointed = light;
        Looking?.Invoke(light < 0 ? null : Min(_from.AddDays(light * each), _to));
        InvalidateVisual();
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 10 || ActualHeight < 6 || GetValue(InkProperty) is not Brush ink || GetValue(AccentProperty) is not Brush accent) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var (each, lights, columns, step, left, top) = Placed();
        var ring = new Pen(accent, Math.Max(1.2, step * 0.11)); ring.Freeze();
        for (var i = 0; i < lights; i++)
        {
            var c = new Point(left + (i % columns + 0.5) * step, top + (i / columns + 0.5) * step);
            DateTime first = _from.AddDays(i * each), last = Min(first.AddDays(each - 1), _to);
            var r = step * (i == _pointed ? 0.42 : 0.31);
            if (i == lights - 1)
            {
                dc.DrawEllipse(null, ring, c, step * 0.36, step * 0.36);
                if (_today >= _to) dc.DrawEllipse(accent, null, c, step * 0.2, step * 0.2);
            }
            else if (_today >= first && _today <= last)
            {
                // A halo as well as the colour: the accent can be as white as the rest.
                dc.PushOpacity(0.32); dc.DrawEllipse(accent, null, c, step * 0.58, step * 0.58); dc.Pop();
                dc.DrawEllipse(accent, null, c, step * 0.36, step * 0.36);
            }
            else if (last < _today) { dc.PushOpacity(0.28); dc.DrawEllipse(ink, null, c, r * 0.5, r * 0.5); dc.Pop(); }
            else { dc.PushOpacity(0.88); dc.DrawEllipse(ink, null, c, r, r); dc.Pop(); }
        }
    }
}
