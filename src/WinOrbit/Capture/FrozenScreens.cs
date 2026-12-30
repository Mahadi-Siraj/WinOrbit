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

/// <summary>A picture of every screen as it is this moment, for the tools that work on a frozen screen.</summary>
internal static class FrozenScreens
{
    /// <summary>One picture for each screen; <c>Pointer</c> is true for the one the mouse pointer is on.</summary>
    internal static List<(MonitorInfo Mon, BitmapSource Shot, bool Pointer)> Take()
    {
        var all = new List<(MonitorInfo, BitmapSource, bool)>();
        int x = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), y = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
        int w = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), h = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
        if (w <= 0 || h <= 0) return all;
        var screens = Snapshot.CaptureScreens(x, y, w, h);
        Native.GetCursorPos(out var cursor);
        foreach (var mon in Monitors.All())
        {
            var part = new Int32Rect(mon.Bounds.Left - x, mon.Bounds.Top - y, mon.Bounds.Width, mon.Bounds.Height);
            if (part.X < 0 || part.Y < 0 || part.X + part.Width > w || part.Y + part.Height > h || part.Width <= 0 || part.Height <= 0) continue;
            var shot = new CroppedBitmap(screens, part);
            shot.Freeze();
            all.Add((mon, shot, cursor.X >= mon.Bounds.Left && cursor.X < mon.Bounds.Right && cursor.Y >= mon.Bounds.Top && cursor.Y < mon.Bounds.Bottom));
        }
        return all;
    }

    /// <summary>Only one of these tools is up at a time: close the lens and whichever other one is open.</summary>
    internal static void CloseOthers()
    {
        ReadingLens.CloseNow();
        if (TextGrab.Active) TextGrab.CloseAll();
        if (ColourPick.Active) ColourPick.CloseAll();
        if (ScreenCapture.Active) ScreenCapture.CloseAll();
    }

    private static int _turn;

    /// <summary>
    /// One overlay for each screen, the keyboard on the one under the pointer, once live glass is in the picture.
    /// False when nothing was opened because one of these tools was started during that wait, or <paramref name="stop"/> says not to.
    /// </summary>
    internal static async Task<bool> OpenAll<T>(List<T> open, Func<MonitorInfo, BitmapSource, T> make, Action<T> focused, Func<bool>? stop = null) where T : Window
    {
        var turn = ++_turn;
        if (Hub.LiveGlass is { } glass) await glass.ReadyForShot();
        if (turn != _turn || open.Count > 0 || stop?.Invoke() == true) return false;   // the shortcut twice in a row, or another tool's
        T? focus = null;
        foreach (var (mon, shot, pointer) in Take())
        {
            var overlay = make(mon, shot);
            open.Add(overlay);
            overlay.Show();
            if (pointer) focus = overlay;
        }
        focus ??= open.FirstOrDefault();
        if (focus is not null) focused(focus);
        return true;
    }

    internal static void CloseAll<T>(List<T> open, Func<bool> busy) where T : Window
    {
        foreach (var o in open.ToList()) o.Close();
        open.Clear();
        // The frozen screens are large pictures: give their memory back once they're gone.
        App.TrimMemorySoon(busy);
    }
}

/// <summary>A window over one screen for its frozen picture: no frame, on top, exactly the screen's size.</summary>
internal abstract class ScreenWindow : Window
{
    protected readonly MonitorInfo Mon;
    /// <summary>The screen's scaling: device pixels for each of Windows' own units.</summary>
    protected double Scale => Mon.Scale <= 0 ? 1 : Mon.Scale;
    private readonly int _pictureWidth;

    protected ScreenWindow(MonitorInfo mon, BitmapSource shot)
    {
        Mon = mon;
        _pictureWidth = shot.PixelWidth;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;          // layered windows draw reliably on every GPU driver
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = mon.Bounds.Left / Scale;
        Top = mon.Bounds.Top / Scale;
        Width = mon.Bounds.Width / Scale;
        Height = mon.Bounds.Height / Scale;
        Cursor = Cursors.Cross;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "F.Family");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        SourceInitialized += (_, _) => Place();
        Loaded += (_, _) => Place();   // again, after Windows has given the window its screen's DPI
    }

    /// <summary>Exactly over its screen, in device pixels, above everything else.</summary>
    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, Mon.Bounds.Left, Mon.Bounds.Top, Mon.Bounds.Width, Mon.Bounds.Height, Native.SWP_NOACTIVATE);
    }

    public void TakeFocus()
    {
        Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Focus();
    }

    /// <summary>Device pixels of the picture per DIP of this window.</summary>
    protected double PixelsPerDip => ActualWidth > 0 ? _pictureWidth / ActualWidth : 1;

    protected Point ToPixels(Point p) => new(p.X * PixelsPerDip, p.Y * PixelsPerDip);
}

/// <summary>One screen's frozen picture over the screen itself, with a hint in a corner the island leaves free.</summary>
internal abstract class FrozenWindow : ScreenWindow
{
    /// <summary>The picture; null once the window has closed.</summary>
    protected BitmapSource? Shot;
    protected readonly int ShotWidth, ShotHeight;
    /// <summary>The picture at the bottom, the hint on top; what a tool draws goes between.</summary>
    protected readonly Grid Room;
    private readonly Border _hint;
    private readonly StackPanel _hintBody = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    protected FrozenWindow(MonitorInfo mon, BitmapSource shot, string title, string name, string icon) : base(mon, shot)
    {
        Shot = shot;
        ShotWidth = shot.PixelWidth;
        ShotHeight = shot.PixelHeight;
        Title = "WinOrbit " + title;
        Background = Brushes.Black;
        System.Windows.Automation.AutomationProperties.SetName(this, name);

        var image = new Image { Source = shot, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);

        // The hint sits away from the island (at the bottom, above the taskbar, while the island is on the top edge).
        var bottom = ScreenText.HintAtBottom(Hub.Settings.Island.Enabled, Hub.Settings.Island.Edge);
        var taskbar = Math.Max(0, mon.Bounds.Bottom - mon.Work.Bottom) / Scale;
        var glyph = new TextBlock { Text = icon, FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var badge = new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 12, 0),
            Background = new SolidColorBrush(ScreenText.Vivid(Ui.Accent)),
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
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { badge, _hintBody } },
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.35, Color = Colors.Black },
        };
        _hint.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
        _hint.SetResourceReference(Border.BorderBrushProperty, "T.Rim");
        Content = Room = new Grid { Children = { image, _hint } };

        Loaded += (_, _) =>
        {
            if (Motion.Still) return;
            _hint.Opacity = 0;
            var lift = new TranslateTransform(0, _hint.VerticalAlignment == VerticalAlignment.Bottom ? 12 : -12);
            _hint.RenderTransform = lift;
            Motion.To(_hint, OpacityProperty, 1, 180);
            Motion.To(lift, TranslateTransform.YProperty, 0, 320, Motion.Spring);
        };
        Closed += (_, _) => Shot = null;
    }

    /// <summary>
    /// The hint's words. Keys in square brackets (<c>[Esc]</c>, <c>[Ctrl] [A]</c>) are drawn as keycaps, and a
    /// <c>·</c> becomes a quiet separator.
    /// </summary>
    protected void Say(string text)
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
}
