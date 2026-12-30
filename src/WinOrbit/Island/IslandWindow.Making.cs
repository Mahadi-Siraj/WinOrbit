using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// The shelf at work: a zip or smaller copies being made (FileShelf.MakeAsync), whether they were dropped on a tile or
/// asked for on the shelf's page. Told where you are looking: in the shelf's heading while its page is open, else on a card.
/// </summary>
public partial class IslandWindow
{
    private static readonly string CancelTip = Lang.T("Cancel (nothing is left behind)");
    private int _jobCard;
    private ShelfJob? _mine;
    private string? _shelfNote;
    private DispatcherTimer? _shelfNoteTimer;

    private bool ShelfInView => _expanded && _tab == "shelf" && IsVisible;
    /// <summary>Nothing is held over the shelf: then its heading says what letting go would do.</summary>
    private bool HeadingFree => !_tilesOut && ShelfMouth.Visibility != Visibility.Visible;

    /// <param name="swallowed">Ends when the files have gone down the tile, so nothing is told over that.</param>
    private async void Make(ShelfAction what, string[] files, Task? swallowed = null)
    {
        if (what == ShelfAction.Text)
        {
            if (swallowed is not null) await swallowed;
            if (!_closing) CopyPictureText(files[0]);
            return;
        }
        var work = Hub.Shelf.MakeAsync(what, files);   // at once: some programs clear away what they dragged soon after the drop
        if (!work.IsCompleted) _mine = Hub.Shelf.Job;
        if (swallowed is not null) await swallowed;
        // Most are done before a card about it could be read.
        await Task.WhenAny(work, Task.Delay(400));
        if (!work.IsCompleted) { _jobCard = -1; OnShelfJob(); }
        var made = await work;
        if (made.End == ShelfEnd.Busy) { if (!_closing) Say(Glyph.Info, Lang.T("Still busy with the last one · try again soon"), 2); return; }   // that one's card stays its own
        var card = _jobCard;
        (_jobCard, _mine) = (0, null);
        if (_closing) return;
        // Hidden (a game, a film) the card about the work would stand in the way of the one about its end.
        if (card > 0 && CardShowing == card && (!IsVisible || made.End == ShelfEnd.Cancelled)) EndCard();
        var (title, sub) = DropWords.Result(what, files, made);
        if (made.End == ShelfEnd.Cancelled) { Say(Glyph.Cancel, title, 2); return; }
        if (ShelfInView) { Note(made.End == ShelfEnd.Done ? sub : $"{title} · {sub}"); return; }   // what was made is first on the shelf, with its name
        ShowOrOwe(() => ShowMade(what, title, sub, made));
    }

    private void ShowMade(ShelfAction what, string title, string sub, ShelfMade made)
    {
        if (made.End != ShelfEnd.Done)
        {
            ShowCard(made.End == ShelfEnd.NotSmaller ? DropWords.Icon(what) : Glyph.Warning, title, sub, ShelfColour, 6);
            return;
        }
        var file = made.Files[0];
        var picture = what == ShelfAction.Smaller ? ShelfThumb(file) : null;
        ShowCard(DropWords.Icon(what), title, sub, ShelfColour, 6, art: picture, finishFrom: picture is null ? ShelfColour : null, files: made.Files,
            onClick: made.Files.Count == 1 ? () => OpenFile(file) : () => ShowInFolder(file), actions: [(Glyph.Folder, Lang.T("Show in folder"), () => ShowInFolder(file))]);
    }

    /// <summary>The work got further, began or ended.</summary>
    private void OnShelfJob()
    {
        var job = Hub.Shelf.Job;
        if (ShelfInView && !_tilesOut)
        {
            // Begun or ended: its Cancel button comes or goes. In between only the words change.
            if (job is null != (ShelfTools.Tag is null)) RenderShelf();
            else if (HeadingFree) ShelfHeader.Text = ShelfHeading();
        }
        if (_jobCard == 0 || job is null || job != _mine || job.Cancelled || _expanded || !IsVisible) return;
        if (CardShowing != _jobCard)
        {
            // Whatever else the capsule is saying goes first; the card comes (back) after it.
            if (_card || CHud.Visibility == Visibility.Visible || CPeek.Visibility == Visibility.Visible) return;
            ShowCard(DropWords.Icon(job.What), DropWords.Working(job.What, job.Sources), Progress(job), ShelfColour, 3600, actions: [(Glyph.Cancel, CancelTip, job.Cancel)]);
            _jobCard = _cardId;
            CardRing.Ink = new SolidColorBrush(ShelfColour);
            CardRing.Visibility = Visibility.Visible;
        }
        CardSub.Text = Progress(job);
        CardRing.Value = job.Done;
    }

