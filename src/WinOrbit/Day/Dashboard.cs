using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Island;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using WinOrbit.Widgets;
using WinOrbit.WindowsIntegration;

namespace WinOrbit.Day;

/// <summary>
/// Your day over the whole screen: the <see cref="Horizon"/>, and in the ground under it the time per kind, water, what is
/// left to do, the week and the song. It shows and changes the same data as the Day tab, and the island stays on top of it.
/// </summary>
public sealed class Dashboard : Window
{
    private static Dashboard? _open;

    public static void Open()
    {
        if (_open is { } v) { v.Activate(); return; }
        MusicMode.Shut();
        Skylight.Skylight.Shut();
        _open = new Dashboard();
        ((Window)_open).Show();
        _open.Activate();
    }

    internal static void Shut() => _open?.Close();

    /// <summary>The keyboard shortcut.</summary>
    public static void Toggle() { if (_open is { IsActive: true } v) v.Close(); else Open(); }

    // ------------------------------------------------------------------ sums

    /// <summary>How much larger or smaller than designed (for 1920 × 1080) everything is on a screen of this size.</summary>
    internal static double Unit(double width, double height) => Math.Clamp(Math.Min(width / 1920, height / 1080), 0.85, 1.7);

    /// <summary>
    /// The size at which all of it fits. <paramref name="tall"/> says how high the page is at a size. A small screen, or a large
    /// one set to 175 %, has less room than <see cref="Unit"/> takes.
    /// </summary>
    internal static double Fitting(double unit, double height, Func<double, double> tall)
    {
        while (unit > Least && tall(unit) > height) unit -= 0.05;
        return Math.Max(Least, unit);
    }

    private const double Least = 0.5;

    /// <summary>How strong the theme's tint has to be over the wallpaper for <paramref name="text"/>, itself a little see-through, to read on its darkest and its lightest part.</summary>
    internal static double Veil(Color tint, Color text, Color darkest, Color lightest)
    {
        double ink = text.A / 255.0;
        text.A = 255;
        bool Reads(Color wall, double a) { var under = ColorMath.Lerp(wall, tint, a); return ColorMath.Contrast(ColorMath.Lerp(under, text, ink), under) >= 4.5; }
        // A light theme needs more, or a dark wallpaper turns it grey.
        for (double a = ColorMath.Luminance(tint) > 0.4 ? 0.76 : 0.55; a < 0.96; a += 0.03) if (Reads(darkest, a) && Reads(lightest, a)) return a;
        return 0.96;
    }

    /// <summary>The wallpaper as soft light, whatever blur the theme has, with its darkest and its lightest part.</summary>
    private static (BitmapSource Picture, Color Darkest, Color Lightest) Soft(BitmapSource backdrop)
    {
        var scale = Math.Min(1, 320.0 / backdrop.PixelWidth);
        var small = new FormatConvertedBitmap(new TransformedBitmap(backdrop, new ScaleTransform(scale, scale)), PixelFormats.Bgr32, null, 0);
        int w = small.PixelWidth, h = small.PixelHeight;
        var px = new byte[w * h * 4];
        small.CopyPixels(px, w * 4, 0);
        WallpaperEngine.BoxBlur(px, w, h, 9);
        Color dark = Colors.White, light = Colors.Black;
        int least = int.MaxValue, most = -1;
        for (int i = 0; i + 3 < px.Length; i += 4 * 7)
        {
            int y = 2126 * px[i + 2] + 7152 * px[i + 1] + 722 * px[i];
            if (y < least) { least = y; dark = Color.FromRgb(px[i + 2], px[i + 1], px[i]); }
            if (y > most) { most = y; light = Color.FromRgb(px[i + 2], px[i + 1], px[i]); }
        }
        var soft = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        soft.Freeze();
        return (soft, dark, light);
    }

    // ------------------------------------------------------------------ parts

