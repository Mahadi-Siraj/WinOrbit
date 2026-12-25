using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>
/// A year of light over the chosen place: every column is a day from midnight to midnight in the colours of its sky, so
/// the long days of summer swell in the middle. Point along it for any day's sunrise and sunset.
/// </summary>
internal sealed class SunWidget : WidgetView
{
    internal const double Narrow = 230, Low = 230;
    private readonly DispatcherTimer _minute = new(DispatcherPriority.Background);
    private readonly YearOfLight _year = new();
    private readonly Grid _body = new();
    private TextBlock? _head, _big, _rise, _set, _length, _gold;
    private double _size;
    private int _look = -1;     // day of the year from 0, -1 = not looking

    public SunWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_body);
        _minute.Tick += (_, _) => { if (_head is null) Build(); else Fill(); Arm(); };   // a place may have been chosen
        _year.Looking += Look;
        SizeChanged += (_, _) => { if (Running) Build(); };
        Build();
    }

    protected override void OnStart() { Build(); Arm(); }
    protected override void OnStop() => _minute.Stop();

    private void Arm()
    {
        _minute.Interval = TimeSpan.FromMilliseconds(60_050 - DateTime.Now.TimeOfDay.TotalMilliseconds % 60_000);
        _minute.Start();
    }

    private double Across => ActualWidth > 0 ? ActualWidth + 2 * Inset : Instance.Width;
    private double Down => ActualHeight > 0 ? ActualHeight + 2 * Inset : Instance.Height;

    private void Build()
    {
        _body.Children.Clear();
        _body.RowDefinitions.Clear();
        (_rise, _set, _length, _gold, _look) = (null, null, null, null, -1);
        bool narrow = Across < Narrow, tall = Down >= Low;
        _head = WidgetLook.Caps("", 10.5, "T.Text");
        _head.TextTrimming = TextTrimming.CharacterEllipsis;
        _big = WidgetLook.Big(_size = tall ? 38 : Down < 130 ? 22 : 28);
        _big.Margin = new Thickness(0, 3, 0, 0);
        var words = new StackPanel();
        words.Children.Add(_head);
        words.Children.Add(_big);
        var top = new Grid();
        top.Children.Add(words);
        if (!narrow)
        {
            (_rise, _set) = (WidgetLook.Data("", 12), WidgetLook.Data("", 12));
            var times = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) };
            _set.Margin = new Thickness(0, 3, 0, 0);
            foreach (var t in new[] { _rise, _set }) { t.HorizontalAlignment = HorizontalAlignment.Right; times.Children.Add(t); }
            top.Children.Add(times);
        }
        Add(top, GridLength.Auto);
        _year.Margin = new Thickness(0, tall ? 14 : 8, 0, 0);
        _year.Months = tall && !narrow;
        Add(_year, new GridLength(1, GridUnitType.Star));
        if (tall && !narrow)
        {
            (_length, _gold) = (WidgetLook.Data("", 11), WidgetLook.Data("", 11));
            _length.Margin = new Thickness(0, 10, 0, 0);
            _gold.Margin = new Thickness(0, 3, 0, 0);
            Add(_length, GridLength.Auto);
            Add(_gold, GridLength.Auto);
        }
        Fill();

        void Add(UIElement e, GridLength height)
        {
            _body.RowDefinitions.Add(new RowDefinition { Height = height });
            Grid.SetRow(e, _body.RowDefinitions.Count - 1);
            _body.Children.Add(e);
        }
    }

    /// <param name="day">The day of the year from 0, or -1 to let go.</param>
    internal void Look(int day)
    {
        if (_look == day) return;
        _look = day;
        Fill();
    }

    private void Fill()
    {
        if (_head is null || _big is null) return;
        if (Here.Place is not { } place)
        {
            var why = Lang.T("Choose a place in Settings › Your place.");
            _body.Children.Clear();
            _body.RowDefinitions.Clear();
            _body.Children.Add(WidgetLook.Head("Sun"));
            _body.Children.Add(Ui.Text(why, "Text.Caption", 12.5).With(t => t.VerticalAlignment = VerticalAlignment.Center));
            _head = null;
            AutomationProperties.SetName(this, Lang.F($"Sun. {why}"));
            return;
        }
        var now = DateTime.Now;
        SunDay On(DateTime d) => SunDay.Of(d, place.Lat, place.Lon, TimeZoneInfo.Local);
        var looking = _look >= 0;
        var date = looking ? new DateTime(now.Year, 1, 1).AddDays(_look) : now.Date;
        var day = On(date);
        var next = SunDay.Next(now, On);
        var length = SunDay.Length(day.Light);
        var narrow = _rise is null;

        var head = looking ? Fmt.On(date, "ddd d MMM")
            : next is not { } n ? day.Still
            : narrow ? n.Rise ? Lang.T("Sunrise") : Lang.T("Sunset")
            : $"{(n.Rise ? Lang.T("Sunrise") : Lang.T("Sunset"))} {PrayerTimes.In(n.At - now)}";
        WidgetLook.SetCaps(_head, head);
        if (narrow && !looking && next is { } soon) { _big.Inlines.Clear(); _big.Text = Prayers.Time(soon.At); }
        else Units(_big, length, _size);

        if (_rise is not null && _set is not null)
        {
            (_rise.Text, _set.Text) = day is { Rise: { } r, Set: { } s } ? ($"↑ {Prayers.Time(r)}", $"↓ {Prayers.Time(s)}") : ("", looking ? day.Up ? Lang.T("sun all day") : Lang.T("no sun") : "");
            // The one that comes next stands out.
            Mark(_rise, !looking && next?.Rise == true);
            Mark(_set, !looking && next?.Rise == false);
        }
        if (_length is not null && _gold is not null)
        {
            var today = looking ? SunDay.Length((day.Light - On(now.Date).Light).Duration()) : "";
            _length.Text = !looking ? Lang.F($"Light {SunDay.Change(day.Light, On(date.AddDays(-1)).Light)}")
                : day.Light == On(now.Date).Light ? Lang.T("As light as today") : (day.Light > On(now.Date).Light ? Lang.F($"{today} more light than today") : Lang.F($"{today} less light than today"));
            _gold.Text = day.Golden is [var early, var late] ? Lang.F($"Golden hour to {Prayers.Time(early.To)}, from {Prayers.Time(late.From)}") : "";
        }
        _year.Show(place.Lat, place.Lon, now, day, looking ? _look : -1);
        var times = day is { Rise: { } up, Set: { } down } ? Lang.F($"Sunrise {Prayers.Time(up)}, sunset {Prayers.Time(down)}, {length} of light") : day.Up ? Lang.T("The sun stays up") : Lang.T("The sun stays down");
        AutomationProperties.SetName(this, Lang.F($"Sun. {(looking ? date.ToString("D", CultureInfo.CurrentCulture) : Lang.T("Today"))}: {times}"));
    }

    private static void Mark(TextBlock t, bool on)
    {
        t.SetResourceReference(TextBlock.ForegroundProperty, on ? "T.Text" : "T.Text2");
        t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
    }

    /// <summary>"8 h 34 min" with the units small.</summary>
    private static void Units(TextBlock t, string length, double size)
    {
        t.Inlines.Clear();
        foreach (var part in length.Split(' '))
            t.Inlines.Add(char.IsDigit(part[0]) ? new Run((t.Inlines.Count > 0 ? " " : "") + part) : new Run(" " + part) { FontSize = Math.Round(size * 0.5) });
    }

    protected internal override void Click() { if (Here.Place is null) Open(); }
    public override void BuildMenu(ItemCollection items) => items.Add(Item("Place…", Open));
    private static void Open() => App.Current.ShowSetting("settings", "Your place");
}

