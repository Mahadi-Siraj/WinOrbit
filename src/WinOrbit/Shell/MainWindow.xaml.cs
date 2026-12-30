using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WinOrbit.Interop;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Shell;

public partial class MainWindow : Window
{
    private static readonly List<(string Id, string Glyph, string Name, Func<PageBase> Create)> _pages = new()
    {
        ("home", DockIcons.Home, Lang.T("Home"), () => new HomePage()),
        ("appearance", DockIcons.Appearance, Lang.T("Appearance"), () => new AppearancePage()),
        ("studio", DockIcons.Lens, Lang.T("Liquid Glass Editor"), () => new StudioPage()),
        ("wallpaper", DockIcons.Scene, Lang.T("Wallpaper & Gradients"), () => new WallpaperPage()),
        ("island", DockIcons.Island, Lang.T("Dynamic Island"), () => new IslandPage()),
        ("master", DockIcons.Master, Lang.T("Master mode"), () => new MasterPage()),
        ("widgets", DockIcons.Widgets, Lang.T("Widgets"), () => new WidgetsPage()),
        ("rainmeter", DockIcons.Meter, Lang.T("Rainmeter"), () => new RainmeterPage()),
        ("tweaks", DockIcons.Desktop, Lang.T("Windows Tweaks"), () => new TweaksPage()),
        ("profiles", DockIcons.Profiles, Lang.T("Profiles"), () => new ProfilesPage()),
        ("settings", DockIcons.Settings, Lang.T("Settings"), () => new SettingsPage()),
        ("about", DockIcons.About, Lang.T("About & Diagnostics"), () => new AboutPage()),
    };

    private PageBase? _current;
    private string _currentId = "";
    private bool _systemBackdrop, _software;
    private readonly bool _layered;

    /// <summary>The graphics driver never showed this window. The app opens it again, layered.</summary>
    internal event Action? NotShown;

    /// <param name="layered">
    /// Hand Windows finished pictures instead of drawing straight to the screen. Some drivers never show a window drawn
    /// that way, and wait a tenth of a second on every frame. The graphics card does the work in both.
    /// </param>
    public MainWindow(bool layered = false)
    {
        _layered = layered;
        InitializeComponent();
        if (layered) DrawLayered();
        Resources.MergedDictionaries.Add(Hub.Theme.SettingsAccent);
        foreach (var p in _pages)
        {
            var item = new ListBoxItem { Content = DockIcons.Label(p.Glyph, p.Name), DataContext = p.Id, ToolTip = p.Name };
            System.Windows.Automation.AutomationProperties.SetName(item, p.Name);
            Nav.Items.Add(item);
        }
        SourceInitialized += (_, _) => ApplyBackdrop();
        // With software rendering the material is opaque: DWM backdrops need a transparent hardware surface.
        if (!layered || Hub.Settings.General.ForceSoftwareRendering)
            RenderGuard.Attach(this, Frame, () => { _software = true; ApplyBackdrop(); }, () => NotShown?.Invoke());
        Hub.Theme.Applied += OnTheme;
        Hub.Profiles.Changed += OnProfiles;
        Closed += (_, _) =>
        {
            Hub.Theme.Applied -= OnTheme;
            Hub.Profiles.Changed -= OnProfiles;
            _current?.Leave();
        };
        StateChanged += (_, _) =>
        {
            MaxButton.Content = WindowState == WindowState.Maximized ? "" : "";
            System.Windows.Automation.AutomationProperties.SetName(MaxButton, WindowState == WindowState.Maximized ? Lang.T("Restore down") : Lang.T("Maximise"));
            // A maximised chrome-less window overhangs the screen by the resize border; pad it back in.
            Frame.Margin = WindowState == WindowState.Maximized && !_layered ? new Thickness(7) : new Thickness(0);
            RoundCorners();
            // On the taskbar nobody sees the page either.
            if (WindowState == WindowState.Minimized) _current?.Leave(); else if (IsVisible) _current?.Enter();
        };
        SizeChanged += (_, e) => SideColumn.Width = new GridLength(SideWidth(e.NewSize.Width));
        IsVisibleChanged += (_, _) =>
        {
            // Pages with live data stop all work while the window is hidden.
            if (!IsVisible) _current?.Leave();
            else
            {
                _current?.Enter();
                UpdateOptionalPages();
            }
        };
        Scroller.AddHandler(ManipulationCompletedEvent, new EventHandler<ManipulationCompletedEventArgs>(OnPageReleased), true);
        PreviewKeyDown += OnKeys;
        SearchBox.GotKeyboardFocus += (_, _) =>
        {
            if (!SettingsSearch.Learned) ReadPages();
            // The list closes when the box loses the keyboard, to another window too: bring it back for what is still typed.
            if (!SearchPopup.IsOpen && SearchBox.Text.Trim().Length >= 2) RenderHits();
        };
        UpdateProfileChip();
        UpdateOptionalPages();
        Navigate("home");
    }

