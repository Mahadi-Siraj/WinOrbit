using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>
/// One screen, frozen, with the capture bar. Moving the pointer lights up the window under it; dragging draws an area
/// with its size beside it. In Photo mode a drag or a click takes the picture at once (it flies into the island); in
/// Video mode the area stays, with handles to move and resize it, until Record.
/// </summary>
internal sealed class CaptureOverlay : Window
{
    private const double Handle = 9;   // how close (DIPs) the pointer must be to grab an edge or corner

    private readonly MonitorInfo _mon;
    private readonly BitmapSource _shot;
    private readonly IReadOnlyList<CaptureWindow> _windows;
    private readonly Image _image;
    private readonly Layer _layer;
    private readonly Border _bar;
    private readonly StackPanel _controls = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _hint;
    private readonly Canvas _fly = new() { IsHitTestVisible = false };
    private Point? _down;
    private Rect _downSel;
    private string _grab = "";   // "" (new area), "move", or the edges being dragged: "l", "tr", "b"…
    private bool _dragging, _done;

    public CaptureOverlay(MonitorInfo mon, BitmapSource shot, IReadOnlyList<CaptureWindow> windows)
    {
        _mon = mon;
        _shot = shot;
        _windows = windows;
        Title = "WinOrbit screen capture";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;           // also lets the frozen picture fade to reveal the live screen
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var scale = mon.Scale <= 0 ? 1 : mon.Scale;
        Left = mon.Bounds.Left / scale; Top = mon.Bounds.Top / scale;
        Width = mon.Bounds.Width / scale; Height = mon.Bounds.Height / scale;
        Cursor = Cursors.Cross;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "F.Family");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        System.Windows.Automation.AutomationProperties.SetName(this, Lang.T("Screenshot or record the screen"));

        _image = new Image { Source = shot, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        _layer = new Layer(this);

        _hint = Ui.Text("", "Text.Caption", 11.5, null, "T.Text2");
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.Margin = new Thickness(0, 7, 0, 1);
        var bottom = ScreenText.HintAtBottom(Hub.Settings.Island.Enabled, Hub.Settings.Island.Edge);
        var taskbar = Math.Max(0, mon.Bounds.Bottom - mon.Work.Bottom) / scale;
        _bar = new Border
        {
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(7, 7, 7, 6),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top,
            Margin = bottom ? new Thickness(0, 0, 0, taskbar + 24) : new Thickness(0, 24, 0, 0),
            Cursor = Cursors.Arrow,
            Child = new StackPanel { Children = { _controls, _hint } },
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.4, Color = Colors.Black },
        };
        _bar.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
        _bar.SetResourceReference(Border.BorderBrushProperty, "T.Rim");
        _bar.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _bar.MouseLeftButtonUp += (_, e) => e.Handled = true;

        Content = new Grid { Children = { _image, _layer, _bar, _fly } };
        Refresh();

