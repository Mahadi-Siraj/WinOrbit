using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// Live activities from scripts and apps (opt-in, through the local pipe): the capsule shows the program's icon in a
/// ring that fills with its progress (or empties with its countdown), its title and a percentage, a short value or the
/// time left. The second one waits in the side bubble. "Needs you" and "done" arrive as cards that name the program.
/// Nothing a program sends can open, run or link to anything.
/// </summary>
public partial class IslandWindow
{
    private static readonly Color ActivityDone = Color.FromRgb(0x34, 0xC7, 0x59), ActivityWaiting = Color.FromRgb(0xFF, 0x9F, 0x0A);
    private DispatcherTimer? _appClock;
    private bool _appShown;
    private string _appShownKey = "";

    /// <summary>Whether an activity may show: the switch is on, or it is the Preview's pretend one.</summary>
    private bool ActivityAllowed(AppActivity? a) => a is not null && (S.AppActivities || a.Sender == IslandController.PreviewSender);

    private int ActivityCount => Hub.Island?.Activities.Items.Count(ActivityAllowed) ?? 0;

    /// <summary>A colour deepened (same hue) until it reads as text on light glass: 4.5:1 against white.</summary>
    internal static Color ReadableOnLight(Color c)
    {
        var k = ColorMath.ForMode(c, false);
        for (var i = 0; i < 20 && ColorMath.Contrast(k, Colors.White) < 4.5; i++) k = ColorMath.Lerp(k, Colors.Black, 0.08);
        return k;
    }

    private Brush ActivityInk(AppActivity a)
    {
        // The bright system colours read on dark glass; on light glass they are deepened (same hue) so "42%" stays legible.
        Brush Ink(Color c) => Frozen(Hub.Theme.IsDark ? c : ReadableOnLight(c));
        if (a.State == ActivityState.Attention) return Ink(ActivityWaiting);
        return a.Tint switch
        {
            "blue" => Ink(Color.FromRgb(0x0A, 0x84, 0xFF)),
            "green" => Ink(ActivityDone),
            "orange" => Ink(ActivityWaiting),
            "red" => Ink(Color.FromRgb(0xFF, 0x45, 0x3A)),
            "purple" => Ink(Color.FromRgb(0xBF, 0x5A, 0xF2)),
            "pink" => Ink(Color.FromRgb(0xFF, 0x37, 0x5F)),
            "teal" => Ink(Color.FromRgb(0x40, 0xC8, 0xE0)),
            "yellow" => Ink(Color.FromRgb(0xFF, 0xD6, 0x0A)),
            _ => TryFindResource("T.Accent") as Brush ?? Ink(Color.FromRgb(0x0A, 0x84, 0xFF)),
        };
    }

    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private static SolidColorBrush Soft(Brush ink, byte alpha)
    {
        var c = ink is SolidColorBrush s ? s.Color : Color.FromRgb(0x0A, 0x84, 0xFF);
        return Frozen(Color.FromArgb(alpha, c.R, c.G, c.B));
    }

    private void InitActivities() =>
        IsVisibleChanged += (_, _) => UpdateAppClock(ShownActivity());

    /// <summary>The app activity in the capsule, if one is there.</summary>
    private AppActivity? ShownActivity() =>
        CApp.Visibility == Visibility.Visible ? Hub.Island?.Activities.Items.FirstOrDefault(x => x.Sender + "/" + x.Id == _appShownKey) : null;

    public void OnActivitiesChanged()
    {
        if (!_expanded) RefreshCompact();
    }

    /// <summary>Called from RefreshCompact: show, update or hide the capsule's activity.</summary>
    private void UpdateAppActivity(bool show)
    {
        var a = show ? Hub.Island.Activities.Items.Where(ActivityAllowed).OrderByDescending(x => x.State == ActivityState.Attention).ThenByDescending(x => x.Started).FirstOrDefault() : null;
        CApp.Visibility = a is not null ? Visibility.Visible : Visibility.Collapsed;
        if (a is not null)
        {
            var key = a.Sender + "/" + a.Id;
            if ((!_appShown || key != _appShownKey) && CNormal.Visibility == Visibility.Visible && !_expanded) { Pop(CApp); if (!_appShown) Droplet(0.8); }
            DrawAppActivity(a, !_appShown || key != _appShownKey);
            _appShownKey = key;
        }
        _appShown = a is not null;
    }

