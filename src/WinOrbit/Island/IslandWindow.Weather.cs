using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// The weather page: now (big temperature, condition, feels-like, wind, humidity, the next sunrise or sunset), the next
/// three days, and a line for the next day and night (or the week). Looking along the line turns the page, and the sky
/// behind the glass, to that hour. While it is open the glass takes on the sky's colours — blue for a
/// clear day, slate for rain, deep indigo at night. Weather needs the internet, so like the widget it stays off until
/// it is switched on (with a place) in Settings › Privacy; it shares the widget's 30-minute cache.
/// </summary>
public partial class IslandWindow
{
    private Brush? _skyWash;
    private string _skyKey = "";

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static readonly Color RainBlue = Color.FromRgb(0x5A, 0xA9, 0xFF);

    /// <summary>Rain (or snow) is likely soon while it's dry now: a card, once per spell.</summary>
    private void OnRainSoon(int minutes, int chance, string what)
    {
        if (!S.RainAlerts || Held("rain alert")) return;
        var place = Hub.Settings.Privacy.WeatherPlace;
        var detail = chance >= 0 ? Lang.F($"{chance}% chance") : Lang.T("Likely");
        if (!string.IsNullOrWhiteSpace(place)) detail += " · " + place.Split(',')[0];
        ShowCard(Glyph.Cloud, RainAlerts.Title(minutes, what), detail, RainBlue, 6,
            onClick: S.Modules.Contains("weather") ? () => { Expand(false); ShowTab("weather"); } : null);
    }

    private void RefreshWeather()
    {
        UpdateSky();
        if (_expanded && _tab == "weather") ShowWeather();
    }

    private async void ShowWeather(bool force = false)
    {
        if (!Hub.Weather.Enabled)
        {
            WeatherOff();
            SetSky(null);
            return;
        }
        var shown = Hub.Weather.Last;
        if (shown is not null) RenderWeather(shown);
        else WeatherMessage(LineIcons.CloudSun, Lang.T("Getting the weather…"), Hub.Settings.Privacy.WeatherPlace);
        try
        {
            var r = await Hub.Weather.GetAsync(force);
            if (r is null || ReferenceEquals(r, shown) || !_expanded || _tab != "weather") return;
            RenderWeather(r);
        }
        catch (Exception ex)
        {
            if (_tab != "weather") return;
            if (shown is null) WeatherMessage(LineIcons.Cloud, Lang.T("Weather unavailable"), ex.Message);
            else if (DateTime.Now - shown.Fetched > TimeSpan.FromHours(1))   // an hour-old sky is no longer "now"
            {
                var h24 = Hub.Settings.General.Use24Hour;
                WeatherMessage(LineIcons.Cloud, Lang.T("Weather unavailable"), Lang.F($"Last updated {(shown.Fetched.Date == DateTime.Today ? "" : shown.Fetched.ToString("ddd ", CultureInfo.CurrentCulture))}{Fmt.Said(shown.Fetched, h24)}"));
                SetSky(null);
            }
        }
    }