/// <summary>The year's picture, today's line with the sun at this minute, and the day the pointer is on.</summary>
internal sealed class YearOfLight : FrameworkElement
{
    internal const int Rows = 120;
    private const double Letters = 15;
    private static readonly Brush Veil = Frozen(Color.FromArgb(0x80, 0x10, 0x14, 0x28)), Light = Brushes.White;
    private static (string Key, ImageBrush Picture)? _made;     // one place, whichever widgets show it

    private ImageBrush? _picture;
    private DateTime _now;
    private SunDay? _day;
    private int _look = -1, _days = 365;
    private bool _up;

    internal bool Months;
    /// <summary>The day of the year from 0, or -1 when the pointer has left.</summary>
    internal event Action<int>? Looking;

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    internal void Show(double lat, double lon, DateTime now, SunDay day, int look)
    {
        (_now, _day, _look, _days) = (now, day, look, DateTime.IsLeapYear(now.Year) ? 366 : 365);
        _up = SunMath.Altitude(now.ToUniversalTime(), lat, lon) > SunMath.Rise;
        var key = string.Create(CultureInfo.InvariantCulture, $"{now.Year}|{lat}|{lon}|{TimeZoneInfo.Local.Id}");
        if (_made?.Key != key)
        {
            var pixels = Paint(now.Year, lat, lon, TimeZoneInfo.Local);
            var bitmap = BitmapSource.Create(_days, Rows, 96, 96, PixelFormats.Bgr32, null, pixels, _days * 4);
            bitmap.Freeze();
            var brush = new ImageBrush(bitmap) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze();
            _made = (key, brush);
        }
        _picture = _made.Value.Picture;
        InvalidateVisual();
    }

