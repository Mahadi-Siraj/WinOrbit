using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Shell;

/// <summary>
/// "Show me around": a light that moves over the settings window from one thing to the next, saying in a sentence what
/// each is for, with a button that does it for real. Offered once, at the end of the setup, and from Settings whenever.
/// </summary>
internal sealed class Tour : Grid
{
    /// <param name="Target">What the light rests on; null for something outside this window.</param>
    internal sealed record Stop(string Glyph, string Title, string Text, string Keys, Func<FrameworkElement?>? Target, string? TryLabel = null, Action? Try = null);

    private const double CardWidth = 336, Gap = 18;

    private static readonly DependencyProperty TravelProperty = DependencyProperty.Register("Travel", typeof(double), typeof(Tour), new PropertyMetadata(1.0, (d, _) => ((Tour)d).Draw()));

    private readonly IReadOnlyList<Stop> _stops;
    private readonly Action _done;
    private readonly RectangleGeometry _all = new(), _hole = new() { RadiusX = 18, RadiusY = 18 };
    private readonly Border _ring = new() { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    private readonly Border _card = new() { Width = CardWidth, CornerRadius = new CornerRadius(20), Padding = new Thickness(20, 18, 20, 16), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private Rect _from, _to;
    private int _at;

    internal Tour(IReadOnlyList<Stop> stops, Action done)
    {
        _stops = stops;
        _done = done;
        AutomationProperties.SetName(this, Lang.T("Show me around"));
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(this, KeyboardNavigationMode.Cycle);
        var dim = new CombinedGeometry(GeometryCombineMode.Exclude, _all, _hole);
        Children.Add(new System.Windows.Shapes.Path { Data = dim, Fill = new SolidColorBrush(Color.FromArgb(0xB8, 0, 0, 0)) });
        Children.Add(new Border { Background = Brushes.Transparent });   // the window underneath waits; only the card answers
        _ring.SetResourceReference(Border.BorderBrushProperty, "T.Accent");
        Children.Add(_ring);
        _card.SetResourceReference(Border.BackgroundProperty, "T.Popup");
        _card.SetResourceReference(Border.BorderBrushProperty, "T.StrokeStrong");
        Children.Add(_card);
        SizeChanged += (_, _) => { _from = _to = Spot(); Draw(); };
        PreviewKeyDown += OnKey;
        Loaded += (_, _) => Go(0);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: End(); break;
            case Key.Right or Key.PageDown: Go(_at + 1); break;
            case Key.Left or Key.PageUp: Go(_at - 1); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Go(int index)
    {
        if (index < 0) return;
        if (index >= _stops.Count) { End(); return; }
        _at = index;
        _from = Between(_from, _to, (double)GetValue(TravelProperty));
        _to = Spot();
        if (_from.Width <= 0) _from = _to;
        Fill();
        Springs.Stop(this, TravelProperty);
        SetValue(TravelProperty, 0.0);
        Springs.To(this, TravelProperty, 1, 0.5, 0.86);
        Motion.Enter(_card, 8, 240);
    }

    private void End()
    {
        Springs.Stop(this, TravelProperty);
        _done();
    }

    private Rect Spot()
    {
        if (_at >= _stops.Count || _stops[_at].Target?.Invoke() is not { IsVisible: true } el || Window.GetWindow(el) != Window.GetWindow(this)) return Rect.Empty;
        el.BringIntoView();
        el.UpdateLayout();
        var box = el.TransformToVisual(this).TransformBounds(new Rect(el.RenderSize));
        box.Inflate(5, 5);
        return box;
    }

    /// <summary>Where the light is on its way; a stop without a place in the window closes it down where it was.</summary>
    internal static Rect Between(Rect from, Rect to, double t)
    {
        if (to.IsEmpty) to = from.IsEmpty ? Rect.Empty : new Rect(from.X + from.Width / 2, from.Y + from.Height / 2, 0, 0);
        if (from.IsEmpty) from = to.IsEmpty ? Rect.Empty : new Rect(to.X + to.Width / 2, to.Y + to.Height / 2, 0, 0);
        if (to.IsEmpty) return Rect.Empty;
        double At(double a, double b) => a + (b - a) * t;
        return new Rect(At(from.X, to.X), At(from.Y, to.Y), Math.Max(0, At(from.Width, to.Width)), Math.Max(0, At(from.Height, to.Height)));
    }

    /// <summary>The card beside the light (right of it, else below, else above), always whole inside the window; in the middle when there is no light.</summary>
    internal static Point Place(Rect spot, Size card, Size window)
    {
        double Inside(double v, double size, double room) => Math.Clamp(v, 12, Math.Max(12, room - size - 12));
        if (spot.IsEmpty) return new(Inside((window.Width - card.Width) / 2, card.Width, window.Width), Inside((window.Height - card.Height) / 2, card.Height, window.Height));
        if (spot.Right + Gap + card.Width + 12 <= window.Width && spot.Width < window.Width / 3)
            return new(spot.Right + Gap, Inside(spot.Y + spot.Height / 2 - card.Height / 2, card.Height, window.Height));
        var below = spot.Bottom + Gap;
        return new(Inside(spot.X, card.Width, window.Width), below + card.Height + 12 <= window.Height ? below : Inside(spot.Y - Gap - card.Height, card.Height, window.Height));
    }

    private void Draw()
    {
        if (ActualWidth <= 0) return;
        _all.Rect = new Rect(0, 0, ActualWidth, ActualHeight);
        var spot = Between(_from, _to, (double)GetValue(TravelProperty));
        var lit = !spot.IsEmpty && spot.Width > 4;
        _hole.Rect = lit ? spot : new Rect(0, 0, 0, 0);
        _ring.Visibility = lit ? Visibility.Visible : Visibility.Collapsed;
        if (lit) { _ring.Margin = new Thickness(spot.X, spot.Y, 0, 0); _ring.Width = spot.Width; _ring.Height = spot.Height; }
        _card.Measure(new Size(CardWidth, double.PositiveInfinity));
        var size = _card.DesiredSize;
        var card = new Size(CardWidth, size.Height - _card.Margin.Top);
        var a = Place(_from, card, RenderSize); var b = Place(_to, card, RenderSize);
        var t = Math.Clamp((double)GetValue(TravelProperty), 0, 1.04);
        _card.Margin = new Thickness(a.X + (b.X - a.X) * t, Math.Max(0, a.Y + (b.Y - a.Y) * t), 0, 0);
    }

    private void Fill()
    {
        var stop = _stops[_at];
        var last = _at == _stops.Count - 1;
        var body = new StackPanel();
        var head = Ui.Grid("auto,*,auto");
        head.Children.Add(stop.Glyph.Length > 2 ? Ui.LineIcon(stop.Glyph, 20, "T.Accent") : Ui.Icon(stop.Glyph, 18, "T.Accent"));
        head.Children.Add(Ui.Text(Lang.F($"{_at + 1} of {_stops.Count}"), "Text.Caption", 12).At(0, 2));
        body.Children.Add(head);
        var title = Ui.Text(stop.Title, "Text.Title", 19);
        title.Margin = new Thickness(0, 10, 0, 4);
        body.Children.Add(title);
        body.Children.Add(Ui.Text(stop.Text, "Text.Body", 13.5).With(t => { t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 20; }));
        if (stop.Keys.Length > 0)
        {
            var keys = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            foreach (var key in stop.Keys.Split('+'))
            {
                var cap = new Border { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1, 1, 1, 2), Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 6, 0), Child = Ui.Text(key, "Text.Body", 12, FontWeights.SemiBold) };
                cap.SetResourceReference(Border.BackgroundProperty, "T.Input");
                cap.SetResourceReference(Border.BorderBrushProperty, "T.StrokeStrong");
                keys.Children.Add(cap);
            }
            body.Children.Add(keys);
        }
        if (stop.Try is { } go) body.Children.Add(Kit.Btn(stop.TryLabel ?? "Try it", go, Glyph.Play).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 14, 0, 0); }));
        var nav = Ui.Grid("auto,*,auto,auto");
        nav.Margin = new Thickness(0, 18, 0, 0);
        if (!last) nav.Children.Add(Kit.Btn("Skip", End));
        if (_at > 0) nav.Children.Add(Kit.Btn("Back", () => Go(_at - 1)).At(0, 2).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        var next = Kit.Btn(last ? "Done" : "Next", () => Go(_at + 1), last ? Glyph.Check : Glyph.Right, true);
        nav.Children.Add(next.At(0, 3));
        body.Children.Add(nav);
        _card.Child = body;
        AutomationProperties.SetName(next, last ? Lang.T("Finish the tour") : Lang.T("Next stop"));   // Home has a Next of its own, for music
        AutomationProperties.SetHelpText(next, $"{stop.Title}. {stop.Text}{(stop.Keys.Length > 0 ? Lang.F($" Shortcut: {stop.Keys}.") : "")}");
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => next.Focus());
    }

    /// <summary>The places worth knowing, in the order people meet them. What is turned off is left out.</summary>
    internal static List<Stop> Places(Core.AppSettings s, Func<string, FrameworkElement?> page, FrameworkElement search)
    {
        var stops = new List<Stop>();
        var edge = s.Island.Edge switch
        {
            "Bottom" => Lang.T("bottom|edge of the screen"), "Left" => Lang.T("left|edge of the screen"),
            "Right" => Lang.T("right|edge of the screen"), _ => Lang.T("top|edge of the screen")
        };
        if (s.Island.Enabled)
        {
            stops.Add(new(Glyph.More, Lang.T("Your island"), Lang.F($"It sits at the {edge} of your screen and grows when something happens: music, a timer, a download, a call. Click it to open it."), s.General.HotkeyIsland, null, Lang.T("Open it"), () => Hub.Island.Expand()));
            stops.Add(new(Glyph.Copy, Lang.T("Drop files on it"), Lang.T("Drag any file to the island and let go. It waits there until you drag it out again, even into another app."), "", null, Lang.T("Show me"), () => Hub.Island.Demo("shelf-drop")));
        }
        stops.Add(new(Glyph.Search, Lang.T("Find anything"), Lang.T("Apps, files, sums and settings, from anywhere in Windows. Just start typing."), s.General.HotkeyLauncher, null, Lang.T("Open the launcher"), () => ((App)Application.Current).ToggleLauncher()));
        stops.Add(new(DockIcons.Island, Lang.T("Make the island yours"), Lang.T("Its look, its size, its tabs and what may show up on it."), "", () => page("island")));
        stops.Add(new(DockIcons.Widgets, Lang.T("Widgets"), Lang.T("Clocks, music, weather and more for your desktop. Add one, then drag it where you like."), "", () => page("widgets")));
        stops.Add(new(DockIcons.Appearance, Lang.T("Colours and glass"), Lang.T("Black, frosted or liquid glass, dark or light."), "", () => page("appearance")));
        stops.Add(new(Glyph.Search, Lang.T("Lost? Search"), Lang.T("Type what you want to change, such as battery or lyrics, and jump straight to it. This tour is under Settings, General."), "Ctrl+K", () => search));
        return stops;
    }
}
