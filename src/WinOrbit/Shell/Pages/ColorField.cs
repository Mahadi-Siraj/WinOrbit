using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Shell.Pages;

/// <summary>
/// Colour field: a swatch that opens a picker with hue/saturation/lightness sliders, hex entry and
/// suggested swatches (the wallpaper palette first).
/// </summary>
public sealed class ColorField : Button
{
    private Color _color;
    private readonly Border _swatch = new() { Width = 22, Height = 22, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1) };
    private readonly TextBlock _hex = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 2, 0), FontSize = 12.5, Width = 62 };
    public event Action<Color>? Changed;

    public Color Color
    {
        get => _color;
        set { _color = value; _swatch.Background = new SolidColorBrush(value); _hex.Text = ColorMath.Hex(value); }
    }

    public ColorField(Color initial, string name = "Colour")
    {
        SetResourceReference(StyleProperty, typeof(Button));   // implicit styles don't reach subclasses
        Padding = new Thickness(7, 5, 10, 5);
        _swatch.SetResourceReference(Border.BorderBrushProperty, "T.StrokeStrong");
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(_swatch);
        sp.Children.Add(_hex);
        Content = sp;
        Color = initial;
        System.Windows.Automation.AutomationProperties.SetName(this, name);
        Click += (_, _) => Open();
    }

    private void Open()
    {
        var (h0, s0, l0) = ColorMath.ToHsl(_color);
        double h = h0, s = s0, l = l0;
        var popup = new Popup { PlacementTarget = this, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = Motion.Still ? PopupAnimation.None : PopupAnimation.Fade, VerticalOffset = 4 };
        // Frosted glass like the menus (see the ContextMenu style): blurred backdrop, theme lens, a frost layer for the text.
        var card = new GlassSurface { Width = 292, CornerRadius = new CornerRadius(14), Margin = new Thickness(12), SampleWallpaper = true, ShadowSize = 24 };
        var frost = new Border { CornerRadius = new CornerRadius(14), IsHitTestVisible = false };
        frost.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
        System.Windows.Documents.TextElement.SetForeground(card, (Brush)FindResource("T.Text"));
        var stack = new StackPanel();
        var preview = new Border { Height = 46, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 12) };
        stack.Children.Add(preview);

        Rectangle Track(Brush fill) => new() { Height = 8, RadiusX = 4, RadiusY = 4, Fill = fill, Margin = new Thickness(0, 0, 0, -15), IsHitTestVisible = false };
        var hueBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (var i = 0; i <= 6; i++) hueBrush.GradientStops.Add(new GradientStop(ColorMath.FromHsl(i * 60, 1, 0.5), i / 6.0));
        var satBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        var litBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        var hex = new TextBox { Margin = new Thickness(0, 12, 0, 0) };
        var updating = false;

        var opening = true;
        void Refresh(bool fromHex = false)
        {
            var c = ColorMath.FromHsl(h, s, l);
            preview.Background = new SolidColorBrush(c);
            satBrush.GradientStops.Clear();
            satBrush.GradientStops.Add(new GradientStop(ColorMath.FromHsl(h, 0, l), 0));
            satBrush.GradientStops.Add(new GradientStop(ColorMath.FromHsl(h, 1, l), 1));
            litBrush.GradientStops.Clear();
            litBrush.GradientStops.Add(new GradientStop(Colors.Black, 0));
            litBrush.GradientStops.Add(new GradientStop(ColorMath.FromHsl(h, s, 0.5), 0.5));
            litBrush.GradientStops.Add(new GradientStop(Colors.White, 1));
            if (!fromHex) { updating = true; hex.Text = ColorMath.Hex(c); updating = false; }
            Color = c;
            if (!opening) Changed?.Invoke(c);
        }

        Slider Make(double max, double value, Action<double> set)
        {
            var sl = new Slider { Minimum = 0, Maximum = max, Value = value, Margin = new Thickness(0, 0, 0, 8) };
            sl.Resources.Add("T.Accent", Brushes.Transparent);
            sl.Resources.Add("T.Track", Brushes.Transparent);
            sl.ValueChanged += (_, e) => { if (updating) return; set(e.NewValue); Refresh(); };
            return sl;
        }
        Slider hs = Make(360, h, v => h = v), ss = Make(1, s, v => s = v), ls = Make(1, l, v => l = v);
        foreach (var (label, track, slider) in new[] { ("Hue", Track(hueBrush), hs), ("Saturation", Track(satBrush), ss), ("Lightness", Track(litBrush), ls) })
        {
            System.Windows.Automation.AutomationProperties.SetName(slider, Lang.T(label));
            stack.Children.Add(Ui.Text(Lang.T(label), "Text.Label").With(t => t.Margin = new Thickness(0, 0, 0, 4)));
            stack.Children.Add(track);
            stack.Children.Add(slider);
        }
        hex.TextChanged += (_, _) =>
        {
            if (updating) return;
            var c = ColorMath.Parse(hex.Text, Colors.Transparent);
            if (c.A == 0 || hex.Text.Trim().TrimStart('#').Length is not (3 or 6)) return;
            (h, s, l) = ColorMath.ToHsl(c);
            updating = true; hs.Value = h; ss.Value = s; ls.Value = l; updating = false;
            Refresh(true);
        };
        stack.Children.Add(hex);

        stack.Children.Add(Ui.Text(Lang.T("FROM YOUR WALLPAPER"), "Text.Label").With(t => t.Margin = new Thickness(0, 14, 0, 6)));
        var swatches = new WrapPanel();
        var p = Hub.Wallpaper.Palette;
        var suggestions = new[] { p.Accent, p.Secondary, p.Complement }.Concat(p.Swatches.Take(5))
            .Concat(new[] { "#4C8DFF", "#8C7CFF", "#FF6B8B", "#FFB454", "#36C9A0", "#5BC0EB", "#E6E8EE", "#1C1F26" }.Select(x => ColorMath.Parse(x)));
        foreach (var c in suggestions.Distinct())
        {
            var b = new Press { Width = 26, Height = 26, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 6), Background = new SolidColorBrush(c), ToolTip = ColorMath.Hex(c), BorderThickness = new Thickness(1) };
            b.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
            System.Windows.Automation.AutomationProperties.SetName(b, ColorMath.Hex(c));
            b.Pressed += () => { (h, s, l) = ColorMath.ToHsl(c); updating = true; hs.Value = h; ss.Value = s; ls.Value = l; updating = false; Refresh(); };
            swatches.Children.Add(b);
        }
        stack.Children.Add(swatches);
        card.Content = new Grid { Children = { frost, new Border { Padding = new Thickness(16), Child = stack } } };
        popup.Child = card;
        Refresh();
        opening = false;
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        card.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; popup.IsOpen = false; Focus(); } };
        popup.IsOpen = true;
        if (IsKeyboardFocused) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => hs.Focus());
    }
}
