using System.Windows;
using System.Windows.Controls;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Shell.Pages;

public sealed partial class SettingsPage
{
    /// <summary>Settings › Prayer times: the place, the method, corrections and the card.</summary>
    private UIElement PrayerFold()
    {
        var s = Hub.Settings.Prayer;
        void Changed() { Hub.Store.Save(); Hub.Widgets.RefreshTime(); Hub.Island.Apply(); Rebuild(); }

        var today = Prayers.On(DateTime.Now) is { } t
            ? string.Join(" · ", t.Select((at, i) => $"{PrayerTimes.Name((Prayer)i, at.DayOfWeek)} {Prayers.Time(at)}"))
            : Prayers.Place is null ? "Choose a place to see today's times." : "The sun does not rise or set here today.";
        var place = Prayers.Place is { } p ? p.Name + (s.Lat is null ? " (the weather's place)" : "")
            + (PrayerTimes.FarZone(p.Lon, TimeZoneInfo.Local.GetUtcOffset(DateTime.Now)) ? ". Far from this PC's time zone: the times are on this PC's clock." : "") : "No place chosen";
        var methods = PrayerTimes.Methods;
        var auto = PrayerTimes.Methods.First(m => m.Id == PrayerTimes.MethodFor("auto", Region()).Id);
        var names = methods.Select(m => m.Name).Prepend($"Automatic ({auto.Name})").ToList();
        var chosen = Math.Max(0, Array.FindIndex(methods, m => m.Id == s.Method) + 1);
        var corrections = s.Corrections.Count == 5 && s.Corrections.Any(c => c != 0) ? string.Join("  ", s.Corrections.Select(c => c > 0 ? $"+{c}" : c.ToString())) : "None";

        return Kit.Fold(Glyph.Clock, "Prayer times", "Worked out on this PC from the sun. No internet needed.",
            "Add the Prayer times widget on the Widgets page, or choose Prayer under Dynamic Island › Collapsed capsule. In the launcher type \"prayer\" or a prayer's name. Mosques can differ by a few minutes: use the corrections to match yours.", Kit.FoldState.None,
            Kit.Row("Today", today, Kit.Btn("Add the widget", () => Hub.Widgets.Add("prayer"), Glyph.Add), false),
            Kit.Row("Place", place, Kit.Buttons(
                Kit.Btn("Type coordinates…", () =>
                {
                    var typed = Dialogs.Prompt("Place for prayer times", "Latitude and longitude, for example 51.51, -0.13. A map app shows them when you hold on a spot. They stay on this PC.", s.Lat is { } la && s.Lon is { } lo ? FormattableString.Invariant($"{la}, {lo}") : "");
                    if (string.IsNullOrWhiteSpace(typed)) return;
                    if (PrayerTimes.Coordinates(typed) is not { } at) { Dialogs.Message("Not a place", "Type two numbers: latitude (-90 to 90) and longitude (-180 to 180)."); return; }
                    (s.Lat, s.Lon) = (at.Lat, at.Lon);
                    Changed();
                }),
                Kit.Btn("Use the weather's", () => { (s.Lat, s.Lon) = (null, null); Changed(); }).With(b => b.Visibility = s.Lat is not null && Hub.Settings.Privacy.WeatherPlace.Length > 0 ? Visibility.Visible : Visibility.Collapsed))),
            Kit.Row("Method", "Communities use different angles for Fajr and Isha.", Kit.Combo(names, chosen, i => { s.Method = i == 0 ? "auto" : methods[i - 1].Id; Changed(); }, 300)),
            Kit.Row("Asr", "When a shadow is as long as its object, or twice as long.", Kit.Segmented(["Standard", "Hanafi"], s.Hanafi ? 1 : 0, i => { s.Hanafi = i == 1; Changed(); }, "Asr")),
            Kit.Row("Corrections", $"Minutes for Fajr, Dhuhr, Asr, Maghrib and Isha: {corrections}", Kit.Btn("Change…", () =>
            {
                var typed = Dialogs.Prompt("Corrections", "Five numbers, in minutes: Fajr, Dhuhr, Asr, Maghrib, Isha. For example 0 2 0 0 -3.", s.Corrections.Count == 5 ? string.Join(" ", s.Corrections) : "0 0 0 0 0");
                if (string.IsNullOrWhiteSpace(typed)) return;
                if (PrayerTimes.Corrections(typed) is not { } five) { Dialogs.Message("Not five numbers", "Type five whole numbers between -60 and 60, with spaces between them."); return; }
                s.Corrections = [.. five];
                Changed();
            })),
            Kit.Row("Hijri date", PrayerTimes.Hijri(DateTime.Now, s.HijriShift)?.Text ?? "Not known for this year.", Kit.Segmented(["A day earlier", "As calculated", "A day later"], Math.Clamp(s.HijriShift, -1, 1) + 1, i => { s.HijriShift = i - 1; Changed(); }, "Hijri date")),
            Kit.ToggleRow("Say it on the island", "A quiet card when a prayer's time begins. No sound.", s.Remind, v => { s.Remind = v; Hub.Store.Save(); }));
    }

    private static string Region()
    {
        try { return System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { return ""; }
    }
}
