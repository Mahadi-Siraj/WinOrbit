using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The calendar page: pick a day on the month grid to see its events; type "9:30 Stand-up" or "dentist fri 3pm" and
/// press Enter to add one. Events stay on this PC. Ten minutes before an event with a time, and again when it starts,
/// the island grows into a reminder card. An event with travel minutes has neither: the closed island counts down to
/// the leaving time, and one card says when to go (<see cref="LeaveBy"/>).
/// </summary>
public partial class IslandWindow
{
    private static readonly Color EventRed = Color.FromRgb(0xFF, 0x5A, 0x5F);
    private DateTime _calDay = DateTime.Today;
    private readonly HashSet<string> _reminded = new(), _overrunSaid = new();
    private static readonly Dictionary<(string, string), (DateTime, DateTime)> LeftFor = new();   // the "Time to leave" cards shown, by every island
    private (CalendarEvent Event, int Minutes)? _leave, _leaveDemo;
    private bool _leaveShown, _overrunLooked;

    private static List<CalendarEvent> Events => Hub.Store.Data.Events;

    private void InitCalendar()
    {
        CalView.Marked = d => Events.Any(e => e.Date.Date == d);
        CalView.DayClicked += d => { _calDay = d; CalView.Select(d); UpdateCalendar(); Poke(); };
    }

    // ----- parsing and queries (pure, so they can be tested) -----

    private static readonly Regex TimeFirst = new(@"^\s*([0-9]{1,2})(?:[:.]([0-9]{2}))?\s*(a\.?m\.?|p\.?m\.?)?\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// "9:30 Stand-up", "14:30 Dentist", "7pm Dinner", "9.15am Gym" → a time and a title. A bare number without minutes
    /// or am/pm ("3 books to return") is not a time, so it stays part of the title.
    /// </summary>
    internal static (TimeSpan? Time, string Title) ParseEvent(string text)
    {
        text = text.Trim();
        var m = TimeFirst.Match(text);
        if (!m.Success || (!m.Groups[2].Success && !m.Groups[3].Success)) return (null, text);
        var hour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var minute = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        if (minute > 59) return (null, text);
        if (m.Groups[3].Success)
        {
            if (hour is < 1 or > 12) return (null, text);
            var pm = m.Groups[3].Value.StartsWith('p') || m.Groups[3].Value.StartsWith('P');
            hour = hour % 12 + (pm ? 12 : 0);
        }
        else if (hour > 23) return (null, text);
        return (new TimeSpan(hour, minute, 0), m.Groups[4].Value.Trim());
    }

    /// <summary>A day's events: all-day ones first, then by time.</summary>
    internal static List<CalendarEvent> EventsOn(IEnumerable<CalendarEvent> all, DateTime day) =>
        all.Where(e => e.Date.Date == day.Date).OrderBy(e => e.Time ?? TimeSpan.MinValue).ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>
    /// Which reminder is due at <paramref name="now"/>: "soon" (≤ 10 minutes away), "now" (started up to 5 minutes ago) or null.
    /// With travel minutes only "leave": by the start you are on your way, and a second card would be nagging.
    /// </summary>
    internal static string? ReminderDue(CalendarEvent e, DateTime now)
    {
        if (e.Start is not { } s) return null;
        if (LeaveBy.Travels(e)) return LeaveBy.Due(e, now.ToUniversalTime(), TimeZoneInfo.Local) ? "leave" : null;
        var lead = s - now;
        // A reminder: only on its minute (the clock wakes on minute boundaries, so 30 s covers timer drift).
        if (e.AtTimeOnly) return lead <= TimeSpan.FromSeconds(30) && lead > TimeSpan.FromMinutes(-5) ? "now" : null;
        if (lead > TimeSpan.FromMinutes(1) && lead <= TimeSpan.FromMinutes(10.5)) return "soon";
        if (lead <= TimeSpan.FromMinutes(1) && lead > TimeSpan.FromMinutes(-5)) return "now";
        return null;
    }

    // ----- the page -----

    private void UpdateCalendar()
    {
        var ci = CultureInfo.CurrentCulture;
        var d = _calDay;
        var today = DateTime.Today;
        var prefix = d == today ? Lang.T("Today · ") : d == today.AddDays(1) ? Lang.T("Tomorrow · ") : d == today.AddDays(-1) ? Lang.T("Yesterday · ") : "";
        CalDay.Text = (prefix + d.ToString("dddd", ci)).ToUpper(ci);
        CalNumber.Text = d.Day.ToString(ci);
        CalMonth.Text = d.ToString("MMMM yyyy", ci);
        CalWeek.Text = Lang.F($"Week {ISOWeek.GetWeekOfYear(d)} · day {d.DayOfYear}");

        CalEvents.Children.Clear();
        var list = EventsOn(Events, d);
        if (list.Count == 0)
            CalEvents.Children.Add(Ui.Text(d == today ? Lang.T("Nothing planned today") : Lang.T("Nothing planned"), "Text.Caption", 12, brush: "T.Text3").With(t => t.Margin = new Thickness(0, 2, 0, 0)));
        foreach (var ev in list) CalEvents.Children.Add(EventRow(ev));
    }

    private FrameworkElement EventRow(CalendarEvent ev)
    {
        var row = new Grid { Margin = new Thickness(0, 1, 0, 3), Background = Brushes.Transparent };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 2, 7, 2), Background = new SolidColorBrush(EventRed).Frozen() };
        var when = Ui.Text(ev.Start is { } s ? Fmt.Said(s, Hub.Settings.General.Use24Hour) : Lang.T("All day"), "Text.Caption", 11.5, FontWeights.SemiBold, "T.Text2");
        when.Margin = new Thickness(0, 0, 7, 0); when.VerticalAlignment = VerticalAlignment.Center; when.MinWidth = 34;
        var title = Ui.Text(ev.Title, "Text.Body", 12.5);
        title.TextTrimming = TextTrimming.CharacterEllipsis; title.VerticalAlignment = VerticalAlignment.Center; title.ToolTip = ev.Title;
        // Faded out rather than hidden, so the keyboard (Tab) and screen readers can still reach it.
        var remove = new Button { Content = Glyph.Cancel, FontSize = 9, Width = 20, Height = 20, ToolTip = Lang.T("Remove"), Opacity = 0 };
        remove.SetResourceReference(StyleProperty, "Button.Icon");
        System.Windows.Automation.AutomationProperties.SetName(remove, Lang.F($"Remove {ev.Title}"));
        remove.Click += (_, _) =>
        {
            Day.DayBoard.Remove(ev);
            UpdateCalendar();
            CalView.Build();
        };
        row.MouseEnter += (_, _) => remove.Opacity = 1;
        row.MouseLeave += (_, _) => { if (!remove.IsKeyboardFocused) remove.Opacity = 0; };
        remove.GotKeyboardFocus += (_, _) => remove.Opacity = 1;
        remove.LostKeyboardFocus += (_, _) => { if (!row.IsMouseOver) remove.Opacity = 0; };

