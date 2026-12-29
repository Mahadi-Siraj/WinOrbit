using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Windows.Graphics.Capture;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>
/// "Magnifying lens". A round glass leaves the island, flies to the pointer and stays with it, showing the live screen
/// underneath enlarged. Its middle is exactly where the pointer is and clicks go through it, so the apps below work as
/// always. Ctrl and the wheel change how much it enlarges, Ctrl + Shift and the wheel how big it is; Esc sends it home.
/// </summary>
public static class ReadingLens
{
    internal const string Icon = "\uE8A3";
    private static LensWindow? _open;
    private static bool _starting;

    public static bool Active => _open is not null;

    /// <summary>The shortcut: opens the lens, or sends it home.</summary>
    public static async void Toggle()
    {
        if (_open is { } open) { open.Leave(); return; }
        if (_starting) return;
        _starting = true;
        try
        {
            if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException("This version of Windows can't show the screen to apps.");
            var pointer = LensWindow.Pointer();
            var screen = Monitors.FromPoint((int)pointer.X, (int)pointer.Y);
            var home = Hub.Island?.Windows.FirstOrDefault(w => w.Device == screen.Device)?.CapsuleCentre();
            var lens = new LensWindow(screen, home);
            _beginning = lens;
            await lens.Begin();
            _open = lens;
        }
        catch (Exception) when (_beginning is null && !App.Exiting) { }   // CloseNow: another screen tool took its place
        catch (Exception ex)
        {
            Log.Error("Magnifying lens", ex);
            Hub.Island?.Peek(Glyph.Warning, Lang.T("The lens couldn't open"));
        }
        finally { (_starting, _beginning) = (false, null); }
    }

    private static LensWindow? _beginning;

    /// <summary>Open after <paramref name="ms"/>, so a menu or the launcher that asked for it has gone from the screen first.</summary>
    public static void ToggleSoon(int ms = 220)
    {
        Ui.After(ms, Toggle);
    }

    /// <summary>Gone at once: another screen tool is opening, or WinOrbit is closing.</summary>
    internal static void CloseNow()
    {
        _open?.Close();
        if (_beginning is not { } lens) return;
        _beginning = null;
        lens.Close();
    }

    internal static void Forget(LensWindow lens)
    {
        if (_open != lens) return;
        _open = null;
        App.TrimMemorySoon(() => Active);
    }
}

/// <summary>The sums behind the lens, in pixels of the screen.</summary>
internal static class LensMath
{
    internal const double LeastZoom = 1.5, MostZoom = 8, LeastSize = 180, MostSize = 420, SizeStep = 30;
    /// <summary>How long the flight from the island takes, and the shorter one home.</summary>
    internal const double Out = 0.46, Home = 0.26;

    internal static double Zoom(double zoom) => double.IsFinite(zoom) ? Math.Clamp(zoom, LeastZoom, MostZoom) : 2.5;
    internal static double Size(double size) => double.IsFinite(size) ? Math.Clamp(size, LeastSize, MostSize) : 300;

    /// <summary>The next zoom for a turn of the wheel: each notch the same step to the eye, and a touchpad's small part of a notch its part of it.</summary>
    internal static double Turn(double zoom, int delta) => Zoom(zoom * Math.Pow(1.2, delta / 120.0));
    internal static double Grow(double size, int delta) => Size(size + delta / 120.0 * SizeStep);

    /// <summary>The square of the screen a lens this wide (<paramref name="across"/>) shows with its middle at <paramref name="at"/>, and the whole pixels to fetch for it.</summary>
    internal static (Rect View, Int32Rect Pixels) Under(Point at, double across, double zoom)
    {
        var side = across / zoom;
        double left = at.X - side / 2, top = at.Y - side / 2;
        int x = (int)Math.Floor(left), y = (int)Math.Floor(top), n = Fetched(across, zoom);
        return (new Rect(left - x, top - y, side, side), new Int32Rect(x, y, n, n));
    }

    /// <summary>One pixel more than the view, which rarely starts on a whole one.</summary>
    internal static int Fetched(double across, double zoom) => (int)Math.Ceiling(across / zoom) + 1;

    /// <summary>Where along the way (0..1) after this share of the time: off quickly, in gently, with a touch too far on the way out.</summary>
    internal static double Flight(double share, bool home)
    {
        share = Math.Clamp(share, 0, 1);
        if (home) return Physics.Smooth(share);
        var back = share - 1;
        return 1 + 1.9 * back * back * back + 0.9 * back * back;
    }

