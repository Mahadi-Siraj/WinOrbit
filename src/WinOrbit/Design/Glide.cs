using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>
/// The mouse wheel for every scrolling part of WinOrbit. A turn of the wheel sets a place to go to and the page glides
/// there; more turns move that place and keep the speed. While a page moves, its cards trail behind it, the further from
/// the pointer the more, so they spread and close up again as if on springs; pushed past an end, the page gives a little.
/// It draws only while something moves. Under Reduced Motion the page goes straight to its place.
/// </summary>
internal sealed class Glide
{
    /// <summary>How far one of the wheel's lines goes, how far cards trail at most, and how far a page gives at its ends (px).</summary>
    internal const double Line = 34, MostTrail = 13, MostGive = 20;
    /// <summary>A viewer that was just turned keeps the wheel at its end; after this long the one around it takes over.</summary>
    private const int KeepMs = 400;
    private const double Period = 0.34, FinePeriod = 0.14;

    private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached("Glide", typeof(Glide), typeof(Glide));

    private readonly ScrollViewer _view;
    private readonly FrameLoop _loop;
    private readonly List<(FrameworkElement Card, TranslateTransform Move, double Top)> _cards = [];
    private double _at, _speed, _to, _asked, _trail, _give, _giveSpeed, _pointer, _period = Period;
    private long _turned;
    private bool _gliding;

    private Glide(ScrollViewer view)
    {
        _view = view;
        _loop = new FrameLoop(Frame, full: true);
        view.Unloaded += (_, _) => Stop();
        view.IsVisibleChanged += (_, _) => { if (!view.IsVisible) Stop(); };
    }

    /// <summary>Call once, before the first window.</summary>
    internal static void Install() =>
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(OnWheel));

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var view = (ScrollViewer)sender;
        if (e.Handled || e.Delta == 0 || view.CanContentScroll && view.ScrollableHeight > 0) return;   // lists that scroll by item keep WPF's way
        e.Handled = true;
        if (view.ScrollableHeight > 0 && view.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled)
        {
            if (view.GetValue(StateProperty) is not Glide glide) view.SetValue(StateProperty, glide = new Glide(view));
            if (glide.Turn(e.Delta)) return;
        }
        // WPF's own handler would keep a turn that moves nothing. Hand it to whatever is around.
        if (VisualTreeHelper.GetParent(view) is UIElement around)
            around.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = around });
    }

    /// <summary>How far a turn goes. The size of a notch follows Windows' own setting (-1 = a page at a time).</summary>
    internal static double Distance(int delta, int lines, double viewport)
    {
        var most = viewport * 0.85;
        return -delta / 120.0 * (lines < 0 ? most : Math.Min(lines * Line, most));
    }

    private bool Turn(int delta)
    {
        var now = Environment.TickCount64;
        var end = _view.ScrollableHeight;
        if (!_gliding) (_at, _to) = (_view.VerticalOffset, _view.VerticalOffset);
        var wanted = _to + Distance(delta, SystemParameters.WheelScrollLines, _view.ViewportHeight);
        var to = Math.Clamp(wanted, 0, end);
        var past = wanted - to;
        if (Math.Abs(to - _to) < 0.5 && Math.Abs(past) > 0 && now - _turned > KeepMs && Around(_view)) return false;
        _turned = now;
        _to = to;
        if (Motion.Intensity <= 0.01) { Stop(); _view.ScrollToVerticalOffset(to); return true; }

        // A touchpad sends many small turns that are smooth already: follow those closely.
        _period = Math.Abs(delta) < 120 ? FinePeriod : Period;
        _pointer = Mouse.GetPosition(_view).Y;
        if (past != 0) _giveSpeed = Math.Clamp(_giveSpeed - past * 3, -420, 420);
        if (!_gliding)
        {
            _gliding = true;
            _asked = _at;
            _speed = 0;
        }
        FindCards();
        _loop.Run(true);
        return true;
    }

    private static bool Around(DependencyObject view)
    {
        for (var up = VisualTreeHelper.GetParent(view); up is not null; up = VisualTreeHelper.GetParent(up))
            if (up is ScrollViewer { ScrollableHeight: > 0 }) return true;
        return false;
    }

    private void Frame(double dt)
    {
        // Something else moved the page: its bar, a key, a finger, or a page that opened at its top.
        if (_gliding && Math.Abs(_view.VerticalOffset - _asked) > 1.5) { _gliding = false; _speed = 0; }
        if (_gliding)
        {
            _to = Math.Min(_to, _view.ScrollableHeight);
            Springs.Advance(ref _at, ref _speed, _to, 2 * Math.PI / (_period * Motion.TimeScale), 1, dt);
            if (Math.Abs(_at - _to) < 0.3 && Math.Abs(_speed) < 8) { (_at, _speed) = (_to, 0); _gliding = false; }
            _asked = Math.Clamp(_at, 0, _view.ScrollableHeight);
            _view.ScrollToVerticalOffset(_asked);
        }
        _trail = FrameLoop.Follow(_trail, Trail(_speed), dt, 0.09, 0.09);
        Springs.Advance(ref _give, ref _giveSpeed, 0, 2 * Math.PI / 0.36, 1, dt);
        _give = Math.Clamp(_give, -MostGive, MostGive);
        if (!_gliding && Math.Abs(_trail) < 0.1 && Math.Abs(_give) < 0.1 && Math.Abs(_giveSpeed) < 2) { Stop(); return; }

        var height = Math.Max(1, _view.ViewportHeight);
        foreach (var (card, move, top) in _cards)
            move.Y = Lag(top - _view.VerticalOffset, card.ActualHeight, _pointer, height) * _trail + _give;
    }

    /// <summary>How far the furthest cards are behind at a speed (px a second): soon noticeable, never more than <see cref="MostTrail"/>.</summary>
    internal static double Trail(double speed) => MostTrail * Math.Tanh(speed / 1500);

    /// <summary>A card's share of the trail: none under the pointer, all of it a screen away.</summary>
    internal static double Lag(double top, double height, double pointer, double viewport)
    {
        var away = pointer < top ? top - pointer : pointer > top + height ? pointer - top - height : 0;
        return Math.Min(1, away / viewport);
    }

    private void FindCards()
    {
        if (_cards.Count > 0) return;
        DependencyObject? inside = _view.Content as DependencyObject;
        while (inside is ContentControl or Decorator) inside = inside is Decorator d ? d.Child : (inside as ContentControl)!.Content as DependencyObject;
        if (inside is not (StackPanel or WrapPanel)) return;
        foreach (UIElement child in ((Panel)inside).Children)
        {
            // One that is moving for a reason of its own is left alone.
            if (child is not FrameworkElement { Visibility: Visibility.Visible } card || card.RenderTransform != Transform.Identity) continue;
            var top = card.TranslatePoint(default, _view).Y + _view.VerticalOffset;
            var move = new TranslateTransform();
            card.RenderTransform = move;
            _cards.Add((card, move, top));
        }
    }

    private void Stop()
    {
        _loop.Run(false);
        foreach (var (card, move, _) in _cards) if (card.RenderTransform == move) card.ClearValue(UIElement.RenderTransformProperty);
        _cards.Clear();
        _gliding = false;
        _speed = _trail = _give = _giveSpeed = 0;
    }
}
