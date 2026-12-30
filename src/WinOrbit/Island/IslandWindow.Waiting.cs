using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// Reminders that stay until they are answered (<see cref="Reminders"/>). Each comes as a card, the most urgent first.
/// Unanswered, it becomes a bead at the end of the capsule: its icon, and how many there are. The bead stands still. A click
/// on it brings the card back, or one card with a line for each, so that every one can be answered by itself.
/// </summary>
public partial class IslandWindow
{
    private const int MostLines = 4;
    private const double LineHeight = 46;
    private readonly HashSet<int> _waitTold = [];    // shown while somebody was here
    private readonly HashSet<int> _waitBlind = [];   // shown, but nobody touched the PC
    private bool _settled, _wasAway;
    private int _waitCard;                       // the reminder whose card is on show; -1: the card with all of them
    private WaitingList? _waitDemo;

    private WaitingList Waits => _waitDemo ?? Hub.Island.Reminders.List;

    /// <summary>What waits, most urgent first. Water keeps quiet with the island.</summary>
    private List<WaitingItem> Waiting() =>
        _waitDemo is null && !Reminders.Keep ? [] : WaitingList.Ordered(Waits.Items.Where(i => i.Kind != WaitKind.Water || !Hub.Island.Rest.Quiet), DateTime.Now);

    /// <summary>Somebody is looking at the timer itself.</summary>
    internal bool ShowingTimer => _expanded && _tab == "focus" && IsVisible && !Unseen && StepAway.Idle() < Pace.Away;

    private void InitWaiting()
    {
        CWait.Pressed += () => { _hoverIntent.Stop(); if (Waiting() is { Count: > 0 } items) { foreach (var i in items) _waitTold.Add(i.Stamp); ShowWaiting(items); } };
        // Resting on the bead doesn't open the island; going on to the rest of the capsule does.
        CWait.MouseLeave += (_, _) => { if (S.ExpandOnHover && !_expanded && Pill.IsMouseOver) { _hoverIntent.Stop(); _hoverIntent.Start(); } };
    }

    /// <summary>Start-up is over: what waited when WinOrbit closed is shown once.</summary>
    private void SettleWaiting() { _settled = true; _wasAway = true; PayOwedSoon(); }

    /// <summary>Something came, was answered on any screen or in a widget, or is over.</summary>
    internal void WaitingChanged()
    {
        if (_card && _waitCard != 0)
        {
            var items = Waiting();
            if (_waitCard > 0 ? items.All(i => i.Stamp != _waitCard) : items.Count == 0) EndCard();
            else if (_waitCard < 0)
            {
                ShowWaitingLines(items);
                // One that came while the card was up has now been shown: its light and sound belong here, not to a second card.
                if (_waitDemo is null && IsVisible && !Unseen && StepAway.Idle() < Pace.Away)
                    foreach (var i in items) if (_waitTold.Add(i.Stamp)) Announce(i);
            }
        }
        if (!_expanded) RefreshCompact();
        PayOwedSoon();
    }

    /// <summary>The next reminder nobody has seen, if the island is free for it. True when it shows one.</summary>
    private bool NextWaiting()
    {
        if (!_settled || Waiting() is not { Count: > 0 } items) return false;
        var asleep = Unseen || !IsVisible;
        var idle = _waitDemo is null && StepAway.Idle() >= Pace.Away;
        if ((asleep || idle) && items.Any(i => !_waitTold.Contains(i.Stamp))) _wasAway = true;
        if (_expanded && !asleep && !idle && _waitDemo is null) SayWaiting(items);
        var free = !asleep && !_expanded && !_card && !_flying && !_pressed && CPeek.Visibility != Visibility.Visible;
        HashSet<int> shown = idle ? [.. _waitTold, .. _waitBlind] : _waitTold;
        var (what, item) = WaitingList.Next(items, shown, DateTime.Now, free, _wasAway && !idle);
        if (what == WaitingList.Show.Nothing) return false;
        var fresh = !idle && !_waitBlind.Contains(item!.Stamp);
        if (idle) _waitBlind.Add(item!.Stamp);
        else if (what == WaitingList.Show.Card) _waitTold.Add(item!.Stamp);
        else foreach (var i in items) _waitTold.Add(i.Stamp);
        if (!idle) _wasAway = false;
        if (what == WaitingList.Show.Summary) ShowWaitingLines(items); else ShowWaitingCard(item!);
        if ((fresh || idle) && _waitDemo is null) Announce(item!);
        return true;
    }