    /// <summary>A pixel for each day and each twelve minutes of its clock, in the colour of the sky then.</summary>
    internal static int[] Paint(int year, double lat, double lon, TimeZoneInfo zone)
    {
        var days = DateTime.IsLeapYear(year) ? 366 : 365;
        var sky = new int[361];     // by half degrees of the sun's height
        for (var i = 0; i < sky.Length; i++) { var c = SkyStrip.Sky(i / 2.0 - 90); sky[i] = c.R << 16 | c.G << 8 | c.B; }
        var pixels = new int[days * Rows];
        for (var d = 0; d < days; d++)
        {
            var noon = new DateTime(year, 1, 1, 12, 0, 0, DateTimeKind.Unspecified).AddDays(d);
            var ahead = zone.GetUtcOffset(noon).TotalMinutes;
            var (dec, eq) = SunMath.At(DateTime.SpecifyKind(noon.AddMinutes(-ahead), DateTimeKind.Utc));
            double a = Math.Sin(lat * SunMath.Rad) * Math.Sin(dec * SunMath.Rad), b = Math.Cos(lat * SunMath.Rad) * Math.Cos(dec * SunMath.Rad);
            for (var r = 0; r < Rows; r++)
            {
                var hour = ((r + 0.5) * 1440 / Rows - ahead + eq + 4 * lon) / 4 - 180;
                var height = Math.Asin(Math.Clamp(a + b * Math.Cos(hour * SunMath.Rad), -1, 1)) / SunMath.Rad;
                pixels[r * days + d] = sky[(int)Math.Round((height + 90) * 2)];
            }
        }
        return pixels;
    }

    /// <summary>The day under a point.</summary>
    internal static int DayAt(double x, double width, int days) => Math.Clamp((int)(x / width * days), 0, days - 1);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (ActualWidth < 40 || e.LeftButton == MouseButtonState.Pressed) return;   // being carried
        Looking?.Invoke(DayAt(e.GetPosition(this).X, ActualWidth, _days));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Looking?.Invoke(-1);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>To a screen reader the year is a slider over its days; back on today it lets go.</summary>
    private sealed class Peer(YearOfLight owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        private YearOfLight Year => (YearOfLight)Owner;
        private int Today => Year._now.DayOfYear - 1;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        protected override string GetClassNameCore() => nameof(YearOfLight);
        protected override string GetNameCore() => Lang.T("Day of the year");
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        public void SetValue(double value)
        {
            var day = (int)Math.Clamp(Math.Round(value), 0, Maximum);
            Year.Looking?.Invoke(day == Today ? -1 : day);
        }
        public double Value => Year._look < 0 ? Today : Year._look;
        public bool IsReadOnly => false;
        public double Minimum => 0;
        public double Maximum => Year._days - 1;
        public double LargeChange => 30;
        public double SmallChange => 1;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight - (Months ? Letters : 0);
        if (_picture is null || _day is null || w < 40 || h < 12) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        dc.DrawRoundedRectangle(_picture, null, new Rect(0, 0, w, h), 6, 6);
        double X(int day) => Math.Clamp((day + 0.5) / _days * w, 6, w - 6);     // the sun has to fit on New Year too
        double Y(DateTime t) => Math.Clamp(t.TimeOfDay.TotalDays * h, 0, h);
        void Line(double x, double opacity)
        {
            dc.PushOpacity(opacity);
            dc.DrawRectangle(Veil, null, new Rect(x - 1.5, 0, 3, h));
            dc.DrawRectangle(Light, null, new Rect(x - 0.5, 0, 1, h));
            dc.Pop();
        }
        void Dot(double x, double y, double r, bool full)
        {
            var c = new Point(Math.Clamp(x, r + 1.5, w - r - 1.5), Math.Clamp(y, r + 1.5, h - r - 1.5));
            dc.DrawEllipse(Veil, null, c, r + 1.5, r + 1.5);
            if (full) dc.DrawEllipse(Light, null, c, r, r);
            else dc.DrawEllipse(null, new Pen(Light, 1.5), c, r - 0.75, r - 0.75);
        }

        var today = X(_now.DayOfYear - 1);
        Line(today, _look < 0 ? 1 : 0.55);
        if (_look < 0) Dot(today, Y(_now), h < 40 ? 3 : 4.5, _up);      // the sun: a ring while it is under the horizon
        else
        {
            var x = X(_look);
            Line(x, 1);
            if (_day.Rise is { } rise) Dot(x, Y(rise), 2.5, true);
            if (_day.Set is { } set) Dot(x, Y(set), 2.5, true);
        }
        if (!Months || TryFindResource("T.Text2") is not Brush ink) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        for (var m = 0; m < 12; m++)
        {
            var name = CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(m + 1);
            if (name.Length == 0) continue;
            var t = new FormattedText(name[..1].ToUpper(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 10, ink, dpi);
            dc.DrawText(t, new Point((m + 0.5) / 12 * w - t.Width / 2, h + 3));
        }
    }
}