    private void WeatherOff()
    {
        var sp = WeatherMessage(LineIcons.CloudSun, Lang.T("Weather is off"),
            Lang.T("It needs the internet, so it stays off until you turn it on and choose a place. Only that place's coordinates are sent, to Open-Meteo (no account)."));
        var b = Ui.Button("Set up weather", () => { Collapse(); App.Current.ShowMain("settings"); });
        b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 12, 0, 0); b.FontSize = 12;
        sp.Children.Add(b);
    }

    private StackPanel WeatherMessage(string icon, string title, string detail)
    {
        TabWeather.Children.Clear();
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 330 };
        sp.Children.Add(Ui.LineIcon(icon, 34, "T.Text3", 1.5));
        sp.Children.Add(Ui.Text(title, "Text.Sub", 15).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 3); }));
        sp.Children.Add(Ui.Text(detail, "Text.Caption", 12).With(t => { t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; }));
        TabWeather.Children.Add(sp);
        return sp;
    }

    private bool _weatherWeek;

    private void RenderWeather(WeatherReport r)
    {
        var p = Hub.Settings.Privacy;
        var h24 = Hub.Settings.General.Use24Hour;
        var ci = CultureInfo.CurrentCulture;
        TabWeather.Children.Clear();

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // ---- now, or the hour or day being looked at
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var picture = new Border { Width = 50, Height = 50, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 14, 0) };
        top.Children.Add(picture);
        var now = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var label = Ui.Text("", "Text.Label", 11).With(t => t.TextTrimming = TextTrimming.CharacterEllipsis);
        var big = new TextBlock { FontSize = S.PanelHeight < 285 ? 32 : 40, FontWeight = FontWeights.SemiBold, Margin = new Thickness(-2, -4, 0, -4) };
        var words = Ui.Text("", "Text.Body", 12.5).With(t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; });
        var small = Ui.Text("", "Text.Caption", 11.5).With(t => { t.Margin = new Thickness(0, 2, 0, 0); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; });
        now.Children.Add(label); now.Children.Add(big); now.Children.Add(words); now.Children.Add(small);
        Grid.SetColumn(now, 1);
        top.Children.Add(now);

        var pictured = "";
        void Say(WeatherGlimpse g)
        {
            (label.Text, big.Text, words.Text, small.Text) = (g.Label, g.Big, g.Words, g.Small);
            var (_, icon) = WeatherService.Describe(g.Code, g.Day);
            if (pictured != icon)
            {
                pictured = icon;
                picture.Child = Ui.LineIcon(icon, 50, Ink(g.Code, g.Day), 1.4);
            }
            SetSky(g.Code, g.Day);
        }
        Say(WeatherGlimpse.Now(r, p, h24, S.PanelWidth >= 440));

        // ---- the next three days; a press turns the line under them into the week and back
        var days = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var d in r.Days.Skip(1).Take(3))
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Ui.Text(d.Date.ToString("ddd", ci), "Text.Caption", 11.5, FontWeights.SemiBold, "T.Text2").With(t => t.VerticalAlignment = VerticalAlignment.Center));
            row.Children.Add(Ui.LineIcon(WeatherService.Describe(d.Code).Icon, 16, Ink(d.Code, true), 1.7).With(v => { Grid.SetColumn(v, 1); v.HorizontalAlignment = HorizontalAlignment.Left; }));
            var temps = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            temps.Inlines.Add(new Run($"{d.Max:0}°") { FontWeight = FontWeights.SemiBold });
            temps.Inlines.Add(new Run($"  {d.Min:0}°").With(run => run.SetResourceReference(TextElement.ForegroundProperty, "T.Text3")));
            Grid.SetColumn(temps, 2);
            row.Children.Add(temps);
            days.Children.Add(row);
        }

        // ---- the line
        var line = new WeatherThread { Focusable = true, FocusVisualStyle = (Style)FindResource("Focus") };
        line.Looking += i =>
        {
            var g = i < 0 || i == 0 && !line.Week ? WeatherGlimpse.Now(r, p, h24, S.PanelWidth >= 440)
                : line.Week ? WeatherGlimpse.Of(r.Days[i], p, h24, i == 0) : WeatherGlimpse.Of(r.Hours[i], r, p, h24);
            Say(g);
            if (i >= 0 && line.IsKeyboardFocused) SearchFeedback.Announce(line, "WinOrbit.Weather.Line", $"{g.Label}, {g.Big}, {g.Words}, {g.Small}");
        };
        var turn = Ui.Text("", "Text.Caption", 11, FontWeights.SemiBold, "T.Text2");
        // Whose data this is: Open-Meteo's licence (CC BY 4.0) asks for it next to the forecast.
        var foot = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
        foot.Children.Add(Ui.Text(Lang.T("Open-Meteo.com"), "Text.Caption", 10, null, "T.Text3").With(t => { t.Margin = new Thickness(10, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(t, Dock.Right); }));
        foot.Children.Add(turn);
        days.Children.Add(foot);
        Button press = null!;
        press = Ui.Button("", () => { _weatherWeek = !_weatherWeek; Lay(true); }, "Button.Ghost")
            .With(b => { b.Content = days; b.Padding = new Thickness(9, 5, 9, 6); b.Margin = new Thickness(8, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center; });
        void Lay(bool grow)
        {
            var week = _weatherWeek && r.Days.Count > 1 || r.Hours.Count < 2;
            line.Show(r, week, h24, p.WeatherFahrenheit, grow);
            turn.Text = week ? Lang.T("‹ Hours") : Lang.T("Week ›");
            System.Windows.Automation.AutomationProperties.SetName(press, week ? Lang.T("Show the next hours") : Lang.T("Show the week"));
            press.ToolTip = week ? Lang.T("Show the next hours") : Lang.T("Show the week");
        }
        Lay(true);
        Grid.SetColumn(press, 2);
        if (r.Days.Count > 1) top.Children.Add(press);
        root.Children.Add(top);

        if (r.Hours.Count > 1 || r.Days.Count > 1)
        {
            var card = new Border { Child = line, Padding = new Thickness(4, 5, 4, 3), Margin = new Thickness(0, 8, 0, 0), MaxHeight = 220 };
            card.SetResourceReference(StyleProperty, "Card.Inset");
            card.Padding = new Thickness(4, 5, 4, 3);
            Grid.SetRow(card, 1);
            root.Children.Add(card);
        }
        TabWeather.Children.Add(root);
        if (Motion.Intensity > 0.01) Motion.Enter(root, 6, 200);
    }

    /// <summary>Each condition's icon colour: warm sun, pale moon, grey cloud, blue rain, icy snow, violet storm.</summary>
    private static Brush Ink(int code, bool day)
    {
        var c = code switch
        {
            0 or 1 => day ? Color.FromRgb(0xFF, 0xC2, 0x3D) : Color.FromRgb(0xC7, 0xD2, 0xFE),
            2 => day ? Color.FromRgb(0xFF, 0xCE, 0x6B) : Color.FromRgb(0xB4, 0xC0, 0xE0),
            >= 51 and <= 67 or >= 80 and <= 82 => Color.FromRgb(0x5A, 0xA9, 0xFF),
            >= 71 and <= 77 or 85 or 86 => Color.FromRgb(0x9F, 0xD8, 0xFF),
            >= 95 => Color.FromRgb(0xB7, 0x94, 0xF6),
            _ => Color.FromRgb(0xA9, 0xB8, 0xCC),
        };
        return Frozen(new SolidColorBrush(ColorMath.ForMode(c, Hub.Theme.IsDark)));
    }

    /// <summary>The sky behind the glass for a condition: (top-left light, middle, far corner).</summary>
    internal static (Color A, Color B, Color C) SkyColors(int code, bool day) => (code, day) switch
    {
        (0 or 1, true) => (Color.FromRgb(0x3B, 0x9E, 0xFF), Color.FromRgb(0x7F, 0xD4, 0xFF), Color.FromRgb(0xFF, 0xD5, 0x80)),
        (2, true) => (Color.FromRgb(0x4A, 0x90, 0xE2), Color.FromRgb(0x9F, 0xC5, 0xE8), Color.FromRgb(0xD6, 0xE2, 0xEE)),
        (>= 95, _) => (Color.FromRgb(0x7E, 0x5B, 0xC9), Color.FromRgb(0x3E, 0x36, 0x7A), Color.FromRgb(0x5B, 0x3F, 0x9E)),
        (>= 51 and <= 67 or >= 80 and <= 82, _) => (Color.FromRgb(0x3A, 0x6E, 0xA5), Color.FromRgb(0x5D, 0x8A, 0xB8), Color.FromRgb(0x2C, 0x4A, 0x6E)),
        (>= 71 and <= 77 or 85 or 86, _) => (Color.FromRgb(0xB8, 0xD8, 0xF5), Color.FromRgb(0xE6, 0xF0, 0xFA), Color.FromRgb(0x9E, 0xC1, 0xE6)),
        (0 or 1, false) => (Color.FromRgb(0x3B, 0x2F, 0x8F), Color.FromRgb(0x1E, 0x2A, 0x78), Color.FromRgb(0x0F, 0x17, 0x4A)),
        (_, false) => (Color.FromRgb(0x3D, 0x45, 0x66), Color.FromRgb(0x2A, 0x33, 0x55), Color.FromRgb(0x1A, 0x20, 0x38)),
        _ => (Color.FromRgb(0x8A, 0x9B, 0xB0), Color.FromRgb(0xA0, 0xAE, 0xC0), Color.FromRgb(0x6B, 0x7A, 0x8F)),
    };

    private void SetSky(WeatherReport? r)
    {
        if (r is not null) { SetSky(r.Code, r.IsDay); return; }
        _skyWash = null; _skyKey = "";
        UpdateArtWash();
    }

    private void SetSky(int code, bool day)
    {
        var (a, b, c) = SkyColors(code, day);
        var key = $"sky:{a}{b}{c}";
        if (key == _skyKey && _skyWash is not null) { UpdateArtWash(); return; }
        (_skyWash, _skyKey) = (WashBrush(a, b, c), key);
        UpdateArtWash();
    }
}

