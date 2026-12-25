using System.Windows;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Shell.Pages;

public sealed partial class SettingsPage
{
    /// <summary>Settings › Your place: for everything that is worked out from the sky.</summary>
    private UIElement PlaceFold()
    {
        var s = Hub.Settings.Place;
        void Changed() { Hub.Store.Save(); Hub.Widgets.RefreshTime(); Hub.Island.Apply(); Rebuild(); }
        var place = Here.Place is { } p ? p.Name + (s.Lat is null ? Lang.T(" (the weather's place)") : "")
            + (PrayerTimes.FarZone(p.Lon, TimeZoneInfo.Local.GetUtcOffset(DateTime.Now)) ? Lang.T(". Far from this PC's time zone: the times are on this PC's clock.") : "") : Lang.T("No place chosen");
        return Kit.Fold(Glyph.Globe, "Your place", "For the sun, the moon and Skylight. It stays on this PC.",
            "The Sun widget, Skylight, the moon and the launcher's sunrise and sunset are worked out for this place, without internet. Without one of your own, the weather's place is used.", Kit.FoldState.None,
            Kit.Row("Place", place, Kit.Buttons(
                Kit.Btn("Choose…", () =>
                {
                    var typed = Dialogs.Prompt("Your place", "A large city near you, for example London, or latitude and longitude, for example 51.51, -0.13. A map app shows them when you hold on a spot.",
                        s.Lat is { } la && s.Lon is { } lo ? s.Name.Length > 0 ? s.Name : FormattableString.Invariant($"{la}, {lo}") : "");
                    if (string.IsNullOrWhiteSpace(typed)) return;
                    if (Here.Read(typed) is not { } at)
                    {
                        Dialogs.Message("Place not found", "WinOrbit knows only the best-known cities without internet. Type two numbers instead: latitude (-90 to 90) and longitude (-180 to 180).");
                        return;
                    }
                    (s.Lat, s.Lon, s.Name) = at;
                    Changed();
                }),
                Kit.Btn("Clear", () => { (s.Lat, s.Lon, s.Name) = (null, null, ""); Changed(); }).With(b => b.Visibility = s.Lat is not null ? Visibility.Visible : Visibility.Collapsed)), false));
    }

    /// <summary>Settings › Add-ons: extras that stay out of sight until somebody wants them. Each one's own settings follow once it is on.</summary>
    private IEnumerable<UIElement> AddOnFolds()
    {
        var rows = AddOns.All.Select((a, i) => Kit.ToggleRow(a.Name, a.About, AddOns.IsOn(a.Id), v => { AddOns.Set(a.Id, v); Rebuild(); }, i > 0, a.Glyph)).ToArray();
        yield return Kit.Fold(Glyph.Add, "Add-ons", "Extras that not everybody needs.", "While one is off you won't see it anywhere: not in the widgets, on the island or in the launcher.", Kit.FoldState.Count, rows);
        if (AddOns.IsOn(AddOns.Prayer)) yield return PrayerFold();
    }
}
