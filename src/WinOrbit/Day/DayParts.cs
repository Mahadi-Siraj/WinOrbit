using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Day;

/// <summary>A drinking glass filled to a level. The water leans to one side and back when some is poured.</summary>
internal sealed class GlassFace : FrameworkElement
{
    private static readonly DependencyProperty WaterProperty = DependencyProperty.Register("Water", typeof(Brush), typeof(GlassFace), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty RimProperty = DependencyProperty.Register("Rim", typeof(Brush), typeof(GlassFace), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty LevelProperty = DependencyProperty.Register("Level", typeof(double), typeof(GlassFace), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty WaveProperty = DependencyProperty.Register("Wave", typeof(double), typeof(GlassFace), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    internal GlassFace()
    {
        IsHitTestVisible = false;
        SetResourceReference(WaterProperty, "T.Own.water");
        SetResourceReference(RimProperty, "T.Text2");
    }

    internal void Fill(double level, bool move)
    {
        level = Math.Clamp(level, 0, 1);
        if (!move || Motion.Intensity <= 0.01) { Rest(); SetValue(LevelProperty, level); return; }
        Springs.To(this, LevelProperty, level, 0.42, 0.68);
        Springs.Kick(this, WaveProperty, 60, 0, 0.42, 0.16);
    }

    internal void Rest()
    {
        Springs.Stop(this, LevelProperty);
        Springs.Stop(this, WaveProperty);
        SetValue(WaveProperty, 0.0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 8 || h < 8 || GetValue(WaterProperty) is not Brush water || GetValue(RimProperty) is not Brush rim) return;
        const double line = 1.8;
        double lean = w * 0.13, r = w * 0.16, top = line, bottom = h - line / 2;
        var wall = new StreamGeometry();
        using (var c = wall.Open())
        {
            c.BeginFigure(new Point(line / 2, top), true, false);
            c.LineTo(new Point(lean, bottom - r), true, true);
            c.QuadraticBezierTo(new Point(lean + 1, bottom), new Point(lean + r, bottom), true, true);
            c.LineTo(new Point(w - lean - r, bottom), true, true);
            c.QuadraticBezierTo(new Point(w - lean - 1, bottom), new Point(w - lean, bottom - r), true, true);
            c.LineTo(new Point(w - line / 2, top), true, true);
        }
        wall.Freeze();

        var level = Math.Clamp((double)GetValue(LevelProperty), 0, 1.04);
        if (level > 0.005)
        {
            var wave = Math.Clamp((double)GetValue(WaveProperty), -4, 4);
            var y = bottom - (bottom - top - 5) * level;
            var body = new StreamGeometry();
            using (var c = body.Open())
            {
                c.BeginFigure(new Point(0, y + wave), true, true);
                c.BezierTo(new Point(w * 0.33, y - wave * 1.6), new Point(w * 0.66, y + wave * 1.6), new Point(w, y - wave), false, true);
                c.LineTo(new Point(w, h), false, false);
                c.LineTo(new Point(0, h), false, false);
            }
            body.Freeze();
            dc.PushClip(wall);
            dc.PushOpacity(0.85);
            dc.DrawGeometry(water, null, body);
            dc.Pop();
            dc.Pop();
        }
        var pen = new Pen(rim, line) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, wall);
    }
}

/// <summary>The glass of the day: press it for each glass you drink. The minus under it takes one back.</summary>
internal sealed class WaterGlass : Grid
{
    private readonly GlassFace _face = new() { Width = 32, Height = 38 };
    private readonly Button _press = new() { Padding = new Thickness(8, 5, 8, 3), MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _count = WidgetLook.Data("", 11.5, "T.Text");
    private readonly Button _less;
    private int _shown = -1;

    internal WaterGlass()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _press.SetResourceReference(StyleProperty, "Button.Ghost");
        _press.Content = _face;
        _press.Click += (_, _) => Hub.Day.Sip();
        _press.KeyDown += (_, e) => { if (e.Key is Key.Subtract or Key.OemMinus or Key.Back) { Hub.Day.Unsip(); e.Handled = true; } };
        Children.Add(_press);
        _less = Ui.IconButton("\uE738", "Take one glass back", () => { Hub.Day.Unsip(); _press.Focus(); }, 20);
        _less.FontSize = 9;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _count.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(_less);
        row.Children.Add(_count);
        row.Children.Add(new Border { Width = 20 });   // keeps the number under the glass
        Children.Add(row.At(1, 0));
    }

    internal void Show(int count, int goal)
    {
        var move = _shown >= 0 && _shown != count && IsVisible;
        _shown = count;
        _face.Fill(count / (double)goal, move);
        _count.Text = $"{count}/{goal}";
        _less.Visibility = count > 0 ? Visibility.Visible : Visibility.Hidden;
        var say = Lang.F($"Water: {count} of {goal} glasses today{(count >= goal ? Lang.T(", goal reached") : "")}");
        AutomationProperties.SetName(_press, Lang.F($"{say}. Press for one more"));
        _press.ToolTip = count >= goal ? Lang.T("Goal reached. Press for one more") : Lang.T("Press for each glass of water");
    }

    internal void Rest() => _face.Rest();
}

/// <summary>One kind of time: its name, how long today and how far to its goal. Press to start it, press again to stop.</summary>
internal sealed class KindButton : Button
{
    private readonly string _kind;
    private readonly TextBlock _icon, _name, _time;
    private readonly SegmentBar _bar;
    private readonly bool _meter;
    private bool _running;

    /// <param name="meter">Off where there is no room for the bar to the goal.</param>
    internal KindButton(string kind, bool meter, double size)
    {
        _kind = kind;
        SetResourceReference(StyleProperty, "Button.Ghost");
        Padding = new Thickness(8, 5, 8, 7);
        MinWidth = 0;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var key = DayLine.ColourKey(kind);
        _icon = Ui.Icon(Glyph.Play, 10, key);
        _icon.VerticalAlignment = VerticalAlignment.Center;
        _name = WidgetLook.Caps("", 10);
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _time = WidgetLook.Big(size);
        _meter = meter;
        _bar = new SegmentBar(12, 4) { HotAbove = double.PositiveInfinity, Colour = key, Margin = new Thickness(0, 5, 0, 0) };
        var time = Ui.Grid("*,auto");
        time.Margin = new Thickness(0, 3, 0, 0);
        time.Children.Add(_time);
        time.Children.Add(_icon.At(0, 1));
        Content = new StackPanel { Children = { _name, time, _bar } };
        Click += (_, _) => Hub.Day.Toggle(_kind);
    }

    internal void Show(TimeSpan today, bool running)
    {
        var name = Hub.Day.Name(_kind);
        var goal = Math.Clamp(Hub.Day.Kind(_kind).GoalMinutes, 0, 24 * 60);
        WidgetLook.SetCaps(_name, name);
        _name.SetResourceReference(TextBlock.ForegroundProperty, running ? DayLine.ColourKey(_kind) : "T.Text2");
        _icon.Text = running ? "\uE71A" : Glyph.Play;   // a square: press to stop
        _time.Text = DayMath.Short(today);
        _bar.Visibility = !_meter ? Visibility.Collapsed : goal > 0 ? Visibility.Visible : Visibility.Hidden;
        if (goal > 0) _bar.Set(today.TotalMinutes / goal * 100);
        if (running && !_running && IsVisible) Springs.Kick(Scale(), ScaleTransform.ScaleXProperty, 0.9, 1, 0.34, 0.5);
        _running = running;
        AutomationProperties.SetName(this, Lang.F($"{name}: {DayMath.Long(today)}{(goal > 0 ? Lang.F($" of {DayMath.Long(TimeSpan.FromMinutes(goal))}") : "")} today, {(running ? Lang.T("running. Press to stop") : Lang.T("press to start"))}"));
        ToolTip = running ? Lang.F($"Stop {name}") : Lang.F($"Start {name}{(goal > 0 ? Lang.F($" · goal {DayMath.Long(TimeSpan.FromMinutes(goal))} a day") : "")}");
    }

    private ScaleTransform Scale()
    {
        if (_time.RenderTransform is ScaleTransform s && !s.IsFrozen) return s;
        _time.RenderTransformOrigin = new Point(0, 0.7);
        s = new ScaleTransform();
        System.Windows.Data.BindingOperations.SetBinding(s, ScaleTransform.ScaleYProperty, new System.Windows.Data.Binding(nameof(s.ScaleX)) { Source = s });   // one spring for both
        _time.RenderTransform = s;
        return s;
    }
}

/// <summary>The last seven days as slim stacks, one colour per kind, today at the end.</summary>
internal sealed class WeekBars : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(WeekBars), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private List<(DateTime Day, List<(string Kind, TimeSpan Time)> Times)> _days = [];

    internal WeekBars() => SetResourceReference(InkProperty, "T.Text");

    internal static List<(string Kind, TimeSpan Time)> Stack(IEnumerable<DayPiece> pieces) =>
        new[] { "study", "work", "business", DayMath.Focus }.Select(k => (k, DayMath.Time(pieces, k))).Where(t => t.Item2 > TimeSpan.Zero).ToList();

    internal void Show(DateTime today, Func<DateTime, IEnumerable<DayPiece>> pieces)
    {
        _days = Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).Select(d => (d, Stack(pieces(d)))).ToList();
        AutomationProperties.SetName(this, Lang.F($"Last seven days: {string.Join(", ", _days.Select(d => $"{d.Day:dddd} {DayMath.Long(Sum(d.Times))}"))}"));
        ToolTip = string.Join("\n", _days.Select(d => $"{d.Day:ddd}  {DayMath.Long(Sum(d.Times))}"));
        InvalidateVisual();
    }

    private static TimeSpan Sum(IEnumerable<(string, TimeSpan Time)> times) => times.Aggregate(TimeSpan.Zero, (a, t) => a + t.Time);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight - 15;
        if (_days.Count == 0 || w < 40 || h < 12) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        var most = Math.Max(2, _days.Max(d => Sum(d.Times).TotalHours));   // a first ten minutes is not a full bar
        double cell = w / 7, bar = Math.Min(10, cell * 0.5);
        var face = new Typeface(WidgetLook.Current.Data, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (var i = 0; i < _days.Count; i++)
        {
            var (day, times) = _days[i];
            double x = cell * i + (cell - bar) / 2, y = h;
            if (times.Count == 0) dc.DrawRoundedRectangle(Find("T.Track"), null, new Rect(x, h - 2.5, bar, 2.5), 1.2, 1.2);
            foreach (var (kind, time) in times)
            {
                var tall = Math.Max(2.5, time.TotalHours / most * (h - 2));
                dc.DrawRoundedRectangle(Find(DayLine.ColourKey(kind)), null, new Rect(x, Math.Max(0, y - tall), bar, Math.Max(1.5, tall - 1)), 1.6, 1.6);
                y -= tall;
            }
            var name = new FormattedText(day.ToString("ddd", CultureInfo.CurrentCulture)[..1].ToUpper(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, face, 9.5, Find(i == _days.Count - 1 ? "T.Text" : "T.Text2"), pixels);
            dc.DrawText(name, new Point(x + (bar - name.Width) / 2, h + 3));
        }
    }

    private Brush Find(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
}
