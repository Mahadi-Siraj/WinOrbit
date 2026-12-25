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
using WinOrbit.Services;
using WinOrbit.Shell;
using WinOrbit.Wallpaper;
using Shapes = System.Windows.Shapes;

namespace WinOrbit.Widgets;

/// <summary>
/// The time in up to five cities, each with a strip of its next 24 hours in the colours of its own sky. Pointing along a
/// strip moves every city to that moment, so a time that suits everyone can be seen at once.
/// </summary>
internal sealed class WorldClockWidget : WidgetView
{
    /// <param name="Lat">Where it is, for its real sunrise and sunset. Null: daytime is taken as 6:00 to 18:00.</param>
    internal sealed record City(string Id, string Name, double? Lat = null, double? Lon = null)
    {
        /// <summary>As it is kept in the widget's options: the zone alone for one of <see cref="Cities"/>.</summary>
        internal string Kept => Cities.Any(c => c == this) ? Id : $"{Id}|{Name}";
    }

    internal static readonly City[] Cities =
    [
        new("UTC", "UTC"), new("Pacific Standard Time", Lang.Key("Los Angeles"), 34.05, -118.24), new("Eastern Standard Time", Lang.Key("New York"), 40.71, -74.01),
        new("E. South America Standard Time", Lang.Key("São Paulo"), -23.55, -46.63), new("GMT Standard Time", Lang.Key("London"), 51.51, -0.13),
        new("W. Europe Standard Time", Lang.Key("Berlin"), 52.52, 13.41), new("Arabian Standard Time", Lang.Key("Dubai"), 25.2, 55.27), new("India Standard Time", Lang.Key("Mumbai"), 19.08, 72.88),
        new("Singapore Standard Time", Lang.Key("Singapore"), 1.35, 103.82), new("China Standard Time", Lang.Key("Shanghai"), 31.23, 121.47),
        new("Tokyo Standard Time", Lang.Key("Tokyo"), 35.68, 139.69), new("AUS Eastern Standard Time", Lang.Key("Sydney"), -33.87, 151.21)
    ];

    /// <summary>The most cities one widget shows (a Large widget fits five rows).</summary>
    internal const int MaxCities = 5;
    private const double RoomForStrip = 300, RowForStrip = 76;

    private sealed record Row(City City, TimeZoneInfo Zone, Shapes.Ellipse Dot, TextBlock Under, TextBlock Time, SkyStrip? Strip);

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly StackPanel _rows = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly List<Row> _shown = [];
    private Row? _pointed;
    private double _look;      // 0 = now, 1 = this time tomorrow

    private List<string> Zones => [.. Instance.Opt("zones", "Eastern Standard Time;GMT Standard Time;Tokyo Standard Time").Split(';', StringSplitOptions.RemoveEmptyEntries)];

