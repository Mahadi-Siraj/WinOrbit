using System.Globalization;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>The next prayer in the closed island (Collapsed capsule › Prayer) and a card when its time begins.</summary>
public partial class IslandWindow
{
    private static readonly Color PrayerGreen = Color.FromRgb(0x4C, 0xC3, 0x8A);
    private static DateTime _prayerSaid;   // for all islands: said once, on whichever screen shows it first

    /// <summary>What stands beside the time: the date, or with the Prayer glance the next prayer.</summary>
    private string CapsuleDate(DateTime now) =>
        Glance == "prayer" && Prayers.Around(now).Next is { } next
            ? $"{PrayerTimes.Name(next.Prayer, next.At.DayOfWeek)} {Prayers.Time(next.At)}"
            : now.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    /// <summary>A prayer that began in the last minutes and was not said yet: up to ten, so a busy island can say it a little later.</summary>
    internal static bool PrayerDue(DateTime? began, DateTime now, DateTime said) => began is { } at && at != said && now - at < TimeSpan.FromMinutes(10);

    /// <summary>Runs on the minute.</summary>
    private void CheckPrayer(DateTime now)
    {
        if (!Hub.Settings.Prayer.Remind || !AddOns.IsOn(AddOns.Prayer) || _expanded || _card || !IsVisible || Hub.Power.Locked || Hub.Power.Display == 0) return;
        var (last, next) = Prayers.Around(now);
        if (last is not { } began || !PrayerDue(began.At, now, _prayerSaid)) return;
        _prayerSaid = began.At;
        ShowPrayer(began.Prayer, began.At, next?.At);
    }

    private void ShowPrayer(Prayer prayer, DateTime at, DateTime? next) =>
        ShowCard(Glyph.Clock, PrayerTimes.Name(prayer, at.DayOfWeek), Prayers.Time(at) + (next is { } then ? $" · next at {Prayers.Time(then)}" : ""), PrayerGreen, 10);
}