    private static string Progress(ShelfJob job) => job is { What: ShelfAction.Smaller, Sources.Count: 1 } ? Lang.T("One moment…") : $"{job.Done * 100:0} %";

    /// <summary>The heading of the shelf's page: what just happened, else what is being made, else what is there.</summary>
    private string ShelfHeading()
    {
        if (_shelfNote is not null) return _shelfNote;
        if (Hub.Shelf.Job is { } job) return $"{DropWords.Working(job.What, job.Sources)} · {Progress(job)}";
        var (all, files) = (Hub.Shelf.Count, Hub.Shelf.Items.Count(i => i.Kind != ShelfKind.Text));
        return FileShelf.Summary(files, all - files) + (all == 0 ? "" : Lang.T(" · drag out to use"));
    }

    /// <summary>An answer to something done here: on the capsule, in the shelf's heading, or at the foot of the open panel.</summary>
    internal void Say(string glyph, string text, double seconds)
    {
        if (!IsVisible) return;
        if (ShelfInView && !_editingTabs) Note(text, Math.Max(seconds, 3));
        else if (_expanded) Tell(glyph, text, Math.Max(seconds, 3));
        else Peek(glyph, text, seconds);
    }

    private Border? _told;
    private int _tells;

    private void Tell(string glyph, string text, double seconds)
    {
        if (_told is null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Icon("", 12, "T.Accent").With(t => { t.Margin = new Thickness(0, 0, 8, 0); t.VerticalAlignment = VerticalAlignment.Center; }), Ui.Text("", "Text.Body", 12.5).With(t => t.TextTrimming = TextTrimming.CharacterEllipsis) } };
            _told = new Border { Child = row, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 6, 14, 6), Margin = new Thickness(8), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Opacity = 0 };
            System.Windows.Automation.AutomationProperties.SetLiveSetting(row.Children[1], System.Windows.Automation.AutomationLiveSetting.Polite);
            _told.SetResourceReference(Border.BackgroundProperty, "T.Popup");
            _told.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
            Grid.SetRow(_told, 1);
            Panel.SetZIndex(_told, 2);
            Expanded.Children.Add(_told);
        }
        var parts = ((StackPanel)_told.Child).Children;
        ((TextBlock)parts[0]).Text = glyph;
        ((TextBlock)parts[1]).Text = text;
        parts[1].SetValue(MaxWidthProperty, Math.Max(120, Expanded.Width - 80));
        Announce((TextBlock)parts[1]);
        Motion.To(_told, OpacityProperty, 1, 160);
        var mine = ++_tells;
        Ui.After((int)(seconds * 1000), () => { if (mine == _tells) Motion.To(_told, OpacityProperty, 0, 220); });
    }

    private void Note(string text, double seconds = 6)
    {
        _shelfNote = text;
        if (HeadingFree) { ShelfHeader.Text = text; Announce(ShelfHeader); }
        if (_shelfNoteTimer is null)
        {
            _shelfNoteTimer = new DispatcherTimer();
            _shelfNoteTimer.Tick += (_, _) =>
            {
                _shelfNoteTimer.Stop();
                _shelfNote = null;
                if (ShelfInView && HeadingFree) ShelfHeader.Text = ShelfHeading();
            };
        }
        _shelfNoteTimer.Stop();
        _shelfNoteTimer.Interval = TimeSpan.FromSeconds(seconds);
        _shelfNoteTimer.Start();
    }

    /// <summary>Has a screen reader read an element whose words changed.</summary>
    private static void Announce(UIElement what)
    {
        if (!AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) return;
        (UIElementAutomationPeer.FromElement(what) ?? UIElementAutomationPeer.CreatePeerForElement(what))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
