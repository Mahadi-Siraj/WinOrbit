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
        if (!move || Motion.Still) { Rest(); SetValue(LevelProperty, level); return; }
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

/// <summary>One tracker in little room: its name, its number and how far to its goal. A press does what is usual for it.</summary>
internal sealed class KindButton : Button
{
    private readonly DayKind _kind;
    private readonly TextBlock _icon, _name, _big;
    private readonly SegmentBar _bar;
    private readonly bool _meter;
    private bool _running;

    /// <summary>A menu is about to open. Without it there is none, and the one of what is behind opens.</summary>
    internal Action<ContextMenu>? MenuOpening { init { ContextMenu = new ContextMenu(); ContextMenuOpening += (_, _) => { ContextMenu.Items.Clear(); TrackerDesk.Menu(ContextMenu, _kind, DateTime.Today, k => TrackerDesk.Ask(k, DateTime.Today)); value?.Invoke(ContextMenu); }; } }

    /// <param name="meter">Off where there is no room for the bar to the goal.</param>
    internal KindButton(DayKind kind, bool meter, double size)
    {
        _kind = kind;
        SetResourceReference(StyleProperty, "Button.Ghost");
        Padding = new Thickness(8, 5, 8, 7);
        MinWidth = 0;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var key = DayLine.ColourKey(kind.Id);
        _icon = Ui.Icon(Glyph.Play, 10, key);
        _icon.VerticalAlignment = VerticalAlignment.Center;
        _name = WidgetLook.Caps("", 10);
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        // Values and money are longer than a time.
        _big = WidgetLook.Big(kind.Measure is Trackers.Number or Trackers.Money ? size * 0.8 : size);
        _big.TextTrimming = TextTrimming.CharacterEllipsis;
        _meter = meter;
        _bar = new SegmentBar(12, 4) { HotAbove = double.PositiveInfinity, Colour = key, Margin = new Thickness(0, 5, 0, 0) };
        var value = Ui.Grid("*,auto");
        value.Height = size * 1.34;
        value.Margin = new Thickness(0, 3, 0, 0);
        _big.VerticalAlignment = VerticalAlignment.Bottom;
        value.Children.Add(_big);
        value.Children.Add(_icon.At(0, 1));
        Content = new StackPanel { Children = { _name, value, _bar } };
        Click += (_, _) => TrackerDesk.Press(_kind);
    }

    internal void Show()
    {
        var s = Hub.Day.State(_kind, DateTime.Today);
        WidgetLook.SetCaps(_name, s.Name);
        _name.SetResourceReference(TextBlock.ForegroundProperty, s.Running ? DayLine.ColourKey(_kind.Id) : "T.Text2");
        var (icon, act) = TrackerTile.Act(s);
        _icon.Text = icon;
        _big.Text = s.Big;
        var aims = Trackers.Goal(_kind, false) > 0 && _kind.Measure is not (Trackers.Number or Trackers.Money) || _kind.Measure == Trackers.Tick;
        _bar.Visibility = !_meter ? Visibility.Collapsed : aims ? Visibility.Visible : Visibility.Hidden;
        if (aims) _bar.Set(s.Level * 100);
        if (s.Running && !_running && IsVisible) Springs.Kick(Scale(), ScaleTransform.ScaleXProperty, 0.9, 1, 0.34, 0.5);
        _running = s.Running;
        AutomationProperties.SetName(this, $"{s.Say}. {act}");
        ToolTip = $"{s.Say}\n{Lang.Capital(act)}";
    }

    private ScaleTransform Scale()
    {
        if (_big.RenderTransform is ScaleTransform s && !s.IsFrozen) return s;
        _big.RenderTransformOrigin = new Point(0, 0.7);
        s = new ScaleTransform();
        System.Windows.Data.BindingOperations.SetBinding(s, ScaleTransform.ScaleYProperty, new System.Windows.Data.Binding(nameof(s.ScaleX)) { Source = s });   // one spring for both
        _big.RenderTransform = s;
        return s;
    }
}

