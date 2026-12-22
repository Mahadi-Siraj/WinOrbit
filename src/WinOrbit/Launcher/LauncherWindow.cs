using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>
/// The launcher: press the shortcut, type, press Enter. Finds apps (desktop and Store), Windows and WinOrbit
/// settings, quick actions, recent files, does maths and unit conversion, and falls back to a web search in
/// your own browser. Liquid Glass like the island; hides the moment it loses focus.
/// </summary>
public sealed class LauncherWindow : Window
{
    private const double Pad = 30, PanelWidth = 640;
    private readonly GlassSurface _glass = new() { SampleWallpaper = true, CornerRadius = new CornerRadius(26), ShadowSize = 30 };
    private readonly TextBox _box = new();
    private readonly TextBlock _hint = new();
    private readonly StackPanel _list = new();
    private readonly SelectionTrack _track = new() { Radius = 14, Inset = 1, Margin = new Thickness(10, 8, 10, 4) };
    private readonly List<(TextBlock Subtitle, TextBlock Enter)> _labels = [];
    private CancellationTokenSource? _session;
    private readonly TextBlock _footer = new();
    private List<LauncherItem> _results = new();
    private List<LauncherItem> _snapshot = new();
    private int _selected;
    private bool _navigated;
    private string? _armed;

    public LauncherWindow()
    {
        Title = "WinOrbit Launcher";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = PanelWidth + Pad * 2;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "F.Family");
        SetResourceReference(ForegroundProperty, "T.Text");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        // search row
        var search = new Grid { Height = 58, Margin = new Thickness(20, 4, 20, 4) };
        search.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        search.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        search.Children.Add(Ui.Icon(Glyph.Search, 18, "T.Accent").With(t => { t.Margin = new Thickness(0, 0, 14, 0); }));
        _box.SetResourceReference(StyleProperty, "TextBox.Bare");
        _box.FontSize = 21;
        _box.VerticalContentAlignment = VerticalAlignment.Center;
        _box.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(_box, "Search apps, settings and actions");
        AutomationProperties.SetHelpText(_box, "Use Up and Down to choose a result, Enter to select, Escape to clear or close.");
        _box.TextChanged += (_, _) =>
        {
            Refresh();
            if (IsVisible && _box.Text.Length > 0) AnnounceSelection();
        };
        _box.PreviewKeyDown += OnKey;
        _hint.Text = "Search apps, settings, files — or type a sum";
        _hint.FontSize = 21;
        _hint.IsHitTestVisible = false;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.Margin = new Thickness(2, 0, 0, 0);
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "T.Text3");
        var boxHost = new Grid { Children = { _hint, _box } };
        Grid.SetColumn(boxHost, 1);
        search.Children.Add(boxHost);

        var divider = new Border { Height = 1, Margin = new Thickness(18, 0, 18, 0) };
        divider.SetResourceReference(Border.BackgroundProperty, "T.Divider");

        _track.Children.Add(_list);
        _footer.FontSize = 11;
        _footer.Margin = new Thickness(22, 2, 22, 12);
        _footer.SetResourceReference(TextBlock.ForegroundProperty, "T.Text3");


        var stack = new StackPanel { Children = { search, divider, _track, _footer } };
        _glass.Content = stack;
        Content = new Grid { Margin = new Thickness(Pad), Children = { _glass } };

        Hub.Clipboard.Changed += RefreshClipboard;
        Hub.Shelf.Changed += RefreshShelf;
        Closed += (_, _) =>
        {
            EndSession();
            Hub.Clipboard.Changed -= RefreshClipboard;
            Hub.Shelf.Changed -= RefreshShelf;
        };
        Deactivated += (_, _) => Dismiss();
        LocationChanged += (_, _) => _glass.UpdateBackdrop();
        SizeChanged += (_, _) => _glass.UpdateBackdrop();
    }

    /// <summary>Open on the monitor under the mouse, a quarter of the way down, with the text selected.</summary>
    public void Open()
    {
        _snapshot = LauncherIndex.Snapshot();
        EndSession();
        _session = new();
        _ = RefreshAfterIndex(LauncherIndex.RefreshApps(), _session.Token);
        _ = RefreshAfterIndex(LauncherIndex.RefreshRecent(), _session.Token);
        Native.GetCursorPos(out var cursor);
        var mon = Monitors.All().FirstOrDefault(m => cursor.X >= m.Bounds.Left && cursor.X < m.Bounds.Right && cursor.Y >= m.Bounds.Top && cursor.Y < m.Bounds.Bottom) ?? Monitors.Primary;
        var scale = mon.Scale <= 0 ? 1 : mon.Scale;
        Left = (mon.Bounds.Left + mon.Bounds.Width / 2.0) / scale - Width / 2;
        Top = (mon.Bounds.Top + mon.Bounds.Height * 0.2) / scale - Pad;
        _armed = null;
        Refresh();
        Show();
        Activate();
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.SetForegroundWindow(hwnd);
        _box.Focus();
        _box.SelectAll();
        _glass.BeginAnimation(OpacityProperty, null);
        _glass.Opacity = 1;
        if (Motion.Intensity > 0.01)
        {
            _glass.Opacity = 0;
            var st = new ScaleTransform(0.97, 0.97);
            _glass.RenderTransformOrigin = new Point(0.5, 0);
            _glass.RenderTransform = st;
            Motion.To(_glass, OpacityProperty, 1, 160);
            Motion.To(st, ScaleTransform.ScaleXProperty, 1, 260, Motion.Spring);
            Motion.To(st, ScaleTransform.ScaleYProperty, 1, 260, Motion.Spring);
        }
        _glass.UpdateBackdrop();
    }

    private void EndSession()
    {
        _session?.Cancel();
        _session?.Dispose();
        _session = null;
    }

    private async Task RefreshAfterIndex(Task warming, CancellationToken session)
    {
        if (warming.IsCompleted) return;
        try
        {
            await warming.WaitAsync(session);
            if (!session.IsCancellationRequested && IsVisible && !_navigated && _armed is null && (!LocalQuery(_box.Text) || ClipSearch.Term(_box.Text) is not null))
                Refresh();
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { return; }
        catch (Exception ex) { Log.WarnOnce("Refreshing launcher results", ex); }
    }

    internal static bool LocalQuery(string text) =>
        ClipSearch.Term(text) is not null || ShelfSearch.Term(text) is not null || TaskCommand.Matches(text.TrimStart());

    public void Dismiss()
    {
        if (!IsVisible) return;
        EndSession();
        Hide();
        if (LocalQuery(_box.Text)) _box.Clear();
        _armed = null;
    }

    private void RefreshShelf()
    {
        if (ShelfSearch.Term(_box.Text) is not null) Refresh();
    }

    private void RefreshClipboard()
    {
        if (ClipSearch.Term(_box.Text) is not null) Refresh();
    }

    private void Refresh()
    {
        _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _results = LauncherIndex.Search(_box.Text, _snapshot);
        _selected = 0;
        _navigated = false;
        _armed = null;
        Render();
    }

    private void Render()
    {
        _track.Select(null);
        _labels.Clear();
        _list.Children.Clear();
        _footer.Text = _box.Text.Length == 0 ? "Try  /task   ·   shelf   ·   glow music" :
            "↑ ↓  Choose     Enter  Select     Esc  Clear";
        if (_results.Count == 0)
        {
            _list.Children.Add(Ui.Text(_box.Text.Length == 0 ? "Start typing — the apps you open most will show up here." : "No matches.", "Text.Caption", 12.5).With(t => t.Margin = new Thickness(12, 6, 12, 8)));
            return;
        }
        for (var i = 0; i < _results.Count; i++) _list.Children.Add(Row(_results[i], i));
        SelectRow(_selected, true);
    }

    private FrameworkElement Row(LauncherItem item, int index)
    {
        var row = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand, Background = Brushes.Transparent };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        FrameworkElement icon;
        var img = item.AppId is not null ? AppIcons.Get(item.AppId) : null;
        if (img is not null) icon = new Image { Source = img, Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left };
        else
        {
            var bead = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), HorizontalAlignment = HorizontalAlignment.Left };
            bead.SetResourceReference(Border.BackgroundProperty, "T.Input");
            bead.Child = Ui.Icon(item.Glyph, 14, item.Kind is ItemKind.Calc ? "T.Accent" : "T.Text2");
            icon = bead;
        }
        g.Children.Add(icon);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(item.Title, "Text.Body", item.Kind == ItemKind.Calc ? 17 : 14, FontWeights.SemiBold).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
        var sub = Ui.Text(item.Subtitle, "Text.Caption", 11.5);
        sub.TextTrimming = TextTrimming.CharacterEllipsis;
        sub.TextWrapping = TextWrapping.NoWrap;
        text.Children.Add(sub);
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        var enter = Ui.Text("↵", "Text.Caption", 15);
        enter.Margin = new Thickness(8, 0, 0, 0);
        enter.VerticalAlignment = VerticalAlignment.Center;
        enter.Visibility = Visibility.Hidden;
        Grid.SetColumn(enter, 2);
        g.Children.Add(enter);
        _labels.Add((sub, enter));
        row.Child = g;
        // A stationary pointer must not steal a keyboard selection when results change underneath it.
        row.MouseMove += (_, _) => { if (_selected != index) SelectRow(index); };
        row.MouseLeftButtonUp += (_, _) => { if (_selected != index) SelectRow(index); Run(); };
        return row;
    }

    private void SelectRow(int index, bool initial = false)
    {
        if (!initial)
        {
            _navigated = true;
            var previous = _labels[_selected];
            previous.Enter.Visibility = Visibility.Hidden;
            if (_armed is not null)
            {
                previous.Subtitle.Text = _results[_selected].Subtitle;
                previous.Subtitle.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
            }
        }
        _armed = null;
        _selected = index;
        _labels[index].Enter.Visibility = Visibility.Visible;
        _track.Select((FrameworkElement)_list.Children[index], initial);
    }

    internal static string Announcement(LauncherItem item, int index, int count, bool confirm)
    {
        var name = item.Kind switch
        {
            ItemKind.Web => "Web search",
            ItemKind.Recent => "Recent file",
            ItemKind.Clip => "Clipboard result",
            ItemKind.Checklist => "Task result",
            ItemKind.Shelf => "Shelf result",
            _ => item.Title
        };
        return confirm ? $"{name}. Select again to confirm." : $"{name}, {index + 1} of {count}.";
    }

    private void AnnounceSelection()
    {
        var message = _results.Count == 0 ? "No matches." :
            Announcement(_results[_selected], _selected, _results.Count, _armed is not null);
        SearchFeedback.Announce(_box, "WinOrbit.Launcher.Selection", message);
    }

    private void MoveSelection(int delta)
    {
        if (_results.Count == 0) return;
        SelectRow((_selected + delta + _results.Count) % _results.Count);
        AnnounceSelection();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                if (_box.Text.Length > 0) _box.Clear(); else Dismiss();
                e.Handled = true; break;
            case Key.Down:
                MoveSelection(1);
                e.Handled = true; break;
            case Key.Up:
                MoveSelection(-1);
                e.Handled = true; break;
            case Key.Enter:
                Run(); e.Handled = true; break;
        }
    }

    private void Run()
    {
        if (_selected < 0 || _selected >= _results.Count) return;
        var item = _results[_selected];
        if (item.Confirm && _armed != item.Key)
        {
            _armed = item.Key;
            var label = _labels[_selected].Subtitle;
            label.Text = "Select again to confirm";
            label.SetResourceReference(TextBlock.ForegroundProperty, "T.Warn");
            AnnounceSelection();
            return;
        }
        _armed = null;
        Dismiss();
        try
        {
            LauncherIndex.Used(item);
            item.Run();
            if (item.Kind == ItemKind.Calc) Hub.Island.Peek(Glyph.Copy, "Result copied");
        }
        catch (Exception ex)
        {
            if (item.Kind is ItemKind.Clip or ItemKind.Checklist or ItemKind.Shelf)
            {
                Log.Warn("Local launcher action failed: " + ex.GetType().Name);
                Hub.Island.Peek(Glyph.Warning, "Item unavailable");
                return;
            }
            Log.Warn($"Launcher could not open {item.Title}: {ex.Message}");
            Dialogs.Message("Couldn't open that", ex.Message);
        }
    }
}
