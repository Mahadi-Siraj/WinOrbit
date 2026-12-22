using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Shapes = System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

internal sealed class CalendarWidget : WidgetView
{
    private readonly MonthView _month = new();
    private readonly DispatcherTimer _midnight = new();

    public CalendarWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_month);
        SizeChanged += (_, e) => { _month.CellSize = Math.Clamp(Math.Min((e.NewSize.Width - 8) / 7.4, (e.NewSize.Height - 54) / 6.3), 20, 44); _month.Build(); };
        _midnight.Tick += (_, _) => { _month.ShowToday(); Arm(); };
    }

    private void Arm() { _midnight.Interval = DateTime.Today.AddDays(1) - DateTime.Now + TimeSpan.FromSeconds(2); _midnight.Start(); }
    protected override void OnStart() { _month.ShowToday(); Arm(); }
    protected override void OnStop() => _midnight.Stop();
    public override void BuildMenu(ItemCollection items) => items.Add(Item("Go to today", _month.ShowToday));
}

// =====================================================================================
internal sealed class WorldClockWidget : WidgetView
{
    public static readonly (string Id, string City)[] Cities =
    {
        ("UTC", "UTC"), ("Pacific Standard Time", "Los Angeles"), ("Eastern Standard Time", "New York"), ("E. South America Standard Time", "São Paulo"),
        ("GMT Standard Time", "London"), ("W. Europe Standard Time", "Berlin"), ("Arabian Standard Time", "Dubai"), ("India Standard Time", "Mumbai"),
        ("Singapore Standard Time", "Singapore"), ("China Standard Time", "Shanghai"), ("Tokyo Standard Time", "Tokyo"), ("AUS Eastern Standard Time", "Sydney")
    };

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly StackPanel _rows = new() { VerticalAlignment = VerticalAlignment.Center };
    private List<string> Zones => Instance.Opt("zones", "Eastern Standard Time;GMT Standard Time;Tokyo Standard Time").Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();

    public WorldClockWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_rows);
        _timer.Tick += (_, _) => Tick();
    }

    private void Tick()
    {
        _rows.Children.Clear();
        var now = DateTime.UtcNow;
        var local = TimeZoneInfo.Local.GetUtcOffset(now);
        foreach (var id in Zones.Take(MaxCities))
        {
            TimeZoneInfo tz;
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(id); } catch { continue; }
            var there = TimeZoneInfo.ConvertTimeFromUtc(now, tz);
            var diff = tz.GetUtcOffset(now) - local;
            var city = Cities.FirstOrDefault(c => c.Id == id).City ?? id;
            if (_rows.Children.Count > 0)
                _rows.Children.Add(new Shapes.Rectangle { Height = 1, Opacity = 0.7, Margin = new Thickness(16, 4, 0, 4), SnapsToDevicePixels = true }.With(r => r.SetResourceReference(Shapes.Shape.FillProperty, "T.Track")));
            var row = Ui.Grid("auto,*,auto");
            // A filled dot in daylight, a hollow one at night.
            var day = IsDaytime(there);
            var dot = new Shapes.Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = day ? "Daytime there" : "Night-time there" };
            if (day) dot.SetResourceReference(Shapes.Shape.FillProperty, "T.Accent");
            else { dot.StrokeThickness = 1.2; dot.SetResourceReference(Shapes.Shape.StrokeProperty, "T.Text3"); }
            row.Children.Add(dot);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(WidgetLook.Caps(city, 11, "T.Text"));
            var rel = Relative(diff, there.Date, DateTime.Now.Date);
            left.Children.Add(WidgetLook.Data(rel, 10.5, "T.Text3").With(t => t.Margin = new Thickness(0, 2, 0, 0)));
            row.Children.Add(left.At(0, 1));
            var time = WidgetLook.Big(26);
            time.Text = Fmt.Time(there, Hub.Settings.General.Use24Hour);
            time.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(time.At(0, 2));
            _rows.Children.Add(row);
        }
        if (_rows.Children.Count == 0) _rows.Children.Add(Ui.Text("Right-click to choose cities.", "Text.Caption"));
        _timer.Interval = TimeSpan.FromSeconds(60 - DateTime.Now.Second) + TimeSpan.FromMilliseconds(30);
    }

    /// <summary>Daytime is 6:00 to 17:59 wherever the city is.</summary>
    internal static bool IsDaytime(DateTime there) => there.Hour is >= 6 and < 18;

    /// <summary>The most cities one widget shows (a Large widget fits five rows).</summary>
    internal const int MaxCities = 5;

    /// <summary>The line under a city: "+5.5h", "−8h · yesterday", "same time".</summary>
    internal static string Relative(TimeSpan diff, DateTime thereDate, DateTime hereDate)
    {
        var rel = diff == TimeSpan.Zero ? "same time" : $"{(diff > TimeSpan.Zero ? "+" : "−")}{Math.Abs(diff.TotalHours).ToString("0.##", CultureInfo.InvariantCulture)}h";
        if (thereDate.Date != hereDate.Date) rel += thereDate.Date > hereDate.Date ? " · tomorrow" : " · yesterday";
        return rel;
    }

    /// <summary>Whether a city can be ticked in the menu: always to untick it, and to add one only while fewer than <see cref="MaxCities"/> are chosen.</summary>
    internal static bool CanToggle(IReadOnlyCollection<string> chosen, string id) => chosen.Contains(id) || chosen.Count < MaxCities;

    protected override void OnStart() { Tick(); _timer.Start(); }
    protected override void OnStop() => _timer.Stop();

    public override void BuildMenu(ItemCollection items)
    {
        var cities = new MenuItem { Header = "Cities" };
        var zones = Zones;
        foreach (var (id, city) in Cities)
        {
            var item = Item(city, () =>
            {
                if (!zones.Remove(id)) zones.Add(id);
                Instance.Options["zones"] = string.Join(';', zones);
                Save(); Tick();
            }, zones.Contains(id));
            // Only five fit: once five are ticked, untick one before adding another (no silent sixth that never shows).
            if (!CanToggle(zones, id)) { item.IsEnabled = false; item.ToolTip = $"Up to {MaxCities} cities: untick one first"; ToolTipService.SetShowOnDisabled(item, true); }
            cities.Items.Add(item);
        }
        items.Add(cities);
    }
}
