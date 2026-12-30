using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

internal sealed class TextWidget : WidgetView
{
    public TextWidget(WidgetInstance i) : base(i)
    {
        var text = Instance.Opt("text", Lang.T("Make it simple, but significant."));
        var size = SizeOf(Instance.Opt("size", "20"));
        var t = new TextBlock
        {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = Instance.Variant == "bold" ? FontWeights.Bold : Instance.Variant == "light" ? FontWeights.Light : FontWeights.SemiBold,
            TextAlignment = Instance.Opt("align") switch { "center" => TextAlignment.Center, "right" => TextAlignment.Right, _ => TextAlignment.Left },
            LineHeight = size * 1.3
        };
        t.SetResourceReference(TextBlock.ForegroundProperty, Instance.Opt("accent") == "1" ? "T.AccentText" : "T.Text");
        Children.Add(t);
        Background = Brushes.Transparent;
        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { Edit(); e.Handled = true; } };
    }

    /// <summary>The text's size; a shared desktop may hold anything, and WPF refuses 0 or less.</summary>
    internal static double SizeOf(string option) => double.TryParse(option, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && double.IsFinite(s) ? Math.Clamp(s, 8, 200) : 20;

    private void Edit()
    {
        if (Dialogs.Prompt("Edit text", "What should this widget say?", Instance.Opt("text", Lang.T("Make it simple, but significant."))) is { Length: > 0 } t)
        {
            Instance.Options["text"] = t; Save(); Host?.Rebuild();
        }
    }

    protected override void OnStart() { }
    protected override void OnStop() { }

    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Item("Edit text…", Edit));
        items.Add(Choice("Size", "size", ("Small", "14"), ("Medium", "20"), ("Large", "28"), (Lang.Key("Display|very large letters"), "40")));
        items.Add(Choice("Weight", "variant", (Lang.Key("Light|thin letters"), "light"), ("Semibold", ""), ("Bold", "bold")));
        items.Add(Choice("Align", "align", ("Left", ""), ("Centre", "center"), ("Right", "right")));
        items.Add(Item("Use accent colour", () => { Instance.Options["accent"] = Instance.Opt("accent") == "1" ? "0" : "1"; Save(); Host?.Rebuild(); }, Instance.Opt("accent") == "1"));
    }
}

// =====================================================================================
internal sealed class AmbientWidget : WidgetView
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly TextBlock _greeting = new() { FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
    private readonly TextBlock _date = new() { FontSize = 13.5, Foreground = Brushes.White, Opacity = 0.86, Margin = new Thickness(0, 4, 0, 0) };

    public AmbientWidget(WidgetInstance i) : base(i)
    {
        // The wallpaper gradient at full strength, softened by a dark veil so white text always reads.
        Margin = new Thickness(0);   // the card fills the glass; its text keeps the common inset below
        var wash = new Border { Margin = new Thickness(6) };
        wash.SetResourceReference(Border.BackgroundProperty, "T.WashStrong");
        wash.SetResourceReference(Border.CornerRadiusProperty, "R.Control");
        var veil = new Border { Margin = new Thickness(6), Background = new LinearGradientBrush(Color.FromArgb(40, 0, 0, 0), Color.FromArgb(120, 0, 0, 0), 90) };
        veil.SetResourceReference(Border.CornerRadiusProperty, "R.Control");
        Children.Add(wash); Children.Add(veil);
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Inset + 6, 0, Inset + 6, Inset + 4) };
        sp.Children.Add(_greeting); sp.Children.Add(_date);
        Children.Add(sp);
        _timer.Tick += (_, _) => Tick();
    }

    private void Tick()
    {
        var now = DateTime.Now;
        var name = Instance.Opt("name");
        var hello = ClockWidget.Greeting(now);
        _greeting.Text = string.IsNullOrWhiteSpace(name) ? hello : $"{hello}, {name}";
        _date.Text = Fmt.On(now, "dddd, d MMMM");
        _timer.Interval = TimeSpan.FromMinutes(60 - now.Minute);
    }

    protected override void OnStart() { Tick(); _timer.Start(); }
    protected override void OnStop() => _timer.Stop();

    public override void BuildMenu(ItemCollection items) => items.Add(Item("Set name…", () =>
    {
        if (Dialogs.Prompt("Greeting name", "Name to greet (leave empty for none). Stored only on this PC.", Instance.Opt("name")) is { } n) { Instance.Options["name"] = n; Save(); Tick(); }
    }));
}

