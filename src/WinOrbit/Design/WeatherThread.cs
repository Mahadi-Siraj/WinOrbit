using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Design;

/// <summary>
/// The next day as one line: its height and its colour are the temperature, nights are shaded, and rain stands under it as
/// high as it is likely. Or the week: a bar from each day's lowest to its highest temperature, all on one scale. The
/// pointer (or the arrow keys) looks along it; <see cref="Looking"/> tells the page which hour or day to show.
/// </summary>
internal sealed class WeatherThread : FrameworkElement
{
    internal static readonly Color Rain = Color.FromRgb(0x5A, 0xA9, 0xFF);
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(WeatherThread), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((WeatherThread)d)._shape = null));
    private static readonly DependencyProperty SoftProperty = DependencyProperty.Register("Soft", typeof(Brush), typeof(WeatherThread), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((WeatherThread)d)._shape = null));
    private static readonly DependencyProperty GrownProperty = DependencyProperty.Register("Grown", typeof(double), typeof(WeatherThread), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly Typeface Face = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private const double Side = 15, Foot = 15, Head = 15;

    private IReadOnlyList<WeatherHour> _hours = [];
    private IReadOnlyList<WeatherDay> _days = [];
    private bool _week, _h24, _fahrenheit;
    private DrawingGroup? _shape, _words;
    private Point[] _line = [];
    private int _at = -1;

    /// <summary>The hour or day under the pointer, counted from now; -1 when it is let go.</summary>
    public event Action<int>? Looking;

    public WeatherThread()
    {
        SetResourceReference(InkProperty, "T.Text");
        SetResourceReference(SoftProperty, "T.Text2");
        MinHeight = 58;
        SnapsToDevicePixels = true;
        SizeChanged += (_, _) => _shape = null;
        MouseMove += (_, e) => Look(Nearest(e.GetPosition(this).X, ActualWidth, Count, _week));
        MouseLeave += (_, _) => { if (!IsKeyboardFocused) Look(-1); };
        LostKeyboardFocus += (_, _) => { if (!IsMouseOver) Look(-1); };
        KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right or Key.Home or Key.End or Key.Escape) || Count == 0) return;
            if (e.Key == Key.Escape && _at < 0) return;   // nothing to let go of: the island may close
            Look(e.Key switch { Key.Left => Math.Max(0, _at - 1), Key.Right => Math.Min(Count - 1, _at + 1), Key.Home => 0, Key.End => Count - 1, _ => -1 });
            e.Handled = true;
        };
    }

    public bool Week => _week;
    /// <summary>An hour or day is being looked at.</summary>
    internal bool Holding => _at >= 0;
    private int Count => _week ? _days.Count : _hours.Count;

    public void Show(WeatherReport r, bool week, bool h24, bool fahrenheit, bool grow)
    {
        (_hours, _days, _week, _h24, _fahrenheit) = (r.Hours, r.Days, week, h24, fahrenheit);
        _shape = null;
        _at = -1;
        AutomationProperties.SetName(this, week ? WeekWords(r.Days) : DayWords(r.Hours, h24));
        BeginAnimation(GrownProperty, null);
        if (grow && Motion.Intensity > 0.01)
        {
            SetValue(GrownProperty, 0.0);
            Motion.To(this, GrownProperty, 1, 620, Motion.EaseOut);
        }
        else SetValue(GrownProperty, 1.0);
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>To a screen reader the line is a slider over the hours or days.</summary>
    private sealed class Peer(WeatherThread owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        private WeatherThread Line => (WeatherThread)Owner;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        protected override string GetClassNameCore() => nameof(WeatherThread);
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue && Line.Focusable ? this : base.GetPattern(pattern);
        public void SetValue(double value) => Line.Look((int)Math.Clamp(Math.Round(value), 0, Maximum));
        public double Value => Math.Max(0, Line._at);
        public bool IsReadOnly => false;
        public double Minimum => 0;
        public double Maximum => Math.Max(0, Line.Count - 1);
        public double LargeChange => 6;
        public double SmallChange => 1;
    }

    private void Look(int at)
    {
        if (at == _at) return;
        var was = Math.Max(0, _at);
        _at = at;
        InvalidateVisual();
        Looking?.Invoke(at);
        if (UIElementAutomationPeer.FromElement(this) is { } peer)
            peer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, (double)was, (double)Math.Max(0, at));
    }

    // ------------------------------------------------------------------ sums

    /// <summary>The hour on the line (its ends sit a margin in), or the day whose column it is, nearest to the pointer.</summary>
    internal static int Nearest(double x, double width, int count, bool columns)
    {
        if (count == 0 || width <= 2 * Side) return -1;
        var at = columns ? Math.Floor(x / width * count) : Math.Round((x - Side) / (width - 2 * Side) * (count - 1));
        return (int)Math.Clamp(at, 0, count - 1);
    }

    /// <summary>Ice blue in the frost, green in the mild, amber at 25° and red from 38°, blended between.</summary>
    internal static Color Heat(double celsius)
    {
        (double At, Color C)[] marks =
        [
            (-10, Color.FromRgb(0x8F, 0xB4, 0xFF)), (2, Color.FromRgb(0x5C, 0xC8, 0xF5)), (13, Color.FromRgb(0x54, 0xD6, 0xA8)),
            (20, Color.FromRgb(0xC4, 0xD8, 0x5A)), (25, Color.FromRgb(0xFF, 0xC2, 0x3D)), (31, Color.FromRgb(0xFF, 0x8A, 0x3D)), (38, Color.FromRgb(0xFF, 0x54, 0x4A)),
        ];
        if (double.IsNaN(celsius) || celsius <= marks[0].At) return marks[0].C;
        for (var i = 1; i < marks.Length; i++)
            if (celsius <= marks[i].At)
            {
                var ((a, from), (b, to)) = (marks[i - 1], marks[i]);
                var t = (celsius - a) / (b - a);
                byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
                return Color.FromRgb(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
            }
        return marks[^1].C;
    }

    /// <summary>
    /// Slopes for a smooth curve through evenly spaced heights that never swings past them, so the line shows no
    /// temperature the forecast doesn't have (Fritsch–Carlson).
    /// </summary>
    internal static double[] Slopes(IReadOnlyList<double> y)
    {
        var m = new double[y.Count];
        for (var i = 1; i < y.Count - 1; i++)
        {
            double a = y[i] - y[i - 1], b = y[i + 1] - y[i];
            m[i] = a * b <= 0 ? 0 : 2 * a * b / (a + b);
        }
        if (y.Count > 1) { m[0] = y[1] - y[0]; m[^1] = y[^1] - y[^2]; }
        return m;
    }

    /// <summary>What a screen reader says for the line.</summary>
    internal static string DayWords(IReadOnlyList<WeatherHour> hours, bool h24)
    {
        var known = hours.Where(h => !double.IsNaN(h.Temperature)).ToList();
        if (known.Count == 0) return Lang.T("The next hours are not known");
        WeatherHour high = known.MaxBy(h => h.Temperature)!, low = known.MinBy(h => h.Temperature)!, wet = known.MaxBy(h => h.RainChance)!;
        string At(DateTime t) => t.ToString(h24 ? "HH:mm" : "h tt", CultureInfo.CurrentCulture);
        return Lang.F($"The next {hours.Count - 1} hours: highest {high.Temperature:0}° at {At(high.Time)}, lowest {low.Temperature:0}° at {At(low.Time)}{(wet.RainChance >= 30 ? Lang.F($", rain most likely at {At(wet.Time)}, {wet.RainChance}%") : Lang.T(", hardly any rain"))}. Arrow keys look along it.");
    }

    internal static string WeekWords(IReadOnlyList<WeatherDay> days) =>
        Lang.F($"The week: {string.Join("; ", days.Select(d => Lang.F($"{d.Date.ToString("dddd", CultureInfo.CurrentCulture)} {WeatherService.Describe(d.Code).Text.ToLowerInvariant()}, {d.Min:0}° to {d.Max:0}°")))}. Arrow keys look along it.");

    // ------------------------------------------------------------------ drawing

    private Color Tone(double t) => ColorMath.ForMode(Heat(_fahrenheit ? (t - 32) / 1.8 : t), Hub.Theme.IsDark);
    private static Color Faint(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private FormattedText Text(string text, double size, Brush ink) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>Text centred on x, kept inside the element.</summary>
    private void Put(DrawingContext dc, FormattedText t, double x, double y) =>
        dc.DrawText(t, new Point(Math.Clamp(x - t.Width / 2, 0, Math.Max(0, ActualWidth - t.Width)), y));

    private double Base => ActualHeight - Foot;

    protected override void OnRender(DrawingContext dc)
    {
        // The whole of it answers the pointer, not only the line.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (Count < 2 || ActualWidth < 120 || ActualHeight < 40 || GetValue(InkProperty) is not Brush ink || GetValue(SoftProperty) is not Brush soft) return;
        if (_shape is null)
        {
            (_shape, _words) = (new DrawingGroup(), new DrawingGroup());
            using var shape = _shape.Open();
            using var words = _words.Open();
            if (_week) DrawWeek(shape, words, ink, soft); else DrawDay(shape, words, ink, soft);
        }
        var grown = (double)GetValue(GrownProperty);
        if (grown < 1)
        {
            dc.PushTransform(new ScaleTransform(1, grown, 0, Base));
            dc.DrawDrawing(_shape);
            dc.Pop();
            dc.PushOpacity(grown * grown);
            dc.DrawDrawing(_words);
            dc.Pop();
        }
        else { dc.DrawDrawing(_shape); dc.DrawDrawing(_words); }

        if (_at < 0) return;
        if (_week)
        {
            var w = ActualWidth / _days.Count;
            dc.PushOpacity(0.09);
            dc.DrawRoundedRectangle(ink, null, new Rect(w * _at + 2, 0, w - 4, ActualHeight), 8, 8);
            dc.Pop();
        }
        else if (_at < _line.Length && !double.IsNaN(_line[_at].Y))
        {
            var p = _line[_at];
            var tone = Tone(_hours[_at].Temperature);
            dc.PushOpacity(0.4);
            dc.DrawLine(Frozen(new Pen(ink, 1)), new Point(Math.Round(p.X) + 0.5, p.Y), new Point(Math.Round(p.X) + 0.5, Base));
            dc.Pop();
            dc.DrawEllipse(Frozen(new RadialGradientBrush(Faint(tone, 0x90), Faint(tone, 0))), null, p, 14, 14);
            dc.DrawEllipse(ink, null, p, 5, 5);
            dc.DrawEllipse(Frozen(new SolidColorBrush(tone)), null, p, 3, 3);
        }
    }

    private void DrawDay(DrawingContext shape, DrawingContext words, Brush ink, Brush soft)
    {
        var n = _hours.Count;
        var step = (ActualWidth - 2 * Side) / (n - 1);
        double X(double i) => Side + i * step;
        var known = _hours.Where(h => !double.IsNaN(h.Temperature)).ToList();
        if (known.Count < 2) { _line = []; return; }
        double high = known.Max(h => h.Temperature), low = known.Min(h => h.Temperature);
        // A flat day stays flat: under six degrees the line doesn't use the whole height.
        var span = Math.Max(high - low, _fahrenheit ? 11 : 6);
        double top = Head + 3, bottom = Base - 9;
        double Y(double t) => bottom - (t - (high + low) / 2 + span / 2) / span * (bottom - top);
        _line = [.. _hours.Select((h, i) => new Point(X(i), Y(h.Temperature)))];

        // Night: a shade from dusk to dawn.
        shape.PushOpacity(0.055);
        for (var i = 0; i < n;)
        {
            if (_hours[i].IsDay) { i++; continue; }
            var from = i;
            while (i < n && !_hours[i].IsDay) i++;
            double a = from == 0 ? 0 : X(from - 0.5), b = i == n ? ActualWidth : X(i - 0.5);
            shape.DrawRoundedRectangle(ink, null, new Rect(a, 0, Math.Max(0, b - a), Base), 6, 6);
        }
        shape.Pop();

        // Rain, as high as it is likely.
        var blue = ColorMath.ForMode(Rain, Hub.Theme.IsDark);
        var wet = Frozen(new LinearGradientBrush(Faint(blue, 0x78), Faint(blue, 0x24), 90));
        var bar = Math.Max(3, step * 0.46);
        for (var i = 0; i < n; i++)
            if (_hours[i].RainChance >= 10)
            {
                var tall = Math.Max(bar, _hours[i].RainChance / 100.0 * (Base - top));
                shape.DrawRoundedRectangle(wet, null, new Rect(X(i) - bar / 2, Base - tall, bar, tall), bar / 2, bar / 2);
            }

        // The line, coloured by its own temperature.
        var stops = new GradientStopCollection();
        for (var i = 0; i < n; i++) if (!double.IsNaN(_hours[i].Temperature)) stops.Add(new GradientStop(Tone(_hours[i].Temperature), (double)i / (n - 1)));
        var pen = Frozen(new Pen(new LinearGradientBrush(stops, new Point(X(0), 0), new Point(X(n - 1), 0)) { MappingMode = BrushMappingMode.Absolute }, 2.6)
            { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        var geometry = new StreamGeometry();
        using (var c = geometry.Open())
        {
            for (var i = 0; i < n;)
            {
                if (double.IsNaN(_line[i].Y)) { i++; continue; }
                var from = i;
                while (i < n && !double.IsNaN(_line[i].Y)) i++;
                var y = _line[from..i].Select(p => p.Y).ToArray();
                var m = Slopes(y);
                c.BeginFigure(_line[from], false, false);
                for (var k = 1; k < y.Length; k++)
                    c.BezierTo(new Point(X(from + k - 1) + step / 3, y[k - 1] + m[k - 1] / 3), new Point(X(from + k) - step / 3, y[k] - m[k] / 3), _line[from + k], true, true);
            }
        }
        shape.DrawGeometry(null, pen, Frozen(geometry));
        if (!double.IsNaN(_line[0].Y)) shape.DrawEllipse(ink, null, _line[0], 3.4, 3.4);   // now

        // The highest and the lowest, and the clock along the foot.
        int hi = IndexOf(known.MaxBy(h => h.Temperature)!), lo = IndexOf(known.MinBy(h => h.Temperature)!);
        var highest = Text($"{high:0}°", 11, ink);
        Put(words, highest, X(hi), _line[hi].Y - highest.Height - 3);
        if (Math.Abs(hi - lo) * step > 26) { var t = Text($"{low:0}°", 11, soft); Put(words, t, X(lo), _line[lo].Y - t.Height - 3); }
        var wettest = _hours.Select((h, i) => (h.RainChance, i)).Max();
        if (wettest.RainChance >= 30 && Math.Abs(wettest.i - hi) * step > 34 && Math.Abs(wettest.i - lo) * step > 34 && Base - _line[wettest.i].Y > 24)
            Put(words, Text($"{wettest.RainChance}%", 10, Frozen(new SolidColorBrush(blue))), X(wettest.i), Base - 14);
        var every = step * 3 >= 48 ? 3 : step * 4 >= 44 ? 4 : 6;
        for (var i = 0; i < n; i++)
            if (_hours[i].Time.Hour % every == 0)
                Put(words, Text(_hours[i].Time.ToString(_h24 ? "HH:mm" : "h tt", CultureInfo.CurrentCulture), 10, soft), X(i), Base + 2);
    }

    private int IndexOf(WeatherHour hour)
    {
        for (var i = 0; i < _hours.Count; i++) if (ReferenceEquals(_hours[i], hour)) return i;
        return 0;
    }

    private void DrawWeek(DrawingContext shape, DrawingContext words, Brush ink, Brush soft)
    {
        double high = _days.Max(d => d.Max), low = _days.Min(d => d.Min), span = Math.Max(high - low, 1);
        double column = ActualWidth / _days.Count, top = Head, bottom = Base - 15, wide = Math.Min(9, column * 0.2);
        double Y(double t) => bottom - (t - low) / span * (bottom - top);
        var blue = Frozen(new SolidColorBrush(ColorMath.ForMode(Rain, Hub.Theme.IsDark)));
        for (var i = 0; i < _days.Count; i++)
        {
            var d = _days[i];
            var x = column * (i + 0.5);
            double a = Y(d.Max), b = Math.Max(Y(d.Min), Y(d.Max) + wide);
            var fill = Frozen(new LinearGradientBrush(Tone(d.Max), Tone(d.Min), 90));
            shape.DrawRoundedRectangle(fill, null, new Rect(x - wide / 2, a, wide, b - a), wide / 2, wide / 2);
            Put(words, Text($"{d.Max:0}°", 11, ink), x, a - 15);
            Put(words, Text($"{d.Min:0}°", 11, soft), x, b + 1);
            var name = Text(i == 0 ? Lang.T("Today") : d.Date.ToString("ddd", CultureInfo.CurrentCulture), 10.5, i == 0 ? ink : soft);
            Put(words, name, x, Base + 1);
            if (d.RainChance >= 30) words.DrawEllipse(blue, null, new Point(x + name.Width / 2 + 5, Base + 1 + name.Height / 2), 2, 2);
        }
    }
}