    private void DrawAppActivity(AppActivity a, bool changed = false)
    {
        var now = DateTime.UtcNow;
        var ink = ActivityInk(a);
        var ringed = a.Look is ActivityLook.Progress or ActivityLook.Countdown;
        CAppRing.Visibility = ringed ? Visibility.Visible : Visibility.Collapsed;
        CAppRing.Ink = ink;
        // Do not inherit the previous app's progress or continuously animate a countdown.
        var value = a.Ring(now);
        if (changed || a.Look != ActivityLook.Progress || !CAppRing.IsVisible)
            Springs.To(CAppRing, Ring.ValueProperty, value, 0);
        else if (Springs.TargetOf(CAppRing, Ring.ValueProperty) != value)
            Springs.To(CAppRing, Ring.ValueProperty, value, SurfaceTokens.Selection.Period, Springs.Smooth);
        CAppDisc.Background = ringed ? null : Soft(ink, 0x38);
        CAppGlyph.Text = a.Glyph;
        CAppGlyph.Foreground = ink;
        CAppTitle.Text = a.Title;
        var trailing = a.Trailing(now);
        if (a.State == ActivityState.Attention && trailing.Length == 0) trailing = Lang.T("Needs you");
        CAppValue.Text = trailing;
        CAppValue.Foreground = ink;
        CAppValue.Visibility = trailing.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var tip = a.Text.Length > 0 ? $"{a.Title} · {a.Text}" : a.Title;
        CApp.ToolTip = Lang.F($"{tip}\nFrom {a.Sender}");
        System.Windows.Automation.AutomationProperties.SetName(CApp, Lang.F($"{tip}, {trailing}, from {a.Sender}"));
    }

    /// <summary>A countdown ticks once a second, only while it is on screen in the capsule or the bubble.</summary>
    private void UpdateAppClock(AppActivity? shown)
    {
        var countdown = shown?.Look == ActivityLook.Countdown || (_second is "app" or "app2" && Hub.Island.Activities.Items.Any(x => x.Look == ActivityLook.Countdown && ActivityAllowed(x)));
        var run = countdown && IsVisible && !_expanded && !_card;
        if (run)
        {
            _appClock ??= new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => TickAppClock(), Dispatcher);
            if (!_appClock.IsEnabled) _appClock.Start();
        }
        else _appClock?.Stop();
    }

    private void TickAppClock()
    {
        if (_expanded || !IsVisible || _card) { _appClock?.Stop(); return; }
        if (ShownActivity() is { } a)
        {
            var before = CAppValue.Text.Length;
            DrawAppActivity(a);
            if (CAppValue.Text.Length != before) FitCompact();
        }
        if (_second is "app" or "app2") ShowSecond();
    }

    /// <summary>The bubble's look for the first or second app activity.</summary>
    private string ShowSecondActivity(string id)
    {
        var list = Hub.Island.Activities.Items.Where(ActivityAllowed).OrderByDescending(x => x.State == ActivityState.Attention).ThenByDescending(x => x.Started).ToList();
        var a = id == "app2" ? list.ElementAtOrDefault(1) : list.FirstOrDefault();
        if (a is null) return "";
        var now = DateTime.UtcNow;
        var ink = ActivityInk(a);
        var ringed = a.Look is ActivityLook.Progress or ActivityLook.Countdown;
        SatArt.Background = ringed ? null : Soft(ink, 0x38);
        SatArt.Margin = new Thickness(0);
        SatRing.Visibility = ringed ? Visibility.Visible : Visibility.Collapsed;
        SatRing.Ink = ink;
        SatRing.Value = a.Ring(now);
        SatActGlyph.Text = a.Glyph;
        SatActGlyph.Visibility = Visibility.Visible;
        SatActGlyph.Foreground = ink;
        var trailing = a.Trailing(now);
        return Lang.F($"{a.Title}{(trailing.Length > 0 ? " · " + trailing : "")} · from {a.Sender}");
    }

    /// <summary>A program's activity asked for attention: a card that names the program (no click action, as for every pipe card).</summary>
    public void ActivityNeedsYou(AppActivity a)
    {
        if (!ActivityAllowed(a) || Held("app card")) return;
        var line = a.Text.Length > 0 ? $"{a.Sender} · {a.Text}" : Lang.F($"{a.Sender} · Needs your attention");
        ShowCard(a.Glyph, a.Title, line, ActivityWaiting, 6);
    }

    /// <summary>A program's activity finished: a short card with its last words, then it leaves the capsule.</summary>
    public void ActivityFinished(AppActivity a)
    {
        if (!ActivityAllowed(a) || Held("app card")) return;
        var line = a.Text.Length > 0 ? $"{a.Sender} · {a.Text}" : a.Sender;
        ShowCard(a.Icon is "info" ? Glyph.Check : a.Glyph, a.Title, line, ActivityDone, 4, finishFrom: AccentColor());
    }
}