    /// <summary>The way between the island and the pointer, bowed a little to the side so that it is thrown and not dragged.</summary>
    internal static Point Way(Point from, Point to, double along)
    {
        var line = to - from;
        var bow = Math.Sin(Math.PI * Math.Clamp(along, 0, 1)) * 0.12;
        return from + line * along + new Vector(-line.Y, line.X) * bow;
    }

    internal static string Says(double zoom) => zoom.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + "×";
}

internal sealed class LensWindow : Window
{
    // The rim: how wide the rounded part is and how far beyond the glass it gathers in; the margin holds shadow and label.
    private const double Bevel = 30, Reach = 22, Split = 0.09, Rim = 0.75, Around = 46;
    private static readonly double Pad = Math.Ceiling(Reach * (1 + LiquidLensEffect.MaxFlex) * (1 + Split)) + 2;
    private const int EscId = 1;

    /// <summary>Where the pointer is. Replaced only by the offline picture tests.</summary>
    internal static Func<Point> Pointer { get; set; } = () => Native.GetCursorPos(out var p) ? new(p.X, p.Y) : default;

    private readonly Ellipse _glass = new();
    private readonly Ellipse _shade = new() { IsHitTestVisible = false };
    private readonly ImageBrush _picture = new() { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
    private readonly Rectangle _sheet = new();
    private readonly Grid _drop = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new(0.5, 0.5) };
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly Border _label;
    private readonly TextBlock _says;
    private readonly FrameLoop _frames;
    private readonly DispatcherTimer _look;      // in case Windows dropped the hook, and to keep on top
    private readonly DispatcherTimer _hush = new() { Interval = TimeSpan.FromSeconds(1.4) };
    private readonly Point? _home;
    private LiquidLensEffect? _lens;
    private LensFeed? _feed;
    private MonitorInfo _screen;
    private WriteableBitmap? _bitmap;
    private byte[] _fresh = [], _shown = [];
    private Int32Rect _shownPixels;
    private (Point At, double Zoom, double Size, Rect View, Int32Rect Pixels)? _asked;
    private IntPtr _hwnd, _hook;
    private Native.LowLevelMouseProc? _proc;
    private Point _at, _pointer, _from;
    private double _zoom, _size, _wantZoom, _wantSize, _along, _flex, _time;
    private long _seen = -1;
    private bool _leaving, _arrived, _closed, _switching;
    private readonly DispatcherTimer _again = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(66) };
    private long _changed;   // when the glass last showed something new

    private static CaptureSettings Options => Hub.Settings.Capture;

    internal LensWindow(MonitorInfo screen, Point? home)
    {
        _screen = screen; _home = home;
        _zoom = _wantZoom = LensMath.Zoom(Options.LensZoom);
        _size = _wantSize = LensMath.Size(Options.LensSize);
        Title = Lang.T("Magnifying lens");
        AutomationProperties.SetName(this, Lang.T("Magnifying lens"));
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Focusable = false; IsHitTestVisible = false; Topmost = true;
        Left = Top = -32000; Width = Height = _size + Around * 2;

        RenderOptions.SetBitmapScalingMode(_sheet, BitmapScalingMode.HighQuality);
        _sheet.Fill = _picture;
        _shade.Margin = new Thickness(-Around * 0.6);
        _drop.RenderTransform = _scale;
        _drop.Children.Add(_shade);
        _drop.Children.Add(_sheet);
        _drop.Children.Add(_glass);
        _says = Ui.Text("", "Text.Caption", 12.5, FontWeights.SemiBold, "T.Text");
        _label = new Border { Child = _says, CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 4, 11, 5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, BorderThickness = new Thickness(1), Opacity = 0 };
        _label.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
        _label.SetResourceReference(Border.BorderBrushProperty, "T.Rim");
        Content = new Grid { Children = { _drop, _label } };

        _frames = new FrameLoop(Step, full: true);
        _look = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _look.Tick += (_, _) =>
        {
            if (Pointer() != _pointer) Wake();
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        };
        _again.Tick += (_, _) => { _again.Stop(); Wake(); };
        _hush.Tick += (_, _) => { _hush.Stop(); Motion.To(_label, OpacityProperty, 0, 220); };
        Closed += (_, _) => End();
    }

    /// <summary>Open the window unseen, start the picture of the screen, and set off once the first one is here.</summary>
    internal async Task Begin()
    {
        try
        {
            Show();
            _hwnd = new WindowInteropHelper(this).Handle;
            Native.AddExStyle(_hwnd, Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
            // Or the lens would see itself in the screen it enlarges, for ever.
            if (!Native.SetWindowDisplayAffinity(_hwnd, Native.WDA_EXCLUDEFROMCAPTURE)) throw new InvalidOperationException("Windows wouldn't keep the lens out of its own picture.");
            if (LiquidLensEffect.Usable(this)) _sheet.Effect = _lens = new LiquidLensEffect { Light = new Point4D(-0.5, -0.87, 0, Split) };
            else _glass.Stroke = Brushes.White;
            _feed = await Open(_screen);
            for (var i = 0; _feed.Pictures == 0 && i < 100; i++) await Task.Delay(10);
            if (_closed) throw new InvalidOperationException("The lens was closed while it opened.");
            if (_feed.Pictures == 0) throw new TimeoutException("Windows sent no picture of the screen.");
        }
        catch { Close(); _feed?.Dispose(); throw; }

        _pointer = Pointer();
        _from = _home ?? _pointer;
        _at = Motion.Still ? _pointer : _from;
        _arrived = Motion.Still;
        _along = Motion.Still ? 1 : 0;
        Dress();
        HwndSource.FromHwnd(_hwnd)?.AddHook(OnMessage);
        Native.RegisterHotKey(_hwnd, EscId, 0, Native.VK_ESCAPE);
        _proc = OnMouse;   // in a field, so that it outlives the hook
        _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
        if (Hub.Power is { } power) power.ScreenChanged += OnScreen;
        _look.Start();
        Say(Lang.T("Ctrl + wheel zooms · Esc closes"), 2.6);
        Wake();
    }

    private Task<LensFeed> Open(MonitorInfo screen)
    {
        var side = LensMath.Fetched((LensMath.MostSize + Pad * 2) * screen.Scale, LensMath.LeastZoom);
        return Task.Run(() => new LensFeed(screen, side, () => Dispatcher.BeginInvoke(DispatcherPriority.Render, Arrived), ex => Dispatcher.BeginInvoke(() => Lost(ex))));
    }

    private void Lost(Exception? ex)
    {
        if (_closed) return;
        if (ex is not null) { Log.Error("Magnifying lens", ex); Hub.Island?.Peek(Glyph.Warning, Lang.T("The lens had to close")); }
        Close();
    }

    private void OnScreen() => Dispatcher.BeginInvoke(() => { if (Hub.Power?.IsScreenShowing == false) Close(); });

    /// <summary>Fly home and close.</summary>
    internal void Leave()
    {
        if (_leaving || _closed) return;
        if (Motion.Still) { Close(); return; }
        _leaving = true; _arrived = false; _time = 0;
        _from = _at;
        Motion.To(_label, OpacityProperty, 0, 90);
        Wake();
    }

    private void Wake() { if (!_closed) _frames.Run(true); }

    /// <summary>
    /// The screen changed somewhere. While the glass itself has shown the same for a while (a video or a moving wallpaper
    /// plays elsewhere), it looks fifteen times a second; as soon as something under it changes, at every frame again.
    /// </summary>
    private void Arrived()
    {
        if (_closed || _frames.Running) return;
        if (Calm) _again.Start(); else Wake();
    }

    private bool Calm => Environment.TickCount64 - _changed > 500;

    // ------------------------------------------------------------------ every frame, while something moves

    private void Step(double dt)
    {
        var feed = _feed;
        if (_closed || feed is null) return;
        try
        {
            Take(feed);
            _pointer = Pointer();
            var before = _at;
            _time += dt;
            if (_leaving)
            {
                var share = _time / LensMath.Home;
                _along = 1 - LensMath.Flight(share, true);
                _at = LensMath.Way(_home ?? _from, _from, _along);
                if (share >= 1) { Close(); return; }
            }
            else if (!_arrived)
            {
                var share = _time / LensMath.Out;
                _along = LensMath.Flight(share, false);
                _at = LensMath.Way(_from, _pointer, _along);
                _arrived = share >= 1;
            }
            else _at = Motion.Still || (_pointer - _at).Length < 0.4 ? _pointer : _at + (_pointer - _at) * (1 - Math.Exp(-dt / 0.026));   // a breath behind the hand

            _zoom = Settle(_zoom, _wantZoom, dt, 0.002);
            _size = Settle(_size, _wantSize, dt, 0.2);
            var speed = dt > 0 ? (_at - before).Length / dt / _screen.Scale : 0;
            var flex = Motion.Still ? 0 : Math.Clamp((speed - 300) / 3200, 0, LiquidLensEffect.MaxFlex);
            _flex = Math.Abs(flex - _flex) < 0.004 ? flex : _flex + (flex - _flex) * (1 - Math.Exp(-dt / 0.07));

            Follow();
            var pictures = feed.Pictures;
            var under = Ask();
            var rests = _arrived && !_leaving && _at == _pointer && _zoom == _wantZoom && _size == _wantSize && _flex == flex && Same(under);
            if (_asked is null && rests && Calm && _looked) { _looked = false; _frames.Run(false); if (pictures != _seen) _again.Start(); }
            else if (_asked is null && (pictures != _seen || under.Pixels != _shownPixels || !Same(under)))
            {
                feed.Ask(under.Pixels);
                _asked = under;
                _seen = pictures;
                Take(feed);
            }
            else if (_asked is null && rests) _frames.Run(false);
        }
        catch (Exception ex) { Lost(ex); }
    }

    private static double Settle(double from, double to, double dt, double near) =>
        Motion.Still || Math.Abs(to - from) < near ? to : from + (to - from) * (1 - Math.Exp(-dt / 0.06));

    private double Across(double size) => (size + (_lens is null ? 0 : Pad * 2)) * _screen.Scale;

    private (Point At, double Zoom, double Size, Rect View, Int32Rect Pixels) Ask()
    {
        var (view, pixels) = LensMath.Under(new Point(_at.X - _feed!.Screen.Bounds.Left, _at.Y - _feed.Screen.Bounds.Top), Across(_size), _zoom);
        return (_at, _zoom, _size, view, pixels);
    }

    private (Point At, double Zoom, double Size, Rect View, Int32Rect Pixels) _now;
    private double _nowAlong = -1, _nowFlex = -1;
    private bool _looked;   // under the glass, since the frames were started
    private bool Same((Point At, double Zoom, double Size, Rect View, Int32Rect Pixels) under) => under == _now && _along == _nowAlong && _flex == _nowFlex;

    /// <summary>Show what was asked for, in the place it was asked for, once the graphics card has it.</summary>
    private void Take(LensFeed feed)
    {
        if (_asked is not { } a) return;
        var n = a.Pixels.Width;
        var bytes = n * n * 4;
        if (_fresh.Length < bytes) { _fresh = new byte[bytes]; _shown = new byte[bytes]; _shownPixels = default; }
        if (!feed.TryTake(_fresh)) return;
        _asked = null;
        _looked = true;
        if (_bitmap is null || _bitmap.PixelWidth < n)
        {
            var side = Math.Max(n, LensMath.Fetched(Across(LensMath.MostSize), LensMath.LeastZoom));
            _bitmap = new WriteableBitmap(side, side, 96, 96, PixelFormats.Bgr32, null);
            _picture.ImageSource = _bitmap;
            _shownPixels = default;
        }
        if (a.Pixels != _shownPixels || !_fresh.AsSpan(0, bytes).SequenceEqual(_shown.AsSpan(0, bytes)))
        {
            _bitmap.WritePixels(new Int32Rect(0, 0, n, n), _fresh, n * 4, 0);
            (_fresh, _shown) = (_shown, _fresh);
            _shownPixels = a.Pixels;
            _changed = Environment.TickCount64;
        }
        if (Same(a)) return;
        (_now, _nowAlong, _nowFlex) = (a, _along, _flex);
        _picture.Viewbox = a.View;
        var grown = 0.16 + 0.84 * _along;
        _scale.ScaleX = _scale.ScaleY = Math.Max(0.02, grown);
        _drop.Opacity = Math.Clamp(_along * 4, 0, 1);
        if (_drop.Width != a.Size) Dress(a.Size);
        if (_lens is not null) _lens.Lens = new Point4D(Reach, _flex, Rim, 0);
        var across = (a.Size + Around * 2) * _screen.Scale;
        // Near the foot of the screen the label would be cut off: it moves to the top of the glass.
        _label.VerticalAlignment = a.At.Y + across / 2 > _screen.Bounds.Bottom ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        Native.SetWindowPos(_hwnd, IntPtr.Zero, (int)Math.Round(a.At.X - across / 2), (int)Math.Round(a.At.Y - across / 2), (int)Math.Round(across), (int)Math.Round(across),
            Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
    }

    private void Dress(double? size = null)
    {
        var d = size ?? _size;
        _drop.Width = _drop.Height = d;
        if (_lens is not null)
        {
            _lens.Shape = new Point4D(d, d, Bevel, 0);
            _lens.Radii = new Point4D(d / 2, d / 2, d / 2, d / 2);
            _lens.Pad = new Point4D(Pad, Pad, Pad, Pad);
        }
        else
        {
            // No graphics card to bend the rim: a plain round window with a bright edge.
            _sheet.RadiusX = _sheet.RadiusY = d / 2;
            _glass.StrokeThickness = 1.5;
        }
        var edge = d / (d + Around * 1.2);
        _shade.Fill = new RadialGradientBrush(new GradientStopCollection
        {
            new(Colors.Transparent, edge - 0.03), new(Color.FromArgb(0x5A, 0, 0, 0), edge - 0.005), new(Color.FromArgb(0x24, 0, 0, 0), edge + (1 - edge) * 0.35), new(Colors.Transparent, 1)
        });
    }

    /// <summary>The pointer went to another screen: its picture takes over as soon as it is there.</summary>
    private async void Follow()
    {
        if (_switching || _leaving || !_arrived) return;
        var screen = Monitors.FromPoint((int)_at.X, (int)_at.Y);
        if (screen.Device == _screen.Device) return;
        _switching = true;
        LensFeed? next = null;
        try
        {
            next = await Open(screen);
            for (var i = 0; next.Pictures == 0 && i < 100 && !_closed; i++) await Task.Delay(10);
            if (_closed) { next.Dispose(); return; }
            _feed?.Dispose();
            (_feed, _screen, _asked, _bitmap, _seen, _shownPixels) = (next, screen, null, null, -1, default);
            Wake();
        }
        catch (Exception ex) { next?.Dispose(); Lost(ex); }
        finally { _switching = false; }
    }

    // ------------------------------------------------------------------ keys and the wheel

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && wParam.ToInt64() == EscId) { Leave(); handled = true; }
        return IntPtr.Zero;
    }

    // In WinOrbit's own process, and only while the lens is open; everything but Ctrl and the wheel is passed straight on.
    private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            try
            {
                if ((int)wParam == Native.WM_MOUSEWHEEL && !_leaving && Native.GetAsyncKeyState(Native.VK_CONTROL) < 0)
                {
                    var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                    Turn((short)((data.MouseData >> 16) & 0xFFFF), Native.GetAsyncKeyState(Native.VK_SHIFT) < 0);
                    return new IntPtr(1);
                }
                Wake();
            }
            catch (Exception ex) { Log.WarnOnce("Lens wheel", ex); }
        }
        return Native.CallNextHookEx(_hook, code, wParam, lParam);
    }

    internal void Turn(int delta, bool size)
    {
        if (size) { _wantSize = LensMath.Grow(_wantSize, delta); Options.LensSize = Math.Round(_wantSize); }
        else { _wantZoom = LensMath.Turn(_wantZoom, delta); Options.LensZoom = Math.Round(_wantZoom, 1); Say(LensMath.Says(_wantZoom), 1.1); }
        Wake();
    }

    private void Say(string text, double seconds)
    {
        _says.Text = text;
        _hush.Stop();
        _hush.Interval = TimeSpan.FromSeconds(seconds);
        _hush.Start();
        Motion.To(_label, OpacityProperty, 1, 140);
    }

    private void End()
    {
        if (_closed) return;
        _closed = true;
        _frames.Run(false);
        _look.Stop();
        _hush.Stop();
        _again.Stop();
        if (_hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
        if (Hub.Power is { } power) power.ScreenChanged -= OnScreen;
        _feed?.Dispose();
        _feed = null;
        _picture.ImageSource = null;
        Hub.Store.Save();   // the zoom and size it was left at
        ReadingLens.Forget(this);
    }
}