/// <summary>What the top of the weather page says about now, one hour or one day.</summary>
internal sealed record WeatherGlimpse(string Label, string Big, string Words, string Small, int Code, bool Day)
{
    internal static WeatherGlimpse Now(WeatherReport r, PrivacySettings p, bool h24, bool roomy)
    {
        var details = new List<string>();
        if (r.Days.Count > 0) details.Add($"↑ {r.Days[0].Max:0}°  ↓ {r.Days[0].Min:0}°");
        details.Add($"{r.Wind:0} {(p.WeatherFahrenheit ? Lang.T("mph") : Lang.T("km/h"))}");
        if (r.Humidity >= 0 && roomy) details.Add($"{r.Humidity}%");
        if (SunEvent(r, h24) is { } sun) details.Add(sun);
        return new(p.WeatherPlace.ToUpper(CultureInfo.CurrentCulture), $"{r.Temperature:0}°", Lang.F($"{WeatherService.Describe(r.Code, r.IsDay).Text} · feels {r.Feels:0}°"), string.Join(" · ", details), r.Code, r.IsDay);
    }

    internal static WeatherGlimpse Of(WeatherHour h, WeatherReport r, PrivacySettings p, bool h24)
    {
        var today = r.Hours.Count == 0 || h.Time.Date == r.Hours[0].Time.Date;
        return new(((today ? Lang.T("Today") : h.Time.ToString("dddd", CultureInfo.CurrentCulture)) + " · " + h.Time.ToString(h24 ? "HH:mm" : "h tt", CultureInfo.CurrentCulture)).ToUpper(CultureInfo.CurrentCulture),
            double.IsNaN(h.Temperature) ? "–" : $"{h.Temperature:0}°", WeatherService.Describe(h.Code, h.IsDay).Text, Chance(h.RainChance, h.Code), h.Code, h.IsDay);
    }