    /// <summary>The sidebar always shows every section's name; it's a little narrower in a small window.</summary>
    internal static double SideWidth(double window) => window < 1000 ? 212 : 248;

    // ------------------------------------------------------------------ settings search
    private List<SettingHit> _hits = new();
    private int _hitIndex;

    internal static IEnumerable<(string Id, string Name, Func<PageBase> Create)> SearchablePages()
        => _pages.Where(p => p.Id != "rainmeter" || Hub.Rainmeter.PageWanted()).Select(p => (p.Id, p.Name, p.Create));

    /// <summary>With the search box open, one page at a time between key presses, so the first search has little left to read.</summary>
    private void ReadPages() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
    {
        if (SearchBox.IsKeyboardFocusWithin && !SettingsSearch.LearnPage()) ReadPages();
    });

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _hits = SettingsSearch.Find(SearchBox.Text);
        _hitIndex = 0;
        RenderHits();
    }

    private void RenderHits()
    {
        SearchTrack.Select(null);
        SearchResults.Children.Clear();
        if (SearchBox.Text.Trim().Length < 2) { SearchPopup.IsOpen = false; return; }
        if (_hits.Count == 0)
            SearchResults.Children.Add(Ui.Text(Lang.T("No settings match."), "Text.Caption", 12.5).With(t => t.Margin = new Thickness(10, 8, 10, 8)));
        for (var i = 0; i < _hits.Count; i++)
        {
            var hit = _hits[i];
            var index = i;
            var row = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            row.MouseMove += (_, _) => { if (index != _hitIndex) ChooseHit(index); };
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(hit.Label, "Text.Body", 13, FontWeights.SemiBold).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
            sp.Children.Add(Ui.Text(hit.PageName + (hit.Description.Length > 0 ? " · " + hit.Description : ""), "Text.Caption", 11).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
            row.Child = sp;
            row.MouseLeftButtonUp += (_, _) => { _hitIndex = index; OpenHit(); };
            SearchResults.Children.Add(row);
        }
        SearchPopup.IsOpen = true;
        if (_hits.Count > 0) ChooseHit(0, announce: true);
        else SearchFeedback.Announce(SearchBox, "WinOrbit.Settings.Selection", Lang.T("No settings match."));
    }

    private void ChooseHit(int index, bool announce = false)
    {
        _hitIndex = index;
        SearchTrack.Select((FrameworkElement)SearchResults.Children[index]);
        if (announce)
        {
            var hit = _hits[index];
            SearchFeedback.Announce(SearchBox, "WinOrbit.Settings.Selection",
                Lang.F($"{hit.Label}, {hit.PageName}, {index + 1} of {_hits.Count}."));
        }
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down when _hits.Count > 0: ChooseHit((_hitIndex + 1) % _hits.Count, announce: true); e.Handled = true; break;
            case Key.Up when _hits.Count > 0: ChooseHit((_hitIndex - 1 + _hits.Count) % _hits.Count, announce: true); e.Handled = true; break;
            case Key.Enter: OpenHit(focus: true); e.Handled = true; break;
            case Key.Escape: SearchBox.Clear(); SearchPopup.IsOpen = false; FocusSection(); e.Handled = true; break;
        }
    }

    private void OnSearchLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Let a click on a result land before the list closes.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { if (!SearchBox.IsKeyboardFocusWithin && !SearchPopup.IsMouseOver) SearchPopup.IsOpen = false; });
    }

    private void FocusSection()
    {
        if (Nav.SelectedItem is ListBoxItem selected) selected.Focus();
        else Nav.Focus();
    }

    private void OpenHit(bool focus = false)
    {
        if (_hitIndex < 0 || _hitIndex >= _hits.Count) return;
        var hit = _hits[_hitIndex];
        SearchPopup.IsOpen = false;
        SearchBox.Clear();
        OpenSetting(hit.PageId, hit.Label, focus);
    }

    /// <summary>The setting last asked for and its page, for a window that has to take this one's place.</summary>
    private (PageBase? Page, string Label) _asked;

    /// <summary>Open a page and reveal one setting on it (used by search and the launcher).</summary>
    public void OpenSetting(string pageId, string label, bool focus = false)
    {
        Navigate(pageId);
        var page = _current;
        _asked = (page, label);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (page is null || page != _current || !IsVisible) return;
            SettingsSearch.Reveal(page, label, focus);
            if (focus && SearchBox.IsKeyboardFocusWithin) FocusSection();
        });
    }

    /// <summary>A setting flipped in the launcher: through the switch on the open page if it's there, and a page that shows the same setting follows.</summary>
    internal bool Flip(PlainSwitch plain, bool on)
    {
        bool[] States() => [.. PlainSwitches.All.Where(p => p.PageId == _currentId).Select(p => p.IsOn(Hub.Settings))];
        var here = _currentId == plain.PageId;
        var before = States();
        if (!PlainSwitches.Set(plain, on, here ? _current : null)) return false;
        if (!here && !before.SequenceEqual(States()))
        {
            Reload();
        }
        return true;
    }

    /// <summary>Pages that only show with Settings › Show advanced settings on.</summary>
    internal static readonly string[] AdvancedPages = { "studio", "master", "wallpaper", "tweaks", "rainmeter" };

    /// <summary>
    /// Whether a page is listed in the sidebar: advanced pages only with advanced settings on, the Rainmeter page only when
    /// it's useful (Settings › Rainmeter page; "Always show" lists it even with simple settings), and the open page always.
    /// </summary>
    internal static bool Listed(string id, bool advanced, bool rainmeterWanted, string rainmeterChoice, bool current) =>
        current || id switch
        {
            "rainmeter" => rainmeterChoice == "always" || (advanced && rainmeterWanted),
            _ => advanced || !AdvancedPages.Contains(id)
        };

    public void UpdateOptionalPages()
    {
        StarButton.Visibility = Hub.Settings.General.WelcomeDone ? Visibility.Visible : Visibility.Collapsed;   // not while setting up
        var advanced = Hub.Settings.General.Advanced;
        var wanted = Hub.Rainmeter.PageWanted();
        for (var i = 0; i < _pages.Count && i < Nav.Items.Count; i++)
            if (Nav.Items[i] is ListBoxItem item)
                item.Visibility = Listed(_pages[i].Id, advanced, wanted, Hub.Settings.Rainmeter.PageVisibility, _pages[i].Id == _currentId) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Starts the tour of what is where (Shell/Tour.cs), over the page that is open.</summary>
    internal void ShowAround()
    {
        SearchPopup.IsOpen = false;
        TourHost.Content = new Tour(Tour.Places(Hub.Settings, id => Nav.Items[_pages.FindIndex(p => p.Id == id)] as FrameworkElement, (FrameworkElement)SearchPopup.Parent), () =>
        {
            TourHost.Content = null;
            TourHost.Visibility = Visibility.Collapsed;
            FocusSection();
        });
        TourHost.Visibility = Visibility.Visible;
    }

    private void OnKeys(object sender, KeyEventArgs e)
    {
        if (TourHost.Visibility == Visibility.Visible) return;   // the tour has the keyboard
        if (Keyboard.FocusedElement is TextBox { Tag: SettingsPage.HotkeyBox }) return;   // it is being given a shortcut, and that may be one of these
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is >= Key.D1 and <= Key.D9)
        {
            // Ctrl+N picks the Nth page that is actually listed.
            var visible = Nav.Items.OfType<ListBoxItem>().Select((it, i) => (it, i)).Where(x => x.it.Visibility == Visibility.Visible).ToList();
            var n = e.Key - Key.D1;
            if (n < visible.Count) Nav.SelectedIndex = visible[n].i;
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.W) { Close(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.F or Key.K) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
        else _current?.OnKey(e);
    }

    // Touch overscroll stays local to the page. Mouse wheels and nested sliders keep their normal behaviour.
    private void OnPageBoundary(object? sender, ManipulationBoundaryFeedbackEventArgs e)
    {
        if (e.OriginalSource != Scroller) return;
        e.Handled = true;
        var y = Motion.Still ? 0 : Physics.RubberBand(e.BoundaryFeedback.Translation.Y, 22);
        SurfaceTokens.Follow.Move(PagePull, TranslateTransform.YProperty, y);
    }

    private void OnPageReleased(object? sender, ManipulationCompletedEventArgs e) =>
        SurfaceTokens.Lift.Move(PagePull, TranslateTransform.YProperty, 0);

    private void OnTheme()
    {
        ApplyBackdrop();
        if (Motion.Still) Springs.To(PagePull, TranslateTransform.YProperty, 0, 0);
        UpdateProfileChip();
    }

    internal void ApplyBackdrop()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        // The glass frame covers the whole window, so with a system menu Windows paints its own minimise, maximise
        // and close buttons under ours, and clear glass shows them through as a ghosted second set.
        Native.RemoveStyle(hwnd, Native.WS_SYSMENU);
        var source = HwndSource.FromHwnd(hwnd);
        var material = _software || _layered ? "glass" : Hub.Settings.General.WindowMaterial;
        _systemBackdrop = material != "glass" && WindowFx.ApplySystemBackdrop(this, Hub.Theme.IsDark, material == "acrylic");
        if (source?.CompositionTarget is not null) source.CompositionTarget.BackgroundColor = _systemBackdrop || _layered ? Colors.Transparent : Colors.Black;
        // Without a system backdrop (Windows 10, or "Glass" chosen) use WinOrbit's own wallpaper-sampled glass.
        FallbackGlass.Visibility = _systemBackdrop ? Visibility.Collapsed : Visibility.Visible;
        FallbackGlass.SampleWallpaper = !_systemBackdrop;
        Tint.Opacity = _systemBackdrop ? 1 : 0.6;
    }

    /// <summary>What Windows does for an ordinary window and not for a layered one: round corners, a thin edge, a maximised size that leaves the taskbar free.</summary>
    private void DrawLayered()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
        {
            CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = default, CornerRadius = default, UseAeroCaptionButtons = false
        });
        _edge = new Border { BorderThickness = new Thickness(1), IsHitTestVisible = false };
        _edge.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        Frame.Children.Add(_edge);
        Frame.SizeChanged += (_, _) => RoundCorners();
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(LimitMaximised);
    }

    private Border? _edge;

    private void RoundCorners()
    {
        if (_edge is null) return;
        var radius = WindowState == WindowState.Maximized ? 0 : 8;
        _edge.CornerRadius = new CornerRadius(radius);
        _edge.Visibility = radius == 0 ? Visibility.Collapsed : Visibility.Visible;
        var clip = new RectangleGeometry(new Rect(Frame.RenderSize), radius, radius);
        clip.Freeze();
        Frame.Clip = clip;
    }

    private static IntPtr LimitMaximised(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message == Native.WM_GETMINMAXINFO) Native.MaximiseInWorkArea(hwnd, l);
        return IntPtr.Zero;
    }

    /// <summary>Open where another settings window is, on the same page.</summary>
    internal void TakeOver(MainWindow other)
    {
        Navigate(other._currentId);
        if (other._asked is { Page: { } page, Label: var label } && page == other._current) OpenSetting(_currentId, label, true);
        WindowStartupLocation = WindowStartupLocation.Manual;
        var place = other.RestoreBounds;
        if (!place.IsEmpty) (Left, Top, Width, Height) = (place.X, place.Y, place.Width, place.Height);
        WindowState = other.WindowState;
        ShowActivated = other.IsActive;
        Show();
    }

    public void Navigate(string id)
    {
        var index = _pages.FindIndex(p => p.Id == id);
        if (index < 0) index = 0;
        if (Nav.SelectedIndex == index && _current is not null) { _current.Enter(); return; }
        Nav.SelectedIndex = index;
    }

    private void OnNav(object sender, SelectionChangedEventArgs e) => Show(false);

    private void Show(bool force)
    {
        if (Nav.SelectedIndex < 0) return;
        var p = _pages[Nav.SelectedIndex];
        if (p.Id == _currentId && !force) return;
        _current?.Leave();
        _currentId = p.Id;
        try
        {
            _current = p.Create();
            _current.Owner = this;
            PageTitle.Text = Lang.T(_current.Title);
            PageSubtitle.Text = _current.Subtitle;
            PageSubtitle.Visibility = string.IsNullOrEmpty(_current.Subtitle) ? Visibility.Collapsed : Visibility.Visible;
            PageHost.Content = _current;
            PinnedSlot.Content = _current.Pinned;
            Springs.To(PagePull, TranslateTransform.YProperty, 0, 0);
            Scroller.ScrollToTop();
            _current.Enter();
            UpdateOptionalPages();   // an advanced page opened from search or a link stays listed while it's open
            Motion.Enter(Header, 8, 260);
            Motion.Enter(_current, 5, 290);
            if (!force) Motion.Cascade(_current);
        }
        catch (Exception ex)
        {
            Log.Error($"Page {p.Id} failed", ex);
            PinnedSlot.Content = null;
            PageHost.Content = Ui.Text(Lang.F($"This page could not be shown. Details are in the log (About & Diagnostics).\n\n{ex.Message}"), "Text.Muted");
        }
    }

    /// <summary>Back to the start of the page, for a flow that shows its next step in the same place.</summary>
    internal void ToTop() => Scroller.ScrollToTop();

    /// <summary>Rebuild the current page (after an import or a profile switch changed what it shows).</summary>
    public void Reload()
    {
        var offset = Scroller.VerticalOffset;
        Show(true);
        if (!IsVisible || WindowState == WindowState.Minimized) _current?.Leave();   // a page nobody sees does no work
        Scroller.ScrollToVerticalOffset(offset);
    }

    private IslandSettings _shownFor = Hub.Settings.Island;

    /// <summary>A profile brings its own settings; the open page was still holding on to the old ones.</summary>
    private void OnProfiles()
    {
        UpdateProfileChip();
        if (ReferenceEquals(_shownFor, Hub.Settings.Island)) return;
        _shownFor = Hub.Settings.Island;
        Dispatcher.BeginInvoke(Reload);
    }

    private void UpdateProfileChip()
    {
        var p = Hub.Profiles.Find(Hub.Settings.ActiveProfileId);
        ProfileName.Text = p?.Name ?? Lang.T("Custom");
        ProfileChip.ToolTip = Lang.F($"Switch profile · {ProfileName.Text}");
        System.Windows.Automation.AutomationProperties.SetName(ProfileChip, ProfileChip.ToolTip.ToString());
        ProfileGlyph.Text = p?.Glyph ?? Glyph.Personalize;
        SideSubtitle.Text = Hub.Theme.Current.Shown;
    }

    private void OnProfileChip(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var p in Hub.Profiles.All)
        {
            var item = new MenuItem { Header = p.Name, IsChecked = p.Id == Hub.Settings.ActiveProfileId };
            item.Click += (_, _) => Hub.Profiles.Apply(p);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var manage = new MenuItem { Header = Lang.T("Manage profiles…") };
        manage.Click += (_, _) => Navigate("profiles");
        menu.Items.Add(manage);
        menu.PlacementTarget = (UIElement)sender;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        menu.IsOpen = true;
    }

    private void OnStar(object s, RoutedEventArgs e)
    {
        Island.IslandWindow.OpenUri(AppInfo.Repository);
        if (Hub.Settings.General.StarAsked) return;
        Hub.Settings.General.StarAsked = true;   // found it alone: no need to ask later
        Hub.Store.Save();
    }

    private void OnMinimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object s, RoutedEventArgs e)
    {
        Close();      // App sees to the rest, however the window was closed: it runs on from the tray, or quits
    }
}
