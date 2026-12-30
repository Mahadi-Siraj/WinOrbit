using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>
/// What shows on screen around a recording, and never in it (Windows leaves these windows out of every capture):
/// the 3-2-1 countdown, then viewfinder corners round the recorded area. When no island is showing, a small red
/// stop button sits above the area. The frame lets every click through.
/// </summary>
internal sealed class RecordFrame : Window
{
    private readonly MonitorInfo _mon;
    private readonly Int32Rect _area;   // the screen's own pixels
    private readonly Layer _layer;
    private StopPill? _stop;
    private bool _closed;

    public RecordFrame(MonitorInfo mon, Int32Rect area)
    {
        _mon = mon;
        _area = area;
        Title = "WinOrbit recording frame";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var scale = mon.Scale <= 0 ? 1 : mon.Scale;
        Left = mon.Bounds.Left / scale; Top = mon.Bounds.Top / scale;
        Width = mon.Bounds.Width / scale; Height = mon.Bounds.Height / scale;
        IsHitTestVisible = false;
        SetResourceReference(FontFamilyProperty, "F.Family");
        _layer = new Layer(this);
        Content = _layer;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.AddExStyle(hwnd, Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
            if (!Visible) Native.SetWindowDisplayAffinity(hwnd, Native.WDA_EXCLUDEFROMCAPTURE);
            Place();
        };
        // Windows resizes a window that lands on a screen with another scale.
        Loaded += (_, _) => Place();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        SizeChanged += (_, _) => _layer.InvalidateVisual();
        Closed += (_, _) => { _closed = true; _layer.Stop(); StopButton(); };
    }

    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, _mon.Bounds.Left, _mon.Bounds.Top, _mon.Bounds.Width, _mon.Bounds.Height, Native.SWP_NOACTIVATE);
    }

    /// <summary>
    /// The frame, countdown and stop pill stay out of every capture, this recording's included. Setting
    /// WINORBIT_DIAG_SHOW_FRAME=1 lets screen grabs see them, for testing how they look.
    /// </summary>
    private static readonly bool Visible = Environment.GetEnvironmentVariable("WINORBIT_DIAG_SHOW_FRAME") == "1";

    private Rect AreaDip()
    {
        var s = ActualWidth > 0 ? ActualWidth / _mon.Bounds.Width : 1 / (_mon.Scale <= 0 ? 1 : _mon.Scale);
        return new Rect(_area.X * s, _area.Y * s, _area.Width * s, _area.Height * s);
    }

    /// <summary>Counts 3, 2, 1 in the middle of the area. False when it was cancelled (the shortcut pressed again).</summary>
    public async Task<bool> CountdownAsync(Func<bool> cancelled)
    {
        for (var n = 3; n >= 1; n--)
        {
            _layer.Count(n);
            for (var waited = 0; waited < 1000; waited += 50)
            {
                if (cancelled() || !IsLoaded) { Close(); return false; }
                await Task.Delay(50);
            }
        }
        _layer.Count(0);
        return !cancelled();
    }

    /// <summary>The recording has started: corners round the area, and a stop button when there's no island to stop it from.</summary>
    public void Recording()
    {
        _layer.Count(0);
        _layer.Corners(true);
        StopButton();
        if (Hub.Island is not { } island) return;
        island.ShowingChanged += Look;
        Closed += (_, _) => island.ShowingChanged -= Look;
        // A moment later: an island that moves to another display is gone only until the next one is made.
        void Look() => Dispatcher.BeginInvoke(DispatcherPriority.Background, StopButton);
    }

    /// <summary>The stop button is there for as long as no island is.</summary>
    private void StopButton()
    {
        var needed = !_closed && !(Hub.Island?.Showing ?? false);
        if (needed == _stop is not null) return;
        if (needed)
        {
            _stop = new StopPill(_mon, _area.X + _area.Width / 2, AreaDip().Y - 44);
            _stop.Show();
        }
        else { _stop!.Close(); _stop = null; }
    }

    /// <summary>Draws the countdown and the corners; the frame itself is see-through.</summary>
    private sealed class Layer : FrameworkElement
    {
        private readonly RecordFrame _owner;
        private readonly Stopwatch _clock = new();
        private int _count;
        private double _countAt;
        private bool _corners, _ticking;

        public Layer(RecordFrame owner) { _owner = owner; IsHitTestVisible = false; _clock.Start(); }

        public void Count(int n) { _count = n; _countAt = _clock.Elapsed.TotalMilliseconds; Tick(); }
        public void Corners(bool on) { _corners = on; _countAt = _clock.Elapsed.TotalMilliseconds; Tick(); }
        public void Stop() { if (_ticking) { CompositionTarget.Rendering -= OnFrame; _ticking = false; } }

        private void Tick()
        {
            InvalidateVisual();
            if (_ticking || Motion.Still) return;
            _ticking = true;
            CompositionTarget.Rendering += OnFrame;
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            InvalidateVisual();
            if (_clock.Elapsed.TotalMilliseconds - _countAt > (_count > 0 ? 1000 : 400)) Stop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var a = _owner.AreaDip();
            var full = new Rect(0, 0, ActualWidth, ActualHeight);
            var t = !Motion.Still ? Math.Clamp((_clock.Elapsed.TotalMilliseconds - _countAt) / 1000, 0, 1) : 1;
            var red = Color.FromRgb(0xFF, 0x45, 0x3A);
            if (_count > 0)
            {
                // Dim round the area, so it's clear what will be recorded.
                var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(a, 8, 8));
                dc.DrawGeometry(Colors.Black.Solid(0.42), null, outside);
                dc.DrawRoundedRectangle(null, new Pen(Colors.White.Solid(0.8), 1.5), a, 8, 8);

                // A frosted disc with the number; it pops in, and a ring drains as the second passes.
                var c = new Point(a.X + a.Width / 2, a.Y + a.Height / 2);
                var pop = !Motion.Still ? Physics(Math.Clamp(t / 0.35, 0, 1)) : 1;
                var r = 62 * (0.82 + 0.18 * pop);
                dc.DrawEllipse(Color.FromRgb(0x14, 0x14, 0x18).Solid(0.72), new Pen(Colors.White.Solid(0.22), 1), c, r, r);
                var sweep = 1 - t;
                if (sweep > 0.001) dc.DrawGeometry(null, new Pen(red.Solid(0.95), 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Ring.Arc(c, r - 7, sweep));
                var text = new FormattedText(_count.ToString(), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(_owner.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 52 * (0.9 + 0.1 * pop), Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.PushOpacity(Math.Clamp(t / 0.15, 0, 1) * 0.6 + 0.4);
                dc.DrawText(text, new Point(c.X - text.Width / 2, c.Y - text.Height / 2));
                dc.Pop();
                return;
            }
            if (!_corners) return;
            var whole = a.Width >= ActualWidth - 2 && a.Height >= ActualHeight - 2;
            if (whole) return;   // the whole screen: the island (or the stop button) says it's recording
            // Viewfinder corners just outside the area.
            var len = Math.Min(22, Math.Min(a.Width, a.Height) / 4);
            var grow = !Motion.Still ? Physics(Math.Clamp(t / 0.4, 0, 1)) : 1;
            var pen = new Pen(red.Solid(0.95), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var o = 3.0;   // outside the edge, so they're never in the picture even without capture exclusion
            var l = len * grow;
            Corner(dc, pen, new Point(a.Left - o, a.Top - o), l, 1, 1);
            Corner(dc, pen, new Point(a.Right + o, a.Top - o), l, -1, 1);
            Corner(dc, pen, new Point(a.Left - o, a.Bottom + o), l, 1, -1);
            Corner(dc, pen, new Point(a.Right + o, a.Bottom + o), l, -1, -1);
        }

        private static void Corner(DrawingContext dc, Pen pen, Point p, double len, int dx, int dy)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(p.X + dx * len, p.Y), false, false);
                c.LineTo(p, true, true);
                c.LineTo(new Point(p.X, p.Y + dy * len), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        /// <summary>An ease-out with a slight overshoot, the shape of a lively spring.</summary>
        private static double Physics(double t) => 1 + 2.2 * Math.Pow(t - 1, 3) + 1.2 * Math.Pow(t - 1, 2);
    }

    /// <summary>A small red glass button with the time, for stopping a recording when no island is on screen.</summary>
    private sealed class StopPill : Window
    {
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(0.5) };
        private readonly TextBlock _time;

        /// <param name="centre">Where its middle goes, in the screen's own pixels from its left edge.</param>
        /// <param name="top">Its top, in DIPs from the screen's upper edge.</param>
        public StopPill(MonitorInfo mon, int centre, double top)
        {
            // In pixels: the screen it goes to may be scaled differently from the one it is born on.
            void Place()
            {
                var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, mon.Bounds.Left + centre - (int)(ActualWidth * dpi / 2),
                    mon.Bounds.Top + (int)(Math.Max(8, top) * dpi), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            Title = Lang.T("Stop recording");
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SetResourceReference(FontFamilyProperty, "F.Family");
            Cursor = Cursors.Hand;
            ToolTip = Lang.T("Stop recording");
            _time = new TextBlock { Text = "0:00", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
            var square = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2.5), Background = Brushes.White, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            var pill = new Border
            {
                CornerRadius = new CornerRadius(17), Padding = new Thickness(14, 8, 16, 8), Margin = new Thickness(12),
                Background = new SolidColorBrush(Color.FromArgb(0xEE, 0xE5, 0x30, 0x27)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { square, _time } },
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.4, Color = Colors.Black },
            };
            Content = pill;
            System.Windows.Automation.AutomationProperties.SetName(this, Lang.T("Stop recording"));
            Loaded += (_, _) => Place();
            DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);   // it has its new size only after this
            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                Native.AddExStyle(hwnd, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
                if (!Visible) Native.SetWindowDisplayAffinity(hwnd, Native.WDA_EXCLUDEFROMCAPTURE);
            };
            MouseLeftButtonUp += (_, _) => ScreenCapture.StopRecording();
            _timer.Tick += (_, _) => _time.Text = Fmt.Clock(ScreenCapture.Elapsed);
            _timer.Start();
            Closed += (_, _) => _timer.Stop();
        }
    }
}
