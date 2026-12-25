using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Widgets;

/// <summary>
/// The prayer times on the sun's real path over the chosen place: the line is how high the sun stands through the day, the
/// thin line across is the horizon, and every prayer sits where the sun is at its time. Redrawn once a minute.
/// </summary>
internal sealed class PrayerWidget : WidgetView
{
    internal const double Narrow = 230, Low = 230;
    private readonly DispatcherTimer _minute = new(DispatcherPriority.Background);
    private readonly SunPath _path = new() { Margin = new Thickness(0, 2, 0, 8) };
    private readonly Grid _body = new();

    public PrayerWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_body);
        _minute.Tick += (_, _) => { Show(); Arm(); };
        SizeChanged += (_, _) => { if (Running) Show(); };
        Show();
    }

    protected override void OnStart() { Show(); Arm(); }
    protected override void OnStop() => _minute.Stop();

    private void Arm()
    {
        _minute.Interval = TimeSpan.FromMilliseconds(60_050 - DateTime.Now.TimeOfDay.TotalMilliseconds % 60_000);
        _minute.Start();
    }

    private double Across => ActualWidth > 0 ? ActualWidth + 2 * Inset : Instance.Width;
    private double Down => ActualHeight > 0 ? ActualHeight + 2 * Inset : Instance.Height;

    private void Show()
    {
        _body.Children.Clear();
        _body.RowDefinitions.Clear();
        var now = DateTime.Now;
        var (_, next) = Prayers.Around(now);
        if (Here.Place is not { } place || Prayers.On(now) is not { } times || next is not { } coming)
        {
            var why = Here.Place is null ? Lang.T("Choose a place in Settings › Your place.") : Lang.T("The sun does not rise or set here today.");
            Add(WidgetLook.Head("Prayer times"), GridLength.Auto);
            Add(Ui.Text(why, "Text.Caption", 12.5).With(t => t.VerticalAlignment = VerticalAlignment.Center), new GridLength(1, GridUnitType.Star));
            AutomationProperties.SetName(this, Lang.F($"Prayer times. {why}"));
            return;
        }

        var name = PrayerTimes.Name(coming.Prayer, coming.At.DayOfWeek);
        var left = PrayerTimes.In(coming.At - now);
        AutomationProperties.SetName(this, Lang.F($"Prayer times. {name} at {Prayers.Time(coming.At)}, {left}"));
        _path.Set(times, coming.At, place.Lat, place.Lon, now);

        if (Across < Narrow)
        {
            Add(WidgetLook.Head(name), GridLength.Auto);
            Add(WidgetLook.Big(Down < 150 ? 24 : 32).With(t => t.Text = Prayers.Time(coming.At)), GridLength.Auto);
            Add(WidgetLook.Data(left), GridLength.Auto);
            if (Down >= 130) Add(_path, new GridLength(1, GridUnitType.Star));
            return;
        }

        Add(WidgetLook.Head($"{name} {Prayers.Time(coming.At)}", WidgetLook.Data(left)), GridLength.Auto);
        Add(_path, new GridLength(1, GridUnitType.Star));
        if (Down < Low) { Add(Columns(times, coming.At), GridLength.Auto); return; }
        foreach (var row in Rows(times, coming.At)) Add(row, GridLength.Auto);
        var hijri = PrayerTimes.Hijri(now, Hub.Settings.Prayer.HijriShift)?.Text;
        var foot = WidgetLook.Data(hijri is null ? place.Name : $"{hijri} · {place.Name}", 11, "T.Text3");
        foot.Margin = new Thickness(0, 8, 0, 0);
        Add(foot, GridLength.Auto);
    }

    private void Add(UIElement e, GridLength height)
    {
        _body.RowDefinitions.Add(new RowDefinition { Height = height });
        Grid.SetRow(e, _body.RowDefinitions.Count - 1);
        _body.Children.Add(e);
    }

    /// <summary>The five prayers side by side, name over time.</summary>
    private static UniformGrid Columns(DateTime[] times, DateTime next)
    {
        var g = new UniformGrid { Rows = 1 };
        foreach (var (name, at, on) in Five(times, next))
        {
            var cell = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            cell.Children.Add(Ui.Text(name, "Text.Caption", 11, on ? FontWeights.SemiBold : null, on ? "T.Text" : "T.Text2").With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
            cell.Children.Add(WidgetLook.Data(Prayers.Time(at), 11, on ? "T.Text" : "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; if (on) t.FontWeight = FontWeights.SemiBold; }));
            g.Children.Add(cell);
        }
        return g;
    }

    /// <summary>The five prayers under each other, the next one marked.</summary>
    private static IEnumerable<UIElement> Rows(DateTime[] times, DateTime next)
    {
        foreach (var (name, at, on) in Five(times, next))
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.Children.Add(Ui.Text(name, "Text.Body", 13, on ? FontWeights.SemiBold : null, on ? "T.Text" : "T.Text2"));
            g.Children.Add(WidgetLook.Data(Prayers.Time(at), 12.5, on ? "T.Text" : "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Right; t.VerticalAlignment = VerticalAlignment.Center; if (on) t.FontWeight = FontWeights.SemiBold; }));
            yield return g;
        }
    }

    private static IEnumerable<(string Name, DateTime At, bool Next)> Five(DateTime[] times, DateTime next) =>
        times.Select((at, i) => (Prayer: (Prayer)i, at)).Where(t => t.Prayer != Prayer.Sunrise)
            .Select(t => (PrayerTimes.Name(t.Prayer, t.at.DayOfWeek), t.at, t.at == next));

    protected internal override void Click() { if (Here.Place is null) Open(); }
    public override void BuildMenu(ItemCollection items) => items.Add(Item("Place, method and corrections…", Open));
    private static void Open() => App.Current.ShowSetting("settings", "Your place");
}

/// <summary>The sun's height through one day as a line, the prayers on it and the sun where it is now.</summary>
internal sealed class SunPath : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(SunPath), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty AccentProperty = DependencyProperty.Register("Accent", typeof(Brush), typeof(SunPath), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private const int Steps = 96;
    private const double Edge = 7;   // room for the sun's glow at the top and the ends

    private DateTime[] _times = [];
    private DateTime _next, _now, _day;
    private double _lat, _lon;
    private readonly double[] _height = new double[Steps + 1];

    public SunPath()
    {
        SetResourceReference(InkProperty, "T.Text");
        SetResourceReference(AccentProperty, "T.Accent");
        IsHitTestVisible = false;
        MinHeight = 24;
    }

    public void Set(DateTime[] times, DateTime next, double lat, double lon, DateTime now)
    {
        if (_day != now.Date || _lat != lat || _lon != lon)
        {
            (_day, _lat, _lon) = (now.Date, lat, lon);
            for (var i = 0; i <= Steps; i++) _height[i] = Height(_day.AddDays((double)i / Steps));
        }
        (_times, _next, _now) = (times, next, now);
        InvalidateVisual();
    }

    private new double Height(DateTime local) => SunMath.Altitude(local.ToUniversalTime(), _lat, _lon);

    protected override void OnRender(DrawingContext dc)
    {
        if (_times.Length == 0 || ActualWidth < 40 || ActualHeight < 16 || GetValue(InkProperty) is not Brush ink || GetValue(AccentProperty) is not Brush accent) return;
        double top = _height.Max(), bottom = _height.Min(), w = ActualWidth - 2 * Edge, h = ActualHeight - 2 * Edge;
        if (top - bottom < 1) return;
        double Y(double a) => Edge + (top - a) / (top - bottom) * h;
        double X(DateTime t) => Edge + Math.Clamp((t - _day).TotalDays, 0, 1) * w;
        Point At(DateTime t) => new(X(t), Y(Height(t)));

        var horizon = Math.Round(Y(0)) + 0.5;
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(new Point(Edge, Y(_height[0])), false, false);
            for (var i = 1; i <= Steps; i++) c.LineTo(new Point(Edge + w * i / Steps, Y(_height[i])), true, true);
        }
        line.Freeze();
        var thin = new Pen(ink, 1); thin.Freeze();
        var path = new Pen(ink, 1.6) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; path.Freeze();

        dc.PushOpacity(0.22); dc.DrawLine(thin, new Point(0, horizon), new Point(ActualWidth, horizon)); dc.Pop();
        // Day over the horizon, night under it, fainter.
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, Math.Max(0, horizon))));
        dc.PushOpacity(0.8); dc.DrawGeometry(null, path, line); dc.Pop(); dc.Pop();
        dc.PushClip(new RectangleGeometry(new Rect(0, horizon, ActualWidth, Math.Max(0, ActualHeight - horizon))));
        dc.PushOpacity(0.3); dc.DrawGeometry(null, path, line); dc.Pop(); dc.Pop();

        for (var i = 0; i < _times.Length; i++)
        {
            if ((Prayer)i == Prayer.Sunrise || _times[i].Date != _day) continue;
            if (_times[i] == _next) dc.DrawEllipse(accent, null, At(_times[i]), 4, 4);
            else dc.DrawEllipse(ink, null, At(_times[i]), 2.4, 2.4);
        }

        var up = Height(_now) > SunMath.Rise;
        var sun = At(_now);
        var warm = ColorMath.ForMode(Color.FromRgb(0xFF, 0xB4, 0x3C), Hub.Theme.IsDark);
        if (up)
        {
            var glow = new RadialGradientBrush(Color.FromArgb(0x90, warm.R, warm.G, warm.B), Color.FromArgb(0, warm.R, warm.G, warm.B)); glow.Freeze();
            dc.DrawEllipse(glow, null, sun, 13, 13);
            var fill = new SolidColorBrush(warm); fill.Freeze();
            dc.DrawEllipse(fill, null, sun, 5, 5);
        }
        else
        {
            // Below the horizon only its outline is left.
            var ring = new SolidColorBrush(warm); ring.Freeze();
            var pen = new Pen(ring, 1.5); pen.Freeze();
            dc.DrawEllipse(null, pen, sun, 4.5, 4.5);
        }
    }
}