    private readonly MonitorInfo _screen;
    private readonly Grid _root = new() { Opacity = 0 }, _page = new(), _below = new();
    private readonly Image _wall = new() { Stretch = System.Windows.Media.Stretch.Fill };
    private readonly Rectangle _veil = new(), _ground = new() { VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.45 };
    private readonly ScaleTransform _unit = new();
    private readonly Horizon _horizon;
    private readonly TextBlock _time = WidgetLook.Big(104), _date = Ui.Text("", "Text.Body", 21, FontWeights.SemiBold), _ahead = Ui.Text("", "Text.Body", 16, null, "T.Text"), _sum = WidgetLook.Data("", 14);
    private readonly WrapPanel _whole = new() { Margin = new Thickness(5, 5, 0, 0), MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Runway _runway;
    private string _wholeWas = "";
    private readonly StackPanel _weather = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Button _undo, _back;
    private readonly Grid _tiles = new() { Margin = new Thickness(-8, 0, 0, 0) };
    private readonly Button _light;
    private string _listed = "-";
    private readonly DayTasks _tasks;
    private readonly TextBlock _left = WidgetLook.Caps("", 11), _weekName = WidgetLook.Caps("", 11);
    private readonly WeekBars _week;
    private readonly DashboardSong _song = new();
    private readonly DayBox _box;
    private readonly DayPulse _pulse;
    private readonly FrameworkElement[] _parts;
    private bool _closing, _arrived;
    private string _laid = "";
    private DateTime _day = DateTime.Today;
    private (string Title, CalendarEvent? Event, DateTime? Time)? _load;

    private Dashboard()
    {
        _pulse = new DayPulse(Dispatcher, Render);
        _screen = MusicMode.IslandScreen();
        Title = Lang.T("Dashboard · WinOrbit");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;      // as Music Mode: layered windows draw reliably on every driver
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        (Left, Top, Width, Height) = (_screen.Bounds.Left / _screen.Scale, _screen.Bounds.Top / _screen.Scale, _screen.Bounds.Width / _screen.Scale, _screen.Bounds.Height / _screen.Scale);
        SetResourceReference(FontFamilyProperty, "F.Family");
        AutomationProperties.SetName(this, Lang.T("Dashboard"));
        RenderOptions.SetBitmapScalingMode(_wall, BitmapScalingMode.Linear);

        _box = new DayBox(15, 46) { Shown = () => _day };
        _horizon = new Horizon { Asked = at => { _horizon!.Marked = at; _box.Ask(at); }, Carried = e => Lift(e.Title, e), Travel = Go };
        _tasks = new DayTasks { Size = 14.5, Usual = 300, Rows = 6, Core = 3, Carried = title => Lift(title, null) };
        _week = new WeekBars { Height = 116, Picked = Go, LayoutTransform = new ScaleTransform(1.35, 1.35) };
        _box.ForChanged += () => _horizon.Marked = _box.For;
        _tiles.SizeChanged += (_, e) => { if (e.WidthChanged) Tile(); };
        _tasks.SizeChanged += (_, e) => { if (e.WidthChanged) _pulse.Queue(); };   // how many of them fit
        _below.SizeChanged += (_, e) => { if (e.HeightChanged) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, Fit); };
        _light = Ui.Button("Light day", () => Hub.Day.SetLight(_day, !Hub.Day.Light(_day)), "Button.Ghost");
        _back = Ui.Button("Today", () => Go(DateTime.Today), "Button.Ghost");
        _back.Padding = new Thickness(10, 3, 10, 4);
        _back.Margin = new Thickness(10, 2, 0, -4);

        _undo = Ui.Button("Undo", () => Hub.Day.Undo(), "Button.Ghost");
        _undo.Padding = new Thickness(10, 3, 10, 4);
        _undo.Margin = new Thickness(8, -4, 0, -4);
        AutomationProperties.SetName(_undo, Lang.T("Undo the last correction of your day"));

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        words.Children.Add(_time);
        _date.Margin = new Thickness(5, 6, 0, 0);
        words.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _date, _back } });
        _ahead.Margin = new Thickness(5, 5, 0, 0);
        words.Children.Add(_ahead);
        words.Children.Add(_whole);
        words.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(5, 5, 0, 0), Children = { _sum, _undo } });
        var close = Ui.IconButton(Glyph.Cancel, "Close the dashboard", Close, 44);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 0, -12, 10);
        _runway = new Runway { Travel = Go, MaxWidth = 960, Margin = new Thickness(90, -8, 70, 0), VerticalAlignment = VerticalAlignment.Top };
        var head = Ui.Grid("auto,*,auto");
        head.Margin = new Thickness(Horizon.Side, 44, Horizon.Side, 0);
        head.Children.Add(words);
        head.Children.Add(_runway.At(0, 1));
        head.Children.Add(new StackPanel { MinWidth = 90, Children = { close, _weather } }.At(0, 2));

        _parts = [Part(TrackersHead(), _tiles), Part(_left, _tasks), Part(_weekName, _week), Part(WidgetLook.Caps("Now playing", 11), _song)];
        _below.Margin = new Thickness(Horizon.Side, 6, Horizon.Side, 0);
        foreach (var part in _parts) _below.Children.Add(part);
        _box.Margin = new Thickness(Horizon.Side, 26, Horizon.Side, 40);
        _box.MaxWidth = 860;

        void Row(UIElement e, GridLength height)
        {
            _page.RowDefinitions.Add(new RowDefinition { Height = height });
            _page.Children.Add(e.At(_page.RowDefinitions.Count - 1, 0));
        }
        // The land may reach up behind the clock.
        Row(head, GridLength.Auto);
        Row(_horizon, new GridLength(1, GridUnitType.Star));
        _page.RowDefinitions[1].MinHeight = 236;   // a hill, its line and a ticket
        Row(_below, GridLength.Auto);
        Row(_box, GridLength.Auto);
        _page.LayoutTransform = _unit;

        _ground.SetResourceReference(Shape.FillProperty, "T.WindowTint");
        foreach (var part in new UIElement[] { _wall, _veil, _ground, _page }) _root.Children.Add(part);
        Content = _root;

        _horizon.MouseWheel += (_, e) => { e.Handled = true; Go(_day.AddDays(e.Delta > 0 ? -1 : 1)); };
        MouseMove += (_, e) => Haul(e.GetPosition(_horizon));
        MouseLeftButtonUp += (_, _) => Put(true);
        LostMouseCapture += (_, _) => Put(false);
        SizeChanged += (_, _) => Arrange();
        _horizon.LayoutUpdated += (_, _) => Earth();
        Activated += (_, _) => Look();
        Deactivated += (_, _) => Look();
        StateChanged += (_, _) => Look();
        Hub.Power.ScreenChanged += OnOutside;
        Hub.Shell.DisplayChanged += OnDisplay;
        Hub.Foreground.ForegroundChanged += Look;
        Hub.Foreground.FullscreenChanged += Look;   // F11 changes no window
        Hub.Wallpaper.BackdropsChanged += Paint;
        Hub.Theme.Applied += Paint;
        Loaded += (_, _) => Arrive();
    }

    private static FrameworkElement Part(FrameworkElement name, FrameworkElement body)
    {
        var part = new DockPanel { LastChildFill = true, MinHeight = 196 };
        name.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(name, Dock.Top);
        part.Children.Add(name);
        if (name is TextBlock) body.VerticalAlignment = VerticalAlignment.Top;
        part.Children.Add(body);
        return part;
    }

    /// <summary>The heading of the trackers, with what changes all of them.</summary>
    private Grid TrackersHead()
    {
        var g = Ui.Grid("*,auto,auto");
        g.Children.Add(WidgetLook.Caps("Trackers", 11));
        _light.Padding = new Thickness(9, 2, 9, 3);
        _light.MinHeight = 0;
        _light.FontSize = 12;
        _light.Margin = new Thickness(0, -6, 0, -6);
        g.Children.Add(_light.At(0, 1));
        var plus = Ui.IconButton(Glyph.Add, "Choose trackers", TrackerDesk.Choose, 26);
        plus.FontSize = 12;
        plus.Margin = new Thickness(4, -7, 0, -7);
        g.Children.Add(plus.At(0, 2));
        return g;
    }

    /// <summary>How many columns and rows <paramref name="n"/> trackers take: one row as long as each has room to stand in, else low ones in rows that are as even as can be.</summary>
    internal static (int Columns, int Rows) Shelves(int n, double width)
    {
        if (n < 2) return (1, 1);
        if (width / n >= 118) return (n, 1);
        var most = Math.Clamp((int)(width / 158), 2, n);
        var rows = (n + most - 1) / most;
        return ((n + rows - 1) / rows, rows);
    }

    /// <summary>Lays the trackers out again when the list or the room for it has changed.</summary>
    private void Tile()
    {
        var kinds = Hub.Day.Shown;
        if (kinds.Count > Trackers.Most) kinds = kinds[..Trackers.Most];
        if (_tiles.ActualWidth <= 0) return;
        var (columns, rows) = Shelves(kinds.Count, _tiles.ActualWidth);
        var now = $"{Trackers.Sign(kinds)}\n{columns}";
        if (now == _listed) return;
        _listed = now;
        foreach (var old in _tiles.Children.OfType<TrackerTile>()) old.Rest();
        var focus = _tiles.Children.OfType<TrackerTile>().FirstOrDefault(t => t.IsKeyboardFocusWithin)?.Kind.Id;
        _tiles.Children.Clear();
        _tiles.ColumnDefinitions.Clear();
        _tiles.RowDefinitions.Clear();
        for (var n = 0; n < columns; n++) _tiles.ColumnDefinitions.Add(new ColumnDefinition());
        for (var n = 0; n < rows; n++) _tiles.RowDefinitions.Add(new RowDefinition { Height = rows > 1 ? new GridLength(1, GridUnitType.Star) : new GridLength(172) });
        _tiles.Height = rows > 1 ? Math.Max(172, rows * 76) : 172;
        if (kinds.Count == 0)
        {
            var none = new StackPanel { Margin = new Thickness(8, 4, 0, 0) };
            none.Children.Add(Ui.Text(Lang.T("Study, the gym, pages, money, your weight: anything you want to see from day to day."), "Text.Body", 14.5, null, "T.Text2"));
            none.Children.Add(Ui.Button("Choose trackers", TrackerDesk.Choose, "Button.Accent").With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 14, 0, 0); }));
            _tiles.Children.Add(none);
            return;
        }
        for (var n = 0; n < kinds.Count; n++)
        {
            var tile = new TrackerTile(kinds[n], rows > 1 ? TileSize.Low : TileSize.Large) { Ask = k => _box.Ask(k, _day), MenuFor = (menu, k) => TrackerDesk.Menu(menu, k, _day, a => _box.Ask(a, _day)), MaxWidth = kinds.Count < 3 ? 240 : double.PositiveInfinity };
            tile.Show(_day);
            _tiles.Children.Add(tile.At(n / columns, n % columns));
            if (tile.Kind.Id == focus) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => tile.Focus());
        }
    }

    // ------------------------------------------------------------------ the window

    private void Fill()
    {
        if (_closing) return;
        var b = _screen.Bounds;
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, b.Left, b.Top, b.Width, b.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    /// <summary>Windows proposes another size for another scaling; this one stays as large as the screen.</summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Fill);
    }

    private void Arrive()
    {
        Fill();
        Paint();
        Arrange();
        Look();
        Motion.To(_root, OpacityProperty, 1, 320);
        // Once the tickets have their places.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => { if (!_closing) _horizon.Arrive(); });
    }

    private void Arrange()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        _unit.ScaleX = _unit.ScaleY = Unit(ActualWidth, ActualHeight);
        Columns();
        Fit();
    }

    /// <summary>Makes everything smaller until it fits. It never grows here, so it cannot go back and forth.</summary>
    private void Fit()
    {
        if (_closing || ActualWidth <= 0) return;
        var was = _unit.ScaleX;
        var unit = Fitting(was, ActualHeight, u =>
        {
            _unit.ScaleX = _unit.ScaleY = u;
            Columns();
            _page.Measure(new Size(ActualWidth, double.PositiveInfinity));
            return _page.DesiredSize.Height;
        });
        _unit.ScaleX = _unit.ScaleY = unit;
        _page.InvalidateMeasure();
    }

    /// <summary>The screen this covers, while it does. The widgets under it rest.</summary>
    internal static string? CoveredDevice { get; private set; }
    internal static event Action? CoveredChanged;

    private static void Cover(string? device)
    {
        if (CoveredDevice == device) return;
        CoveredDevice = device;
        CoveredChanged?.Invoke();
    }

    /// <summary>Side by side, or two and two where the screen is narrow. Without a song the others share its place.</summary>
    private void Columns()
    {
        bool narrow = ActualWidth / _unit.ScaleX < 1300, song = _song.HasSong;
        int many = Hub.Day.Shown.Count;
        double first = many < 5 ? 5 : many < 7 ? 6.2 : 7.4;
        var how = $"{narrow}{song}{first}";
        if (how == _laid) return;
        _laid = how;
        _parts[3].Visibility = song ? Visibility.Visible : Visibility.Collapsed;
        _below.ColumnDefinitions.Clear();
        _below.RowDefinitions.Clear();
        double[] wide = narrow ? [1, 1] : song ? [first, 3.2, 2.6, 3.2] : [first, 3.6, 3];
        foreach (var w in wide)
        {
            if (_below.ColumnDefinitions.Count > 0) _below.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            _below.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        }
        if (narrow) foreach (var h in new[] { GridLength.Auto, new GridLength(24), GridLength.Auto }) _below.RowDefinitions.Add(new RowDefinition { Height = h });
        for (int i = 0; i < _parts.Length; i++) _parts[i].At(narrow ? i / 2 * 2 : 0, narrow ? i % 2 * 2 : i * 2);
    }

    /// <summary>The ground begins where the day's line runs.</summary>
    private void Earth()
    {
        if (_closing || !_horizon.IsVisible || _horizon.ActualHeight <= 0) return;
        var tall = Math.Max(0, ActualHeight - _horizon.TranslatePoint(new Point(0, _horizon.Ground), _root).Y);
        if (Math.Abs(tall - (double.IsNaN(_ground.Height) ? -1 : _ground.Height)) > 0.5) _ground.Height = tall;
    }

    private void Paint()
    {
        if (_closing) return;
        var tint = (TryFindResource("T.WindowTint") as SolidColorBrush)?.Color ?? Colors.Black;
        var text = (TryFindResource("T.Text2") as SolidColorBrush)?.Color ?? Colors.White;
        tint.A = 255;
        _veil.Fill = new SolidColorBrush(tint);
        _veil.Opacity = 1;
        if (Hub.Wallpaper.Backdrop(_screen.Device) is not { } backdrop) return;
        (_wall.Source, var dark, var light) = Soft(backdrop);
        _veil.Opacity = Veil(tint, text, dark, light);
    }

    /// <summary>Whether anyone can see this. Behind a full-screen app, or with the screen off, nothing is worked out.</summary>
    private void Look()
    {
        if (_closing) return;
        var front = IsActive || Hub.Foreground.ForegroundDevice != _screen.Device;
        var seen = IsVisible && WindowState != WindowState.Minimized && Hub.Power.IsScreenShowing && (front || !Hub.Foreground.IsFullscreen);
        Cover(IsVisible && WindowState != WindowState.Minimized ? _screen.Device : null);
        if (seen == _pulse.Started) return;
        if (!seen) { Rest(); return; }
        if (!_arrived) { _arrived = true; _box.Reset(); }
        _song.Start(() => { if (!_closing) Columns(); });
        _pulse.Start();
    }

    private void Rest()
    {
        _pulse.Stop();
        _song.Stop();
        _horizon.Rest();
        foreach (var tile in _tiles.Children.OfType<TrackerTile>()) tile.Rest();
    }

    // ------------------------------------------------------------------ other days, and giving things a time

    internal const int Back = 60, Forth = RunwayMath.Far;

    /// <summary>Shows another day: the land slides in from its side.</summary>
    private void Go(DateTime day)
    {
        var today = DateTime.Today;
        day = day.Date < today.AddDays(-Back) ? today.AddDays(-Back) : day.Date > today.AddDays(Forth) ? today.AddDays(Forth) : day.Date;
        if (day == _day || _load is not null) return;
        int side = day > _day ? 1 : -1;
        _day = day;
        _box.Ask(null);
        Render();
        if (Motion.Intensity <= 0.01) return;
        if (_horizon.RenderTransform is not TranslateTransform slide || slide.IsFrozen) _horizon.RenderTransform = slide = new TranslateTransform();
        slide.X = 70 * side;
        _horizon.Opacity = 0.25;
        Springs.To(slide, TranslateTransform.XProperty, 0, 0.42, Springs.Smooth);
        Springs.To(_horizon, OpacityProperty, 1, 0.3, Springs.Smooth);
    }

    /// <summary>Takes a task or a ticket in hand.</summary>
    private void Lift(string title, CalendarEvent? from)
    {
        _box.Ask(null);
        if (!CaptureMouse()) return;
        _load = (title, from, null);
        Panel.SetZIndex(_horizon, 1);
        Haul(Mouse.GetPosition(_horizon));
    }

    private void Haul(Point at)
    {
        if (_load is { } load) _load = load with { Time = _horizon.Carry(load.Title, load.Event, at) };
    }

    /// <summary>Lets go: over the day it gets that time, anywhere else nothing happens.</summary>
    private void Put(bool here)
    {
        if (_load is not { } load) return;
        _load = null;
        ReleaseMouseCapture();
        Panel.SetZIndex(_horizon, 0);
        bool kept = here && load.Time is not null;
        if (kept) _box.Say(DayBoard.Plan(load.Title, load.Time!.Value, load.Event, dropped: load.Event is null));
        _horizon.PutDown(kept ? load.Event ?? Hub.Store.Data.Events.FirstOrDefault(e => e.Start == load.Time && e.Title == load.Title.Trim()) : null);
    }

    private void OnOutside() => Dispatcher.BeginInvoke(Look);

    /// <summary>A screen came, went or changed: too much moved, so it goes.</summary>
    private void OnDisplay() => Dispatcher.BeginInvoke(() => { if (!_closing && Monitors.Find(_screen.Device) is var now && (now.Device != _screen.Device || !now.Bounds.Equals(_screen.Bounds))) Close(); });

    protected override void OnClosing(CancelEventArgs e) { base.OnClosing(e); _closing = !e.Cancel; }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Rest();
        Hub.Power.ScreenChanged -= OnOutside;
        Hub.Shell.DisplayChanged -= OnDisplay;
        Hub.Foreground.ForegroundChanged -= Look;
        Hub.Foreground.FullscreenChanged -= Look;
        Hub.Wallpaper.BackdropsChanged -= Paint;
        Hub.Theme.Applied -= Paint;
        if (ReferenceEquals(_open, this)) { _open = null; Cover(null); }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;
        var empty = _box.Box.Text.Length == 0;
        switch (e.Key)
        {
            case Key.Escape when _load is not null: Put(false); break;
            case Key.Escape when !empty: _box.Box.Clear(); break;
            case Key.Escape when _box.Asks: _box.Ask(null); break;
            case Key.Escape when _day != DateTime.Today: Go(DateTime.Today); break;
            case Key.Escape: Close(); break;
            case Key.PageUp: Go(_day.AddDays(-1)); break;
            case Key.PageDown: Go(_day.AddDays(1)); break;
            case Key.Home when empty: Go(DateTime.Today); break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>Whatever you type goes into the box, wherever the focus is.</summary>
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (e.Handled || _box.Box.IsKeyboardFocused || e.Text.Length == 0 || char.IsControl(e.Text[0]) || char.IsWhiteSpace(e.Text[0])) return;
        e.Handled = true;
        _box.Box.Focus();
        _box.Box.AppendText(e.Text);
        _box.Box.CaretIndex = _box.Box.Text.Length;
    }

    // ------------------------------------------------------------------ showing

    private DateTime _was = DateTime.Today;

    private void Render()
    {
        var now = DateTime.Now;
        // Left open past midnight on today, it goes on to the new day.
        if (_day == _was && now.Date != _was) _day = now.Date;
        _was = now.Date;
        bool today = _day == now.Date;
        var pieces = Hub.Day.Pieces(_day);
        _time.Text = Fmt.Time(now, Hub.Settings.General.Use24Hour);
        var date = Lang.Capital(Fmt.On(_day, "dddd d MMMM"));
        _date.Text = _day == now.Date.AddDays(1) ? Lang.F($"Tomorrow · {date}") : _day == now.Date.AddDays(-1) ? Lang.F($"Yesterday · {date}") : date;
        _back.Visibility = today ? Visibility.Collapsed : Visibility.Visible;
        _ahead.Text = DayNow.Ahead(Hub.Store.Data.Events, now);
        _ahead.Visibility = today ? Visibility.Visible : Visibility.Collapsed;
        _sum.Text = DayNow.Sum(DayMath.Time(pieces), today ? Hub.Day.Streak() : 0, false);
        _undo.Visibility = Hub.Day.CanUndo ? Visibility.Visible : Visibility.Collapsed;
        Whole(now);
        _runway.Show(Hub.Store.Data.Events, now);
        _horizon.Show(now, _day);
        Columns();
        Tile();
        foreach (var tile in _tiles.Children.OfType<TrackerTile>()) tile.Show(_day);
        var light = Hub.Day.Light(_day);
        // Only a goal for the day can be made lighter.
        _light.Visibility = light || Hub.Day.Shown.Any(k => Trackers.Goal(k, true) != Trackers.Goal(k, false)) && _day >= now.Date.AddDays(-1) ? Visibility.Visible : Visibility.Collapsed;
        _light.Content = light ? "✓ " + Lang.T("Light day") : Lang.T("Light day");
        _light.SetResourceReference(ForegroundProperty, light ? "T.Accent" : "T.Text2");
        _light.ToolTip = light ? Lang.T("Half of each goal is enough on this day. Press to go back to the whole goals") : Lang.T("Not your day? Half of each goal will do, and your streaks go on");
        AutomationProperties.SetName(_light, light ? Lang.T("Light day, on. Half of each goal is enough") : Lang.T("Light day, off"));
        var open = _tasks.Show();
        WidgetLook.SetCaps(_left, open == 0 ? "To do" : Lang.F($"To do · {open} left"));
        _week.Show(now.Date, Hub.Day.Pieces);
        _week.Chosen = _day;
        WidgetLook.SetCaps(_weekName, _week.Total < TimeSpan.FromMinutes(1) ? "Last seven days" : Lang.F($"Last seven days · {DayMath.Long(_week.Total)}"));
        ShowWeather();
    }

    /// <summary>What lasts the whole day has no hour to hang from, so it stands under the date.</summary>
    private void Whole(DateTime now)
    {
        var events = Hub.Store.Data.Events.Where(e => e.Date.Date == _day && e.Time is null && !string.IsNullOrWhiteSpace(e.Title)).ToList();
        var what = $"{_day:d}\n" + string.Join('\n', events.Select(e => $"{e.Id} {e.Title}"));
        if (what == _wholeWas) return;
        _wholeWas = what;
        _whole.Children.Clear();
        foreach (var e in events.Take(4))
        {
            var dot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(Shape.FillProperty, "T.Own.calendar");
            var name = Ui.Text(e.Title.Trim(), "Text.Body", 15, FontWeights.SemiBold);
            (name.TextWrapping, name.TextTrimming, name.MaxWidth) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, 380);
            var row = new Press { Margin = new Thickness(0, 0, 16, 2), CornerRadius = new CornerRadius(6), ToolTip = Lang.F($"{e.Title.Trim()}, all day"), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, name } }, ContextMenu = Horizon.Menu(e) };
            AutomationProperties.SetName(row, Lang.F($"{e.Title.Trim()}, all day"));
            row.Pressed += () => { row.ContextMenu.PlacementTarget = row; row.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; row.ContextMenu.IsOpen = true; };
            _whole.Children.Add(row);
        }
        if (events.Count > 4) _whole.Children.Add(Ui.Text(Lang.F($"and {events.Count - 4} more"), "Text.Caption", 13, null, "T.Text2"));
        _whole.Visibility = events.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ShowWeather()
    {
        if (!Hub.Weather.Enabled) { _weather.Children.Clear(); return; }
        WeatherReport? r;
        try { r = await Hub.Weather.GetAsync(); }
        catch (Exception ex) { Log.Warn($"Dashboard weather: {ex.Message}"); r = Hub.Weather.Last; }
        if (r is null || _closing) return;
        var (text, icon) = WeatherService.Describe(r.Code, r.IsDay);
        _weather.Children.Clear();
        var top = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        top.Children.Add(Ui.LineIcon(icon, 30, "T.Text", 1.5).With(i => i.Margin = new Thickness(0, 0, 12, 0)));
        top.Children.Add(WidgetLook.Big(38).With(t => t.Text = $"{r.Temperature:0}°"));
        _weather.Children.Add(top);
        _weather.Children.Add(Ui.Text(text, "Text.Caption", 14, null, "T.Text2").With(t => t.HorizontalAlignment = HorizontalAlignment.Right));
        // Whose data this is: its licence (CC BY 4.0) asks for it next to the weather.
        _weather.Children.Add(Ui.Text(Lang.T("Open-Meteo.com"), "Text.Caption", 11, null, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Right; t.Margin = new Thickness(0, 2, 0, 0); }));
    }
}

