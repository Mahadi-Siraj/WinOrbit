using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

public partial class IslandWindow
{
    private static readonly FileShelf Shelf = new();
    private bool _shelfDrag;
    private int _hintVersion;

    // Give feedback in place. Never navigate, focus a tab or change the user's pin just for hovering.
    private DragDropEffects ShelfEffect(DragEventArgs e)
    {
        if (_dragOut || !S.Modules.Contains("shelf") || !e.Data.GetDataPresent(DataFormats.FileDrop))
            return DragDropEffects.None;
        return e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
    }

    private void OnShelfDrag(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = ShelfEffect(e);
        e.Handled = true;
        if (e.Effects == DragDropEffects.None) { EndShelfDrag(); return; }
        if (_shelfDrag) return;
        _shelfDrag = true;
        _hoverIntent.Stop();
        _collapseTimer.Stop();
        _hintVersion++;
        ShelfHint.HorizontalAlignment = HorizontalAlignment.Stretch;
        ShelfHint.VerticalAlignment = VerticalAlignment.Stretch;
        ShelfHint.Padding = new Thickness(0);
        ShelfHintText.Text = _expanded ? "Drop to keep on the file shelf" : "+ Shelf";
        ShelfHint.Visibility = Visibility.Visible;
    }

    private void EndShelfDrag()
    {
        if (!_shelfDrag) return;
        _shelfDrag = false;
        ShelfHint.Visibility = Visibility.Collapsed;
        ArmCollapse();
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        try
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            var effect = ShelfEffect(e);
            if (effect == DragDropEffects.None || e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
            var added = Shelf.Add(files);
            e.Effects = effect; // never report Move to the source
            EndShelfDrag();
            if (!_expanded)
            {
                Expand(false);
                ShowTab("shelf");
            }
            if (_tab == "shelf") ShelfScroll.ScrollToTop();
            else ShowShelfReceipt(added);
        }
        catch (Exception ex) { Log.Warn("File shelf drop: " + ex.Message); }
        finally { EndShelfDrag(); }
    }

    private async void ShowShelfReceipt(int count)
    {
        var version = ++_hintVersion;
        ShelfHint.HorizontalAlignment = HorizontalAlignment.Center;
        ShelfHint.VerticalAlignment = VerticalAlignment.Bottom;
        ShelfHint.Padding = new Thickness(16, 6, 16, 6);
        ShelfHintText.Text = count == 0 ? "Already on shelf" : $"+{count} on shelf";
        ShelfHint.Visibility = Visibility.Visible;
        await Task.Delay(900);
        if (version == _hintVersion) ShelfHint.Visibility = Visibility.Collapsed;
    }

    private void OnShelfChanged()
    {
        if (_expanded && _tab == "shelf") RenderShelf();
        else ShelfList.Children.Clear();
    }

    private void OnShelfClear(object sender, RoutedEventArgs e) => Shelf.Clear();

    private void RenderShelf()
    {
        // Adding a file on another display should not take the keyboard away from a selected item.
        var focused = ShelfList.Children.OfType<Border>().FirstOrDefault(c => c.IsKeyboardFocusWithin);
        var index = focused is null ? -1 : ShelfList.Children.IndexOf(focused);
        var selected = focused?.Tag as string;
        ShelfList.Children.Clear();
        var paths = Shelf.Paths;
        ShelfEmpty.Visibility = paths.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShelfHeader.Text = paths.Count == 0 ? "File shelf" : $"{paths.Count} on shelf · drag out or double-click";
        foreach (var path in paths) ShelfList.Children.Add(ShelfChip(path));
        if (index < 0) return;
        if (paths.Count == 0) { ShelfClear.Focus(); return; }
        var next = ShelfList.Children.OfType<Border>().FirstOrDefault(c => (string)c.Tag == selected)
            ?? (Border)ShelfList.Children[Math.Min(index, paths.Count - 1)];
        next.Focus();
    }

    private FrameworkElement ShelfChip(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        if (name.Length == 0) name = path;
        var chip = new Border
        {
            Width = 96, Height = 84, Margin = new Thickness(4), CornerRadius = new CornerRadius(12),
            Cursor = Cursors.Hand, ToolTip = path, Padding = new Thickness(5), BorderThickness = new Thickness(1),
            Focusable = true, Tag = path
        };
        chip.SetResourceReference(Border.BackgroundProperty, "T.Card");
        chip.GotKeyboardFocus += (_, _) => chip.SetResourceReference(Border.BorderBrushProperty, "T.Accent");
        chip.LostKeyboardFocus += (_, _) => chip.ClearValue(Border.BorderBrushProperty);
        AutomationProperties.SetName(chip, name);
        AutomationProperties.SetHelpText(chip, "Enter to open or show in folder. Delete removes this reference.");
        var g = new Grid();
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var glyph = ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" ? Glyph.Photo
            : ext is ".mp3" or ".wav" or ".flac" or ".m4a" ? Glyph.Music : ext.Length == 0 ? Glyph.Folder : Glyph.Page;
        var icon = Ui.Icon(glyph, 22, "T.Accent");
        sp.Children.Add(icon);
        var label = Ui.Text(name, "Text.Caption", 11);
        label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        label.MaxHeight = 30;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.Margin = new Thickness(0, 6, 0, 0);
        sp.Children.Add(label);
        g.Children.Add(sp);
        var remove = Ui.IconButton(Glyph.Cancel, $"Remove {name} from shelf (the file stays)", () => Shelf.Remove(path), 22)
            .With(b => { b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(0, -4, -4, 0); b.FontSize = 8; });
        g.Children.Add(remove);
        chip.Child = g;

        void Unavailable()
        {
            icon.Text = Glyph.Warning;
            label.Text = "Unavailable";
            chip.ToolTip = path + "\nReconnect the drive or try again.";
            AutomationProperties.SetName(chip, name + ", unavailable");
        }

        void Open()
        {
            try
            {
                if (Directory.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                else if (!File.Exists(path)) Unavailable();
                else if (!SafeToOpen(path)) ShowInFolder(path);
                else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { Log.Warn("File shelf open: " + ex.Message); Unavailable(); }
        }

        chip.KeyDown += (_, e) =>
        {
            if (!chip.IsKeyboardFocused) return;
            if (e.Key == Key.Enter) Open();
            else if (e.Key == Key.Delete) Shelf.Remove(path);
            else return;
            e.Handled = true;
        };
        Point? down = null;
        chip.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { down = null; Open(); return; }
            down = e.GetPosition(chip);
        };
        chip.MouseLeftButtonUp += (_, _) => down = null;
        chip.MouseMove += (_, e) =>
        {
            if (down is null || e.LeftButton != MouseButtonState.Pressed) { down = null; return; }
            var p = e.GetPosition(chip);
            if (Math.Abs(p.X - down.Value.X) + Math.Abs(p.Y - down.Value.Y) < 6) return;
            down = null;
            if (!File.Exists(path) && !Directory.Exists(path)) { Unavailable(); return; }
            _dragOut = true;
            _collapseTimer.Stop();
            try { DragDrop.DoDragDrop(chip, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy | DragDropEffects.Link); }
            catch (Exception ex) { Log.Warn("File shelf drag: " + ex.Message); }
            finally { _dragOut = false; ArmCollapse(); }
        };
        return chip;
    }
}
