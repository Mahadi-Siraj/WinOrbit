using System.Windows;
using System.Windows.Controls;
using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The Day tab (off until you choose it), the running kind in the closed capsule, and the two cards of the day: a kind
/// that ended while the PC slept, and time for some water. What it shows comes from <see cref="DayBook"/>.
/// </summary>
public partial class IslandWindow
{
    internal const string GlyphDay = "\uE9D9";
    private DayBoard? _day;
    private ContextMenu? _dayMenu;                   // the island stays open while it is
    private (DaySpan Span, bool Longest)? _dayEnded; // ended while nobody could see it

    private void InitDay()
    {
        Hub.Day.Changed += OnDay;
        Hub.Day.EndedAway += OnDayEnded;
        Hub.Day.Thirsty += OnThirsty;
    }

    private void CleanupDay()
    {
        Hub.Day.Changed -= OnDay;
        Hub.Day.EndedAway -= OnDayEnded;
        Hub.Day.Thirsty -= OnThirsty;
        UpdateDayLife();
    }

    private void OnDay() { if (!_expanded) RefreshCompact(); }

    /// <summary>The board follows the day only while you look at it.</summary>
    private void UpdateDayLife()
    {
        if (!(_expanded && _tab == "day" && IsVisible)) { _day?.Stop(); return; }
        if (_day is null)
        {
            _day = new DayBoard(DayPlace.Island)
            {
                CanOpenCalendar = () => ActiveTabs().Contains("calendar"),
                OpenCalendar = day =>
                {
                    ShowTab("calendar");
                    if (day.Date == DateTime.Today) return;
                    _calDay = day.Date;
                    CalView.Select(_calDay);
                    UpdateCalendar();
                },
                MenuOpening = menu =>
                {
                    // The one before may still be fading out when the next opens, so only the last one lets go.
                    _dayMenu = menu;
                    menu.Closed += (_, _) => { if (_dayMenu != menu) return; _dayMenu = null; ArmCollapse(); };
                }
            };
            // The island takes no keys until something in it asks for them.
            _day.Box!.PreviewMouseDown += (_, _) => { SetInteractive(true); Dispatcher.BeginInvoke(() => _day.Box.Focus()); };
            TabDay.Children.Add(_day);
        }
        _day.Start();
    }

    // ----- the closed capsule -----

    /// <summary>A kind is running, and its focus block (if it has one) is not already shown as the timer.</summary>
    private static bool DayRunning => Hub.Day.Run is { } run && !(run.Timed && S.ShowTimer && Hub.Timers.IsActive);

    /// <summary>Time on a kind lasts for hours, so a song that plays keeps the capsule and the kind waits beside it. Over a paused song it comes first.</summary>
    internal static bool DayFirst(bool running, bool media, bool playing) => running && !(media && playing);

    private void UpdateDay(bool show)
    {
        CDay.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || Hub.Day.Run is not { } run) return;
        var ink = DayLine.ColourKey(run.Kind);
        CDayGlyph.SetResourceReference(TextBlock.ForegroundProperty, ink);
        CDayText.SetResourceReference(RollingText.ForegroundProperty, ink);
        var text = DayTip();
        CDayText.Text = text;
    }

    private static string DayTip() => Hub.Day.Run is { } run ? $"{Hub.Day.Name(run.Kind)} {DayMath.Long(Hub.Day.RunTime)}" : "";

    /// <summary>How much of the kind's goal is done, today or this week as it is set, for the ring round its bubble.</summary>
    private static double DayDone()
    {
        if (Hub.Day.Run is not { } run) return 0;
        var kind = Hub.Day.Kind(run.Kind);
        return kind.GoalMinutes <= 0 ? 1 : Math.Clamp(Hub.Day.State(kind, DateTime.Today).Level, 0, 1);
    }

    // ----- cards -----

    private static bool Unseen => Hub.Power.Locked || Hub.Power.Display == 0;

    /// <summary>It waits for the PC to be unlocked with its screen on, however long that takes.</summary>
    private void OnDayEnded(DaySpan span, bool longest) { if (Reminders.Keep) return; _dayEnded = (span, longest); TellDayEnded(); }

    private void TellDayEnded()
    {
        if (_dayEnded is not { } e || Unseen) return;
        _dayEnded = null;
        ShowOrOwe(() => ShowDayEnded(e.Span.Kind, e.Span.End.ToLocalTime(), e.Longest));
    }

    internal static (string Title, string Detail) DayEndedText(string kind, DateTime end, bool longest) =>
        (Lang.F($"{Hub.Day.Name(kind)} ended {Fmt.Said(end, Hub.Settings.General.Use24Hour)}"), longest ? Lang.F($"Nobody stopped it for {DayMath.Longest.TotalHours:0} hours") : Lang.T("The PC was asleep or off after that"));

    private static string DayColour(string kind) => DayLine.ColourKey(kind)["T.Own.".Length..];

    private void ShowDayEnded(string kind, DateTime end, bool longest, bool real = true)
    {
        var (title, detail) = DayEndedText(kind, end, longest);
        ShowCard(GlyphDay, title, detail, OwnColour(DayColour(kind)), 8,
            actions: [(Glyph.Play, Lang.T("Go on"), () => { if (real && Hub.Day.Run is null) Hub.Day.Start(kind); })]);
    }

    private void OnThirsty()
    {
        if (Reminders.Keep || Unseen || Held("glass of water", count: false)) return;   // coming back begins a new wait
        var had = Hub.Day.Sips(DateTime.Now).Count;
        ShowOrOwe(() => { if (Hub.Day.Sips(DateTime.Now).Count == had) ShowThirsty(); else PayOwedSoon(); });   // drunk in the meantime
    }

    private void ShowThirsty(bool real = true) =>
        ShowCard(GlyphWater, Lang.T("Time for some water"), Lang.F($"{Hub.Day.Sips(DateTime.Now).Count} of {Hub.Day.WaterGoal} glasses today"), OwnColour("water"), 8,
            actions: [(Glyph.Check, Lang.T("I drank one"), () => { if (real) Hub.Day.Sip(); })]);

    internal const string GlyphWater = "\uEB42";
}