    /// <summary>The island is open, so the card waits until it closes. What has to be done now is said in a line at once.</summary>
    private void SayWaiting(List<WaitingItem> items)
    {
        if (items.Find(i => !i.Announced && !_waitTold.Contains(i.Stamp) && !_waitBlind.Contains(i.Stamp)) is not { } item || WaitingList.Rank(item, DateTime.Now) > 0) return;
        var (title, detail) = WaitWords(item);
        Say(WaitGlyph(item), $"{title} · {detail}", 8);
        Announce(item);
        item.Announced = true;
    }

    /// <summary>The light round the screen and, for "remind me", the sound: once, from the island that shows it first.</summary>
    private void Announce(WaitingItem item)
    {
        if (item.Announced || item.Kind is not (WaitKind.Leave or WaitKind.Event or WaitKind.Reminder) || WaitingList.Rank(item, DateTime.Now) > 0) return;
        item.Announced = true;
        Hub.Island.Feedback.Reminder();
        if (item.Kind == WaitKind.Reminder) try { System.Media.SystemSounds.Asterisk.Play(); } catch (Exception ex) { Log.WarnOnce("Reminder sound", ex); }
    }

    private void ShowWaiting(List<WaitingItem> items) { if (items.Count == 1) ShowWaitingCard(items[0]); else ShowWaitingLines(items); }

    // ----- the looks of one -----

    private string WaitGlyph(WaitingItem item) => item.Kind switch
    {
        WaitKind.Water => GlyphWater,
        WaitKind.Timer => Glyph.Stopwatch,
        WaitKind.Day => GlyphDay,
        WaitKind.Prayer or WaitKind.Reminder => Glyph.Clock,
        _ => Glyph.Calendar
    };

    private Color WaitColour(WaitingItem item) => item.Kind switch
    {
        WaitKind.Water => OwnColour("water"),
        WaitKind.Timer => OwnColour("timer"),
        WaitKind.Day => OwnColour(DayColour(item.About)),
        WaitKind.Prayer => PrayerGreen,
        _ => OwnColour("calendar")
    };

    private static (string Title, string Detail) WaitWords(WaitingItem item) =>
        WaitingList.Words(item, DateTime.Now, Hub.Settings.General.Use24Hour, Hub.Day.Sips(DateTime.Now).Count, Hub.Day.WaterGoal);

    /// <summary>What you can say to it. The first is the usual answer. Each one is an answer: it stops waiting.</summary>
    private List<(string Glyph, string Name, Action Do)> Answers(WaitingItem item)
    {
        var real = _waitDemo is null;
        (string, string, Action) To(string glyph, string name, Action? act = null) => (glyph, name, () => { Waits.Answer(item); if (real) act?.Invoke(); });
        return item.Kind switch
        {
            WaitKind.Water => [To(Glyph.Check, Lang.T("I drank one"), () => Hub.Day.Sip()), To(Glyph.Cancel, Lang.T("Skip"), Hub.Day.SkipWater)],
            WaitKind.Timer when item.About == "focus" && Hub.Timers is { IsActive: false, Mode: TimerMode.Break } =>
                [To(Glyph.Check, Lang.T("Done")), To(Glyph.Add, Lang.T("10 more"), () => Hub.Timers.MoreFocus(10))],
            WaitKind.Day => [To(Glyph.Check, Lang.T("Got it")), To(Glyph.Play, Lang.T("Go on"), () => { if (Hub.Day.Run is null) Hub.Day.Start(item.About); })],
            WaitKind.Reminder => [To(Glyph.Check, Lang.T("Done"))],
            _ => [To(Glyph.Check, Lang.T("Got it"))]
        };
    }

    // ----- the card of one, and the card of several -----

    private void ShowWaitingCard(WaitingItem item)
    {
        var (title, detail) = WaitWords(item);
        // Words on the buttons, but for the two whose icon says it and whose words are long.
        var answers = Answers(item).Select(a => a.Glyph == Glyph.Play || item.Kind == WaitKind.Water && a.Glyph == Glyph.Check ? a : ("", a.Name, a.Do)).ToList();
        ShowCard(WaitGlyph(item), title, detail, item.Kind == WaitKind.Timer ? Done : WaitColour(item), 9,
            actions: answers, finishFrom: item.Kind == WaitKind.Timer ? OwnColour("timer") : null);
        if (!_card) return;
        _cardStays = true;
        _waitCard = item.Stamp;
    }