// =====================================================================================
internal sealed class WeatherWidget : WidgetView
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = Every };
    private readonly StackPanel _body = new() { VerticalAlignment = VerticalAlignment.Center };
    private const double ForecastHeight = 200, LineHeight = 300;
    private int Room => Instance.Height < ForecastHeight ? 0 : Instance.Height < LineHeight ? 1 : 2;
    private int _room;

    public WeatherWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_body);
        _timer.Tick += async (_, _) => await Refresh(false);
        SizeChanged += (_, _) => { if (Running && Room != _room) OnWeatherChanged(); };   // pulled taller: there is room for the next days
        if (Line)
        {
            Background = Brushes.Transparent;   // the whole line answers the pointer, not only its letters
            MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2 && !Hub.Weather.Enabled) { App.Current.ShowMain("settings"); e.Handled = true; } };
        }
    }

    private async Task Refresh(bool force)
    {
        _timer.Interval = Every;
        Waiting(false);
        if (!Hub.Weather.Enabled)
        {
            _body.Children.Clear();
            _room = Room;
            if (Line)
            {
                // Still one quiet line on the wallpaper while weather is off, not a paragraph; a double-click leads to the switch.
                _body.Children.Add(LineRow(LineIcons.Cloud, Lang.T("Weather"), Lang.T("Off · double-click to turn on"), "T.Text3"));
                return;
            }
            _body.Children.Add(WidgetLook.Head("Weather", WidgetLook.Data("off", 10.5, "T.Text3")));
            _body.Children.Add(Ui.Text(Lang.T("It needs the internet, so it waits until you turn it on and choose a place."), "Text.Caption", 12.5));
            _body.Children.Add(Ui.Button("Turn on in Privacy ›", () => App.Current.ShowMain("settings"), "Button.Ghost").With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-8, 6, 0, 0); b.FontSize = 12; b.Padding = new Thickness(8, 4, 8, 4); }));
            return;
        }
        try
        {
            var r = await Hub.Weather.GetAsync(force);
            if (r is not null && Running) Draw(r);
        }
        catch (Exception ex)
        {
            if (!Running) return;
            Waiting(true);
            if (Hub.Weather.Last is { } last) { Draw(last); return; }   // half an hour old beats an error
            _body.Children.Clear();
            if (Line) { _body.Children.Add(LineRow(LineIcons.Cloud, Lang.T("Weather"), Lang.T("Unavailable right now"), "T.Text3").With(r => r.ToolTip = ex.Message)); return; }
            _body.Children.Add(Ui.Text(Lang.T("Weather unavailable"), "Text.Sub", 15));
            _body.Children.Add(Ui.Text(ex.Message, "Text.Caption", 12));
        }
    }

    private static readonly TimeSpan Every = TimeSpan.FromMinutes(31);
    private bool _waiting;

    /// <summary>After a request that failed, Windows' word that the network changed is what starts the next one, not a clock.</summary>
    private void Waiting(bool on)
    {
        if (_waiting == on) return;
        _waiting = on;
        if (on) System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += OnNetwork;
        else System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= OnNetwork;
    }

    private void OnNetwork(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (!_waiting || !Running) return;
        _timer.Stop();
        _timer.Interval = TimeSpan.FromSeconds(5);   // an address comes before the internet does, and seldom alone
        _timer.Start();
    });

    internal void Draw(WeatherReport r)
    {
        {
            var p = Hub.Settings.Privacy;
            _body.Children.Clear();
            _room = Room;
            var unit = p.WeatherFahrenheit ? "°F" : "°C";
            var (text, icon) = WeatherService.Describe(r.Code, r.IsDay);
            var place = string.IsNullOrWhiteSpace(p.WeatherPlace) ? Lang.T("Weather") : p.WeatherPlace;
            if (Line)
            {
                // The line look, for desktop skins: the sky as a line icon, the place and "Cloudy · 24°C" in spaced capitals.
                _body.Children.Add(LineRow(icon, place, $"{text} · {r.Temperature:0}{unit}", "T.Accent"));
                return;
            }
            _body.Children.Add(WidgetLook.Head(place));
            var top = Ui.Grid("auto,*");
            var picture = new Border { Width = 38, Height = 38, VerticalAlignment = VerticalAlignment.Center, Child = Ui.LineIcon(icon, 38, "T.Accent", 1.5) };
            top.Children.Add(picture);
            var sp = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var big = WidgetLook.Big(40).With(t => t.Text = $"{r.Temperature:0}°");
            var words = Ui.Text(Lang.F($"{text} · feels {r.Feels:0}{unit}"), "Text.Caption", 12).With(t => t.Margin = new Thickness(0, 3, 0, 0));
            sp.Children.Add(big);
            sp.Children.Add(words);
            top.Children.Add(sp.At(0, 1));
            _body.Children.Add(top);
            if (Instance.Height < ForecastHeight) return;   // Medium: the place and now; the next days need a taller widget
            if (Instance.Height >= LineHeight && r.Hours.Count > 1)
            {
                // Large: the day ahead as a line. The pointer on it turns the picture and the number above to that hour.
                var h24 = Hub.Settings.General.Use24Hour;
                var line = new WeatherThread { Height = Math.Clamp(Instance.Height - 236, 70, 150), Margin = new Thickness(-6, 12, -6, 0) };
                line.Looking += at =>
                {
                    var hour = r.Hours[Math.Max(0, at)];
                    var (what, drawn) = at <= 0 ? (text, icon) : WeatherService.Describe(hour.Code, hour.IsDay);
                    picture.Child = Ui.LineIcon(drawn, 38, "T.Accent", 1.5);
                    big.Text = at <= 0 ? $"{r.Temperature:0}°" : double.IsNaN(hour.Temperature) ? "–" : $"{hour.Temperature:0}°";
                    words.Text = at <= 0 ? Lang.F($"{text} · feels {r.Feels:0}{unit}") : $"{hour.Time.ToString(h24 ? "ddd HH:mm" : "ddd h tt", CultureInfo.CurrentCulture)} · {what}";
                };
                line.Show(r, false, h24, p.WeatherFahrenheit, false);
                _body.Children.Add(line);
            }
            _body.Children.Add(new Shapes.Rectangle { Height = 1, Opacity = 0.7, Margin = new Thickness(0, 14, 0, 12) }.With(x => x.SetResourceReference(Shapes.Shape.FillProperty, "T.Track")));
            var days = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            foreach (var d in r.Days.Skip(1).Take(3))
            {
                var cell = new StackPanel();
                cell.Children.Add(WidgetLook.Caps(d.Date.ToString("ddd", CultureInfo.CurrentCulture), 10).With(t => t.HorizontalAlignment = HorizontalAlignment.Left));
                cell.Children.Add(Ui.LineIcon(WeatherService.Describe(d.Code).Icon, 17, "T.Text").With(t => { t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(0, 6, 0, 6); }));
                cell.Children.Add(WidgetLook.Data($"{d.Max:0}° {d.Min:0}°", 11.5, "T.Text"));
                days.Children.Add(cell);
            }
            _body.Children.Add(days);
        }
    }

    private bool Line => Instance.Variant == "line";

    /// <summary>The line look: a line icon, then a title and a detail in spaced capitals.</summary>
    private static Grid LineRow(string icon, string title, string detail, string iconBrush)
    {
        var row = Ui.Grid("auto,*");
        row.Children.Add(Ui.LineIcon(icon, 36, iconBrush, 1.5).With(v => v.VerticalAlignment = VerticalAlignment.Center));
        var lines = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(WidgetLook.Caps(title, 13, "T.Text"));
        lines.Children.Add(WidgetLook.Caps(detail, 10.5, "T.Text2").With(t => t.Margin = new Thickness(0, 4, 0, 0)));
        row.Children.Add(lines.At(0, 1));
        return row;
    }

    private void OnWeatherChanged() => _ = Refresh(false);
    protected override void OnStart()
    {
        Hub.Weather.Invalidated += OnWeatherChanged;
        _timer.Start();
        OnWeatherChanged();
    }
    protected override void OnStop()
    {
        Hub.Weather.Invalidated -= OnWeatherChanged;
        Waiting(false);
        _timer.Stop();
    }
    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Choice("Style", "variant", ("Card", ""), ("Line", "line")));
        items.Add(Item("Refresh now", async () => await Refresh(true)));
    }
}
