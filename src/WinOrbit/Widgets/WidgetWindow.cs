using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>
/// One widget = one small layered window parked at the bottom of the z-order (on the desktop).
/// It never activates on click, never appears in Alt-Tab, and only repaints when its content changes.
/// </summary>
public sealed class WidgetWindow : Window
{
    public const double Pad = 26;     // transparent margin that gives the shadow room
    public WidgetInstance Instance { get; }
    public WidgetKind Kind { get; }
    public IntPtr Handle { get; private set; }
    public bool Raised { get; set; }
    /// <summary>Hidden while something fills the screen it is on.</summary>
    internal bool Aside { get; set; }

    /// <summary>What the pointer grabs: holds the glass card, or (Bare style) the content straight on the wallpaper.</summary>
    private readonly Grid _frame = new() { RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform _scale = new();
    private readonly RotateTransform _tilt = new();
    /// <summary>The widget's content and its resize grip.</summary>
    private readonly Grid _body = new();
    private GlassSurface? _glass;
    private readonly Thumb _grip = new() { Width = 18, Height = 18, Cursor = Cursors.SizeNWSE, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0 };
    private WidgetView _view;
    internal void RefreshTasks()
    {
        if (_view is TasksWidget tasks) tasks.Render();
    }

    /// <summary>"Bare" widgets have no card: their text sits on the wallpaper with a soft shadow, like a clock painted on it.</summary>
    internal static bool IsBare(WidgetInstance i) => i.Opt("style") == "bare";

    // Fully transparent pixels of a layered window let clicks fall through to the desktop. Alpha 1 is invisible but
    // keeps the whole Bare widget draggable, not just its letters.
    private static readonly Brush HitBrush = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)).Frozen();
    private bool _pressed, _dragging, _interactive, _closing, _clicking, _menuOpen;

    /// <summary>The pointer is on it, or its menu is open, while widgets can be moved.</summary>
    internal bool Held => !L.Locked && (_menuOpen || _frame.IsMouseOver);
    /// <summary>A Bare widget with nothing on it can let clicks through to what is behind it.</summary>
    internal bool LetsThrough { set { if (IsBare(Instance)) _frame.Background = value ? null : HitBrush; } }
    internal void Introduce() => _view.Added();
    private Native.POINT _pressCursor;
    private double _pressX, _pressY;
    // The card leans with the pointer's speed, so it stands straight again as soon as the pointer pauses.
    private double _dragSpeed;
    private int _lastX;
    private long _lastMove;
    private readonly DispatcherTimer _pause = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private static LayoutSettings L => Hub.Settings.Layout;

    public WidgetWindow(WidgetInstance instance, WidgetKind kind)
    {
        Instance = instance;
        Kind = kind;
        Title = Lang.F($"WinOrbit · {kind.Name}");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "F.Family");
        SetResourceReference(ForegroundProperty, "T.Text");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        _view = kind.Create(instance);
        _view.Host = this;
        var root = new Grid { Margin = new Thickness(Pad) };
        _body.Children.Add(_view);
        _body.Children.Add(_grip);
        _grip.Template = GripTemplate();
        _frame.RenderTransform = new TransformGroup { Children = { _scale, _tilt } };
        root.Children.Add(_frame);
        Content = root;
        ApplyStyle();
        ApplySize();

        SourceInitialized += (_, _) =>
        {
            Handle = new WindowInteropHelper(this).Handle;
            WindowFx.MakeOverlay(this);
            HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
        };
        Loaded += (_, _) =>
        {
            Place();
            ApplyAppearance();
            _view.Start();
            if (Hub.Ready) Hub.Wallpaper.BackdropsChanged += UpdateBareInk;
            if (!Motion.Still)
            {
                _frame.Opacity = 0;
                Springs.To(_frame, OpacityProperty, Math.Clamp(Instance.Opacity, 0.2, 1), 0.3, Springs.Smooth);
                _scale.ScaleX = _scale.ScaleY = 0.956;
                SetLift(false);
            }
        };
        _pause.Tick += (_, _) => { _pause.Stop(); _dragSpeed = 0; Tilt(0); };
        Closed += (_, _) => { _closing = true; _pause.Stop(); _view.Stop(); if (Hub.Ready) Hub.Wallpaper.BackdropsChanged -= UpdateBareInk; };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        Deactivated += (_, _) => SetInteractive(false);

        _frame.MouseLeftButtonDown += OnDown;
        _frame.MouseMove += OnMove;
        _frame.MouseLeftButtonUp += OnUp;
        _frame.LostMouseCapture += (_, _) => { if (_pressed) FinishDrag(); };
        _frame.MouseRightButtonUp += (_, e) =>
        {
            // A piece with a menu of its own (an app in the launcher, a task) opens that one.
            for (var at = e.OriginalSource as DependencyObject; at is not null && at != _frame; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
                if (at is FrameworkElement { ContextMenu: not null }) return;
            ShowMenu();
            e.Handled = true;
        };
        _frame.MouseEnter += (_, _) => { if (!L.Locked) Motion.To(_grip, OpacityProperty, 0.55, 160); _view.HeldChanged(); };
        _frame.MouseLeave += (_, _) => { Motion.To(_grip, OpacityProperty, 0, 220); _view.HeldChanged(); };
        _grip.DragDelta += OnResize;
        _grip.DragCompleted += (_, _) => { Hub.Store.Save(); Hub.Widgets.NotifyChanged(); };
        // Text input needs focus: grant it only when the user clicks into a text box.
        AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler((_, e) => { if (FindAncestor<TextBox>(e.OriginalSource as DependencyObject) is not null) SetInteractive(true); }), true);
        AllowDrop = true;
    }

    private static ControlTemplate GripTemplate()
    {
        var f = new FrameworkElementFactory(typeof(Grid));
        f.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetValue(TextBlock.TextProperty, "");
        text.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"));
        text.SetValue(TextBlock.FontSizeProperty, 10.0);
        text.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        text.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Right);
        text.SetValue(VerticalAlignmentProperty, VerticalAlignment.Bottom);
        text.SetValue(MarginProperty, new Thickness(0, 0, 5, 5));
        f.AppendChild(text);
        return new ControlTemplate(typeof(Thumb)) { VisualTree = f };
    }

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null)
        {
            if (d is T t) return t;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    /// <summary>Recreate the content (after a variant or option change).</summary>
    public void Rebuild()
    {
        _view.Stop();
        _body.Children.Remove(_view);
        _view = Kind.Create(Instance);
        _view.Host = this;
        _body.Children.Insert(0, _view);
        ApplyStyle();
        if (IsLoaded) _view.Start();
    }

    /// <summary>Glass card or Bare (straight on the wallpaper), from the widget's "style" option.</summary>
    private void ApplyStyle()
    {
        var bare = IsBare(Instance);
        if (bare)
        {
            if (_glass is not null) { _glass.Content = null; _frame.Children.Remove(_glass); _glass = null; }
            if (!_frame.Children.Contains(_body)) _frame.Children.Add(_body);
            _frame.Background = HitBrush;
            _body.SetResourceReference(EffectProperty, "W.BareShadow");
            UpdateBareInk();
        }
        else
        {
            _frame.Background = null;
            _body.ClearValue(EffectProperty);
            if (_glass is null)
            {
                _frame.Children.Remove(_body);
                _glass = new GlassSurface { SampleWallpaper = true, Content = _body };
                _frame.Children.Add(_glass);
            }
            ApplyMaterial();
        }
    }

    /// <summary>The card's material from Widgets › Material; Black always takes light text.</summary>
    private void ApplyMaterial()
    {
        if (_glass is null) return;
        var m = GlassSurface.Material(L.WidgetMaterial);
        _glass.UseMaterial(m);
        SetInk(m == "Black" ? true : null);
    }

    // ---- Bare ink: a bare widget sits on the wallpaper, so its text takes its colour from the wallpaper under it, not
    // from the theme. A light theme over a dark wallpaper would otherwise put dark text on a dark picture.
    private bool? _ink;   // true = light text, false = dark text, null = the theme's own colours

    /// <summary>Light or dark text for the wallpaper under a bare widget: light when the area's average relative
    /// luminance is below 0.18, where white and black text have the same contrast (WCAG).</summary>
    internal static bool LightInk(double luminance) => luminance < 0.18;

    /// <summary>The average relative luminance of BGRA pixels (sRGB, alpha ignored).</summary>
    internal static double AverageLuminance(byte[] bgra)
    {
        var n = bgra.Length / 4;
        if (n == 0) return 0.5;
        double sum = 0;
        for (var k = 0; k < n; k++) sum += Wallpaper.ColorMath.Luminance(Color.FromRgb(bgra[k * 4 + 2], bgra[k * 4 + 1], bgra[k * 4]));
        return sum / n;
    }

    private void UpdateBareInk()
    {
        if (!IsBare(Instance) || !Hub.Ready) return;
        SetInk(WallpaperLuminanceUnder() is { } lum ? LightInk(lum) : null);
    }

    /// <summary>The blurred wallpaper under the widget, averaged; null when there is no picture of that screen yet.</summary>
    private double? WallpaperLuminanceUnder()
    {
        try
        {
            var mon = Monitors.Find(Instance.Monitor);
            if (Hub.Wallpaper.Backdrop(mon.Device) is not System.Windows.Media.Imaging.BitmapSource img || img.PixelWidth < 1 || mon.Bounds.Width < 1 || mon.Bounds.Height < 1) return null;
            double fx = (double)img.PixelWidth / mon.Bounds.Width, fy = (double)img.PixelHeight / mon.Bounds.Height;
            var x = (int)Math.Clamp(Instance.X * fx, 0, img.PixelWidth - 1);
            var y = (int)Math.Clamp(Instance.Y * fy, 0, img.PixelHeight - 1);
            var w = (int)Math.Clamp(Instance.Width * mon.Scale * fx, 1, img.PixelWidth - x);
            var h = (int)Math.Clamp(Instance.Height * mon.Scale * fy, 1, img.PixelHeight - y);
            System.Windows.Media.Imaging.BitmapSource src = img.Format == PixelFormats.Bgra32 || img.Format == PixelFormats.Pbgra32 || img.Format == PixelFormats.Bgr32
                ? img : new System.Windows.Media.Imaging.FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[w * h * 4];
            src.CopyPixels(new Int32Rect(x, y, w, h), pixels, w * 4, 0);
            return AverageLuminance(pixels);
        }
        catch { return null; }
    }

    private void SetInk(bool? light)
    {
        if (_ink == light) return;
        _ink = light;
        var r = _body.Resources;
        foreach (var key in new[] { "T.Text", "T.Text2", "T.Text3", "T.Track", "W.BareShadow" }) r.Remove(key);
        if (light is { } l) PutInk(r, l);
    }

    /// <summary>Text colours for content straight on the wallpaper: light ink on a dark picture, dark ink on a light one.</summary>
    internal static void PutInk(ResourceDictionary r, bool l)
    {
        var ink = l ? Color.FromRgb(0xF6, 0xF7, 0xFA) : Color.FromRgb(0x14, 0x17, 0x1E);
        SolidColorBrush B(Color c, double a) => c.Solid(a);
        r["T.Text"] = B(ink, 1);
        r["T.Text2"] = B(ink, 0.72);
        r["T.Text3"] = B(ink, 0.5);
        r["T.Track"] = l ? B(Colors.White, 0.16) : B(Colors.Black, 0.13);
        r["W.BareShadow"] = ThemeEngine.BareShadow(dark: l);   // a dark shadow under light text, a light one under dark text
    }

    public void SetRunning(bool run) { if (run) _view.Start(); else _view.Stop(); }

    public void ApplySize()
    {
        Width = Math.Max(Kind.MinWidth, Instance.Width) + Pad * 2;
        Height = Math.Max(Kind.MinHeight, Instance.Height) + Pad * 2;
    }

    /// <summary>Switch to one of the standard sizes, keeping the top-left corner where it is.</summary>
    internal void Resize(string sizeId)
    {
        var size = WidgetSizes.Of(sizeId);
        Instance.Width = size.Width;
        Instance.Height = size.Height;
        ApplySize();
        Rebuild();   // some widgets lay out differently at another size (the forecast row, the Small recycle bin)
        Place();
        Hub.Store.Save();
        Hub.Widgets.NotifyChanged();
    }

    public void ApplyAppearance()
    {
        Springs.Stop(_frame, OpacityProperty);
        _frame.Opacity = Math.Clamp(Instance.Opacity, 0.2, 1);
        ApplyMaterial();
        if (Topmost != Instance.Pinned) Topmost = Instance.Pinned;
        if (!Instance.Pinned && Handle != IntPtr.Zero && !Raised) Native.SetWindowPos(Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    /// <summary>Move the window so the glass sits at the instance's stored position on its display.</summary>
    public void Place()
    {
        if (Handle == IntPtr.Zero) return;
        var mon = Monitors.Find(Instance.Monitor);
        var pad = (int)Math.Round(Pad * mon.Scale);
        var (shownX, shownY) = Within(Instance.X, Instance.Y, Instance.Width, mon);
        int x = mon.Bounds.Left + (int)shownX - pad, y = mon.Bounds.Top + (int)shownY - pad;
        Native.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        _glass?.UpdateBackdrop();
        UpdateBareInk();
    }

    /// <summary>Where a widget stands on a screen: its place may be from a larger one that is unplugged now.</summary>
    internal static (double X, double Y) Within(double x, double y, double width, MonitorInfo mon) =>
        (Math.Clamp(x, -width * mon.Scale + 60, Math.Max(0, mon.Bounds.Width - 60 * mon.Scale)),
         Math.Clamp(y, 0, Math.Max(0, mon.Bounds.Height - 40 * mon.Scale)));

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_MOUSEACTIVATE && !_interactive) { handled = true; return new IntPtr(Native.MA_NOACTIVATE); }
        if (msg == Native.WM_WINDOWPOSCHANGING && !Instance.Pinned && !Raised && !_closing)
        {
            // Desktop widgets stay beneath every application window, whatever tries to raise them.
            var pos = Marshal.PtrToStructure<Native.WINDOWPOS>(lParam);
            if ((pos.flags & Native.SWP_NOZORDER) == 0 && pos.hwndInsertAfter != Native.HWND_BOTTOM)
            {
                pos.hwndInsertAfter = Native.HWND_BOTTOM;
                Marshal.StructureToPtr(pos, lParam, false);
            }
        }
        return IntPtr.Zero;
    }

    private void SetInteractive(bool on)
    {
        if (_interactive == on || Handle == IntPtr.Zero) return;
        _interactive = on;
        if (on) { Native.RemoveExStyle(Handle, Native.WS_EX_NOACTIVATE); Activate(); }
        else { Native.AddExStyle(Handle, Native.WS_EX_NOACTIVATE); Keyboard.ClearFocus(); }
    }

    // ----- drag with snapping -----
    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _clicking = false;
        if (FindAncestor<ButtonBase>(e.OriginalSource as DependencyObject) is not null || FindAncestor<TextBox>(e.OriginalSource as DependencyObject) is not null ||
            FindAncestor<Slider>(e.OriginalSource as DependencyObject) is not null || FindAncestor<Thumb>(e.OriginalSource as DependencyObject) is not null) return;
        _clicking = Native.GetCursorPos(out _pressCursor);
        if (L.Locked) return;
        _pressed = true; _dragging = false;
        (_pressX, _pressY) = Within(Instance.X, Instance.Y, Instance.Width, Monitors.Find(Instance.Monitor));
        _pressed = _frame.CaptureMouse();
        if (_pressed) _glass?.Press(true);
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_pressed) return;
        Native.GetCursorPos(out var p);
        int dx = p.X - _pressCursor.X, dy = p.Y - _pressCursor.Y;
        if (!_dragging && Math.Abs(dx) + Math.Abs(dy) < 5) return;
        if (!_dragging)
        {
            _dragging = true;
            _dragSpeed = 0;
            _lastX = p.X;
            _lastMove = Stopwatch.GetTimestamp();
            _carried = default;
            SetLift(true);
            (_carry ??= new FrameLoop(_ => Carry())).Run(true);
        }
    }

    private FrameLoop? _carry;
    private Native.POINT _carried;

    /// <summary>
    /// Takes the card to the pointer, once for every frame the screen shows: moving a window holds the program up for as
    /// long as a frame, so moving it on each of a mouse's hundreds of reports a second leaves the card behind the hand.
    /// </summary>
    private void Carry()
    {
        if (!_dragging || _closing) { _carry?.Run(false); return; }
        if (!Native.GetCursorPos(out var p) || (p.X == _carried.X && p.Y == _carried.Y)) return;
        _carried = p;
        int dx = p.X - _pressCursor.X, dy = p.Y - _pressCursor.Y;
        _dragSpeed = DragSpeed(_dragSpeed, p.X - _lastX, Stopwatch.GetElapsedTime(_lastMove).TotalSeconds);
        _lastX = p.X;
        _lastMove = Stopwatch.GetTimestamp();
        Tilt(DragTilt(_dragSpeed));
        _pause.Stop();
        _pause.Start();

        // Follow the cursor onto another display if it crosses over.
        var current = Monitors.Find(Instance.Monitor);
        var target = Monitors.FromPoint(p.X, p.Y);
        double absX = current.Bounds.Left + _pressX + dx, absY = current.Bounds.Top + _pressY + dy;
        if (target.Device != current.Device)
        {
            _pressX = absX - target.Bounds.Left - dx; _pressY = absY - target.Bounds.Top - dy;
            current = target;
        }
        Instance.Monitor = current.Device;   // also when its own screen is away: it belongs here from now on
        double x = absX - current.Bounds.Left, y = absY - current.Bounds.Top;
        (Instance.X, Instance.Y) = WidgetManager.Snap(x, y, Instance, current, Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
        Place();
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        var click = _clicking && !_dragging && Native.GetCursorPos(out var p) && Math.Abs(p.X - _pressCursor.X) + Math.Abs(p.Y - _pressCursor.Y) < 5;
        _clicking = false;
        if (_pressed)
        {
            if (_dragging) Carry();   // the release point: the last frame may have been before it
            FinishDrag();
        }
        if (click) _view.Click();
    }

    /// <summary>The pointer's sideways speed in pixels a second, smoothed over the last few moves. A gap means it had paused.</summary>
    internal static double DragSpeed(double previous, double moved, double seconds)
    {
        if (seconds > 0.08) previous = 0;
        return previous + (moved / Math.Max(seconds, 0.008) - previous) * 0.35;
    }

    /// <summary>How far a dragged card leans, in degrees: into the movement, never past 1.1.</summary>
    internal static double DragTilt(double speed) => !Motion.Still ? Physics.RubberBand(speed / 400, 1.1) : 0;

    /// <summary>A lifted card is slightly larger; with Reduced Motion it keeps its size.</summary>
    internal static double LiftScale(bool dragging) => dragging && !Motion.Still ? 1.016 : 1;

    private void Tilt(double angle) => SurfaceTokens.Follow.Move(_tilt, RotateTransform.AngleProperty, angle);

    private void SetLift(bool dragging)
    {
        var size = LiftScale(dragging);
        SurfaceTokens.Lift.Move(_scale, ScaleTransform.ScaleYProperty, size);
        if (dragging) { SurfaceTokens.Lift.Move(_scale, ScaleTransform.ScaleXProperty, size); return; }
        // The glass samples what is under the card as drawn, so it looks again once the card is level and full size.
        Springs.To(_scale, ScaleTransform.ScaleXProperty, 1, SurfaceTokens.Lift.Period, SurfaceTokens.Lift.Damping, Settled);
        Springs.To(_tilt, RotateTransform.AngleProperty, 0, SurfaceTokens.Release.Period, SurfaceTokens.Release.Damping, Settled);
    }

    private void Settled() { if (!_closing) _glass?.UpdateBackdrop(); }

    private void FinishDrag()
    {
        _pressed = false;
        _carry?.Run(false);
        _pause.Stop();
        if (_frame.IsMouseCaptured) _frame.ReleaseMouseCapture();
        _glass?.Press(false);
        SetLift(false);
        if (_dragging) { _dragging = false; Hub.Store.Save(); Hub.Widgets.NotifyChanged(); }
    }

    private void OnResize(object sender, DragDeltaEventArgs e)
    {
        if (L.Locked) return;
        var grid = L.SnapToGrid && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) ? Math.Max(4, L.GridSize) : 1;
        var w = Math.Clamp(Instance.Width + e.HorizontalChange, Kind.MinWidth, 1000);
        var h = Math.Clamp(Instance.Height + e.VerticalChange, Kind.MinHeight, 900);
        Instance.Width = Math.Round(w / grid) * grid;
        Instance.Height = Math.Round(h / grid) * grid;
        ApplySize();
    }

    private void ShowMenu()
    {
        var menu = new ContextMenu();
        _view.BuildMenu(menu.Items);
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());

        var current = WidgetSizes.Match(Instance.Width, Instance.Height);
        var size = new MenuItem { Header = Lang.T("Size") };
        foreach (var (id, name) in WidgetSizes.Fitting(Kind.MinWidth, Kind.MinHeight))
        {
            var s = WidgetSizes.Of(id);
            size.Items.Add(WidgetView.Item($"{name}  ({s.Width:0} × {s.Height:0})", () => Resize(id), current == id));
        }
        if (size.Items.Count > 0) menu.Items.Add(size);
        var style = new MenuItem { Header = Lang.T("Look") };
        style.Items.Add(WidgetView.Item("Glass card", () => SetStyle(""), !IsBare(Instance)));
        style.Items.Add(WidgetView.Item("Bare (on the wallpaper)", () => SetStyle("bare"), IsBare(Instance)));
        menu.Items.Add(style);

        var opacity = new MenuItem { Header = Lang.T("Opacity") };
        foreach (var v in new[] { 1.0, 0.85, 0.7, 0.55, 0.4 })
        {
            var item = new MenuItem { Header = $"{v * 100:0}%", IsChecked = Math.Abs(Instance.Opacity - v) < 0.03 };
            item.Click += (_, _) => { Instance.Opacity = v; ApplyAppearance(); Hub.Store.Save(); };
            opacity.Items.Add(item);
        }
        menu.Items.Add(opacity);
        menu.Items.Add(WidgetView.Item("Always on top", () => { Instance.Pinned = !Instance.Pinned; Raised = false; ApplyAppearance(); Hub.Store.Save(); }, Instance.Pinned));
        menu.Items.Add(WidgetView.Item("Lock layout", () => { L.Locked = !L.Locked; Hub.Store.Save(); Hub.Widgets.NotifyChanged(); }, L.Locked));
        menu.Items.Add(WidgetView.Item("Snap to grid", () => { L.SnapToGrid = !L.SnapToGrid; Hub.Store.Save(); Hub.Widgets.NotifyChanged(); }, L.SnapToGrid));
        // Once the menu has closed: tidying remakes this widget too.
        menu.Items.Add(WidgetView.Item("Tidy up widgets", () => Dispatcher.BeginInvoke(Hub.Widgets.TidyUp)));
        if (Hub.Widgets.CanPutBack) menu.Items.Add(WidgetView.Item("Undo tidying up", () => Dispatcher.BeginInvoke(Hub.Widgets.PutBack)));
        menu.Items.Add(new Separator());
        menu.Items.Add(WidgetView.Item("Hide widget", () => Hub.Widgets.SetVisible(Instance, false)));
        menu.Items.Add(WidgetView.Item("Remove widget", () => Hub.Widgets.AskRemove(Instance)));
        menu.Items.Add(new Separator());
        menu.Items.Add(WidgetView.Item("Manage widgets…", () => App.Current.ShowMain("widgets")));
        menu.PlacementTarget = _frame;
        menu.Placement = PlacementMode.MousePoint;
        _menuOpen = true;
        // After the chosen entry has done its work.
        menu.Closed += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { _menuOpen = false; if (!_closing) _view.HeldChanged(); });
        menu.IsOpen = true;
    }

    private void SetStyle(string style)
    {
        if (style.Length == 0) Instance.Options.Remove("style"); else Instance.Options["style"] = style;
        Hub.Store.Save();
        Rebuild();   // the content may lay itself out differently on the wallpaper
        Place();
    }
}