        SourceInitialized += (_, _) => Place();
        Loaded += (_, _) =>
        {
            Place();
            _layer.Start();
            if (Motion.Intensity > 0.01)
            {
                _bar.Opacity = 0;
                var lift = new TranslateTransform(0, bottom ? 14 : -14);
                _bar.RenderTransform = lift;
                Motion.To(_bar, OpacityProperty, 1, 180);
                Motion.To(lift, TranslateTransform.YProperty, 0, 340, Motion.Spring);
            }
            Hover(Mouse.GetPosition(this));
        };
        Closed += (_, _) => { _layer.Stop(); ScreenCapture.Forget(this); };
    }

    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, _mon.Bounds.Left, _mon.Bounds.Top, _mon.Bounds.Width, _mon.Bounds.Height, Native.SWP_NOACTIVATE);
    }

    public void TakeFocus()
    {
        Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Focus();
    }

    private static bool Video => ScreenCapture.VideoMode;
    private double PixelsPerDip => ActualWidth > 0 ? _shot.PixelWidth / ActualWidth : 1;

    // ------------------------------------------------------------------ the bar

    private static readonly string[] Modes = { "text", "photo", "video" };
    private const double SegmentWidth = 82;
    private TranslateTransform? _slide;

    /// <summary>Build the bar for the current mode and options (every screen's bar is rebuilt when one changes).</summary>
    public void Refresh()
    {
        _controls.Children.Clear();
        if (!Video && _layer.Selection is not null && !_dragging) _layer.Select(null);   // Photo takes areas at once; none is kept
        var index = Video ? 2 : 1;

        // The mode switch: a highlight that slides between Text, Photo and Video.
        var seg = new Grid { Height = 34, Width = SegmentWidth * 3 };
        var highlight = new Border { Width = SegmentWidth, CornerRadius = new CornerRadius(13), HorizontalAlignment = HorizontalAlignment.Left };
        highlight.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        var from = _slide?.X ?? index * SegmentWidth;
        _slide = new TranslateTransform(from, 0);
        highlight.RenderTransform = _slide;
        seg.Children.Add(highlight);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        string[] icons = { TextIcon, CameraIcon, VideoIcon };
        string[] labels = { Lang.T("Text"), Lang.T("Photo"), Lang.T("Video") };
        var onAccent = TryFindResource("T.OnAccent") as Brush ?? Brushes.White;   // dark on a pale accent, white on a deep one
        for (var i = 0; i < 3; i++)
        {
            var on = i == index;
            var mode = Modes[i];
            var item = Item(LineGlyph(icons[i], on ? onAccent : null), labels[i], on ? onAccent : null);
            item.Width = SegmentWidth;
            item.ToolTip = i switch { 0 => Lang.T("Copy text from the screen"), 1 => Lang.T("Take a screenshot"), _ => Lang.T("Record the screen") };
            item.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (mode == "text") { ScreenCapture.SwitchToText(); return; }
                if ((mode == "video") != Video) ScreenCapture.Changed(() => ScreenCapture.Options.Mode = mode);
            };
            row.Children.Add(item);
        }
        seg.Children.Add(row);
        _controls.Children.Add(seg);
        if (Math.Abs(from - index * SegmentWidth) > 0.5) Springs.To(_slide, TranslateTransform.XProperty, index * SegmentWidth, 0.34, 0.8);

        _controls.Children.Add(Divider());
        var whole = Item(LineGlyph(ScreenIcon), Lang.T("Whole screen"));
        whole.ToolTip = Video ? Lang.T("Record the whole screen (Space)") : Lang.T("Take the whole screen (Space)");
        whole.MouseLeftButtonUp += (_, e) => { e.Handled = true; WholeScreen(); };
        _controls.Children.Add(whole);
        if (!Video)
        {
            var colour = Item(LineGlyph(ColourIcon), Lang.T("Colour"));
            colour.ToolTip = Lang.T("Pick a colour from the screen (C)");
            colour.MouseLeftButtonUp += (_, e) => { e.Handled = true; ScreenCapture.SwitchToColour(); };
            _controls.Children.Add(colour);
            _controls.Children.Add(Divider());
            var o = ScreenCapture.Options;
            var mark = Chip(MarkIcon, Lang.T("Mark up"), o.MarkUp, Lang.T("Put arrows, words and glass on the screenshot before it is copied (M)"));
            mark.MouseLeftButtonUp += (_, e) => { e.Handled = true; ScreenCapture.Changed(() => o.MarkUp = !o.MarkUp); };
            _controls.Children.Add(mark);
        }

        if (Video)
        {
            var o = ScreenCapture.Options;
            _controls.Children.Add(Divider());
            var sound = Chip(o.SystemSound ? SoundIcon : SoundOffIcon, Lang.T("Sound"), o.SystemSound,
                o.SystemSound ? Lang.T("Records what your speakers play (never the microphone). Click to turn off.") : Lang.T("No sound. Click to record what your speakers play."));
            sound.MouseLeftButtonUp += (_, e) => { e.Handled = true; ScreenCapture.Changed(() => o.SystemSound = !o.SystemSound); };
            _controls.Children.Add(sound);
            var pointer = Chip(PointerIcon, Lang.T("Pointer"), o.ShowPointer, o.ShowPointer ? Lang.T("The mouse pointer shows in the video. Click to hide it.") : Lang.T("The pointer is hidden in the video. Click to show it."));
            pointer.MouseLeftButtonUp += (_, e) => { e.Handled = true; ScreenCapture.Changed(() => o.ShowPointer = !o.ShowPointer); };
            _controls.Children.Add(pointer);
            if (_layer.Selection is { } sel)
            {
                _controls.Children.Add(Divider());
                _controls.Children.Add(RecordButton(sel));
            }
        }

        _controls.Children.Add(Divider());
        var close = Item(LineGlyph(CloseIcon), null);
        close.Width = 38;
        close.ToolTip = Lang.T("Cancel (Esc)");
        close.MouseLeftButtonUp += (_, e) => { e.Handled = true; ScreenCapture.CloseAll(); };
        _controls.Children.Add(close);

        _hint.Text = Video
            ? _layer.Selection is null ? Lang.T("Drag an area or click a window to record · Space for the whole screen · Esc to cancel")
                                       : Lang.T("Drag the edges to adjust · Enter or Record to start · Esc to choose again")
            : Lang.T("Drag an area or click a window · Space for the whole screen · Esc to cancel");
    }

    private FrameworkElement RecordButton(Rect sel)
    {
        var px = ToPixels(sel);
        var dot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = Brushes.White, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = Lang.T("Record"), FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        var size = new TextBlock { Text = $"  {(int)Math.Round(px.Width)} × {(int)Math.Round(px.Height)}", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)), VerticalAlignment = VerticalAlignment.Center };
        var b = new Border
        {
            Height = 34, CornerRadius = new CornerRadius(13), Padding = new Thickness(14, 0, 16, 0), Cursor = Cursors.Hand,
            Background = new LinearGradientBrush(Color.FromRgb(0xFF, 0x5A, 0x4F), Color.FromRgb(0xE0, 0x2E, 0x24), 90),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, label, size } },
            ToolTip = Lang.T("Start recording (Enter)"),
        };
        System.Windows.Automation.AutomationProperties.SetName(b, Lang.T("Start recording"));
        Press(b);
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; StartRecording(); };
        return b;
    }

    /// <summary>A bar item: an icon with an optional label, which lights up under the pointer and dips when pressed.</summary>
    private static Border Item(FrameworkElement icon, string? label, Brush? text = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icon);
        if (label is not null)
        {
            var t = new TextBlock { Text = label, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            if (text is not null) t.Foreground = text; else t.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
            row.Children.Add(t);
        }
        var b = new Border { Height = 34, MinWidth = 34, CornerRadius = new CornerRadius(13), Padding = new Thickness(11, 0, 11, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = row };
        if (label is not null) System.Windows.Automation.AutomationProperties.SetName(b, label);
        b.MouseEnter += (_, _) => { if (text is null) b.SetResourceReference(Border.BackgroundProperty, "T.Input"); };
        b.MouseLeave += (_, _) => { if (text is null) b.Background = Brushes.Transparent; };
        Press(b);
        return b;
    }

    /// <summary>An option that is on or off: a soft accent tint while on.</summary>
    private static Border Chip(string icon, string label, bool on, string tip)
    {
        var b = Item(LineGlyph(icon, null, on ? "T.Accent" : "T.Text3"), label);
        if (on) b.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft");
        b.MouseLeave += (_, _) => { if (on) b.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft"); };
        b.ToolTip = tip;
        return b;
    }

    private static void Press(FrameworkElement b)
    {
        var s = new ScaleTransform(1, 1);
        b.RenderTransformOrigin = new Point(0.5, 0.5);
        b.RenderTransform = s;
        b.PreviewMouseLeftButtonDown += (_, _) => { Springs.To(s, ScaleTransform.ScaleXProperty, 0.94, 0.16, 1); Springs.To(s, ScaleTransform.ScaleYProperty, 0.94, 0.16, 1); };
        void Up() { Springs.To(s, ScaleTransform.ScaleXProperty, 1, 0.34, 0.55); Springs.To(s, ScaleTransform.ScaleYProperty, 1, 0.34, 0.55); }
        b.PreviewMouseLeftButtonUp += (_, _) => Up();
        b.MouseLeave += (_, _) => Up();
    }

    private static FrameworkElement Divider()
    {
        var d = new Border { Width = 1, Height = 20, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        d.SetResourceReference(Border.BackgroundProperty, "T.Stroke");
        return d;
    }

    private static FrameworkElement LineGlyph(string path, Brush? brush = null, string resource = "T.Text") =>
        brush is not null ? Ui.LineIcon(path, 17, brush, 1.8) : Ui.LineIcon(path, 17, resource, 1.8);

    // 24 × 24 line drawings, in the style of WinOrbit's other line icons.
    private const string ColourIcon = "M12 4 C15 8.5 17.5 11.2 17.5 14 A5.5 5.5 0 0 1 6.5 14 C6.5 11.2 9 8.5 12 4 Z M9.4 14.4 A2.7 2.7 0 0 0 12 17";
    private const string MarkIcon = "M4.5 19.5 L5.4 15.6 L15.8 5.2 A1.9 1.9 0 0 1 18.8 8.2 L8.4 18.6 Z M13.6 7.4 L16.6 10.4";
    private const string TextIcon = "M5 6 H19 M12 6 V19 M9 19 H15";
    private const string CameraIcon = "M3.5 8.5 A2 2 0 0 1 5.5 6.5 H8 L9.5 4.5 H14.5 L16 6.5 H18.5 A2 2 0 0 1 20.5 8.5 V17.5 A2 2 0 0 1 18.5 19.5 H5.5 A2 2 0 0 1 3.5 17.5 Z M12 16 A3.2 3.2 0 1 0 12 9.6 A3.2 3.2 0 1 0 12 16 Z";
    private const string VideoIcon = "M3 7.5 A2 2 0 0 1 5 5.5 H13.5 A2 2 0 0 1 15.5 7.5 V16.5 A2 2 0 0 1 13.5 18.5 H5 A2 2 0 0 1 3 16.5 Z M15.5 10.5 L21 7.5 V16.5 L15.5 13.5";
    private const string ScreenIcon = "M3 5.5 A1.5 1.5 0 0 1 4.5 4 H19.5 A1.5 1.5 0 0 1 21 5.5 V15.5 A1.5 1.5 0 0 1 19.5 17 H4.5 A1.5 1.5 0 0 1 3 15.5 Z M9 20.5 H15 M12 17 V20.5";
    private const string SoundIcon = "M4 9.5 H7.5 L12 5.5 V18.5 L7.5 14.5 H4 Z M15.5 9 A4 4 0 0 1 15.5 15 M18 6.5 A7.5 7.5 0 0 1 18 17.5";
    private const string SoundOffIcon = "M4 9.5 H7.5 L12 5.5 V18.5 L7.5 14.5 H4 Z M16 9.5 L21 14.5 M21 9.5 L16 14.5";
    private const string PointerIcon = "M6.5 3.5 V18 L10.3 14.4 L13 20.3 L15.4 19.2 L12.7 13.4 H18 Z";
    private const string CloseIcon = "M7 7 L17 17 M17 7 L7 17";

    // ------------------------------------------------------------------ pointer and keys

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_done) return;
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                if (_layer.Selection is not null) { _layer.Select(null); Refresh(); return; }
                ScreenCapture.CloseAll();
                return;
            case Key.Space:
                e.Handled = true;
                WholeScreen();
                return;
            case Key.Enter:
                e.Handled = true;
                if (Video) { if (_layer.Selection is null) _layer.Select(new Rect(0, 0, ActualWidth, ActualHeight)); StartRecording(); }
                else WholeScreen();
                return;
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Control) == 0: e.Handled = true; ScreenCapture.SwitchToColour(); return;
            case Key.M when !Video: e.Handled = true; ScreenCapture.Changed(() => ScreenCapture.Options.MarkUp = !ScreenCapture.Options.MarkUp); return;
            case Key.T: e.Handled = true; ScreenCapture.SwitchToText(); return;
            case Key.P: e.Handled = true; if (Video) ScreenCapture.Changed(() => ScreenCapture.Options.Mode = "photo"); return;
            case Key.V: e.Handled = true; if (!Video) ScreenCapture.Changed(() => ScreenCapture.Options.Mode = "video"); return;
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_done || _bar.IsMouseOver) return;
        TakeFocus();
        var p = e.GetPosition(this);
        if (e.ClickCount == 2 && Video && _layer.Selection is { } s && s.Contains(p)) { StartRecording(); return; }
        _down = p;
        _dragging = false;
        _grab = Video && _layer.Selection is { } sel ? GrabAt(sel, p, Handle) : "";
        _downSel = _layer.Selection ?? Rect.Empty;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_done) return;
        var p = e.GetPosition(this);
        if (_down is { } d && e.LeftButton == MouseButtonState.Pressed)
        {
            if (!_dragging && ScreenText.IsClick(d, p)) return;
            _dragging = true;
            var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
            var sel = _grab.Length == 0 ? ScreenText.Between(d, p) : Adjust(_downSel, _grab, p - d, bounds, 16);
            sel.Intersect(bounds);
            _layer.Select(sel, live: true);
            return;
        }
        if (_bar.IsMouseOver) { _layer.Hover(null); return; }
        if (Video && _layer.Selection is { } s)
        {
            Cursor = CursorFor(GrabAt(s, p, Handle));
            return;
        }
        Cursor = Cursors.Cross;
        Hover(p);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
        if (_done || _down is null) return;
        _down = null;
        var wasDrag = _dragging;
        _dragging = false;
        if (!wasDrag)
        {
            if (Video && _layer.Selection is not null) return;   // a click on the chosen area keeps it
            // A click: the window under the pointer, or (on the desktop) the whole screen.
            var target = _layer.HoverRect ?? new Rect(0, 0, ActualWidth, ActualHeight);
            if (Video) { _layer.Select(target); Refresh(); }
            else TakePhoto(target, _layer.HoverWindow);
            return;
        }
        if (_layer.Selection is not { } sel || sel.Width < 4 || sel.Height < 4) { _layer.Select(null); Refresh(); return; }
        _layer.Select(sel);   // no longer live: handles appear
        if (Video) Refresh();
        else TakePhoto(sel, null);
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        e.Handled = true;
        ScreenCapture.CloseAll();
    }

    private void Hover(Point p)
    {
        var px = ToPixels(p);
        var win = ScreenCapture.WindowAt(_windows, (int)(px.X + _mon.Bounds.Left), (int)(px.Y + _mon.Bounds.Top));
        _layer.Hover(win);
    }

    private void WholeScreen()
    {
        var all = new Rect(0, 0, ActualWidth, ActualHeight);
        if (Video) { _layer.Select(all); StartRecording(); }
        else TakePhoto(all, null);
    }

    // ------------------------------------------------------------------ taking it

    private Rect ToPixels(Rect r) => new(r.X * PixelsPerDip, r.Y * PixelsPerDip, r.Width * PixelsPerDip, r.Height * PixelsPerDip);
    private Point ToPixels(Point p) => new(p.X * PixelsPerDip, p.Y * PixelsPerDip);
    internal Rect ToDip(Int32Rect screenPx) =>
        new((screenPx.X - _mon.Bounds.Left) / PixelsPerDip, (screenPx.Y - _mon.Bounds.Top) / PixelsPerDip, screenPx.Width / PixelsPerDip, screenPx.Height / PixelsPerDip);

    private Int32Rect PixelArea(Rect dip)
    {
        var px = ToPixels(dip);
        int x = (int)Math.Round(px.X), y = (int)Math.Round(px.Y);
        int r = (int)Math.Round(px.Right), b = (int)Math.Round(px.Bottom);
        x = Math.Clamp(x, 0, _shot.PixelWidth); y = Math.Clamp(y, 0, _shot.PixelHeight);
        r = Math.Clamp(r, x, _shot.PixelWidth); b = Math.Clamp(b, y, _shot.PixelHeight);
        return new Int32Rect(x, y, r - x, b - y);
    }

    private async void TakePhoto(Rect dip, CaptureWindow? window)
    {
        var area = window is null ? PixelArea(dip) : WindowArea(window.Bounds);
        if (area.Width < 2 || area.Height < 2) return;
        _done = true;
        BitmapSource picture = new CroppedBitmap(_shot, area);
        // A window on Windows 11 has rounded corners: make what's outside them see-through, as the window looks.
        if (window is { Maximized: false } && Environment.OSVersion.Version.Build >= 22000 && area.Width == window.Bounds.Width && area.Height == window.Bounds.Height)
            picture = Rounded(picture, 8 * (_mon.Scale <= 0 ? 1 : _mon.Scale));
        picture.Freeze();
        foreach (var other in Application.Current.Windows.OfType<CaptureOverlay>().Where(o => o != this).ToList()) other.Close();
        if (ScreenCapture.Options.MarkUp)
        {
            ScreenCapture.CloseAll();
            MarkupWindow.OpenCopy(picture);
            return;
        }
        await FlyAway(picture, dip);
        ScreenCapture.CloseAll();
        ScreenCapture.FinishPhoto(picture);
    }

    private void StartRecording()
    {
        if (_layer.Selection is not { } sel || _done) return;
        var area = PixelArea(sel);
        if (area.Width < 32 || area.Height < 32) return;
        _done = true;
        var still = new CroppedBitmap(_shot, area);
        var small = new TransformedBitmap(still, new ScaleTransform(Math.Min(1, 160.0 / Math.Max(area.Width, area.Height)), Math.Min(1, 160.0 / Math.Max(area.Width, area.Height))));
        var frozen = new WriteableBitmap(small);
        frozen.Freeze();
        ScreenCapture.Changed(() => ScreenCapture.Options.Mode = "video");
        ScreenCapture.Record(_mon, area, frozen);
    }

    /// <summary>A window's exact pixels on this screen (the part of it that is on this screen).</summary>
    private Int32Rect WindowArea(Int32Rect screenPx)
    {
        int x = Math.Clamp(screenPx.X - _mon.Bounds.Left, 0, _shot.PixelWidth), y = Math.Clamp(screenPx.Y - _mon.Bounds.Top, 0, _shot.PixelHeight);
        int r = Math.Clamp(screenPx.X - _mon.Bounds.Left + screenPx.Width, x, _shot.PixelWidth), b = Math.Clamp(screenPx.Y - _mon.Bounds.Top + screenPx.Height, y, _shot.PixelHeight);
        return new Int32Rect(x, y, r - x, b - y);
    }

    private static BitmapSource Rounded(BitmapSource src, double radius)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, src.PixelWidth, src.PixelHeight), radius, radius));
            dc.DrawImage(src, new Rect(0, 0, src.PixelWidth, src.PixelHeight));
            dc.Pop();
        }
        var rtb = new RenderTargetBitmap(src.PixelWidth, src.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(v);
        return rtb;
    }

    /// <summary>
    /// The shutter: a quick flash over what was taken, the frozen screen fades to the live one, and the picture shrinks
    /// into the island (or the top of the screen when it has none). Reduce motion skips it.
    /// </summary>
    private async Task FlyAway(BitmapSource picture, Rect from)
    {
        if (Motion.Intensity <= 0.01 || !IsLoaded) return;
        _layer.Flash(from);
        var target = Hub.Island?.CapsuleOn(_mon.Device) is { } c
            ? new Point((c.X - _mon.Bounds.Left) / PixelsPerDip, (c.Y - _mon.Bounds.Top) / PixelsPerDip)
            : new Point(ActualWidth / 2, 18);
        var card = new Border
        {
            Width = from.Width, Height = from.Height, CornerRadius = new CornerRadius(4), ClipToBounds = true,
            Background = new ImageBrush(picture) { Stretch = Stretch.Fill },
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Opacity = 0.45, Color = Colors.Black },
        };
        Canvas.SetLeft(card, from.X);
        Canvas.SetTop(card, from.Y);
        _fly.Children.Add(card);
        Motion.To(_bar, OpacityProperty, 0, 120);
        var clock = Stopwatch.StartNew();
        var end = Math.Max(54 / Math.Max(1, from.Width), 0.04);
        var done = new TaskCompletionSource();
        void Frame(object? s, EventArgs e)
        {
            var t = Math.Clamp(clock.Elapsed.TotalMilliseconds / 460, 0, 1);
            var hold = Math.Clamp((clock.Elapsed.TotalMilliseconds - 90) / 370, 0, 1);   // a beat of stillness after the flash
            var k = hold < 0.5 ? 4 * hold * hold * hold : 1 - Math.Pow(-2 * hold + 2, 3) / 2;
            var scale = 1 + (end - 1) * k;
            var w = from.Width * scale;
            var h = from.Height * scale;
            var cx = from.X + from.Width / 2 + (target.X - from.X - from.Width / 2) * k;
            var cy = from.Y + from.Height / 2 + (target.Y - from.Y - from.Height / 2) * k;
            card.Width = w; card.Height = h;
            card.CornerRadius = new CornerRadius(4 + 10 * k);
            Canvas.SetLeft(card, cx - w / 2);
            Canvas.SetTop(card, cy - h / 2);
            card.Opacity = 1 - Math.Clamp((k - 0.75) / 0.25, 0, 1);
            var fade = 1 - Math.Clamp(t / 0.45, 0, 1);
            _image.Opacity = fade;
            _layer.Opacity = fade;
            if (t >= 1) { CompositionTarget.Rendering -= Frame; done.TrySetResult(); }
        }
        CompositionTarget.Rendering += Frame;
        await done.Task;
    }

    // ------------------------------------------------------------------ area editing (tested)

    /// <summary>Which part of the chosen area a press at <paramref name="p"/> takes: edges ("l", "t", "tr"…), "move" inside, or "" outside.</summary>
    internal static string GrabAt(Rect sel, Point p, double reach)
    {
        var grown = sel; grown.Inflate(reach, reach);
        if (!grown.Contains(p)) return "";
        var left = Math.Abs(p.X - sel.Left) <= reach;
        var right = !left && Math.Abs(p.X - sel.Right) <= reach;
        var top = Math.Abs(p.Y - sel.Top) <= reach;
        var bottom = !top && Math.Abs(p.Y - sel.Bottom) <= reach;
        var edge = (top ? "t" : bottom ? "b" : "") + (left ? "l" : right ? "r" : "");
        if (edge.Length > 0) return edge;
        return sel.Contains(p) ? "move" : "";
    }

    /// <summary>The area after dragging <paramref name="grab"/> by <paramref name="by"/>: moved (kept on screen) or resized (never below <paramref name="min"/>).</summary>
    internal static Rect Adjust(Rect start, string grab, Vector by, Rect bounds, double min)
    {
        if (grab == "move")
        {
            var x = Math.Clamp(start.X + by.X, bounds.Left, Math.Max(bounds.Left, bounds.Right - start.Width));
            var y = Math.Clamp(start.Y + by.Y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - start.Height));
            return new Rect(x, y, start.Width, start.Height);
        }
        double l = start.Left, t = start.Top, r = start.Right, b = start.Bottom;
        if (grab.Contains('l')) l = Math.Clamp(l + by.X, bounds.Left, r - min);
        if (grab.Contains('r')) r = Math.Clamp(r + by.X, l + min, bounds.Right);
        if (grab.Contains('t')) t = Math.Clamp(t + by.Y, bounds.Top, b - min);
        if (grab.Contains('b')) b = Math.Clamp(b + by.Y, t + min, bounds.Bottom);
        return new Rect(new Point(l, t), new Point(r, b));
    }

    /// <summary>
    /// Where the size pill goes: under the area, else above it, else inside its top, else inside its bottom — the first
    /// place that's on the screen and clear of the bar (<paramref name="avoid"/>).
    /// </summary>
    internal static Rect PillAt(Rect area, Size pill, Size screen, Rect avoid)
    {
        var x = Math.Clamp(area.Left + area.Width / 2 - pill.Width / 2, 6, Math.Max(6, screen.Width - pill.Width - 6));
        var clear = avoid.IsEmpty ? avoid : Rect.Inflate(avoid, 6, 6);
        Rect? first = null;
        foreach (var y in new[] { area.Bottom + 8, area.Top - pill.Height - 8, area.Top + 8, area.Bottom - pill.Height - 8 })
        {
            var r = new Rect(new Point(x, y), pill);
            if (r.Top < 4 || r.Bottom > screen.Height - 4) continue;
            first ??= r;
            if (clear.IsEmpty || !r.IntersectsWith(clear)) return r;
        }
        return first ?? new Rect(new Point(x, 4), pill);
    }

    /// <summary>The bar's place on this overlay (empty before it's laid out).</summary>
    internal Rect BarRect => _bar.IsLoaded && _bar.ActualWidth > 0 ? _bar.TransformToAncestor(this).TransformBounds(new Rect(_bar.RenderSize)) : Rect.Empty;

    private static Cursor CursorFor(string grab) => grab switch
    {
        "move" => Cursors.SizeAll,
        "l" or "r" => Cursors.SizeWE,
        "t" or "b" => Cursors.SizeNS,
        "tl" or "br" => Cursors.SizeNWSE,
        "tr" or "bl" => Cursors.SizeNESW,
        _ => Cursors.Cross,
    };

    // ------------------------------------------------------------------ drawing

    /// <summary>The dimming, the window under the pointer, the chosen area with its handles and size, and the shutter flash.</summary>
    private sealed class Layer : FrameworkElement
    {
        private readonly CaptureOverlay _owner;
        private readonly Stopwatch _clock = new();
        private double _hoverAt = -1, _flashAt = -1;
        private Rect? _hoverFrom;
        private Rect _flash;
        private bool _live, _ticking;

        public Rect? Selection { get; private set; }
        public CaptureWindow? HoverWindow { get; private set; }
        public Rect? HoverRect { get; private set; }

        public Layer(CaptureOverlay owner) { _owner = owner; IsHitTestVisible = false; }

        private static bool Animate => Motion.Intensity > 0.01;

        public void Start() { _clock.Start(); Tick(); }
        public void Stop() { _clock.Stop(); Untick(); }

        public void Hover(CaptureWindow? win)
        {
            if (win?.Handle == HoverWindow?.Handle) return;
            _hoverFrom = HoverRect;
            HoverWindow = win;
            HoverRect = win is null ? null : OnScreen(_owner.ToDip(win.Bounds));
            _hoverAt = _clock.Elapsed.TotalMilliseconds;
            Tick();
        }

        public void Select(Rect? sel, bool live = false)
        {
            Selection = sel is { IsEmpty: false } s ? s : null;
            _live = live;
            if (Selection is not null) HoverWindow = null;
            InvalidateVisual();
        }

        public void Flash(Rect r) { _flash = r; _flashAt = _clock.Elapsed.TotalMilliseconds; Tick(); }

        private Rect OnScreen(Rect r) { r.Intersect(new Rect(0, 0, ActualWidth, ActualHeight)); return r; }

        private void Tick()
        {
            InvalidateVisual();
            if (!Animate || _ticking) return;
            _ticking = true;
            CompositionTarget.Rendering += OnFrame;
        }

        private void Untick()
        {
            if (!_ticking) return;
            _ticking = false;
            CompositionTarget.Rendering -= OnFrame;
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            InvalidateVisual();
            var now = _clock.Elapsed.TotalMilliseconds;
            if (now > 220 && now - _hoverAt > 200 && (_flashAt < 0 || now - _flashAt > 260)) Untick();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth;
            var h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            var now = _clock.Elapsed.TotalMilliseconds;
            var full = new Rect(0, 0, w, h);
            var accent = ScreenText.Vivid((TryFindResource("T.Accent") as SolidColorBrush)?.Color ?? Color.FromRgb(0x5B, 0x9B, 0xF8));
            var settle = Animate ? Math.Clamp(now / 180, 0, 1) : 1;

            if (Selection is { } sel)
            {
                var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(sel));
                dc.DrawGeometry(Fill(Colors.Black, 0.5), null, outside);
                dc.DrawRectangle(null, new Pen(Fill(Colors.White, 0.95), 1.5), sel);
                if (!_live && ScreenCapture.VideoMode) Handles(dc, sel, accent);
                Size(dc, sel, accent, w, h);
            }
            else if (HoverRect is { } target)
            {
                // The light glides from the last window to this one.
                var t = Animate && _hoverFrom is not null ? Ease(Math.Clamp((now - _hoverAt) / 160, 0, 1)) : 1;
                var r = _hoverFrom is { } f ? Lerp(f, target, t) : target;
                var radius = HoverWindow is { Maximized: false } && Environment.OSVersion.Version.Build >= 22000 ? 8 : 0;
                var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(r, radius, radius));
                dc.DrawGeometry(Fill(Colors.Black, 0.34 * settle), null, outside);
                dc.DrawRoundedRectangle(Fill(accent, 0.08), new Pen(Fill(accent, 0.95), 2), r, radius, radius);
                if (t >= 1) Size(dc, target, accent, w, h);
            }
            else dc.DrawRectangle(Fill(Colors.Black, 0.34 * settle), null, full);

            if (_flashAt >= 0)
            {
                var t = Math.Clamp((now - _flashAt) / 240, 0, 1);
                if (t < 1) dc.DrawRectangle(Fill(Colors.White, 0.55 * (1 - t) * (1 - t)), null, _flash);
            }
        }

        private void Handles(DrawingContext dc, Rect s, Color accent)
        {
            var pen = new Pen(Fill(accent, 1), 1.5);
            var fill = Fill(Colors.White, 1);
            foreach (var p in new[] { s.TopLeft, s.TopRight, s.BottomLeft, s.BottomRight,
                new Point(s.Left + s.Width / 2, s.Top), new Point(s.Left + s.Width / 2, s.Bottom), new Point(s.Left, s.Top + s.Height / 2), new Point(s.Right, s.Top + s.Height / 2) })
                dc.DrawEllipse(fill, pen, p, 4.5, 4.5);
        }

        /// <summary>"1280 × 720" in device pixels, in an accent pill by the area (see <see cref="PillAt"/>).</summary>
        private void Size(DrawingContext dc, Rect s, Color accent, double w, double h)
        {
            var px = _owner.ToPixels(s);
            var label = new FormattedText($"{(int)Math.Round(px.Width)} × {(int)Math.Round(px.Height)}", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(_owner.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 11.5, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var pill = PillAt(s, new Size(label.Width + 16, label.Height + 6), new Size(w, h), _owner.BarRect);
            dc.DrawRoundedRectangle(Fill(accent, 0.95), null, pill, pill.Height / 2, pill.Height / 2);
            dc.DrawText(label, new Point(pill.X + 8, pill.Y + 3));
        }

        private static double Ease(double t) => 1 - Math.Pow(1 - t, 3);

        private static Rect Lerp(Rect a, Rect b, double t) =>
            new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Width + (b.Width - a.Width) * t, a.Height + (b.Height - a.Height) * t);

        private static SolidColorBrush Fill(Color c, double opacity)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(opacity * 255, 0, 255), c.R, c.G, c.B));
            b.Freeze();
            return b;
        }
    }
}