/// <summary>This week as slim stacks, one colour per kind, today's letter in a pill and nothing yet over the days to come.</summary>
internal sealed class WeekBars : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(WeekBars), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private List<(DateTime Day, List<(string Kind, TimeSpan Time)> Times)> _days = [];
    private DateTime _today;

    internal WeekBars() => SetResourceReference(InkProperty, "T.Text");

    /// <summary>A day was pressed. Null: the week is only to look at.</summary>
    internal Action<DateTime>? Picked { get; init { field = value; Cursor = value is null ? null : Cursors.Hand; } }

    /// <summary>The day that stands out; today when it is none of these.</summary>
    internal DateTime Chosen { get; set { if (field == value) return; field = value; InvalidateVisual(); } }

    /// <summary>All the time in the days shown.</summary>
    internal TimeSpan Total => _days.Aggregate(TimeSpan.Zero, (a, d) => a + Sum(d.Times));

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (Picked is null || _days.Count == 0 || ActualWidth <= 0) return;
        e.Handled = true;
        Picked(_days[Math.Clamp((int)(e.GetPosition(this).X / ActualWidth * _days.Count), 0, _days.Count - 1)].Day);
    }

    /// <summary>The time per kind in the order of your list. What is no longer on it comes after, focus blocks last.</summary>
    internal static List<(string Kind, TimeSpan Time)> Stack(IReadOnlyCollection<DayPiece> pieces, IReadOnlyList<string> order)
    {
        int Place(string kind) => kind == DayMath.Focus ? int.MaxValue : order.TakeWhile(k => k != kind).Count();
        return pieces.Select(p => p.Kind).Distinct().OrderBy(Place).ThenBy(k => k, StringComparer.Ordinal).Select(k => (k, DayMath.Time(pieces, k))).Where(t => t.Item2 > TimeSpan.Zero).ToList();
    }

    /// <summary>The seven days of the week <paramref name="today"/> is in.</summary>
    internal static IEnumerable<DateTime> Days(DateTime today, DayOfWeek first) => Enumerable.Range(0, 7).Select(i => Trackers.WeekOf(today, first).AddDays(i));

    internal void Show(DateTime today, Func<DateTime, IReadOnlyCollection<DayPiece>> pieces)
    {
        var order = Hub.Day.KindIds;
        _today = today.Date;
        _days = Days(today, Fmt.FirstDay).Select(d => (d, d > _today ? [] : Stack(pieces(d), order))).ToList();
        var gone = _days.Where(d => d.Day <= _today).ToList();
        AutomationProperties.SetName(this, Lang.F($"This week: {string.Join(", ", gone.Select(d => $"{d.Day:dddd} {DayMath.Long(Sum(d.Times))}"))}"));
        ToolTip = string.Join("\n", gone.Select(d => $"{d.Day:ddd}  {DayMath.Long(Sum(d.Times))}"));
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
        var lit = _days.Any(d => d.Day == Chosen) ? Chosen : Picked is null ? _today : DateTime.MinValue;
        for (var i = 0; i < _days.Count; i++)
        {
            var (day, times) = _days[i];
            double x = cell * i + (cell - bar) / 2, y = h;
            if (day == lit && Picked is not null) dc.DrawRoundedRectangle(Find("T.Track"), null, new Rect(cell * i + 3, 0, cell - 6, ActualHeight), 6, 6);
            if (times.Count == 0 && day <= _today) dc.DrawRoundedRectangle(Find("T.Track"), null, new Rect(x, h - 2.5, bar, 2.5), 1.2, 1.2);
            foreach (var (kind, time) in times)
            {
                var tall = Math.Max(2.5, time.TotalHours / most * (h - 2));
                dc.DrawRoundedRectangle(Find(DayLine.ColourKey(kind)), null, new Rect(x, Math.Max(0, y - tall), bar, Math.Max(1.5, tall - 1)), 1.6, 1.6);
                y -= tall;
            }
            var name = new FormattedText(day.ToString("ddd", CultureInfo.CurrentCulture)[..1].ToUpper(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, face, 9.5, Find(day == lit ? "T.Text" : "T.Text2"), pixels);
            var at = new Point(x + (bar - name.Width) / 2, h + 2);
            if (day == _today) DrawToday(dc, name, at);
            else dc.DrawText(name, at);
        }
    }

    /// <summary>Today's letter, cut out of a solid pill. A bar only says that a day has time on it, so without this the one busy day looks like today.</summary>
    private void DrawToday(DrawingContext dc, FormattedText name, Point at)
    {
        name.SetFontWeight(FontWeights.Bold);
        var middle = new Point(at.X + name.Width / 2, at.Y + name.Baseline - 3.4);
        var pill = new RectangleGeometry(new Rect(middle.X - 8, middle.Y - 6.5, 16, 13), 4.5, 4.5);
        dc.DrawGeometry(Find("T.Text"), null, Geometry.Combine(pill, name.BuildGeometry(at), GeometryCombineMode.Exclude, null));
    }

    private Brush Find(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
}
