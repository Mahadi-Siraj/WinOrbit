using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Island;

/// <summary>
/// The file shelf tab. Dragging files, folders, text or a link over the island opens it on the shelf; drop to park
/// them, then drag one (or all) out into any app later. The list lives in <see cref="FileShelf"/> (Hub.Shelf), shared
/// by every display's island and kept across restarts.
/// </summary>
public partial class IslandWindow
{
    private const string GlyphPaste = "", GlyphZip = "", GlyphDragAll = "", GlyphConvert = "";
    private static readonly Dictionary<string, (ImageSource? Look, DateTime Changed)> ShelfIcons = new(StringComparer.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ dropping in

    private bool Takes(DragEventArgs e) => !_dragOut && S.Modules.Contains("shelf")
        && (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText));

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        if (!Takes(e)) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
        if (!_dragVisit.Active && ShelfMouth.Visibility == Visibility.Visible) { CloseMouth(); RenderShelf(); }   // a preview was playing with files of its own
        _dragVisit.Enter(_tab, _pinned);
        var arriving = !_expanded || _tab != "shelf" || _editingTabs;
        if (!_expanded) Expand(false);
        if (_tab != "shelf" || _editingTabs) ShowTab("shelf");
        _pinned = true;   // stay open while the user aims for the shelf
        if (ShelfMouth.Visibility != Visibility.Visible)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            // One thing is made at a time: while it is, files dropped here are kept, as they are without tiles.
            OpenMouth(ReleaseLabel(files, e.Data.GetData(DataFormats.UnicodeText) as string), files, Hub.Shelf.Job is null ? DropTiles.For(files, File.Exists, Directory.Exists, FileShelf.MaxItems - Hub.Shelf.Count) : null, arriving);
        }
        LeanTo(e.GetPosition(Pill));
        e.Effects = DropEffect(e);
        e.Handled = true;
    }

    private readonly DragVisit _dragVisit = new();

    private void OnDragOver(object sender, DragEventArgs e)
    {
        _dragVisit.Over();
        if (ShelfMouth.Visibility == Visibility.Visible)
        {
            AimAt(e.GetPosition(ShelfTiles));
            LeanTo(e.GetPosition(Pill));
        }
        e.Effects = Takes(e) ? DropEffect(e) : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e)
    {
        // Windows also reports a leave when the drag crosses from one part of the island to the next; an enter follows
        // at once then. So look a moment later (this also catches Esc, which leaves the pointer over the island).
        if (_dragVisit.Leave()) Dispatcher.BeginInvoke(EndDragVisit);
    }

    /// <summary>Gone without dropping: back to the tab and pin from before, and the usual closing time.</summary>
    private void EndDragVisit()
    {
        if (_closing || _dragVisit.Left() is not { } before) return;
        CloseMouth();
        if (_expanded && _tab == "shelf") RenderShelf();   // its own heading again
        SetPinned(_expanded && before.Pinned);
        if (!_expanded) _tab = before.Tab;
        else if (_tab == "shelf" && before.Tab != "shelf") ShowTab(before.Tab);
        ArmCollapse(true);
    }

    /// <summary>Files are linked (they stay put); text is copied onto the shelf.</summary>
    private static DragDropEffects DropEffect(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link | DragDropEffects.Copy : DragDropEffects.Copy;

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = Takes(e) ? DropEffect(e) : DragDropEffects.None;   // never "moved": the program they came from would delete them
        if (e.Effects == DragDropEffects.None) return;
        if (_expanded && _tab == "shelf") AimAt(e.GetPosition(ShelfTiles));
        if (_expanded && _tab == "shelf" && _tilesOut && ShelfTiles.Aimed is { } what && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } held)
        {
            var stay = _dragVisit.Take() is { Pinned: true };
            SetPinned(stay);
            var swallowed = new TaskCompletionSource();
            SwallowInto(new ShelfItem { Kind = Directory.Exists(held[0]) ? ShelfKind.Folder : ShelfKind.File, Path = held[0] }, e.GetPosition(Pill), () =>
            {
                if (stay || _dragVisit.Active) { if (_expanded && _tab == "shelf") RenderShelf(); }
                else Collapse();   // there is nothing to see on the shelf yet: the capsule tells the rest
                swallowed.TrySetResult();
            });
            Make(what, held, swallowed.Task);
            return;
        }
        CloseMouth();
        SetPinned(_expanded && _dragVisit.Take() is { Pinned: true });   // the shelf stays in view; the pin is the user's
        var (added, dropped, words) = (0, 0, "");
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            added = Hub.Shelf.AddPaths(files);
            dropped = Hub.Shelf.Items.TakeWhile(i => files.Contains(i.Path, StringComparer.OrdinalIgnoreCase)).Count();   // also what was there already: it moved to the front
        }
        else if (e.Data.GetData(DataFormats.UnicodeText) is string text && Hub.Shelf.AddText(text)) (added, dropped, words) = (1, 1, text);
        if (_expanded && _tab == "shelf") RenderShelf();
        Swallow(dropped, e.GetPosition(Pill));
        AnnounceShelf(added, words);
        ArmCollapse();
    }

    /// <summary>A short note on the capsule so a drop that lands while the island closes is still confirmed.</summary>
    /// <param name="words">The text that went on, to say so when only its beginning fitted.</param>
    private void AnnounceShelf(int added, string words = "")
    {
        if (added <= 0) return;
        if (Services.FileShelf.IsCut(words)) { Say(GlyphShelf, Lang.F($"Only the first {Services.FileShelf.MaxText.ToString("N0")} characters are on the shelf"), 3); return; }
        var n = Hub.Shelf.Count;
        Peek(GlyphShelf, added == n ? (n == 1 ? Lang.T("On the shelf") : Lang.F($"{n} on the shelf")) : Lang.F($"{added} added · {n} on the shelf"), 2);
    }

    internal void ShowShelved(int added)
    {
        if (added > 0) AnnounceShelf(added);
        else Peek(GlyphShelf, Lang.T("Already on the shelf"), 1.8);
    }

    /// <summary>"Put on the shelf" on a screenshot or download card.</summary>
    private void ShelveFromCard(string path)
    {
        EndCard();
        ShowShelved(Hub.Shelf.AddPaths(new[] { path }));
    }

    /// <summary>Paste: files, a picture or text from the clipboard onto the shelf.</summary>
    private void PasteToShelf()
    {
        var added = 0;
        var words = "";
        var had = false;   // something shelvable was there, new or not
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().ToList();
                added = Hub.Shelf.AddPaths(files);
                had = files.Any(f => File.Exists(f) || Directory.Exists(f));
            }
            else if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } img) added = Hub.Shelf.AddImage(img) ? 1 : 0;
            else if (Clipboard.ContainsText())
            {
                added = Hub.Shelf.AddText(words = Clipboard.GetText()) ? 1 : 0;
                had = !string.IsNullOrWhiteSpace(words);
            }
        }
        catch (Exception ex) { Log.Warn("Shelf paste: " + Log.Kind(ex)); }
        if (added == 0) Say(Glyph.Info, had ? Lang.T("Already on the shelf") : Lang.T("Nothing on the clipboard to shelve"), 1.8);
        else AnnounceShelf(added, words);
    }

    // ------------------------------------------------------------------ the tab

    private void OnShelfChanged() { if (_expanded && _tab == "shelf") RenderShelf(); }

    private void RenderShelf()
    {
        if (_tilesOut) return;   // files are held over the tiles: nothing moves now, and it is drawn when they are gone
        ClearTiles();
        EndSwallow();
        Hub.Shelf.Prune();
        var items = Hub.Shelf.Items;
        ShelfList.Children.Clear();
        ShelfEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var files = items.Count(i => i.Kind != ShelfKind.Text);
        ShelfHeader.Text = ShelfHeading();

        ShelfTools.Children.Clear();
        ShelfTools.Tag = Hub.Shelf.Job;
        if (Hub.Shelf.Job is { } job) ShelfTools.Children.Add(ShelfTool(Glyph.Cancel, CancelTip, job.Cancel));
        ShelfTools.Children.Add(ShelfTool(GlyphPaste, Lang.T("Paste from the clipboard"), PasteToShelf));
        if (files > 1) ShelfTools.Children.Add(DragAllHandle(files));
        if (files > 0 && Hub.Shelf.Job is null) ShelfTools.Children.Add(ShelfTool(GlyphZip, Lang.T("Zip all files into one archive (added to the shelf)"), ZipShelf));
        if (items.Count > 0) ShelfTools.Children.Add(ShelfTool(Glyph.Delete, ClearTip(Hub.Shelf.FilePaths.Any(Hub.Shelf.Made)), Hub.Shelf.Clear));

        foreach (var item in items.ToList()) ShelfList.Children.Add(ShelfChip(item));
        // Forget icons of things no longer on the shelf (a converted copy made again under the same name must not show the old one).
        foreach (var gone in ShelfIcons.Keys.Where(k => !items.Any(i => string.Equals(i.Path, k, StringComparison.OrdinalIgnoreCase))).ToList()) ShelfIcons.Remove(gone);
    }

    private static string ClearTip(bool made) => made
        ? Lang.T("Clear the shelf (your files stay where they are; pasted pictures, zips and converted copies go to the Recycle Bin)")
        : Lang.T("Clear the shelf (your files stay where they are)");

    private static Button ShelfTool(string glyph, string tip, Action click) =>
        Ui.IconButton(glyph, tip, click, 28).With(b => { b.FontSize = 13; b.Margin = new Thickness(2, 0, 0, 0); });

    private void ZipShelf() => Make(ShelfAction.Zip, [.. Hub.Shelf.FilePaths]);

    /// <summary>A handle that drags every file on the shelf out at once.</summary>
    private FrameworkElement DragAllHandle(int files)
    {
        var handle = new ShelfPart(AutomationControlType.Button) { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Margin = new Thickness(2, 0, 0, 0), Cursor = Cursors.SizeAll, Background = Brushes.Transparent, ToolTip = Lang.F($"Drag all {files} files out at once") };
        handle.Child = Ui.Icon(GlyphDragAll, 13, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
        System.Windows.Automation.AutomationProperties.SetName(handle, Lang.T("Drag all files"));
        handle.MouseEnter += (_, _) => handle.SetResourceReference(Border.BackgroundProperty, "T.Card");
        handle.MouseLeave += (_, _) => handle.Background = Brushes.Transparent;
        string[] taken = [];   // what is on a stick that isn't plugged in can't go along, and stays on the shelf
        DragSource(handle, () => new DataObject(DataFormats.FileDrop, taken = [.. Hub.Shelf.FilePaths.Where(p => File.Exists(p) || Directory.Exists(p))]),
            () => { if (S.ShelfUseOnce) Hub.Shelf.Used(Hub.Shelf.Items.Where(i => i.Kind != ShelfKind.Text && taken.Contains(i.Path)).ToList()); },
            () => Hub.Shelf.Items.Where(i => i.Kind != ShelfKind.Text).ToList());
        return handle;
    }

    private FrameworkElement ShelfChip(ShelfItem item)
    {
        var text = item.Kind == ShelfKind.Text;
        var link = text && ClipboardHistory.IsLink(item.Text);
        var chip = new ShelfPart(AutomationControlType.ListItem) { Width = 96, Height = 88, Margin = new Thickness(4), CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Padding = new Thickness(6) };
        chip.SetResourceReference(Border.BackgroundProperty, "T.Card");
        chip.ToolTip = text ? (item.Text.Length > 400 ? item.Text[..400] + "…" : item.Text) : item.Path;
        var name = text ? OneLine(item.Text) : Path.GetFileName(item.Path.TrimEnd('\\', '/'));
        System.Windows.Automation.AutomationProperties.SetName(chip, name);

        var g = new Grid();
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(text
            ? Ui.Icon(link ? Glyph.Link : Glyph.Note, 22, "T.Own.files").With(t => t.HorizontalAlignment = HorizontalAlignment.Center)
            : ChipImage(item));
        sp.Children.Add(Ui.Text(name, "Text.Caption", 11).With(t =>
        {
            t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; t.MaxHeight = 30;
            t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new Thickness(0, 6, 0, 0);
        }));
        g.Children.Add(sp);

        // Small buttons in the corner, shown while the pointer is on the chip.
        var corner = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, -4, 0), Visibility = Visibility.Hidden };
        if (!text && FileShelf.IsImage(item.Path))
        {
            corner.Children.Add(Ui.IconButton(Glyph.Copy, "Copy the picture (paste it straight into a chat)", () => CopyShelfImage(item.Path), 20).With(b => b.FontSize = 9));
            Button? convert = null;
            convert = Ui.IconButton(GlyphConvert, "Picture tools: copy its text, or save it as JPG, PNG or a smaller copy", () => ShowConvertMenu(convert!, item), 20).With(b => b.FontSize = 9);
            corner.Children.Add(convert);
        }
        if (!text) corner.Children.Add(Ui.IconButton(Glyph.Folder, "Show in folder", () => ShowInFolder(item.Path), 20).With(b => b.FontSize = 9));
        corner.Children.Add(Ui.IconButton(Glyph.Cancel, text ? "Remove from shelf" : Hub.Shelf.Made(item.Path) ? "Remove from shelf (its file goes to the Recycle Bin)" : "Remove from shelf (the file stays)", () => Hub.Shelf.Remove(item), 20).With(b => b.FontSize = 8));
        g.Children.Add(corner);
        chip.MouseEnter += (_, _) => corner.Visibility = Visibility.Visible;
        chip.MouseLeave += (_, _) => { if (!chip.IsKeyboardFocusWithin) corner.Visibility = Visibility.Hidden; };
        // By keyboard the same: Tab to a chip, and on to its buttons.
        chip.Focusable = true;
        chip.SetResourceReference(FocusVisualStyleProperty, "Focus");
        chip.IsKeyboardFocusWithinChanged += (_, _) => corner.Visibility = chip.IsKeyboardFocusWithin || chip.IsMouseOver ? Visibility.Visible : Visibility.Hidden;
        chip.Child = g;

        chip.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 2 || FindParent<Button>((DependencyObject)e.OriginalSource) is not null) return;
            e.Handled = true;
            Use();
        };
        chip.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space) || !chip.IsKeyboardFocused) return;
            e.Handled = true;
            Use();
        };
        void Use()
        {
            if (link) { OpenLink(item.Text); return; }
            if (text) { CopyShelfText(item.Text); return; }
            // Programs and scripts are never started from the island: they're shown in their folder instead.
            if (Directory.Exists(item.Path) || SafeToOpen(item.Path)) OpenFile(item.Path); else ShowInFolder(item.Path);
        }
        DragSource(chip, () => text
            ? new DataObject(DataFormats.UnicodeText, item.Text)
            : new DataObject(DataFormats.FileDrop, new[] { item.Path }),
            () => { if (S.ShelfUseOnce) Hub.Shelf.Used([item]); }, () => [item]);
        return chip;
    }

    private FrameworkElement ChipImage(ShelfItem item)
    {
        var photo = FileShelf.IsImage(item.Path);
        var far = FileShelf.Far(item.Path);
        var changed = photo && !far ? File.GetLastWriteTimeUtc(item.Path) : default;   // a picture edited since is drawn again
        if (!ShelfIcons.TryGetValue(item.Path, out var known) || known.Changed != changed)
        {
            var look = photo && !far ? ShelfThumb(item.Path) : null;
            known = ShelfIcons[item.Path] = (look ?? LauncherWidget.ShellIcon(item.Path, far ? item.Kind == ShelfKind.Folder : null), changed);
            if (photo && far) _ = FarThumb(item.Path);
        }
        var src = known.Look;
        if (src is null)
            return Ui.Icon(item.Kind == ShelfKind.Folder ? Glyph.Folder : Glyph.Page, 22, "T.Own.files").With(t => t.HorizontalAlignment = HorizontalAlignment.Center);
        var img = new Image { Source = src, Height = photo ? 40 : 32, MaxWidth = 80, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return photo
            ? new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, Child = img }
            : img;
    }

    /// <summary>A picture on a network drive: its kind's icon until the drive has answered.</summary>
    private async Task FarThumb(string path)
    {
        if (await Task.Run(() => ShelfThumb(path)) is not { } look || !ShelfIcons.ContainsKey(path)) return;
        ShelfIcons[path] = (look, default);
        OnShelfChanged();
    }

    /// <summary>A small thumbnail, or none when the file cannot be read.</summary>
    private static ImageSource? ShelfThumb(string path)
    {
        try { return FileShelf.Thumb(path); }
        catch { return null; }
    }

    /// <summary>A picture's tools (copy its text, convert it); the island stays open while the menu is.</summary>
    private void ShowConvertMenu(FrameworkElement target, ShelfItem item)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var read = new MenuItem { Header = Lang.T("Copy text in picture") };
        read.Click += (_, _) => CopyPictureText(item.Path);
        menu.Items.Add(read);
        menu.Items.Add(new Separator());
        foreach (var (label, to) in FileShelf.ConvertChoices(item.Path))
        {
            var mi = new MenuItem { Header = label };
            mi.Click += (_, _) => { if (to == ShelfConvert.Smaller) Make(ShelfAction.Smaller, [item.Path]); else ConvertShelf(item, to); };
            menu.Items.Add(mi);
        }
        OpenHeld(menu);
    }

    /// <summary>A menu out of the open island, which stays open as long as the menu does.</summary>
    private void OpenHeld(ContextMenu menu)
    {
        var wasPinned = _pinned;
        _pinned = true;
        menu.Closed += (_, _) => { _pinned = _expanded && wasPinned; ArmCollapse(); };
        menu.IsOpen = true;
    }

    private async void ConvertShelf(ShelfItem item, ShelfConvert to)
    {
        Say(GlyphConvert, Lang.T("Converting…"), 6);
        var path = await Hub.Shelf.ConvertAsync(item.Path, to);
        Say(path is null ? Glyph.Warning : GlyphConvert, path is null ? Lang.T("Couldn't convert that picture") : Lang.F($"{Path.GetFileName(path)} is on the shelf"), 2.2);
    }

    /// <summary>Reads the picture's text on this PC (Windows' own text recognition) and puts it on the clipboard.</summary>
    private async void CopyPictureText(string path)
    {
        Say(Glyph.Note, Lang.T("Reading the text…"), 8);
        var (outcome, text) = await PictureText.ReadAsync(path);
        switch (outcome)
        {
            case PictureText.Outcome.Read:
                try { Clipboard.SetText(text); Say(Glyph.Copy, PictureText.CopiedNote(text), 2.2); }
                catch (Exception ex) { Log.Warn("Picture text copy: " + ex.Message); Say(Glyph.Warning, Lang.T("Couldn't reach the clipboard"), 2); }
                break;
            case PictureText.Outcome.NoText: Say(Glyph.Note, Lang.T("No text found in that picture"), 2); break;
            case PictureText.Outcome.NoLanguage: Say(Glyph.Warning, Lang.T("Windows has no text-recognition language"), 3); break;
            default: Say(Glyph.Warning, Lang.T("Couldn't read that picture"), 2); break;
        }
    }

    private void CopyShelfText(string text)
    {
        try { Clipboard.SetText(text); Say(Glyph.Copy, Lang.T("Copied — press Ctrl+V to paste"), 1.6); }
        catch (Exception ex) { Log.Warn("Shelf copy: " + Log.Kind(ex)); }
    }

    /// <summary>The picture itself and the file both go on the clipboard, so chat apps paste the image and folders the file.</summary>
    private void CopyShelfImage(string path)
    {
        try
        {
            var img = FileShelf.Load(path, 0);
            var data = new DataObject();
            data.SetImage(img);
            data.SetFileDropList(new System.Collections.Specialized.StringCollection { path });
            Clipboard.SetDataObject(data, true);
            Say(Glyph.Copy, Lang.T("Picture copied — press Ctrl+V to paste"), 1.8);
        }
        catch (Exception ex) { Log.Warn("Shelf copy picture: " + Log.Kind(ex)); Say(Glyph.Warning, Lang.T("Couldn't copy that picture"), 1.8); }
    }

    /// <summary>Only web addresses (http/https) are ever opened, in the default browser, and only on a double-click.</summary>
    internal static void OpenLink(string url)
    {
        if (!ClipboardHistory.IsLink(url)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn("Shelf link: " + Log.Kind(ex)); }
    }

    /// <summary>Starts a drag out of the island once the pointer has moved a few pixels with the button down.</summary>
    private void DragSource(FrameworkElement source, Func<DataObject> data, Action used, Func<IReadOnlyList<ShelfItem>> items)
    {
        Point? down = null;
        source.PreviewMouseLeftButtonDown += (_, e) =>
        {
            down = FindParent<Button>((DependencyObject)e.OriginalSource) is null ? e.GetPosition(source) : null;        };
        source.MouseMove += (_, e) =>
        {
            if (down is null || e.LeftButton != MouseButtonState.Pressed) { down = null; return; }
            var p = e.GetPosition(source);
            if (Math.Abs(p.X - down.Value.X) + Math.Abs(p.Y - down.Value.Y) < 6) return;
            down = null;
            var wasPinned = _pinned;
            _pinned = true;
            _dragOut = true;   // the island ignores its own drag passing back over it
            // Copy or link only: allowing Move would let Explorer move the user's original file away (same-drive default).
            var taken = false;
            try
            {
                var what = items();
                TakeOut(source, what.Take(3).Select(ShelfChip).ToList(), what.Count);
                taken = DragDrop.DoDragDrop(source, data(), DragDropEffects.Copy | DragDropEffects.Link) != DragDropEffects.None;
                if (taken) used();
            }
            catch (Exception ex) { Log.Warn("Shelf drag: " + Log.Kind(ex)); }
            finally { PutBack(source, taken); _dragOut = false; _pinned = _expanded && wasPinned; ArmCollapse(); }
        };
        source.QueryContinueDrag += (_, e) => { if ((e.KeyStates & DragDropKeyStates.LeftMouseButton) == 0) _heldCard?.Hold(); };
    }

    // What is dragged out, as a card in the hand (HeldCard). Its place on the shelf stays, dimmed, until it is back.
    private HeldCard? _heldCard;

    private void TakeOut(FrameworkElement source, IReadOnlyList<FrameworkElement> looks, int count, Func<Interop.Native.POINT?>? hand = null)
    {
        if (!source.IsVisible) return;
        _heldCard ??= new HeldCard();
        _heldCard.PickUp(looks, count, source.PointToScreen(new Point(source.ActualWidth / 2, Math.Min(12, source.ActualHeight / 2))), hand);
        source.Opacity = 0.32;
    }

    private void PutBack(FrameworkElement source, bool taken)
    {
        void Home()
        {
            source.Opacity = 1;
            if (!taken && source.IsVisible && source != CardTile) Pop(source, 0.9);   // the tile has a scale of its own
        }
        if (_heldCard is { } card) card.PutDown(taken, Home); else Home();
    }

    /// <summary>
    /// A shelf chip or the drag-all handle. A plain Border is invisible to screen readers and UI Automation, so these
    /// announce themselves (their AutomationProperties.Name, help text from the tooltip) as a list item or a button.
    /// </summary>
    private sealed class ShelfPart(AutomationControlType type) : Border
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this, type);

        private sealed class Peer(ShelfPart owner, AutomationControlType type) : FrameworkElementAutomationPeer(owner)
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => type;
            protected override string GetClassNameCore() => "ShelfItem";
            protected override string GetHelpTextCore() => base.GetHelpTextCore() is { Length: > 0 } help ? help : Owner is FrameworkElement { ToolTip: string tip } ? tip : "";
        }
    }

    private static string OneLine(string text)
    {
        var line = text.Split('\n', 2)[0].Trim();
        return line.Length > 60 ? line[..60] + "…" : line;
    }
}

/// <summary>The tab and pin the island had before something was dragged over it. The first enter of a drag counts; the
/// leave and enter between two parts of the island don't end it.</summary>
internal sealed class DragVisit
{
    private (string Tab, bool Pinned)? _before;
    private bool _leaving;

    /// <summary>Something is being held over the island.</summary>
    internal bool Active => _before is not null;
    internal void Enter(string tab, bool pinned) { _leaving = false; _before ??= (tab, pinned); }
    internal void Over() => _leaving = false;
    internal bool Leave() => _leaving = _before is not null;
    /// <summary>What to go back to when the drag really left; null when it came back or nothing was remembered.</summary>
    internal (string Tab, bool Pinned)? Left() => _leaving ? Take() : null;
    internal (string Tab, bool Pinned)? Take() { var before = _before; _before = null; _leaving = false; return before; }
}
