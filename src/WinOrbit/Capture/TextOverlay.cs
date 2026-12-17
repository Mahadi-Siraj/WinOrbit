using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>
/// "Copy text from screen". The shortcut freezes every screen as it is, and the text on it lights up line by line
/// as Windows' own text recognition finds it. Drag over text (or click a line) and it is read again closely, copied,
/// and the island says what was copied. Everything happens on this PC; the frozen picture is never saved and is
/// dropped as soon as the overlay closes.
/// </summary>
public static class TextGrab
{
    private static readonly List<TextOverlay> Open = new();

    public static bool Active => Open.Count > 0;

    /// <summary>Freeze the screens and wait for a drag. Pressing the shortcut again while it is open cancels it.</summary>
    public static void Start()
    {
        if (Active) { CloseAll(); return; }
        try
        {
            int x = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), y = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int w = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), h = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
            if (w <= 0 || h <= 0) return;
            var screens = Snapshot.CaptureScreens(x, y, w, h);
            Native.GetCursorPos(out var cursor);
            TextOverlay? focus = null;
            foreach (var mon in Monitors.All())
            {
                var part = new Int32Rect(mon.Bounds.Left - x, mon.Bounds.Top - y, mon.Bounds.Width, mon.Bounds.Height);
                if (part.X < 0 || part.Y < 0 || part.X + part.Width > w || part.Y + part.Height > h || part.Width <= 0 || part.Height <= 0) continue;
                var shot = new CroppedBitmap(screens, part);
                shot.Freeze();
                var overlay = new TextOverlay(mon, shot);
                Open.Add(overlay);
                overlay.Show();
                if (cursor.X >= mon.Bounds.Left && cursor.X < mon.Bounds.Right && cursor.Y >= mon.Bounds.Top && cursor.Y < mon.Bounds.Bottom) focus = overlay;
            }
            (focus ?? Open.FirstOrDefault())?.TakeFocus();
            Log.Info($"Copy text from screen: opened on {Open.Count} screen(s)");
        }
        catch (Exception ex)
        {
            Log.Error("Copy text from screen", ex);
            CloseAll();
        }
    }

    /// <summary>Start after <paramref name="ms"/>, so a menu or the launcher that asked for it has gone from the screen first.</summary>
    public static void StartSoon(int ms = 220)
    {
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); Start(); };
        t.Start();
    }

    internal static void CloseAll()
    {
        foreach (var o in Open.ToList()) o.Close();
        Open.Clear();
        // The frozen screens are large pictures: give their memory back once they're gone.
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        t.Tick += (_, _) => { t.Stop(); if (!Active) App.TrimMemory(); };
        t.Start();
    }

    /// <summary>The text is on the clipboard: close every overlay and let the island say what was copied.</summary>
    internal static void Copied(string text)
    {
        CloseAll();
        var (title, preview) = ScreenText.Copied(text);
        var accent = (Application.Current.TryFindResource("T.Accent") as SolidColorBrush)?.Color ?? Color.FromRgb(0x5B, 0x9B, 0xF8);
        Hub.Island?.Card(Glyph.Copy, title, preview, accent, 3.2, () => { });
    }

    internal static void Forget(TextOverlay overlay) => Open.Remove(overlay);
}

/// <summary>One screen's frozen picture with the recognised text drawn over it, and the pointer and keys that pick from it.</summary>
internal sealed class TextOverlay : Window
{
    private readonly MonitorInfo _mon;
    private BitmapSource? _shot;
    private readonly int _shotWidth, _shotHeight;
    private readonly TextLayer _layer = new();
    private readonly Border _hint;
    private readonly StackPanel _hintBody = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private IReadOnlyList<ReadLine> _lines = Array.Empty<ReadLine>();   // in the picture's pixels
    private bool _read, _busy;
    private Point? _down;
    private bool _dragging;

    public TextOverlay(MonitorInfo mon, BitmapSource shot)
    {
        _mon = mon;
        _shot = shot;
        _shotWidth = shot.PixelWidth;
        _shotHeight = shot.PixelHeight;
        Title = "WinOrbit Copy text";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;          // layered windows draw reliably on every GPU driver
        Background = Brushes.Black;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var scale = mon.Scale <= 0 ? 1 : mon.Scale;
        Left = mon.Bounds.Left / scale;
        Top = mon.Bounds.Top / scale;
        Width = mon.Bounds.Width / scale;
        Height = mon.Bounds.Height / scale;
        Cursor = Cursors.Cross;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "F.Family");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        System.Windows.Automation.AutomationProperties.SetName(this, "Copy text from screen");