    public WorldClockWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_rows);
        Grid.SetIsSharedSizeScope(_rows, true);   // the strips begin and end under each other
        _timer.Tick += (_, _) => { Fill(); Arm(); };
        SizeChanged += (_, _) => { if (Running) Build(); };
    }

    protected override void OnStart() { Build(); Arm(); }
    protected override void OnStop() => _timer.Stop();

    private void Arm()
    {
        _timer.Interval = TimeSpan.FromSeconds(60 - DateTime.Now.Second) + TimeSpan.FromMilliseconds(30);
        _timer.Start();
    }

    /// <summary>The city a kept entry stands for: "Tokyo Standard Time", or "Bangladesh Standard Time|Dhaka" for one typed in.</summary>
    internal static City Read(string kept)
    {
        var bar = kept.IndexOf('|');
        if (bar < 0) return Cities.FirstOrDefault(c => c.Id == kept) ?? new(kept, kept);
        var name = kept[(bar + 1)..];
        var at = WorldTime.Where(name);
        return new(kept[..bar], name, at?.Lat, at?.Lon);
    }

    /// <summary>The rows themselves. What they say is filled in by <see cref="Fill"/>, every minute and while pointing.</summary>
    private void Build()
    {
        _rows.Children.Clear();
        _shown.Clear();
        (_pointed, _look) = (null, 0);
        double across = ActualWidth > 0 ? ActualWidth + 2 * Inset : Instance.Width, down = ActualHeight > 0 ? ActualHeight : Instance.Height - 2 * Inset;
        var cities = Zones.Take(MaxCities).Select(Read).ToList();
        var under = down / Math.Max(1, cities.Count) >= RowForStrip;      // a strip of its own under each city, or between its name and its time
        var beside = !under && across >= RoomForStrip;
        foreach (var city in cities)
        {
            TimeZoneInfo zone;
            try { zone = TimeZoneInfo.FindSystemTimeZoneById(city.Id); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { continue; }
            if (_shown.Count > 0)
                _rows.Children.Add(new Shapes.Rectangle { Height = 1, Opacity = 0.7, Margin = new Thickness(16, under ? 8 : 4, 0, under ? 8 : 4), SnapsToDevicePixels = true }.With(r => r.SetResourceReference(Shapes.Shape.FillProperty, "T.Divider")));

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = beside ? GridLength.Auto : new GridLength(1, GridUnitType.Star), SharedSizeGroup = beside ? "City" : null });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = beside ? new GridLength(1, GridUnitType.Star) : new GridLength(0) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = beside ? "Time" : null });
            var dot = new Shapes.Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(dot);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(WidgetLook.Caps(Lang.T(city.Name), 11, "T.Text").With(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
            var said = WidgetLook.Data("", 10.5, "T.Text3").With(t => t.Margin = new Thickness(0, 2, 0, 0));
            left.Children.Add(said);
            row.Children.Add(left.At(0, 1));
            var time = WidgetLook.Big(26);
            time.VerticalAlignment = VerticalAlignment.Center;
            time.HorizontalAlignment = HorizontalAlignment.Right;
            row.Children.Add(time.At(0, 3));

            var strip = under || beside ? new SkyStrip() : null;
            var entry = new Row(city, zone, dot, said, time, strip);
            _shown.Add(entry);
            if (strip is not null) strip.Looking += at => Look(_shown.IndexOf(entry), at);
            if (beside) { strip!.Margin = new Thickness(14, 0, 14, 0); row.Children.Add(strip.At(0, 2)); }
            _rows.Children.Add(row);
            if (under) { strip!.Margin = new Thickness(16, 6, 0, 0); _rows.Children.Add(strip); }
        }
        if (_shown.Count == 0) _rows.Children.Add(Ui.Text(Lang.T("Right-click to choose cities."), "Text.Caption"));
        Fill();
    }

    /// <param name="at">How far along the next 24 hours, or -1 to let go.</param>
    internal void Look(int row, double at)
    {
        _pointed = at < 0 ? null : _shown.ElementAtOrDefault(row);
        _look = Math.Max(0, at);
        Fill(false);
    }

    /// <summary>The moment looked at: on a quarter of an hour of your own clock, or simply now.</summary>
    internal static DateTime Moment(DateTime now, double look)
    {
        if (look <= 0) return now;
        var quarter = TimeSpan.FromMinutes(15).Ticks;
        var at = new DateTime((now.AddDays(look).Ticks + quarter / 2) / quarter * quarter, now.Kind);
        return at < now ? now : at;
    }

    private void Fill(bool sky = true)
    {
        if (_shown.Count == 0) return;
        var now = DateTime.UtcNow;
        var utc = Moment(now, _look);
        var here = utc.ToLocalTime();
        var h24 = Hub.Settings.General.Use24Hour;
        foreach (var r in _shown)
        {
            var there = TimeZoneInfo.ConvertTimeFromUtc(utc, r.Zone);
            // A filled dot in daylight, a hollow one at night.
            var day = Sun(r.City, r.Zone, utc) > SunMath.Rise;
            r.Dot.ToolTip = day ? Lang.T("Daytime there") : Lang.T("Night there");
            r.Dot.StrokeThickness = day ? 0 : 1.2;
            if (day) r.Dot.SetResourceReference(Shapes.Shape.FillProperty, "T.Accent"); else r.Dot.Fill = null;
            r.Dot.SetResourceReference(Shapes.Shape.StrokeProperty, "T.Text3");
            r.Time.Text = Fmt.Time(there, h24);
            r.Under.Text = r == _pointed ? Lang.F($"at {Fmt.Said(here, h24)} here") : Relative(r.Zone.GetUtcOffset(utc) - TimeZoneInfo.Local.GetUtcOffset(utc), there.Date, here.Date);
            if (sky) r.Strip?.Show(t => Sun(r.City, r.Zone, t), Midnight(now, r.Zone), now);
            r.Strip?.Mark(_pointed is null ? 0 : (utc - now).TotalDays);
        }
        AutomationProperties.SetName(this, Lang.F($"World clock. {string.Join(". ", _shown.Select(r => $"{Lang.T(r.City.Name)} {Fmt.Said(TimeZoneInfo.ConvertTimeFromUtc(utc, r.Zone), h24)}, {r.Under.Text}"))}"));
    }

    /// <summary>How high the sun stands there: worked out where the place is known, else as if it rose at 6:00 and set at 18:00.</summary>
    internal static double Sun(City city, TimeZoneInfo zone, DateTime utc) => city is { Lat: { } lat, Lon: { } lon }
        ? SunMath.Altitude(utc, lat, lon)
        : Math.Sin((TimeZoneInfo.ConvertTimeFromUtc(utc, zone).TimeOfDay.TotalHours - 6) / 12 * Math.PI) * 60 + SunMath.Rise + 0.001;

    /// <summary>How far along the next 24 hours the date changes there, or -1 when it doesn't.</summary>
    internal static double Midnight(DateTime utc, TimeZoneInfo zone)
    {
        var there = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        // Looked for, not subtracted: a clock change on the way moves it by an hour.
        for (var m = 1; m <= 24 * 60; m++)
            if (TimeZoneInfo.ConvertTimeFromUtc(utc.AddMinutes(m), zone).Date != there.Date) return m / 1440.0;
        return -1;
    }

    /// <summary>The line under a city: "+5.5h", "−8h · yesterday", "same time".</summary>
    internal static string Relative(TimeSpan diff, DateTime thereDate, DateTime hereDate)
    {
        var rel = diff == TimeSpan.Zero ? Lang.T("same time") : $"{(diff > TimeSpan.Zero ? "+" : "−")}{Math.Abs(diff.TotalHours).ToString("0.##", CultureInfo.InvariantCulture)}h";
        if (thereDate.Date != hereDate.Date) rel += thereDate.Date > hereDate.Date ? Lang.T(" · tomorrow") : Lang.T(" · yesterday");
        return rel;
    }

    /// <summary>Whether a city can be ticked in the menu: always to untick it, and to add one only while fewer than <see cref="MaxCities"/> are chosen.</summary>
    internal static bool CanToggle(IReadOnlyCollection<string> chosen, string id) => chosen.Contains(id) || chosen.Count < MaxCities;

    public override void BuildMenu(ItemCollection items)
    {
        var cities = new MenuItem { Header = Lang.T("Cities") };
        var zones = Zones;
        void Keep() { Instance.Options["zones"] = string.Join(';', zones); Save(); Build(); }
        foreach (var kept in Cities.Select(c => c.Id).Concat(zones.Where(z => z.Contains('|'))))
        {
            var item = Item(Lang.T(Read(kept).Name), () => { if (!zones.Remove(kept)) zones.Add(kept); Keep(); }, zones.Contains(kept));
            // Only five fit: once five are ticked, untick one before adding another (no silent sixth that never shows).
            if (!CanToggle(zones, kept)) Full(item);
            cities.Items.Add(item);
        }
        cities.Items.Add(new Separator());
        var other = Item("Another city…", () =>
        {
            if (Dialogs.Prompt("Another city", "A city or country", "", "Add") is not { } typed || string.IsNullOrWhiteSpace(typed)) return;
            if (WorldTime.Zone(typed) is not { } found) { Dialogs.Message("City not found", Lang.F($"There is no “{typed.Trim()}” in the list. Try the nearest big city in the same time zone.")); return; }
            var city = Named(found.Zone.Id, found.Name);
            if (zones.Contains(city.Kept)) return;
            zones.Add(city.Kept);
            Keep();
        });
        if (zones.Count >= MaxCities) Full(other);
        cities.Items.Add(other);
        items.Add(cities);

        static void Full(MenuItem item)
        {
            item.IsEnabled = false;
            item.ToolTip = Lang.F($"Up to {MaxCities} cities: untick one first");
            ToolTipService.SetShowOnDisabled(item, true);
        }
    }

    /// <summary>One of <see cref="Cities"/> when that is what was typed, else a city of that name in the zone.</summary>
    internal static City Named(string zone, string name)
    {
        var clean = name.Replace('|', ' ').Replace(';', ' ').Trim();
        return Cities.FirstOrDefault(c => c.Id == zone && (c.Name.Equals(clean, StringComparison.OrdinalIgnoreCase) || Lang.T(c.Name).Equals(clean, StringComparison.OrdinalIgnoreCase))) ?? Read($"{zone}|{clean}");
    }
}

