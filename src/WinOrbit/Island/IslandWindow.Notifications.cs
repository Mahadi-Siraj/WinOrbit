using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;
using Windows.UI.Notifications.Management;

namespace WinOrbit.Island;

/// <summary>
/// Windows notifications on the island (opt-in): a card with the app's own logo when one arrives, and a
/// Notifications tab listing what Windows' notification centre holds, to open, dismiss or clear.
/// </summary>
public partial class IslandWindow
{
    private static readonly Color NoteTint = Color.FromRgb(0x8E, 0xA4, 0xC8);

    private List<WinNote> _pile = [];   // what the notification card on show stands for
    private int _pileCard;

    /// <summary>A new notification: a card, unless the island is open (then the tab updates instead).</summary>
    public void NotificationArrived(WinNote n)
    {
        if (!S.Notifications || Held("notification")) return;
        ShowNote(n, () => WinNotifications.Open(n), pile => _ = Dismiss(pile, Hub.Island.Notes.Session));
    }

    /// <summary>More from the same chat while its card is up: the card stays, counts and shows the newest.</summary>
    private void ShowNote(WinNote n, Action open, Action<IReadOnlyList<WinNote>> dismiss)
    {
        var pile = WinNotifications.Join(CardShowing > 0 && CardShowing == _pileCard ? _pile : [], n, S.NotificationText);
        var (title, sub) = WinNotifications.CardTexts(pile[0], S.NotificationText, pile.Count);
        ShowCard(GlyphBell, title, sub, NoteTint, 6, logo: n.Logo, onClick: open,
            actions: new (string, string, Action)[] { (Glyph.Cancel, DismissName(pile.Count), () => dismiss(pile)) });
        (_pile, _pileCard) = (pile, CardShowing);
    }

    private static string DismissName(int count) => count > 1 ? Lang.F($"Dismiss all {count}") : Lang.T("Dismiss");

    public void OnNotificationsChanged()
    {
        if (_expanded && _tab == "notifications") RenderNotifications();
        else TabNotifications.Children.Clear();
    }

