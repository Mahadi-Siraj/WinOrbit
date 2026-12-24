using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// Weather in the closed island's glass: a snow globe, or rain on the pane. Always one of them, or whatever falls outside.
/// Carrying the island whirls the snow up and shakes the drops off (<see cref="Carry"/>); opening it clears the glass.
/// </summary>
public partial class IslandWindow
{
    private Sky _skyDemo;
    private bool _skyCleared = true;
    private DispatcherTimer? _skyDemoEnd;

    /// <summary>What falls for a setting ("Off", "Weather", "Snow", "Rain") and the last forecast. One from hours ago says nothing about now.</summary>
    internal static Sky SkyFor(string setting, WeatherReport? last, DateTime now) => setting switch
    {
        "Snow" => Sky.Snow,
        "Rain" => Sky.Rain,
        "Weather" when last is not null && now - last.Fetched < TimeSpan.FromHours(2) => Falling(last.Code),
        _ => Sky.None,
    };

    /// <summary>Snow, rain or neither (WMO codes).</summary>
    internal static Sky Falling(int code) => code is >= 71 and <= 77 or 85 or 86 ? Sky.Snow : RainAlerts.IsWet(code) ? Sky.Rain : Sky.None;

    internal void UpdateSky()
    {
        var sky = _skyDemo != Sky.None ? _skyDemo : SkyFor(S.WeatherInGlass, Hub.Weather.Last, DateTime.Now);
        PillWeather.Corners(Pill.CornerRadius);
        PillWeather.Show(sky);
        if (sky == Sky.None) return;
        PillWeather.Colours(PillWeather.TryFindResource("T.Text") is not SolidColorBrush ink || ink.Color.R > 0x80);
        PillWeather.Live(PillWeather.Awake);   // Reduced Motion may have changed
        UpdateSkyLife();
    }

    private void UpdateSkyLife()
    {
        if (PillWeather.Sky == Sky.None) return;
        // The open panel is for reading. Closing it shakes the globe.
        if (_expanded != _skyCleared)
        {
            _skyCleared = _expanded;
            Motion.To(PillWeather, OpacityProperty, _expanded ? 0 : 1, _expanded ? 90 : 320);
        }
        var on = IsVisible && !_expanded && !_autoHidden && Hub.Power.IsScreenShowing;
        if (on == PillWeather.Awake) return;
        PillWeather.Live(on);
        if (on) PillWeather.Stir(0.7);
    }

    private void DemoSky(Sky sky)
    {
        _skyDemo = sky;
        PillWeather.Show(Sky.None);   // from the first flake, also when it is on already
        UpdateSky();
        _skyDemoEnd ??= new DispatcherTimer(TimeSpan.FromSeconds(16), DispatcherPriority.Background, (_, _) => { _skyDemoEnd!.Stop(); _skyDemo = Sky.None; UpdateSky(); }, Dispatcher);
        _skyDemoEnd.Stop();
        _skyDemoEnd.Start();
    }

    /// <summary>The island's speed on the screen, from the one along its edge and the one away from it.</summary>
    internal static (double X, double Y) OnScreen(string edge, double along, double away) => edge switch
    {
        "Bottom" => (along, -away),
        "Left" => (away, along),
        "Right" => (-away, along),
        _ => (along, away),
    };
}