    internal static WeatherGlimpse Of(WeatherDay d, PrivacySettings p, bool h24, bool today)
    {
        var small = new List<string>();
        if (Chance(d.RainChance, d.Code, true) is { Length: > 0 } rain) small.Add(rain);   // next to the sun's times there is less room
        if (d.Sunrise is { } up && d.Sunset is { } down && up > DateTime.MinValue && down > up) small.Add(Lang.F($"sun {Fmt.Said(up, h24)}–{Fmt.Said(down, h24)}"));
        return new((today ? Lang.T("Today") : Fmt.On(d.Date, "dddd d MMMM")).ToUpper(CultureInfo.CurrentCulture), $"{d.Max:0}°",
            Lang.F($"{WeatherService.Describe(d.Code).Text} · low {d.Min:0}°"), string.Join(" · ", small), d.Code, true);
    }

    /// <summary>"60% chance of snow"; nothing when the forecast has no number.</summary>
    internal static string Chance(int percent, int code, bool brief = false)
    {
        if (percent < 5) return percent < 0 ? "" : Lang.T("Dry");
        var snow = code is >= 71 and <= 77 or 85 or 86;
        if (brief) return snow ? Lang.F($"{percent}% snow") : Lang.F($"{percent}% rain");
        return snow ? Lang.F($"{percent}% chance of snow") : Lang.F($"{percent}% chance of rain");
    }

    /// <summary>"Sunset 16:07" by day, "Sunrise 07:25" by night (in the place's own time).</summary>
    internal static string? SunEvent(WeatherReport r, bool h24)
    {
        var placeNow = r.Hours.Count > 0 ? r.Hours[0].Time : DateTime.Now;
        if (r.IsDay) return r.Days.FirstOrDefault()?.Sunset is { } set ? Lang.F($"Sunset {Fmt.Said(set, h24)}") : null;
        var rise = r.Days.Select(d => d.Sunrise).FirstOrDefault(s => s is { } v && v > placeNow);
        return rise is { } v2 ? Lang.F($"Sunrise {Fmt.Said(v2, h24)}") : null;
    }
}
