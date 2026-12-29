using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using WinOrbit.Interop;
using WinOrbit.Island;
using WinOrbit.Services;

namespace WinOrbit.Design;

/// <summary>
/// A window that fills the island's screen, for the Skylight and the dashboard: it keeps to that screen, looks again whenever
/// it may have come into view or gone out of it, and closes when its screen changes. (Music Mode can also be an ordinary
/// window, so it looks after itself.)
/// </summary>
public abstract class ScreenWindow : Window
{
    private protected readonly MonitorInfo _screen;
    private protected bool _closing;

    private protected ScreenWindow(string title, string name)
    {
        _screen = MusicMode.IslandScreen();
        Title = title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;      // as Music Mode: layered windows draw reliably on every driver
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        (Left, Top, Width, Height) = (_screen.Bounds.Left / _screen.Scale, _screen.Bounds.Top / _screen.Scale, _screen.Bounds.Width / _screen.Scale, _screen.Bounds.Height / _screen.Scale);
        SetResourceReference(FontFamilyProperty, "F.Family");
        AutomationProperties.SetName(this, name);
        Activated += (_, _) => Look();
        Deactivated += (_, _) => Look();
        StateChanged += (_, _) => Look();
        Hub.Power.ScreenChanged += OnOutside;
        Hub.Shell.DisplayChanged += OnDisplay;
        Hub.Foreground.ForegroundChanged += Look;
        Hub.Foreground.FullscreenChanged += Look;   // F11 changes no window
        Hub.Foreground.Looked += OnLooked;
    }

    /// <summary>Works out whether anyone can see this, and starts or stops what it does.</summary>
    private protected abstract void Look();

    /// <summary>Nothing on this screen lies in front of it.</summary>
    private protected bool InFront => IsActive || Hub.Foreground.ForegroundDevice != _screen.Device;

    /// <summary>Behind a full-screen or maximised app, minimised, or with the screen off, nobody sees it.</summary>
    private protected bool InView => IsVisible && WindowState != WindowState.Minimized && Hub.Power.IsScreenShowing && (InFront || !Hub.Foreground.IsFullscreen && !Behind(this, _screen));

    /// <summary>Whether another app's window, maximised for instance, covers all of <paramref name="window"/> but what lies under the taskbar.</summary>
    internal static bool Behind(Window window, MonitorInfo screen)
    {
        if (window.IsActive || window.Topmost || Hub.Foreground.DesktopForeground || Native.GetForegroundWindow() is not (var front and not 0)) return false;
        Native.GetWindowThreadProcessId(front, out var pid);
        return pid != (uint)Environment.ProcessId && Native.GetWindowRect(front, out var f) && Native.GetWindowRect(new WindowInteropHelper(window).Handle, out var mine) && Covers(f, mine, screen.Work);
    }

    internal static bool Covers(Native.RECT front, Native.RECT mine, Native.RECT work) =>
        front.Left <= Math.Max(mine.Left, work.Left) && front.Top <= Math.Max(mine.Top, work.Top) && front.Right >= Math.Min(mine.Right, work.Right) && front.Bottom >= Math.Min(mine.Bottom, work.Bottom);

    private bool _inView;

    /// <summary>The window in front can be maximised without another coming to the front.</summary>
    private void OnLooked()
    {
        if (InView == _inView) return;
        _inView = !_inView;
        Look();
    }

    private protected void Fill()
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

    private void OnOutside() => Dispatcher.BeginInvoke(Look);

    /// <summary>A screen came, went or changed: too much moved, so it goes.</summary>
    private void OnDisplay() => Dispatcher.BeginInvoke(() => { if (!_closing && Monitors.Find(_screen.Device) is var now && (now.Device != _screen.Device || !now.Bounds.Equals(_screen.Bounds))) Close(); });

    protected override void OnClosing(CancelEventArgs e) { base.OnClosing(e); _closing = !e.Cancel; }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Hub.Power.ScreenChanged -= OnOutside;
        Hub.Shell.DisplayChanged -= OnDisplay;
        Hub.Foreground.ForegroundChanged -= Look;
        Hub.Foreground.FullscreenChanged -= Look;
        Hub.Foreground.Looked -= OnLooked;
    }
}