        Grid.SetRowSpan(bar, 2);
        FrameworkElement time = when;
        if (ev.Start is { } begins && begins > DateTime.Now && !ev.AtTimeOnly) time = TravelButton(ev, when, row);
        Grid.SetColumn(time, 1); Grid.SetColumn(title, 2); Grid.SetColumn(remove, 3);
        row.Children.Add(bar); row.Children.Add(time); row.Children.Add(title); row.Children.Add(remove);
        if (ev.Start is { } start && start < DateTime.Now) row.Opacity = 0.5;   // already happened
        return row;
    }

    /// <summary>An event's time is also the button for its travel time: each click takes the next length. The leaving time stands under the title.</summary>
    private Button TravelButton(CalendarEvent ev, TextBlock when, Grid row)
    {
        when.Margin = new Thickness(5, 0, 5, 0);
        when.SetResourceReference(TextBlock.FontFamilyProperty, "F.Family");   // inside an icon button the digits would come from the icon font
        var button = new Button { Content = when, Width = double.NaN, Height = 20, Margin = new Thickness(-5, 0, 2, 0) };   // the hover shape reaches past the text, which stays in line
        button.SetResourceReference(StyleProperty, "Button.Icon");
        var leave = Ui.Text("", "Text.Caption", 10.5);
        leave.TextTrimming = TextTrimming.CharacterEllipsis; leave.TextWrapping = TextWrapping.NoWrap;
        Grid.SetRow(leave, 1); Grid.SetColumn(leave, 1); Grid.SetColumnSpan(leave, 3);
        row.Children.Add(leave);
        void Show()
        {
            var at = LeaveBy.At(ev, TimeZoneInfo.Local);
            leave.Visibility = at is null ? Visibility.Collapsed : Visibility.Visible;
            if (at is { } utc) leave.Text = Lang.F($"Leave {Fmt.Said(utc.ToLocalTime(), Hub.Settings.General.Use24Hour)} · {Fmt.Length(ev.TravelMinutes)} away");
            button.ToolTip = at is null ? Lang.T("Click to add travel time") : Lang.F($"{leave.Text}. Click for longer");
            System.Windows.Automation.AutomationProperties.SetName(button, $"{when.Text}, {ev.Title}. {(at is null ? Lang.T("No travel time") : leave.Text)}");
        }
        button.Click += (_, _) => { ev.TravelMinutes = LeaveBy.Step(ev.TravelMinutes); Hub.Store.SaveData(); Show(); Poke(); };
        Show();
        return button;
    }

    private static readonly string AddHint = Lang.T("Add… e.g. Gym fri 6 PM");

    private void OnCalAddChanged(object sender, TextChangedEventArgs e)
    {
        CalAddHint.Visibility = CalAdd.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        CalAddHint.Text = AddHint;
    }

    private void OnCalAddKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        var (ev, guess) = QuickAdd(CalAdd.Text, _calDay, DateTime.Now);
        if (ev.Title.Length == 0) return;
        Events.Add(ev);
        Hub.Store.SaveData();
        CalAdd.Text = "";
        if (guess.Length > 0) CalAddHint.Text = Lang.F($"Guessed: {guess}");
        _calDay = ev.Date;   // "fri" on a Tuesday: show where it went
        UpdateCalendar();
        CalView.Select(_calDay);
    }

    /// <summary>A line typed in the calendar: the launcher's plan words first, else a title for the picked day, with a time in front or all day.</summary>
    internal static (CalendarEvent Event, string Guess) QuickAdd(string text, DateTime day, DateTime now)
    {
        if (Launcher.PlanCommand.Read(text, now, day) is { } plan) return (plan.Event(), plan.Guess);
        var (time, title) = ParseEvent(text);
        return (new CalendarEvent { Date = day.Date, Time = time, Title = title }, "");
    }

    public void RefreshCalendar()
    {
        CalView.Build();
        if (_expanded && _tab == "calendar") UpdateCalendar();
        if (!_expanded) RefreshCompact();
    }

    // ----- reminders -----

    /// <summary>Runs on the minute: shows a card for an event about to start (or just started), or one it is time to leave for.</summary>
    private void CheckReminders(DateTime now)
    {
        if (Reminders.Keep)
        {
            Hub.Island.Reminders.Look(now);
            PayOwed();   // somebody may be back at the PC
            if (!Unseen) CheckOverrun(true);
            return;
        }
        // Shown later (up to 5 minutes, and time to leave until the start) if the island is busy or hidden, or nobody can see the screen.
        if (!S.EventReminders || _expanded || !IsVisible || Hub.Power.Locked || Hub.Power.Display == 0) return;
        if (_card && CardActions.Children.Count > 0) { Owe(() => CheckReminders(DateTime.Now)); return; }   // its buttons get their time first
        // Anything starting in the next quarter hour or the last few minutes — across midnight too.
        foreach (var ev in Events.Where(e => LeaveBy.Travels(e) || e.Start is { } s && s > now.AddMinutes(-6) && s < now.AddMinutes(15)).OrderBy(e => e.Start))
        {
            var due = ReminderDue(ev, now);
            if (due is null || !(due == "leave" ? LeaveBy.Fresh(LeftFor, ev, Device, DateTime.UtcNow, TimeZoneInfo.Local) : _reminded.Add(Said(ev, due)))) continue;
            if (due == "now") _reminded.Add(Said(ev, "soon"));
            if (due is "now" or "leave") Hub.Island.Feedback.Reminder();
            ShowEventCard(ev, now);
            return;   // one at a time; the next waits for the next minute
        }
        CheckOverrun(true);
    }

    /// <summary>What was said about an event, at the time it had then: moved, it is said again.</summary>
    internal static string Said(CalendarEvent ev, string due) => $"{ev.Id} {ev.Start:s} {due}";

    /// <summary>
    /// A focus or timer that runs past the time to leave (or past the start, without travel) says so, once for each. Looked
    /// at when the timer starts, or when the island closes after that, and then on the minute for events added later.
    /// </summary>
    private void CheckOverrun(bool again = false)
    {
        var t = Hub.Timers;
        if (!t.IsActive) { _overrunSaid.Clear(); _overrunLooked = false; return; }
        if (_overrunLooked && !again || !t.Running || t.Mode is not (TimerMode.Focus or TimerMode.Countdown)) return;
        if (!S.EventReminders || _expanded || _card || !IsVisible) return;
        _overrunLooked = true;
        var now = DateTime.UtcNow;
        var ends = now + t.Remaining;
        if (LeaveBy.Overrun(Events, ends, now, TimeZoneInfo.Local) is not { } hit || !_overrunSaid.Add(hit.Event.Id)) return;
        var h24 = Hub.Settings.General.Use24Hour;
        var travels = LeaveBy.Travels(hit.Event);
        ShowCard(Glyph.Calendar, LeaveBy.OverrunLine(t.Mode, ends.ToLocalTime(), hit.By.ToLocalTime(), travels, h24),
            travels ? $"{hit.Event.Title} {Fmt.Said(hit.Event.Start!.Value, h24)}" : hit.Event.Title, EventRed, 6);
    }

    // ----- time to leave -----

    private (CalendarEvent Event, int Minutes)? LeaveNext() =>
        _leaveDemo ?? (S.EventReminders ? LeaveBy.Next(Events, DateTime.UtcNow, TimeZoneInfo.Local) : null);

    private string LeaveTip() => _leave is not { } l ? "" :
        (l.Minutes == 1 ? Lang.F($"Leave in {l.Minutes} minute · {l.Event.Title} {Fmt.Said(l.Event.Start!.Value, Hub.Settings.General.Use24Hour)}") : Lang.F($"Leave in {l.Minutes} minutes · {l.Event.Title} {Fmt.Said(l.Event.Start!.Value, Hub.Settings.General.Use24Hour)}"));

    /// <summary>Called from RefreshCompact: "Leave in 12" in the capsule.</summary>
    private void UpdateLeave(bool show)
    {
        CLeave.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            CLeaveText.Text = Lang.F($"Leave in {_leave!.Value.Minutes}");
            CLeave.ToolTip = LeaveTip();
            System.Windows.Automation.AutomationProperties.SetName(CLeaveText, LeaveTip());
            if (!_leaveShown && CNormal.Visibility == Visibility.Visible && !_expanded) { Pop(CLeave); Droplet(0.8); }
        }
        _leaveShown = show;
    }

    /// <summary>Preview: the countdown for a few seconds, then the card.</summary>
    private void DemoLeave()
    {
        var at = DateTime.Today.AddHours(DateTime.Now.Hour + 1);
        var ev = new CalendarEvent { Date = at.Date, Time = at.TimeOfDay, Title = Lang.T("Dentist"), TravelMinutes = 20 };
        _leaveDemo = (ev, 12);
        _leaveShown = false;   // appear with the usual pop
        RefreshCompact();
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(4000);
            if (_leaveDemo?.Event != ev) return;   // pressed again: the newer one goes on
            _leaveDemo = null;
            RefreshCompact();
            ShowEventCard(ev, at.AddMinutes(-20));
        });
    }

    private void ShowEventCard(CalendarEvent ev, DateTime now)
    {
        var start = ev.Start!.Value;
        var at = Fmt.Said(start, Hub.Settings.General.Use24Hour);
        Hub.Island.Rest.Misses(ev.AtTimeOnly ? "reminder" : "event", Counts);
        if (ev.AtTimeOnly)
        {
            ShowCard(Glyph.Clock, ev.Title, Lang.F($"Reminder · {at}"), EventRed, 10);
            try { System.Media.SystemSounds.Asterisk.Play(); } catch { /* no sound device: the card is enough */ }
            return;
        }
        if (LeaveBy.Travels(ev)) { ShowCard(Glyph.Calendar, Lang.T("Time to leave"), $"{ev.Title} {at}", EventRed, 10); _cardStays = _card; return; }
        var minutes = (int)Math.Ceiling((start - now).TotalMinutes - 0.05);
        var sub = minutes >= 2 ? Lang.F($"In {minutes} minutes · {at}") : now < start ? Lang.F($"In a minute · {at}") : Lang.F($"Now · {at}");
        ShowCard(Glyph.Calendar, ev.Title, sub, EventRed, minutes >= 2 ? 5 : 7);
    }
}
