using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WinOrbit.Design;
using WinOrbit.Interop;

namespace WinOrbit.Island;

/// <summary>
/// What you drag out of the island, in your hand: a card that hangs from the pointer and swings as you move it. Let go
/// where it is wanted and it settles there; let go anywhere else and it flies back to where it came from, so you can
/// see which of the two happened. It is only a picture: Windows does the dragging, and clicks go through it.
/// Kept, hidden and idle, for the next time.
/// </summary>
internal sealed class HeldCard : Window
{
    private const double Box = 300, HangX = Box / 2, HangY = 96, Grip = 12;

    private readonly Grid _cards = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly RotateTransform _swing = new();
    private readonly ScaleTransform _size = new(1, 1);
    private readonly Stopwatch _watch = new();
    private Func<Native.POINT?> _hand = Pointer;
    private Point _at, _from, _home;
    private double _angle, _turning, _speed;
    private bool _held, _running;
    private Action? _back;   // what is still to be told that it is home again

    private static readonly DependencyProperty WayProperty = DependencyProperty.Register("Way", typeof(double), typeof(HeldCard), new PropertyMetadata(0.0));

    internal HeldCard()
    {
        Title = "WinOrbit held file";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        IsHitTestVisible = false;
        Width = Height = Box;
        var group = new TransformGroup { Children = { _size, _swing } };
        _size.CenterX = _swing.CenterX = HangX;
        _size.CenterY = _swing.CenterY = HangY;
        Content = new Canvas { Children = { new Grid { Width = Box, Height = Box, RenderTransform = group, Children = { _cards } } } };
        SourceInitialized += (_, _) => Native.AddExStyle(new WindowInteropHelper(this).Handle,
            Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
    }

    private static Native.POINT? Pointer() => Native.GetCursorPos(out var p) ? p : null;

    /// <param name="looks">What is on the cards; the first lies on top.</param>
    /// <param name="count">How many things are held.</param>
    /// <param name="home">The middle of the place they came from, in screen pixels.</param>
    /// <param name="hand">Where the hand is, for the preview; the pointer otherwise.</param>
    internal void PickUp(IReadOnlyList<FrameworkElement> looks, int count, Point home, Func<Native.POINT?>? hand = null)
    {
        Back();   // the one before may still be on its way
        _hand = hand ?? Pointer;
        if (looks.Count == 0 || _hand() is not { } p) return;
        _home = home;
        _held = true;
        _angle = _turning = _speed = 0;
        _at = new(p.X, p.Y);
        Springs.Stop(this, WayProperty);
        SetValue(WayProperty, 0.0);
        _cards.Children.Clear();
        for (var i = Math.Min(looks.Count, 3) - 1; i >= 0; i--) _cards.Children.Add(Card(looks[i], i));
        if (count > 1) _cards.Children.Add(Badge(count, looks[0]));
        _cards.BeginAnimation(OpacityProperty, null);
        _cards.Opacity = 1;
        if (!IsVisible) Show();
        Place();
        if (Motion.Intensity > 0.01)
        {
            Springs.Stop(_size, ScaleTransform.ScaleXProperty); Springs.Stop(_size, ScaleTransform.ScaleYProperty);
            _size.ScaleX = _size.ScaleY = 0.86;
            Grow(1, 0.3, 0.55);
        }
        else _size.ScaleX = _size.ScaleY = 1;
        Run(true);
    }

    private static Border Card(FrameworkElement look, int behind)
    {
        var card = new Border
        {
            Child = look, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(HangX - look.Width / 2 - 1, HangY - Grip, 0, 0),
            Effect = Shadow,
            RenderTransformOrigin = new Point(0.5, 0),
            RenderTransform = new RotateTransform(behind switch { 1 => 7, 2 => -6, _ => 0 }),
        };
        look.Margin = default;
        card.SetResourceReference(Border.BackgroundProperty, "T.Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        return card;
    }

    private static readonly DropShadowEffect Shadow = Frozen(new DropShadowEffect { BlurRadius = 22, ShadowDepth = 7, Direction = 270, Opacity = 0.38 });
    private static DropShadowEffect Frozen(DropShadowEffect e) { e.Freeze(); return e; }

    private static Border Badge(int count, FrameworkElement look)
    {
        var text = new TextBlock { Text = count > 99 ? "99+" : count.ToString(), FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, "T.OnAccent");
        var badge = new Border
        {
            Child = text, MinWidth = 22, Height = 22, CornerRadius = new CornerRadius(11), Padding = new Thickness(6, 0, 6, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(HangX + look.Width / 2 - 13, HangY - Grip - 9, 0, 0),
        };
        badge.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        return badge;
    }

    private void Grow(double to, double response, double damping)
    {
        Springs.To(_size, ScaleTransform.ScaleXProperty, to, response, damping);
        Springs.To(_size, ScaleTransform.ScaleYProperty, to, response, damping);
    }

    /// <summary>The button came up: it stays where it is until Windows says whether it was taken.</summary>
    internal void Hold() => _held = false;

    /// <param name="taken">Whether it was accepted where it was let go.</param>
    /// <param name="home">Runs when it is back in its place, or at once when it was taken.</param>
    internal void PutDown(bool taken, Action home)
    {
        _held = false;
        if (!IsVisible || !_running) { home(); return; }
        if (Motion.Intensity <= 0.01) { Gone(); home(); return; }
        if (taken)
        {
            home();
            Grow(0.62, 0.26, Springs.Smooth);
            Motion.To(_cards, OpacityProperty, 0, 170, null, Gone);
            return;
        }
        _from = _at;
        _back = home;
        Springs.To(this, WayProperty, 1, 0.42, 0.9, () => { Gone(); Back(); });
    }

    private void Back()
    {
        var back = _back;
        _back = null;
        back?.Invoke();
    }

    private void Gone()
    {
        if (_held) return;   // the next one is already in the hand
        Run(false);
        Hide();
        _cards.Children.Clear();
    }

    private void Run(bool on)
    {
        if (on == _running) return;
        _running = on;
        if (on) { _watch.Restart(); CompositionTarget.Rendering += Frame; }
        else CompositionTarget.Rendering -= Frame;
    }

    private void Frame(object? sender, EventArgs e)
    {
        var dt = Math.Min(_watch.Elapsed.TotalSeconds, 0.1);
        if (dt < 0.004) return;   // WPF can ask twice for one picture
        _watch.Restart();
        var before = _at;
        if (_held) { if (_hand() is { } p) _at = new(p.X, p.Y); }
        else if ((double)GetValue(WayProperty) is var way and > 0)
        {
            // Home in a small arc, so that it drops into its place rather than sliding there.
            var lift = Math.Sin(Math.Clamp(way, 0, 1) * Math.PI) * Math.Min(60, (_home - _from).Length * 0.15);
            _at = new(_from.X + (_home.X - _from.X) * way, _from.Y + (_home.Y - _from.Y) * way - lift);
        }
        if (Motion.Intensity > 0.01)
        {
            _speed = Physics.Velocity(_speed, _at.X - before.X, dt, 0.35);
            (_angle, _turning) = Physics.Swing(_angle, _turning, _speed / VisualTreeHelper.GetDpi(this).DpiScaleX, dt);
            _swing.Angle = _angle;
        }
        if (_at != before) Place();
    }

    /// <summary>The place it hangs from goes to the hand. On another display Windows changes the window's size itself.</summary>
    private void Place()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST,
            (int)Math.Round(_at.X - HangX * dpi.DpiScaleX), (int)Math.Round(_at.Y - HangY * dpi.DpiScaleY), 0, 0, Native.SWP_NOACTIVATE | Native.SWP_NOSIZE);
    }

    protected override void OnClosed(EventArgs e) { Run(false); base.OnClosed(e); }
}