    private void RenderNotifications()
    {
        TabNotifications.Children.Clear();
        var root = Ui.Grid("*", "auto,*");
        var head = new Grid { Margin = new Thickness(2, 0, 0, 8) };
        var notes = Hub.Island.Notes;
        var list = notes.Current;
        var shown = list.Take(WinNotifications.VisibleLimit).ToArray();
        root.Children.Add(head);
        TabNotifications.Children.Add(root);

        if (WinNotifications.Access != UserNotificationListenerAccessStatus.Allowed)
        {
            head.Children.Add(Ui.Text(Lang.T("Windows isn't sharing notifications"), "Text.Caption"));
            var box = new StackPanel { Margin = new Thickness(4, 6, 4, 0) };
            box.Children.Add(Ui.Text(Lang.T("Allow WinOrbit to read notifications in Windows Settings › Privacy & security › Notifications, then come back here."), "Text.Sub", 13).With(t => t.TextWrapping = TextWrapping.Wrap));
            box.Children.Add(Kit.Btn("Open notification privacy", () => OpenUri("ms-settings:privacy-notifications"), GlyphBell, true).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0); }));
            root.Children.Add(box.At(1, 0));
            return;
        }

        var count = list.Count > shown.Length ? Lang.F($"Newest {shown.Length} of {list.Count}") :
            list.Count == 0 ? Lang.T("No notifications") : (list.Count == 1 ? Lang.F($"{list.Count} notification") : Lang.F($"{list.Count} notifications"));
        head.Children.Add(Ui.Text(count, "Text.Caption").With(t => t.VerticalAlignment = VerticalAlignment.Center));
        if (shown.Length > 0)
            head.Children.Add(new Button { Content = Lang.T("Clear all…"), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 4, 12, 4), FontSize = 12 }
                .With(b => b.Click += (_, _) => ClearNotifications()));

        if (list.Count == 0)
        {
            var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 18) };
            empty.Children.Add(Ui.Icon(GlyphBell, 26, "T.Text3").With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
            empty.Children.Add(Ui.Text(Lang.T("You're all caught up"), "Text.Sub", 14).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 10, 0, 0); }));
            empty.Children.Add(Ui.Text(Lang.T("New notifications pop up on the island and wait here."), "Text.Caption", 11.5).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 4, 0, 0); }));
            root.Children.Add(empty.At(1, 0));
            return;
        }

        var stack = new StackPanel();
        var now = DateTimeOffset.Now;
        var i = 0;
        foreach (var pile in WinNotifications.Piles(shown, S.NotificationText))
        {
            var row = NoteRow(pile, now);
            stack.Children.Add(row);
            if (i < 8) Motion.Enter(row, 6, 200 + i * 30);
            i++;
        }
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = stack }.At(1, 0));
    }

    /// <summary>One question for everything Windows lists at the click; whatever arrives or changes after that stays.</summary>
    private static async void ClearNotifications()
    {
        var notes = Hub.Island.Notes;
        var (all, session) = (notes.Current.ToArray(), notes.Session);
        if (all.Length == 0) return;
        var (title, message) = WinNotifications.ClearQuestion(all.Length);
        if (!Dialogs.Confirm(title, message, "Clear all")) return;
        await Dismiss(all, session);
    }

    private static async Task Dismiss(IReadOnlyList<WinNote> notes, int session)
    {
        var failed = await Hub.Island.Notes.DismissAllAsync(notes, session);
        if (failed > 0) Dialogs.Message("Some notifications stayed", Lang.F($"Windows could not dismiss {failed}. Check notification access and try again."));
    }

    private FrameworkElement NoteRow(List<WinNote> pile, DateTimeOffset now)
    {
        var n = pile[0];
        var row = new Press { Margin = new Thickness(0, 0, 4, 6), Padding = new Thickness(10, 8, 6, 8), CornerRadius = new CornerRadius(14) };
        row.SetResourceReference(Border.BackgroundProperty, "T.Input");
        var g = Ui.Grid("auto,*,auto", "auto");
        g.Children.Add(NoteLogo(n, 30));

        var text = new StackPanel { Margin = new Thickness(10, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        var top = new Grid();
        top.Children.Add(Ui.Text(pile.Count > 1 ? $"{n.App} · {pile.Count}" : n.App, "Text.Caption", 11).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new Thickness(0, 0, 44, 0); }));
        top.Children.Add(Ui.Text(WinNotifications.When(n.At, now), "Text.Caption", 11).With(t => t.HorizontalAlignment = HorizontalAlignment.Right));
        text.Children.Add(top);
        var showText = S.NotificationText;
        text.Children.Add(Ui.Text(showText ? n.Title : Lang.T("New notification"), "Text.Body", 13, FontWeights.SemiBold).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new Thickness(0, 1, 0, 0); }));
        var lines = showText ? WinNotifications.Lines(pile) : [];
        foreach (var line in lines)
            text.Children.Add(Ui.Text(line, "Text.Sub", 12).With(t => { t.TextWrapping = lines.Length > 1 ? TextWrapping.NoWrap : TextWrapping.Wrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxHeight = 34; t.Margin = new Thickness(0, 1, 0, 0); }));
        g.Children.Add(text.At(0, 1));

        var close = Ui.IconButton(Glyph.Cancel, DismissName(pile.Count), () => _ = Dismiss(pile, Hub.Island.Notes.Session), 26);
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Opacity = 0;
        g.Children.Add(close.At(0, 2));
        row.MouseEnter += (_, _) => Motion.To(close, OpacityProperty, 1, 120);
        row.MouseLeave += (_, _) => { if (!row.IsKeyboardFocusWithin) Motion.To(close, OpacityProperty, 0, 160); };
        row.IsKeyboardFocusWithinChanged += (_, _) => Motion.To(close, OpacityProperty, row.IsKeyboardFocusWithin || row.IsMouseOver ? 1 : 0, 120);
        row.Child = g;

        var muted = S.NotificationMuted.Contains(n.App, StringComparer.OrdinalIgnoreCase);
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = Lang.F($"Open {n.App}") }.With(m => m.Click += (_, _) => { WinNotifications.Open(n); Collapse(); }));
        menu.Items.Add(new MenuItem { Header = muted ? Lang.F($"Pop up again for {n.App}") : Lang.F($"Don't pop up for {n.App}") }.With(m => m.Click += (_, _) => { MuteApp(n.App, !muted); }));
        menu.Items.Add(new MenuItem { Header = DismissName(pile.Count) }.With(m => m.Click += (_, _) => _ = Dismiss(pile, Hub.Island.Notes.Session)));
        // The island stays open while the menu does, as for the Day tab's.
        menu.Opened += (_, _) => _dayMenu = menu;
        menu.Closed += (_, _) => { if (_dayMenu != menu) return; _dayMenu = null; ArmCollapse(); };
        row.ContextMenu = menu;

        System.Windows.Automation.AutomationProperties.SetName(row, Lang.F($"Open {n.App}"));
        row.Pressed += () =>
        {
            WinNotifications.Open(n);
            Collapse();
        };
        return row;
    }

    /// <summary>The app's own logo on a soft tile, or a bell when the app has none.</summary>
    private static FrameworkElement NoteLogo(WinNote n, double size)
    {
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "T.Input");
        if (n.Logo is not null)
        {
            var img = new Image { Source = n.Logo, Width = size * 0.78, Height = size * 0.78, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            tile.Child = img;
        }
        else tile.Child = Ui.Icon(GlyphBell, size * 0.5, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
        return tile;
    }

    private void MuteApp(string app, bool mute)
    {
        S.NotificationMuted.RemoveAll(m => m.Equals(app, StringComparison.OrdinalIgnoreCase));
        if (mute) S.NotificationMuted.Add(app);
        Hub.Store.Save();
        Say(GlyphBell, mute ? Lang.F($"{app} won't pop up on the island") : Lang.F($"{app} pops up again"), 2);
        RenderNotifications();
    }

    /// <summary>Preview (Island settings › Preview): a sample notification card, made up on the spot.</summary>
    private void DemoNotification()
    {
        var sample = new WinNote((uint)Environment.TickCount, "", Lang.T("Messages"), Lang.T("Alex"), Lang.T("Are we still on for 6? I booked the table near the window."), DateTimeOffset.Now);
        ShowNote(sample, () => { }, _ => { });
    }
}
