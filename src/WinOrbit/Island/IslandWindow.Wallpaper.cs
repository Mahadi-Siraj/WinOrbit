using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Shell.Pages;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// The Wallpaper tab (opt-in): changes the Windows desktop picture from a folder. Thumbnails, Previous / Shuffle / Next,
/// one screen or all, and Undo for ten seconds. The decisions are in <see cref="WallpaperPicker"/> and the Windows calls
/// in <see cref="WallpaperControl"/> (off the UI thread). Thumbnails are decoded in memory (the picture files are only
/// read, never changed, and nothing is logged about them) and only while this tab is showing: leaving the tab or closing
/// the panel drops them all and cancels any loading.
/// </summary>
public partial class IslandWindow
{
    private const string GlyphWallpaper = Glyph.Picture;
    private const int WallpaperBatch = 12;

    private static readonly ControlTemplate WallpaperTileTemplate = (ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><ContentPresenter/></ControlTemplate>");

    private CancellationTokenSource? _wpCts;
    private IReadOnlyList<string> _wpImages = Array.Empty<string>();
    private readonly Dictionary<string, Border> _wpTiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly WallpaperPicker.UndoMemory _wpUndo = new();
    private IReadOnlyList<(string Screen, string Path)> _wpEach = [];   // the same when the screens showed different pictures
    private readonly Random _wpRandom = new();
    private string? _wpCurrent, _wpWanted, _wpTarget, _wpScreenId, _wpHeroPath;
    private bool _wpSlideshow, _wpDemo, _wpBusy, _wpChanged, _wpFollowing;
    private DispatcherTimer? _wpUndoTimer;
    private Action? _wpPaletteHandler;
    private Border? _wpHero;
    private TextBlock? _wpHeroName, _wpNote, _wpFolderName;
    private Button? _wpUndoButton;
    private Grid? _wpTop;
    private System.Windows.Controls.Primitives.UniformGrid? _wpWrap;
    private double _wpTileHeight = 72;
    private IReadOnlyList<WallpaperScreen> _wpScreens = [];
    private IReadOnlyList<string> _wpPictures = [];   // with no one picture to name: those of the screens asked about

    private bool WallpaperTabLive => _expanded && _tab == "wallpaper" && IsVisible;

    // ------------------------------------------------------------------ building the tab

    /// <summary>Builds the tab's frame at once, then fills in the screens, the current picture and the thumbnails.</summary>
    private void RenderWallpaper()
    {
        ReleaseWallpaperThumbs(keepDemo: true);
        var demo = _wpDemo;
        _wpCts = new CancellationTokenSource();
        var ct = _wpCts.Token;

        TabWallpaper.Children.Clear();
        var root = Ui.Grid("*", "auto,*,auto,auto");

        // Top: the current picture and (with 2 or more screens) the screen chooser.
        _wpTop = Ui.Grid("auto,*,auto", "auto");
        _wpHero = new Border { Width = 64, Height = 36, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 10, 0) };
        _wpHero.SetResourceReference(Border.BackgroundProperty, "T.Card");
        _wpHeroName = Ui.Text(Lang.T("Reading your wallpaper…"), "Text.Sub", 13).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; });
        _wpTop.Children.Add(_wpHero);
        _wpTop.Children.Add(_wpHeroName.At(0, 1));
        root.Children.Add(_wpTop);

        // Middle: thumbnails.
        // Three across, each 16:9, filling the panel's width (the panel size is a setting, so measure rather than fix).
        _wpWrap = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-3, 0, -3, 0) };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _wpWrap, Margin = new Thickness(0, 8, 0, 4) }.At(1, 0);
        scroll.SizeChanged += (_, e) => SizeWallpaperTiles(e.NewSize.Width);
        root.Children.Add(scroll);

        // Note line.
        _wpNote = Ui.Text("", "Text.Caption", 11.5).With(t => { t.Margin = new Thickness(2, 0, 2, 4); t.Visibility = Visibility.Collapsed; });
        root.Children.Add(_wpNote.At(2, 0));

        // Bottom: Previous / Shuffle / Next, the folder, Undo.
        var bottom = Ui.Grid("auto,*,auto,auto", "auto");
        var transport = new StackPanel { Orientation = Orientation.Horizontal };
        transport.Children.Add(WallpaperButton(LineIcons.Previous, Lang.T("Previous wallpaper"), () => WallpaperStep(false)));
        transport.Children.Add(WallpaperButton(LineIcons.Shuffle, Lang.T("Shuffle wallpaper"), WallpaperShuffle));
        transport.Children.Add(WallpaperButton(LineIcons.Next, Lang.T("Next wallpaper"), () => WallpaperStep(true)));
        bottom.Children.Add(transport);
        _wpFolderName = Ui.Text("", "Text.Caption", 11.5).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(10, 0, 8, 0); t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; });
        bottom.Children.Add(_wpFolderName.At(0, 1));
        var choose = Kit.Btn("Choose folder", ChooseWallpaperFolder, Glyph.Folder).With(b => { b.Padding = new Thickness(8, 4, 10, 4); b.FontSize = 11.5; b.VerticalAlignment = VerticalAlignment.Center; });
        bottom.Children.Add(choose.At(0, 2));
        _wpUndoButton = Kit.Btn("Undo", UndoWallpaper, Glyph.Undo).With(b => { b.Padding = new Thickness(8, 4, 10, 4); b.FontSize = 11.5; b.Margin = new Thickness(6, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center; b.Visibility = _wpChanged ? Visibility.Visible : Visibility.Collapsed; });
        bottom.Children.Add(_wpUndoButton.At(0, 3));
        root.Children.Add(bottom.At(3, 0));
        TabWallpaper.Children.Add(root);

        if (demo) { FillWallpaperDemo(); return; }

        if (!_wpFollowing)
        {
            _wpFollowing = true;
            _wpPaletteHandler = () => Dispatcher.BeginInvoke(() => { if (WallpaperTabLive && !_wpBusy) _ = RefreshWallpaperCurrentAsync(); });
            Hub.Wallpaper.PaletteChanged += _wpPaletteHandler;   // the desktop changed (here or in Windows Settings): follow it
        }
        _ = PopulateWallpaperAsync(ct);
    }

    /// <summary>16:9 tiles three across the scroll area's width.</summary>
    internal static double WallpaperTileHeight(double width) => Math.Max(36, (Math.Max(0, width) + 6) / 3 - 6) * 9 / 16;

    private void SizeWallpaperTiles(double width)
    {
        var h = WallpaperTileHeight(width);
        if (Math.Abs(h - _wpTileHeight) < 0.5 || _wpWrap is null) return;
        _wpTileHeight = h;
        foreach (var child in _wpWrap.Children)
            if (child is Button { Content: Border tile }) tile.Height = h;
    }

    private Button WallpaperButton(string icon, string name, Action click)
    {
        var b = new Button { Content = Ui.LineIcon(icon, 16, "T.Text"), ToolTip = name, Margin = new Thickness(0, 0, 2, 0) };
        b.SetResourceReference(StyleProperty, "Button.Icon");
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }

    private async Task PopulateWallpaperAsync(CancellationToken ct)
    {
        try
        {
            var screens = await WallpaperControl.ScreensAsync();
            var slideshow = await WallpaperControl.SlideshowRunningAsync();
            if (ct.IsCancellationRequested) return;
            _wpSlideshow = slideshow;
            _wpScreens = screens;
            _wpScreenId = screens.Any(s => s.Id == S.WallpaperScreen) ? S.WallpaperScreen : null;
            if (screens.Count > 1) AddScreenChooser(screens);
            var current = await ReadWallpaperAsync();
            if (ct.IsCancellationRequested) return;
            if (!_wpBusy) { _wpCurrent = current; _wpWanted = current; }

            var configured = !string.IsNullOrWhiteSpace(S.WallpaperFolder);
            var folder = configured ? S.WallpaperFolder : WallpaperPicker.StartFolder("", _wpCurrent, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            var images = await Task.Run(() => WallpaperPicker.List(folder), ct);
            if (ct.IsCancellationRequested || !WallpaperTabLive) return;
            _wpImages = images;
            if (_wpFolderName is not null)
            {
                var name = Path.GetFileName(folder.TrimEnd('\\', '/'));
                _wpFolderName.Text = string.IsNullOrEmpty(name) ? folder : name;
                _wpFolderName.ToolTip = folder;
            }
            UpdateWallpaperNote(Directory.Exists(folder) ? null : Lang.T("Folder not found"));
            BuildWallpaperTiles(images);
            UpdateWallpaperHero();
            await LoadWallpaperThumbsAsync(images, ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Core.Log.WarnOnce("Filling the wallpaper tab", ex); }
    }

    private void AddScreenChooser(IReadOnlyList<WallpaperScreen> screens)
    {
        if (_wpTop is null) return;
        var options = new List<string> { "All" };
        options.AddRange(screens.Select((_, i) => (i + 1).ToString()));
        var at = _wpScreenId is null ? 0 : screens.ToList().FindIndex(s => s.Id == _wpScreenId) + 1;
        var seg = Kit.Segmented(options, at, i =>
        {
            EndWallpaperUndo(null, EventArgs.Empty);   // it would go to the wrong screen
            _wpScreenId = i == 0 ? null : screens[i - 1].Id;
            S.WallpaperScreen = _wpScreenId ?? "all";
            Hub.Store.Save();
            _ = RefreshWallpaperCurrentAsync();
        }, "Screen");
        seg.VerticalAlignment = VerticalAlignment.Center;
        seg.HorizontalAlignment = HorizontalAlignment.Right;
        if (seg.Child is SelectionTrack track && track.Children.OfType<StackPanel>().FirstOrDefault() is { } sp)
        {
            var radios = sp.Children.OfType<RadioButton>().ToList();
            for (var i = 0; i < radios.Count; i++)
                System.Windows.Automation.AutomationProperties.SetName(radios[i], i == 0 ? Lang.T("All screens") : screens[i - 1].Label);
        }
        _wpTop.Children.Add(seg.At(0, 2));
    }

    private void BuildWallpaperTiles(IReadOnlyList<string> images)
    {
        if (_wpWrap is null) return;
        _wpWrap.Children.Clear();
        _wpTiles.Clear();
        foreach (var path in images)
        {
            var tile = new Border { Height = _wpTileHeight, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent };
            tile.SetResourceReference(Border.BackgroundProperty, "T.Card");
            var button = new Button { Content = tile, Template = WallpaperTileTemplate, Margin = new Thickness(3), Cursor = System.Windows.Input.Cursors.Hand };
            button.SetResourceReference(FocusVisualStyleProperty, "Focus");
            var name = Path.GetFileNameWithoutExtension(path);
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            button.ToolTip = name;
            var target = path;
            button.Click += (_, _) => WallpaperGo(target);
            _wpWrap.Children.Add(button);
            _wpTiles[path] = tile;
            SetWallpaperRing(tile, string.Equals(path, _wpWanted, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static void SetWallpaperRing(Border tile, bool on)
    {
        if (on) tile.SetResourceReference(Border.BorderBrushProperty, "T.Accent");
        else { tile.ClearValue(Border.BorderBrushProperty); tile.BorderBrush = Brushes.Transparent; }
    }

    /// <summary>Moves the accent ring to the picture that is (or is about to be) the wallpaper. Instant, so Reduced Motion needs no special case.</summary>
    private void MarkWallpaperTile()
    {
        foreach (var (path, tile) in _wpTiles) SetWallpaperRing(tile, string.Equals(path, _wpWanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The picture of the screens asked about; when there is no single one, notes what each of them shows.</summary>
    private async Task<string?> ReadWallpaperAsync()
    {
        var current = await WallpaperControl.CurrentAsync(_wpScreenId);
        // Windows also remembers pictures for screens that are unplugged: those don't count.
        _wpPictures = current is not null || _wpScreenId is not null ? []
            : [.. (await WallpaperControl.EachAsync()).Where(e => _wpScreens.Any(s => s.Id == e.Screen)).Select(e => e.Path)];
        return current;
    }

    /// <summary>What to call the wallpaper: its file, or, with no single picture, whether the screens differ or there is none at all.</summary>
    internal static string WallpaperName(string? current, int screens, IReadOnlyList<string> pictures) =>
        current is not null ? Path.GetFileName(current)
        : pictures.Count == 0 ? Lang.T("Solid colour")
        : screens == 1 ? Path.GetFileName(pictures[0]) : Lang.T("Different pictures on each screen");

    private void UpdateWallpaperHero()
    {
        if (_wpHeroName is null || _wpHero is null) return;
        var path = _wpCurrent;
        _wpHeroName.Text = WallpaperName(path, _wpScreens.Count, _wpPictures);
        System.Windows.Automation.AutomationProperties.SetName(_wpHeroName, Lang.F($"Current wallpaper: {_wpHeroName.Text}"));
        if (string.Equals(path, _wpHeroPath, StringComparison.OrdinalIgnoreCase)) return;
        _wpHeroPath = path;
        _wpHero.SetResourceReference(Border.BackgroundProperty, "T.Card");
        if (path is null || _wpDemo) return;
        var ct = _wpCts?.Token ?? CancellationToken.None;
        var hero = _wpHero;
        _ = Task.Run(() => WallpaperThumb(path), ct).ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully && t.Result is { } bmp && WallpaperTabLive && hero == _wpHero && path == _wpHeroPath)
                hero.Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
        }, ct, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void UpdateWallpaperNote(string? problem)
    {
        if (_wpNote is null) return;
        string? text = problem;
        if (text is null && Hub.Wallpaper.LiveApp is { } app) text = Lang.F($"{app} is drawing your desktop; changes show when it's paused or closed");
        if (text is null && _wpImages.Count == 0 && !_wpDemo) text = Lang.T("No pictures here");
        _wpNote.Text = text ?? "";
        _wpNote.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // ------------------------------------------------------------------ thumbnails

    /// <summary>A small in-memory copy of a picture (the file isn't kept open). Null for a file that can't be decoded; that tile stays blank and nothing is logged about it.</summary>
    private static BitmapImage? WallpaperThumb(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = 192;
            img.StreamSource = stream;
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch { return null; }
    }

    private async Task LoadWallpaperThumbsAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        for (var i = 0; i < paths.Count; i += WallpaperBatch)
        {
            var batch = paths.Skip(i).Take(WallpaperBatch).ToArray();
            var loaded = await Task.Run(() => batch.Select(WallpaperThumb).ToArray(), ct);
            if (ct.IsCancellationRequested || !WallpaperTabLive) return;
            for (var k = 0; k < batch.Length; k++)
            {
                if (loaded[k] is not { } bmp || !_wpTiles.TryGetValue(batch[k], out var tile)) continue;
                var brush = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                tile.Background = brush;
                if (!Motion.Still)   // Reduced Motion: no fade-in
                    brush.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160 * Motion.TimeScale)));
            }
        }
    }

    /// <summary>Drops every thumbnail, cancels loading and stops following the desktop. Called when another tab shows or the panel closes.</summary>
    private void ReleaseWallpaperThumbs(bool keepDemo = false)
    {
        if (!keepDemo) _wpDemo = false;
        if (_wpCts is not null) { _wpCts.Cancel(); _wpCts.Dispose(); _wpCts = null; }
        if (_wpFollowing && _wpPaletteHandler is not null) { Hub.Wallpaper.PaletteChanged -= _wpPaletteHandler; _wpPaletteHandler = null; _wpFollowing = false; }
        if (_wpTiles.Count == 0 && _wpHero is null && _wpImages.Count == 0) return;
        foreach (var tile in _wpTiles.Values) tile.Background = null;
        _wpTiles.Clear();
        _wpWrap?.Children.Clear();
        if (_wpHero is not null) _wpHero.Background = null;
        _wpHero = null; _wpHeroName = null; _wpNote = null; _wpFolderName = null; _wpUndoButton = null; _wpTop = null; _wpWrap = null;
        _wpImages = Array.Empty<string>();
        _wpHeroPath = null;
        TabWallpaper.Children.Clear();
    }

    // ------------------------------------------------------------------ changing the wallpaper

    private void WallpaperStep(bool forward)
    {
        if (_wpDemo) return;
        if (WallpaperPicker.ModeFor(_wpSlideshow) == WallpaperPicker.StepMode.Slideshow) { _ = AdvanceWallpaperSlideshowAsync(forward); return; }
        if (WallpaperPicker.Step(_wpImages, _wpWanted ?? _wpCurrent, forward) is { } next) WallpaperGo(next);
    }

    private void WallpaperShuffle()
    {
        if (_wpDemo) return;
        if (WallpaperPicker.Shuffle(_wpImages, _wpWanted ?? _wpCurrent, _wpRandom) is { } pick) WallpaperGo(pick);
    }

    /// <summary>Asks for a picture. One change runs at a time; clicks that arrive meanwhile keep only the latest, which runs next.</summary>
    private void WallpaperGo(string path)
    {
        if (_wpDemo) return;
        _wpWanted = path;
        _wpTarget = path;
        MarkWallpaperTile();
        if (!_wpBusy) _ = ApplyWallpaperAsync();
    }

    private async Task ApplyWallpaperAsync()
    {
        _wpBusy = true;
        string? problem = null;
        try
        {
            while (_wpTarget is { } path)
            {
                _wpTarget = null;
                if (!_wpChanged) _wpEach = _wpCurrent is null && _wpScreenId is null ? await WallpaperControl.EachAsync() : [];
                _wpUndo.Changing(_wpCurrent);
                if (await WallpaperControl.SetAsync(path, _wpScreenId)) { _wpCurrent = path; _wpChanged = true; problem = null; }
                else { problem = Lang.T("Couldn't use that picture"); _wpWanted = _wpCurrent; }
            }
        }
        catch (Exception ex) { Core.Log.WarnOnce("Applying the wallpaper", ex); problem = Lang.T("Couldn't change the wallpaper"); _wpWanted = _wpCurrent; }
        finally { _wpBusy = false; }
        if (!_wpChanged) _wpUndo.Clear();
        MarkWallpaperTile();
        UpdateWallpaperHero();
        UpdateWallpaperNote(problem);
        // With no picture before there is nothing to go back to: forget the change, or no later one would offer Undo.
        if (_wpChanged && !_wpUndo.Any && _wpEach.Count == 0) EndWallpaperUndo(null, EventArgs.Empty);
        else if (_wpChanged)
        {
            if (_wpUndoButton is not null) _wpUndoButton.Visibility = Visibility.Visible;   // the tab may have been left meanwhile
            _wpUndoTimer ??= new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(10) };
            _wpUndoTimer.Tick -= EndWallpaperUndo;
            _wpUndoTimer.Tick += EndWallpaperUndo;
            _wpUndoTimer.Stop();
            _wpUndoTimer.Start();   // each change restarts the 10 seconds
        }
    }

    private void EndWallpaperUndo(object? sender, EventArgs e)
    {
        _wpUndoTimer?.Stop();
        _wpUndo.Clear();
        _wpEach = [];
        _wpChanged = false;
        if (_wpUndoButton is not null) _wpUndoButton.Visibility = Visibility.Collapsed;
    }

    private void UndoWallpaper()
    {
        if (_wpDemo || _wpBusy) return;
        var (back, each) = (_wpUndo.Take(), _wpEach);
        EndWallpaperUndo(null, EventArgs.Empty);
        if (back is null && each.Count == 0) return;
        _wpWanted = back;
        MarkWallpaperTile();
        _ = back is null ? RestoreWallpapersAsync(each) : RestoreWallpaperAsync(back);
    }

    private async Task RestoreWallpaperAsync(string path)
    {
        _wpBusy = true;
        try { if (await WallpaperControl.SetAsync(path, _wpScreenId)) _wpCurrent = path; else { if (_wpTarget is null) _wpWanted = _wpCurrent; UpdateWallpaperNote(Lang.T("Couldn't go back to that picture")); } }
        finally { _wpBusy = false; }
        if (_wpTarget is not null) { await ApplyWallpaperAsync(); return; }   // clicked meanwhile
        MarkWallpaperTile();
        UpdateWallpaperHero();
    }

    /// <summary>Every screen gets its own picture back.</summary>
    private async Task RestoreWallpapersAsync(IReadOnlyList<(string Screen, string Path)> each)
    {
        _wpBusy = true;
        var all = true;
        try { foreach (var (screen, path) in each) all &= await WallpaperControl.SetAsync(path, screen); }
        finally { _wpBusy = false; }
        // Clicked meanwhile. No single picture is current now, so the next Undo gives every screen its own back again.
        if (_wpTarget is not null) { _wpCurrent = null; await ApplyWallpaperAsync(); return; }
        await RefreshWallpaperCurrentAsync();
        if (!all) UpdateWallpaperNote(Lang.T("Couldn't go back to that picture"));
    }

    private async Task AdvanceWallpaperSlideshowAsync(bool forward)
    {
        if (!await WallpaperControl.AdvanceAsync(_wpScreenId, forward)) { UpdateWallpaperNote(Lang.T("Couldn't change the slideshow")); return; }
        await Task.Delay(400);   // Windows swaps the picture a moment after the call
        await RefreshWallpaperCurrentAsync();
    }

    private async Task RefreshWallpaperCurrentAsync()
    {
        var current = await ReadWallpaperAsync();
        if (!WallpaperTabLive || _wpBusy) return;
        _wpCurrent = current; _wpWanted = current;
        MarkWallpaperTile();
        UpdateWallpaperHero();
    }

    private void ChooseWallpaperFolder()
    {
        if (_wpDemo) return;
        var wasPinned = _pinned;
        _pinned = true;   // the island stays open behind the dialog
        try
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Lang.T("Choose a folder of wallpapers") };
            if (dlg.ShowDialog() != true) return;
            S.WallpaperFolder = dlg.FolderName;
            Hub.Store.Save();
            RenderWallpaper();
        }
        finally { _pinned = wasPinned; ArmCollapse(); }
    }

    // ------------------------------------------------------------------ preview

    /// <summary>Opens the panel on this tab with three sample tiles drawn in memory (no user files; nothing is clicked through).</summary>
    private void DemoWallpaper()
    {
        Expand(false);
        _wpDemo = true;   // after Expand: opening the panel releases whatever tab was showing, which clears the flag
        ShowTab("wallpaper");
    }

    private void FillWallpaperDemo()
    {
        if (_wpWrap is null || _wpHero is null) return;
        (Color From, Color To)[] looks = { (Color.FromRgb(0x1B, 0x2A, 0x5E), Color.FromRgb(0x6C, 0x5C, 0xE7)), (Color.FromRgb(0x0F, 0x5C, 0x4D), Color.FromRgb(0x7F, 0xE0, 0xA6)), (Color.FromRgb(0x7A, 0x2E, 0x4E), Color.FromRgb(0xFF, 0xB1, 0x6A)) };
        for (var i = 0; i < looks.Length; i++)
        {
            var g = new LinearGradientBrush(looks[i].From, looks[i].To, 35);
            g.Freeze();
            var tile = new Border { Height = _wpTileHeight, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2), Background = g, BorderBrush = Brushes.Transparent };
            var button = new Button { Content = tile, Template = WallpaperTileTemplate, Margin = new Thickness(3) };
            button.SetResourceReference(FocusVisualStyleProperty, "Focus");
            System.Windows.Automation.AutomationProperties.SetName(button, Lang.F($"Sample {(i + 1)}"));
            _wpWrap.Children.Add(button);
            if (i == 0) { tile.SetResourceReference(Border.BorderBrushProperty, "T.Accent"); _wpHero.Background = g; }
        }
        if (_wpHeroName is not null) _wpHeroName.Text = Lang.T("Sample 1");
        if (_wpFolderName is not null) _wpFolderName.Text = Lang.T("Sample pictures");
    }
}