    private void ShowWaitingLines(List<WaitingItem> items)
    {
        var lines = new StackPanel { Width = 416 };
        foreach (var item in items.Take(MostLines)) lines.Children.Add(WaitLine(item));
        var more = items.Count - MostLines;
        if (more > 0)
        {
            var rest = new TextBlock { Text = Lang.F($"and {more} more"), FontSize = 12, Height = 20, Margin = new Thickness(44, 2, 0, 0) };
            rest.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
            lines.Children.Add(rest);
        }
        ShowCard("", "", "", AccentColor(), 14, lines: lines, height: Math.Min(items.Count, MostLines) * LineHeight + (more > 0 ? 22 : 0) + 14);
        if (!_card) return;
        _cardStays = true;
        _waitCard = -1;
    }

    private Grid WaitLine(WaitingItem item)
    {
        var (title, detail) = WaitWords(item);
        var ink = new SolidColorBrush(WaitColour(item)); ink.Freeze();
        var line = new Grid { Height = LineHeight };
        line.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new());
        line.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var bead = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Background = TileFill(ink.Color) };
        bead.SetResourceReference(Border.BorderBrushProperty, "T.SelectionRim");
        var glyph = new TextBlock { Text = WaitGlyph(item), FontSize = 14, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.SetResourceReference(StyleProperty, "Icon");
        bead.Child = glyph;
        line.Children.Add(bead);

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 10, 0) };
        words.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var sub = new TextBlock { Text = detail, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        words.Children.Add(sub);
        Grid.SetColumn(words, 1);
        line.Children.Add(words);

        var answers = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        // The usual answer stands at the end of every line, so that the hand can stay there.
        foreach (var (mark, name, act) in Answers(item).AsEnumerable().Reverse())
        {
            var b = new Button { Content = mark, FontSize = 14, Width = 32, Height = 32, Margin = new Thickness(2, 0, 0, 0), ToolTip = name };
            b.SetResourceReference(StyleProperty, "Button.Icon");
            AutomationProperties.SetName(b, $"{name}: {title}");
            b.Click += (_, _) => act();
            answers.Children.Add(b);
        }
        Grid.SetColumn(answers, 2);
        line.Children.Add(answers);
        return line;
    }

    // ----- the bead -----

    /// <summary>Called from RefreshCompact. <paramref name="beside"/>: something stands before it in the capsule.</summary>
    private void UpdateWaiting(bool beside)
    {
        var items = Waiting();
        var had = CWait.Visibility == Visibility.Visible;
        CWait.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (items.Count == 0) return;
        var colour = WaitColour(items[0]);
        var ink = new SolidColorBrush(colour); ink.Freeze();
        CWaitGlyph.Text = WaitGlyph(items[0]);
        CWaitGlyph.Foreground = ink;
        CWait.Background = TileFill(colour);
        CWaitCount.Text = $"{items.Count}";
        CWaitCount.Visibility = items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        CWait.Padding = items.Count > 1 ? new Thickness(7, 0, 8, 0) : new Thickness(0);
        CWait.Margin = new Thickness(beside ? 11 : 0, 0, beside ? -7 : 0, 0);   // as far from the capsule's end as from its rims
        var title = WaitWords(items[0]).Title;
        var name = items.Count == 1 ? Lang.F($"Waiting for your answer: {title}") : Lang.F($"{items.Count} reminders are waiting for your answer. First: {title}");
        CWait.ToolTip = name;
        AutomationProperties.SetName(CWait, name);
        if (!had && !_card && !_expanded && CNormal.Visibility == Visibility.Visible) Pop(CWait, 0.6);
    }

    /// <summary>Preview: two at once, for as long as it takes to try them. Nothing you answer here counts.</summary>
    private void DemoWaiting()
    {
        var now = DateTime.Now;
        List<WaitingItem> kept = [];
        var demo = _waitDemo = new WaitingList(() => kept, () => { });
        demo.Put(new() { Kind = WaitKind.Water, At = now, Came = now, Count = Hub.Day.Sips(now).Count });
        demo.Put(new() { Kind = WaitKind.Event, About = "demo", Title = Lang.T("Stand-up"), At = now.AddMinutes(10), Came = now });
        demo.Changed += WaitingChanged;
        foreach (var i in demo.Items) { i.Stamp = int.MaxValue - i.Stamp; _waitTold.Add(i.Stamp); }
        ShowWaitingLines(Waiting());
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(30_000);
            if (_waitDemo != demo) return;   // pressed again: the newer one goes on
            _waitDemo = null;
            WaitingChanged();
        });
    }
}