/// <summary>A place's next 24 hours as a thin band in the colours of its sky: night, dawn, day, dusk. The notch is its midnight.</summary>
internal sealed class SkyStrip : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(SkyStrip), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty MarkedProperty = DependencyProperty.Register("Marked", typeof(double), typeof(SkyStrip), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    private const int Steps = 48;      // half hours
    private const double Band = 7, Ends = 3.5;

    private static readonly (double Height, Color Colour)[] Heights =
    [
        (-16, Color.FromRgb(0x2A, 0x31, 0x5C)), (-7, Color.FromRgb(0x4D, 0x4A, 0x8C)), (-1, Color.FromRgb(0xDB, 0x7F, 0x74)),
        (5, Color.FromRgb(0xF3, 0xBE, 0x79)), (16, Color.FromRgb(0x9B, 0xD0, 0xF0)), (60, Color.FromRgb(0x6C, 0xB9, 0xF2))
    ];

    private LinearGradientBrush? _sky;
    private double _midnight = -1;

    /// <summary>How far along the pointer is (0 to 1), or -1 when it has left.</summary>
    internal event Action<double>? Looking;

    public SkyStrip()
    {
        Height = 18;
        VerticalAlignment = VerticalAlignment.Center;
        SetResourceReference(InkProperty, "T.Text");
    }

    /// <summary>The sky's colour with the sun this high.</summary>
    internal static Color Sky(double height)
    {
        if (height <= Heights[0].Height) return Heights[0].Colour;
        for (var i = 1; i < Heights.Length; i++)
            if (height <= Heights[i].Height)
                return ColorMath.Lerp(Heights[i - 1].Colour, Heights[i].Colour, (height - Heights[i - 1].Height) / (Heights[i].Height - Heights[i - 1].Height));
        return Heights[^1].Colour;
    }

    internal void Show(Func<DateTime, double> sun, double midnight, DateTime utc)
    {
        var stops = new GradientStopCollection(Steps + 1);
        for (var i = 0; i <= Steps; i++) stops.Add(new GradientStop(Sky(sun(utc.AddMinutes(30 * i))), (double)i / Steps));
        _sky = new LinearGradientBrush(stops, new Point(0, 0), new Point(1, 0));
        _sky.Freeze();
        _midnight = midnight;
        InvalidateVisual();
    }

    /// <summary>Where the moment is that the times stand for. Letting go glides back to now.</summary>
    internal void Mark(double at)
    {
        if (at <= 0 && (double)GetValue(MarkedProperty) > 0) { Motion.To(this, MarkedProperty, 0, 220); return; }
        BeginAnimation(MarkedProperty, null);
        SetValue(MarkedProperty, Math.Clamp(at, 0, 1));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (ActualWidth <= 2 * Ends || e.LeftButton == MouseButtonState.Pressed) return;   // being carried
        Looking?.Invoke(Math.Clamp((e.GetPosition(this).X - Ends) / (ActualWidth - 2 * Ends), 0, 1));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Looking?.Invoke(-1);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, top = Math.Round((h - Band) / 2);
        if (_sky is null || w < 24 || GetValue(InkProperty) is not Brush ink) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // easy to point at
        dc.DrawRoundedRectangle(_sky, null, new Rect(0, top, w, Band), Band / 2, Band / 2);
        double X(double at) => Ends + at * (w - 2 * Ends);
        if (_midnight > 0)
        {
            dc.PushOpacity(0.75);
            dc.DrawRectangle(ink, null, new Rect(Math.Round(X(_midnight)), top - 3, 1, Band + 6));
            dc.Pop();
        }
        var x = X((double)GetValue(MarkedProperty));
        dc.DrawRoundedRectangle(ink, null, new Rect(x - 1.5, top - 4, 3, Band + 8), 1.5, 1.5);
    }
}