/// <summary>The song that plays: its cover, its name and three buttons.</summary>
internal sealed class DashboardSong : Grid
{
    private readonly Border _cover = new() { Width = 92, Height = 92, CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _title = Ui.Text("", "Text.Body", 15, FontWeights.SemiBold), _artist = Ui.Text("", "Text.Caption", 13, null, "T.Text2");
    private readonly Button _play;
    private Action? _came;

    internal bool HasSong { get; private set; }

    internal DashboardSong()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition());
        _cover.SetResourceReference(Border.BackgroundProperty, "T.Input");
        foreach (var t in new[] { _title, _artist }) { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }
        _play = Ui.IconButton(Glyph.Play, "Play or pause", () => Hub.Media.PlayPause(), 38);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-9, 6, 0, 0) };
        buttons.Children.Add(Ui.IconButton(Glyph.Previous, "Previous", () => Hub.Media.Previous(), 38));
        buttons.Children.Add(_play);
        buttons.Children.Add(Ui.IconButton(Glyph.Next, "Next", () => Hub.Media.Next(), 38));
        Children.Add(_cover);
        Children.Add(new StackPanel { Margin = new Thickness(16, 2, 0, 0), Children = { _title, _artist, buttons } }.At(0, 1));
    }

    internal void Start(Action came)
    {
        if (_came is not null) return;
        _came = came;
        Hub.Media.Changed += Show;
        Show();
    }

    internal void Stop()
    {
        if (_came is null) return;
        _came = null;
        Hub.Media.Changed -= Show;
    }

    private void Show()
    {
        var m = Hub.Media;
        HasSong = m.HasTrack;
        _title.Text = m.DisplayTitle;
        _title.ToolTip = m.DisplayTitle;
        _artist.Text = m.Artist;
        _artist.Visibility = m.Artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _play.Content = m.IsPlaying ? Glyph.Pause : Glyph.Play;
        _cover.Child = m.Art is null ? Ui.Icon(Glyph.Music, 26, "T.Text2").With(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; }) : null;
        if (m.Art is { } art) _cover.Background = new ImageBrush(art) { Stretch = System.Windows.Media.Stretch.UniformToFill };
        else _cover.SetResourceReference(Border.BackgroundProperty, "T.Input");
        _came?.Invoke();
    }
}