        var image = new Image { Source = shot, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);

        // The hint sits away from the island (at the bottom, above the taskbar, while the island is on the top edge).
        var bottom = ScreenText.HintAtBottom(Hub.Settings.Island.Enabled, Hub.Settings.Island.Edge);
        var taskbar = Math.Max(0, mon.Bounds.Bottom - mon.Work.Bottom) / scale;
        var glyph = new TextBlock { Text = "\uE8D2", FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var icon = new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 12, 0),
            Background = new SolidColorBrush(ScreenText.Vivid((TryFindResource("T.Accent") as SolidColorBrush)?.Color ?? Colors.SteelBlue)),
            Child = glyph,
        };
        _hint = new Border
        {
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(9, 8, 16, 8),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top,
            Margin = bottom ? new Thickness(0, 0, 0, taskbar + 26) : new Thickness(0, 26, 0, 0),
            IsHitTestVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, _hintBody } },
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.35, Color = Colors.Black },
        };
        _hint.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
        _hint.SetResourceReference(Border.BorderBrushProperty, "T.Rim");
        Say("Finding text…");

        Content = new Grid { Children = { image, _layer, _hint } };

        SourceInitialized += (_, _) => Place();
        Loaded += async (_, _) =>
        {
            Place();   // again, after Windows has given the window its screen's DPI
            _layer.Start();
            if (Motion.Intensity > 0.01)
            {
                _hint.Opacity = 0;
                var lift = new TranslateTransform(0, _hint.VerticalAlignment == VerticalAlignment.Bottom ? 12 : -12);
                _hint.RenderTransform = lift;
                Motion.To(_hint, OpacityProperty, 1, 180);
                Motion.To(lift, TranslateTransform.YProperty, 0, 320, Motion.Spring);
            }
            await ReadAll();
        };
        Closed += (_, _) => { _layer.Stop(); _shot = null; TextGrab.Forget(this); };
    }

    /// <summary>Exactly over its screen, in device pixels, above everything else.</summary>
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

    /// <summary>Device pixels of the picture per DIP of this window.</summary>
    private double PixelsPerDip => ActualWidth > 0 ? _shotWidth / ActualWidth : 1;

    private Point ToPixels(Point p) => new(p.X * PixelsPerDip, p.Y * PixelsPerDip);
    private Rect ToPixels(Rect r) => r.IsEmpty ? r : new Rect(r.X * PixelsPerDip, r.Y * PixelsPerDip, r.Width * PixelsPerDip, r.Height * PixelsPerDip);

    /// <summary>
    /// The hint's words. Keys in square brackets (<c>[Esc]</c>, <c>[Ctrl] [A]</c>) are drawn as keycaps, and a
    /// <c>·</c> becomes a quiet separator.
    /// </summary>
    private void Say(string text)
    {
        _hintBody.Children.Clear();
        foreach (var part in System.Text.RegularExpressions.Regex.Split(text, @"(\[[^\]]+\]|·)"))
        {
            if (string.IsNullOrWhiteSpace(part)) continue;
            if (part == "·")
            {
                var dot = new Border { Width = 3, Height = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                dot.SetResourceReference(Border.BackgroundProperty, "T.Text3");
                _hintBody.Children.Add(dot);
            }
            else if (part.StartsWith('[') && part.EndsWith(']'))
            {
                var cap = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
                cap.SetResourceReference(Border.BackgroundProperty, "T.Input");
                cap.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
                cap.Child = Ui.Text(part[1..^1], "Text.Caption", 11, FontWeights.SemiBold, "T.Text");
                _hintBody.Children.Add(cap);
            }
            else
            {
                var t = Ui.Text(part.Trim(), "Text.Body", 13, null, "T.Text");
                t.VerticalAlignment = VerticalAlignment.Center;
                t.Margin = new Thickness(3, 0, 3, 0);
                _hintBody.Children.Add(t);
            }
        }
    }

    private async Task ReadAll()
    {
        if (_shot is null) return;
        var sw = Stopwatch.StartNew();
        var (outcome, lines) = await PictureText.ReadLinesAsync(_shot, Int32Rect.Empty, 1);
        if (!IsLoaded) return;
        _lines = lines;
        _read = true;
        Log.Info($"Copy text from screen: {lines.Count} line(s) found on {_mon.Device.Replace(@"\\.\", "")} in {sw.ElapsedMilliseconds} ms ({outcome})");
        _layer.Show(lines, 1 / PixelsPerDip);
        Say(outcome switch
        {
            PictureText.Outcome.Read => "Drag over text or click a line · [Ctrl] [A] all · [Shift] one line · [Esc] cancel",
            PictureText.Outcome.NoLanguage => "Windows has no text-recognition language — add one in Settings › Time & language",
            PictureText.Outcome.NoText => "No text found here — drag over an area to read it closely · [Esc] cancel",
            _ => "Couldn't read the screen — drag over an area to try closely",
        });
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                if (_layer.Selection is not null && !_busy) { _layer.Select(null, Array.Empty<ReadLine>()); return; }
                TextGrab.CloseAll();
                return;
            case Key.A when ctrl && _read && _lines.Count > 0:
                e.Handled = true;
                _layer.Select(ScreenText.Union(_lines.Select(l => l.Box)), _lines, pixels: true);
                return;
            case Key.Enter:
            case Key.C when ctrl:
                e.Handled = true;
                if (_layer.Selection is { } sel && _layer.Picked.Count > 0) _ = Finish(ToPixels(sel), _layer.Picked, Shift);
                return;
        }
    }

    private static bool Shift => (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_busy) return;
        TakeFocus();
        _down = e.GetPosition(this);
        _dragging = false;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_busy) return;
        var p = e.GetPosition(this);
        if (_down is { } d && e.LeftButton == MouseButtonState.Pressed)
        {
            if (!_dragging && ScreenText.IsClick(d, p)) return;
            _dragging = true;
            var sel = ScreenText.Between(d, p);
            _layer.Select(sel, _read ? ScreenText.Picked(_lines, ToPixels(sel)) : Array.Empty<ReadLine>());
            return;
        }
        var line = _read ? ScreenText.LineAt(_lines, ToPixels(p), 4 * PixelsPerDip) : null;
        _layer.Hover(line);
        Cursor = line is null ? Cursors.Cross : Cursors.IBeam;
    }

    protected override async void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
        if (_busy || _down is not { } d) return;
        _down = null;
        var p = e.GetPosition(this);
        if (!_dragging)
        {
            if (!_read) return;
            var line = ScreenText.LineAt(_lines, ToPixels(p), 4 * PixelsPerDip);
            if (line is null) return;
            _layer.Select(DipRect(line.Box), new[] { line });
            await Finish(line.Box, new[] { line }, Shift);
            return;
        }
        _dragging = false;
        var sel = ScreenText.Between(d, p);
        if (sel.Width < 3 || sel.Height < 3) { _layer.Select(null, Array.Empty<ReadLine>()); return; }
        await Finish(ToPixels(sel), _read ? ScreenText.Picked(_lines, ToPixels(sel)) : Array.Empty<ReadLine>(), Shift);
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        e.Handled = true;
        TextGrab.CloseAll();
    }

    private Rect DipRect(Rect px) => new(px.X / PixelsPerDip, px.Y / PixelsPerDip, px.Width / PixelsPerDip, px.Height / PixelsPerDip);

    /// <summary>
    /// Read the chosen area again, closely (enlarged, where small screen text is read far better), copy what the
    /// selection takes, flash it, and close. If nothing could be read there, say so and stay open.
    /// </summary>
    private async Task Finish(Rect selection, IReadOnlyList<ReadLine> picked, bool oneLine)
    {
        if (_shot is null || _busy) return;
        _busy = true;
        Say("Reading…");
        var area = ScreenText.ReadArea(selection, picked, _shotWidth, _shotHeight, allLines: _lines);
        var text = "";
        IReadOnlyList<ReadLine> shown = picked;
        if (!area.IsEmpty)
        {
            var (outcome, close) = await PictureText.ReadLinesAsync(_shot, area, ScreenText.CloseReadScale(area.Width, area.Height, PictureText.MaxSide));
            if (!IsLoaded) return;
            var closePicked = ScreenText.Picked(close, ScreenText.Grown(selection, picked));
            text = ScreenText.Join(closePicked, oneLine);
            if (text.Length > 0) shown = closePicked;
            if (outcome == PictureText.Outcome.NoLanguage) { Say("Windows has no text-recognition language — add one in Settings › Time & language"); _busy = false; return; }
        }
        if (text.Length == 0) text = ScreenText.Join(picked, oneLine);
        if (text.Length == 0)
        {
            Say("No text there — try a larger area · [Esc] cancel");
            _layer.Select(null, Array.Empty<ReadLine>());
            _busy = false;
            return;
        }
        if (!SetClipboard(text))
        {
            Say("Couldn't reach the clipboard — try again");
            _busy = false;
            return;
        }
        Log.Info($"Copy text from screen: copied {text.Length} characters");
        _layer.Flash(shown);
        if (Motion.Intensity > 0.01) await Task.Delay(260);
        TextGrab.Copied(text);
    }

    /// <summary>The clipboard can be held open by another app for a moment: try a few times.</summary>
    private static bool SetClipboard(string text)
    {
        for (var i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return true; }
            catch { Thread.Sleep(40); }
        }
        return false;
    }

    /// <summary>
    /// Everything drawn over the frozen picture, in one pass: the dimming (deeper outside a drag), the found lines,
    /// the line under the pointer, the words a drag takes, the selection's rim with its word count, a soft scan band
    /// while the text is still being found, and the flash when it is copied.
    /// </summary>
    private sealed class TextLayer : FrameworkElement
    {
        private readonly Stopwatch _clock = new();
        private List<Rect> _lineBoxes = new();       // DIPs
        private double _shownAt = -1, _flashAt = -1;
        private Rect? _hover;
        private List<Rect> _flash = new();
        private List<Rect> _pickedBoxes = new();
        private double _dipPerPixel = 1;
        private bool _ticking;

        public Rect? Selection { get; private set; }
        public IReadOnlyList<ReadLine> Picked { get; private set; } = Array.Empty<ReadLine>();

        private static bool Animate => Motion.Intensity > 0.01;

        public TextLayer() { IsHitTestVisible = false; }

        public void Start() { _clock.Start(); Tick(); }

        public void Stop() { _clock.Stop(); Untick(); }

        public void Show(IReadOnlyList<ReadLine> lines, double dipPerPixel)
        {
            _dipPerPixel = dipPerPixel;
            _lineBoxes = lines.Select(l => Dip(l.Box)).ToList();
            _shownAt = _clock.Elapsed.TotalMilliseconds;
            Tick();
        }

        public void Hover(ReadLine? line)
        {
            Rect? box = line is null ? null : Dip(line.Box);
            if (box == _hover) return;
            _hover = box;
            InvalidateVisual();
        }

        /// <summary>A drag rectangle (DIPs, or picture pixels with <paramref name="pixels"/>) and the words it takes.</summary>
        public void Select(Rect? selection, IReadOnlyList<ReadLine> picked, bool pixels = false)
        {
            Selection = selection is { } s && pixels ? Dip(s) : selection;
            Picked = picked;
            _pickedBoxes = picked.SelectMany(l => l.Words).Select(w => Dip(w.Box)).ToList();
            InvalidateVisual();
        }

        public void Flash(IReadOnlyList<ReadLine> lines)
        {
            _flash = lines.SelectMany(l => l.Words).Select(w => Dip(w.Box)).ToList();
            _flashAt = _clock.Elapsed.TotalMilliseconds;
            Tick();
        }

        private Rect Dip(Rect px) => new(px.X * _dipPerPixel, px.Y * _dipPerPixel, px.Width * _dipPerPixel, px.Height * _dipPerPixel);

        private void Tick()
        {
            if (!Animate) { InvalidateVisual(); return; }
            if (_ticking) return;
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
            var scanning = _shownAt < 0;
            var revealing = _shownAt >= 0 && now - _shownAt < RevealMs(_lineBoxes.Count) + 40;
            var flashing = _flashAt >= 0 && now - _flashAt < 300;
            var dimming = now < 200;
            if (!scanning && !revealing && !flashing && !dimming) Untick();
        }

        private static double RevealMs(int lines) => 220 + Math.Min(lines, 40) * 9;

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth;
            var h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            var now = _clock.Elapsed.TotalMilliseconds;
            var accent = ScreenText.Vivid((TryFindResource("T.Accent") as SolidColorBrush)?.Color ?? Color.FromRgb(0x5B, 0x9B, 0xF8));
            var full = new Rect(0, 0, w, h);

            // Dim the frozen screen a little (more outside a drag), so the overlay reads as a mode, not a frozen PC.
            var settle = Animate ? Math.Clamp(now / 180, 0, 1) : 1;
            if (Selection is { } sel && sel.Width > 0 && sel.Height > 0)
            {
                var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(sel, 6, 6));
                dc.DrawGeometry(Fill(Colors.Black, 0.46), null, outside);
            }
            else dc.DrawRectangle(Fill(Colors.Black, 0.22 * settle), null, full);

            // While the text is being found: a soft band of light sweeps down the screen.
            if (_shownAt < 0 && Animate)
            {
                var y = (now % 1100) / 1100 * (h + 240) - 120;
                var band = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                band.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 0));
                band.GradientStops.Add(new GradientStop(Color.FromArgb(46, accent.R, accent.G, accent.B), 0.5));
                band.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1));
                dc.DrawRectangle(band, null, new Rect(0, y - 120, w, 240));
            }

            // The found lines light up from the top down.
            if (_shownAt >= 0)
            {
                for (var i = 0; i < _lineBoxes.Count; i++)
                {
                    var t = Animate ? Math.Clamp((now - _shownAt - Math.Min(i, 40) * 9) / 220, 0, 1) : 1;
                    if (t <= 0) continue;
                    var ease = 1 - Math.Pow(1 - t, 3);
                    var box = Grow(_lineBoxes[i], 3 + 3 * (1 - ease), 2);
                    dc.DrawRoundedRectangle(Fill(Colors.White, 0.10 * ease), null, box, Radius(box), Radius(box));
                }
            }

            if (_hover is { } hv && Selection is null)
            {
                var box = Grow(hv, 4, 3);
                dc.DrawRoundedRectangle(Fill(Colors.White, 0.12), new Pen(Fill(Colors.White, 0.55), 1), box, Radius(box), Radius(box));
            }

            foreach (var word in _pickedBoxes)
            {
                var box = Grow(word, 1.5, 1.5);
                dc.DrawRoundedRectangle(Fill(accent, 0.34), new Pen(Fill(accent, 0.75), 1), box, 3, 3);
            }

            if (Selection is { } s && s.Width > 0 && s.Height > 0)
            {
                dc.DrawRoundedRectangle(null, new Pen(Fill(accent, 0.95), 1.5), s, 6, 6);
                if (_pickedBoxes.Count > 0) DrawCount(dc, s, _pickedBoxes.Count, accent, w, h);
            }

            if (_flashAt >= 0)
            {
                var t = Animate ? Math.Clamp((now - _flashAt) / 260, 0, 1) : 0.4;
                var glow = Math.Sin(t * Math.PI);
                foreach (var word in _flash)
                {
                    var box = Grow(word, 2 + 3 * glow, 2 + 2 * glow);
                    dc.DrawRoundedRectangle(Fill(accent, 0.30 + 0.45 * glow), null, box, 4, 4);
                }
            }
        }

        private void DrawCount(DrawingContext dc, Rect s, int words, Color accent, double w, double h)
        {
            var label = new FormattedText(words == 1 ? "1 word" : $"{words} words", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(TextElementFamily(), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 11.5, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var pill = new Rect(0, 0, label.Width + 16, label.Height + 6);
            var x = Math.Clamp(s.Right - pill.Width, 4, w - pill.Width - 4);
            var y = s.Bottom + 6 + pill.Height < h ? s.Bottom + 6 : s.Top - pill.Height - 6;
            pill.Offset(x, Math.Max(4, y));
            dc.DrawRoundedRectangle(Fill(accent, 0.92), null, pill, pill.Height / 2, pill.Height / 2);
            dc.DrawText(label, new Point(pill.X + 8, pill.Y + 3));
        }

        private FontFamily TextElementFamily() => TryFindResource("F.Family") as FontFamily ?? new FontFamily("Segoe UI Variable Text, Segoe UI");

        private static Rect Grow(Rect r, double x, double y) { r.Inflate(x, y); return r; }

        private static double Radius(Rect r) => Math.Min(7, r.Height * 0.3);

        private static SolidColorBrush Fill(Color c, double opacity)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(opacity * 255, 0, 255), c.R, c.G, c.B));
            b.Freeze();
            return b;
        }
    }
}
