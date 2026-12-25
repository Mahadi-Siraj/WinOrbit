using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// A Liquid Glass quick-setting tile, shaped like a phone's control-centre tile: clear glass with a lit rim when off,
/// a solid fill when on (white with the accent White, its icon in its own colour), the icon at the top left and the
/// name and status at the bottom left.
/// It reacts like glass under a fingertip: a soft light follows the pointer across it, pressing squeezes it,
/// and a ripple spreads from the exact point you clicked (bright when switching on, dark when switching off).
/// The chevron (or right-click) opens the related settings page.
/// </summary>
public sealed class QuickTile : Grid, IQuickToggle
{
    private static readonly CornerRadius Radius = new(20);
    private Color? _tint;
    private bool _compact;
    private Point _revealAt;
    private long _revealUntil;
    private readonly Grid _content;
    private readonly Border _fill, _sheen, _bead;
    private readonly Ellipse _beadFill;
    private readonly TextBlock _icon, _label, _status, _chevron;
    private readonly Path _path = new() { StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
    private readonly Viewbox _pathBox;
    private readonly Border _light;
    private readonly RadialGradientBrush _lightBrush;
    private readonly Canvas _ripples = new() { IsHitTestVisible = false, ClipToBounds = true };
    private readonly ScaleTransform _scale = new(1, 1);
    private bool _on, _available = true, _down;
    private Point _pressAt;

    public event Action? Toggled;
    public event Action? Secondary;

    public string Label { get => _label.Text; set { _label.Text = value; AutomationProperties.SetName(this, value); } }
    public string Status { get => _status.Text; set { _status.Text = value; if (_compact) ToolTip = $"{Label} · {value}"; } }

    /// <summary>
    /// Icons only: a round glass button with no name or state under it, like a phone's control centre. The name and
    /// state stay in the tooltip and for screen readers; on and off still show as a solid fill against clear glass.
    /// </summary>
    public bool Compact
    {
        get => _compact;
        set
        {
            _compact = value;
            _label.Visibility = _status.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            _chevron.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            _bead.HorizontalAlignment = value ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            _bead.VerticalAlignment = value ? VerticalAlignment.Center : VerticalAlignment.Top;
            Grid.SetRowSpan(_bead, value ? 4 : 1);
            _bead.Width = _bead.Height = value ? 24 : 18;
            _icon.FontSize = value ? 20 : 16;
            _content.Margin = value ? new Thickness(0) : new Thickness(11, 7, 10, 6);
            HorizontalAlignment = value ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            if (value) SetBinding(WidthProperty, new System.Windows.Data.Binding(nameof(ActualHeight)) { RelativeSource = System.Windows.Data.RelativeSource.Self });
            else ClearValue(WidthProperty);
            ToolTip = value ? $"{Label} · {Status}" : null;
            FitShape(new Size(ActualWidth, ActualHeight));
        }
    }

    /// <summary>A Segoe Fluent glyph, or SVG-style path data in a 24×24 box (starts with "M") for a line icon.</summary>
    public string Glyph
    {
        get => _icon.Text;
        set
        {
            var isPath = value.StartsWith('M');
            _icon.Visibility = isPath ? Visibility.Collapsed : Visibility.Visible;
            _pathBox.Visibility = isPath ? Visibility.Visible : Visibility.Collapsed;
            if (isPath) _path.Data = Geometry.Parse(value); else _icon.Text = value;
        }
    }

    public bool IsOn
    {
        get => _on;
        set
        {
            var was = _on;
            _on = value;
            if (was != value && UIElementAutomationPeer.FromElement(this) is TilePeer peer)
                peer.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, was ? ToggleState.On : ToggleState.Off, value ? ToggleState.On : ToggleState.Off);
            var reveal = was != value && Environment.TickCount64 < _revealUntil && !Motion.Still && ActualWidth > 1;
            if (reveal) { _revealUntil = 0; Reveal(_revealAt, value); }
            else Motion.To(_fill, OpacityProperty, value ? 1 : 0, 300, Motion.Settle);
            Motion.To(_sheen, OpacityProperty, value ? 0.95 : 0.55, 300);
            // Keep the old ink until the fill has mostly spread (or drained), so the name never vanishes into it.
            if (reveal) { _ = InkLater(value, value ? 70 : 200); AutomationProperties.SetItemStatus(this, value ? Lang.T("On") : Lang.T("Off")); return; }
            Ink(value);
        }
    }

    private async Task InkLater(bool on, int ms)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(ms * Motion.TimeScale));
        if (_on == on) Ink(on);
    }

    /// <summary>
    /// The fill spreads out from the point you clicked, like liquid filling the glass, and drains back to it when
    /// switched off. One geometry and one animation per click; the clip is removed as soon as it's done.
    /// </summary>
    private void Reveal(Point at, bool on)
    {
        var w = ActualWidth; var h = ActualHeight;
        var max = Math.Sqrt(Math.Pow(Math.Max(at.X, w - at.X), 2) + Math.Pow(Math.Max(at.Y, h - at.Y), 2));
        // Switched back before it had spread: it goes on from the size it has.
        var from = _fill.Clip is EllipseGeometry now ? Math.Min(now.RadiusX, max) : on ? 0 : max;
        var clip = new EllipseGeometry(at, from, from);
        _fill.BeginAnimation(OpacityProperty, null);
        Springs.Stop(_fill, OpacityProperty);
        _fill.Opacity = 1;
        _fill.Clip = clip;
        var grow = new DoubleAnimation(on ? max : 0, TimeSpan.FromMilliseconds((on ? 460 : 320) * Motion.TimeScale)) { EasingFunction = on ? Motion.Settle : Motion.EaseInOut };
        grow.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_fill.Clip, clip)) return;
            _fill.Clip = null;
            if (!_on) _fill.Opacity = 0;
        };
        clip.BeginAnimation(EllipseGeometry.RadiusXProperty, grow);
        clip.BeginAnimation(EllipseGeometry.RadiusYProperty, grow);
    }

    private void Ink(bool value)
    {
        {
            var fg = value ? "T.OnAccent" : "T.Text";
            foreach (var t in new[] { _icon, _label, _status, _chevron }) t.SetResourceReference(TextBlock.ForegroundProperty, fg);
            _path.SetResourceReference(Shape.StrokeProperty, fg);
            if (value && _tint is { } tint)
            {
                var b = new SolidColorBrush(tint); b.Freeze();
                _icon.Foreground = b; _path.Stroke = b;
            }
            _beadFill.SetResourceReference(Shape.FillProperty, fg);
            _beadFill.Opacity = value ? 0.2 : 0.1;
            AutomationProperties.SetItemStatus(this, value ? Lang.T("On") : Lang.T("Off"));
        }
    }

    public void Intro(int index) => QuickIntro.Play(this, _scale, index);

    /// <summary>The icon's own colour when on (shown on a white tile); null keeps the ink colour.</summary>
    public Color? Tint { get => _tint; set { _tint = value; IsOn = _on; } }

    /// <summary>Round in icons-only mode (as wide as it is tall), else a phone tile's corners.</summary>
    private void FitShape(Size size)
    {
        // A short tile keeps the name and drops the state line rather than cutting it in half.
        _status.Visibility = !_compact && size.Height >= StatusFits ? Visibility.Visible : Visibility.Collapsed;
        var r = _compact ? size.Height / 2 : TileRadius(size.Height);
        foreach (var b in Children.OfType<Border>()) b.CornerRadius = new CornerRadius(r);
        if (_fill.Child is Border depth) depth.CornerRadius = new CornerRadius(r);
        _ripples.Clip = new RectangleGeometry(new Rect(size), r, r);
    }

    /// <summary>The height a tile needs for icon, name and state: 7 + 18 + 16 + 14 + 6.</summary>
    internal const double StatusFits = 61;

    /// <summary>Corners as round as a phone's tiles, in proportion to the tile's height.</summary>
    internal static double TileRadius(double height) => Math.Clamp(height * 0.34, 14, 24);

    /// <summary>False when the feature doesn't exist on this PC; clicking then opens Settings instead.</summary>
    public bool IsAvailable
    {
        get => _available;
        set { _available = value; Opacity = value ? 1 : 0.5; }
    }

    public QuickTile()
    {
        MinHeight = 60;
        Margin = new Thickness(3);
        Focusable = true;
        Cursor = Cursors.Hand;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _scale;
        FocusVisualStyle = null;

        var glass = new Border { CornerRadius = Radius };
        glass.SetResourceReference(Border.BackgroundProperty, "T.Card");
        Children.Add(glass);

        // accent fill (on) with depth towards the bottom edge
        _fill = new Border { CornerRadius = Radius, Opacity = 0 };
        _fill.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        _fill.Child = new Border
        {
            CornerRadius = Radius,
            Background = Frozen(new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.45),
                new(Color.FromArgb(0x00, 0, 0, 0), 0.6), new(Color.FromArgb(0x2A, 0, 0, 0), 1)
            }, 90))
        };
        Children.Add(_fill);

        // the light that follows the pointer — the "liquid" feel
        _lightBrush = new RadialGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), 0.5), new(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 1)
        }) { RadiusX = 0.75, RadiusY = 1.1, Center = new Point(0.5, 0.3), GradientOrigin = new Point(0.5, 0.3) };
        _light = new Border { CornerRadius = Radius, Opacity = 0, IsHitTestVisible = false, Background = _lightBrush };
        Children.Add(_light);

        // fixed specular sheen at the top-left, like light on a droplet
        _sheen = new Border
        {
            CornerRadius = Radius, Opacity = 0.55, IsHitTestVisible = false,
            Background = Frozen(new RadialGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x5C, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF), 0.55), new(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 1)
            }) { Center = new Point(0.22, -0.15), GradientOrigin = new Point(0.22, -0.15), RadiusX = 0.95, RadiusY = 1.1 })
        };
        Children.Add(_sheen);

        // click ripples, clipped to the tile's rounded shape
        SizeChanged += (_, e) => FitShape(e.NewSize);
        Children.Add(_ripples);

        // lit rim
        Children.Add(new Border
        {
            CornerRadius = Radius, BorderThickness = new Thickness(1), IsHitTestVisible = false,
            BorderBrush = Frozen(new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x9A, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF), 0.5), new(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF), 1)
            }, 70))
        });

        // Content, laid out like a phone's tile: the icon at the top left, then the name and its state stacked at the
        // bottom left, all on one left edge.
        var content = _content = new Grid { Margin = new Thickness(11, 7, 10, 6), IsHitTestVisible = false };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _bead = new Border { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var beadGrid = new Grid();
        _beadFill = new Ellipse { Opacity = 0.1, Visibility = Visibility.Collapsed };
        _icon = new TextBlock { FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _icon.SetResourceReference(StyleProperty, "Icon");
        beadGrid.Children.Add(_icon);
        _pathBox = new Viewbox { Visibility = Visibility.Collapsed, Child = new Canvas { Width = 24, Height = 24, Children = { _path } } };
        beadGrid.Children.Add(_pathBox);
        _bead.Child = beadGrid;
        content.Children.Add(_bead);
        _label = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 140 };
        _status = new TextBlock { FontSize = 10.5, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left };
        var fitted = new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Child = _label };   // a long name gets a little smaller before it is cut
        Grid.SetRow(fitted, 2);
        Grid.SetRow(_status, 3);
        content.Children.Add(fitted);
        content.Children.Add(_status);
        Children.Add(content);

        _chevron = new TextBlock
        {
            Text = Design.Glyph.Right, FontSize = 9, Opacity = 0, Width = 22, Height = 22, TextAlignment = TextAlignment.Center,
            Padding = new Thickness(0, 6, 0, 0), Margin = new Thickness(0, 4, 4, 0), Background = Brushes.Transparent, ToolTip = Lang.T("Open settings")
        };
        _chevron.SetResourceReference(StyleProperty, "Icon");
        _chevron.HorizontalAlignment = HorizontalAlignment.Right;
        _chevron.VerticalAlignment = VerticalAlignment.Top;
        _chevron.MouseLeftButtonUp += (_, e) => { e.Handled = true; _down = false; Release(); Secondary?.Invoke(); };
        _chevron.MouseLeftButtonDown += (_, e) => e.Handled = true;
        Children.Add(_chevron);

        IsOn = false;

        MouseEnter += (_, _) => { Motion.To(_chevron, OpacityProperty, 0.8, 140); Motion.To(_light, OpacityProperty, 1, 180); };
        MouseLeave += (_, _) =>
        {
            Motion.To(_chevron, OpacityProperty, 0, 160);
            Motion.To(_light, OpacityProperty, 0, 260);
            if (_down) { _down = false; Release(); }
        };
        MouseMove += (_, e) =>
        {
            if (ActualWidth < 1) return;
            var p = e.GetPosition(this);
            var c = new Point(p.X / ActualWidth, p.Y / ActualHeight);
            _lightBrush.Center = c;
            _lightBrush.GradientOrigin = c;
        };
        MouseLeftButtonDown += (_, e) => { _down = true; _pressAt = e.GetPosition(this); Press(); e.Handled = true; };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_down) return;
            _down = false; Release(); e.Handled = true;
            Activate(_pressAt);
        };
        MouseRightButtonUp += (_, e) => { e.Handled = true; Secondary?.Invoke(); };
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter) { e.Handled = true; Press(); Release(); Activate(new Point(ActualWidth / 2, ActualHeight / 2)); }
            else if (e.Key == Key.Apps) { e.Handled = true; Secondary?.Invoke(); }
        };
    }

    /// <summary>
    /// A Grid is invisible to screen readers and UI Automation, so the tile announces itself as a toggle button
    /// ("Wi-Fi, toggle button, on", with its status line as help text) that Narrator and keyboard users can switch.
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new TilePeer(this);

    private sealed class TilePeer(QuickTile owner) : FrameworkElementAutomationPeer(owner), IToggleProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => "QuickTile";
        protected override string GetHelpTextCore() => base.GetHelpTextCore() is { Length: > 0 } help ? help : owner.Status;
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Toggle ? this : base.GetPattern(pattern);
        public ToggleState ToggleState => owner.IsOn ? ToggleState.On : ToggleState.Off;
        public void Toggle() => owner.Activate(new Point(owner.ActualWidth / 2, owner.ActualHeight / 2));
    }

    private void Activate(Point at)
    {
        if (!_available) { Secondary?.Invoke(); return; }
        var wasOn = _on;
        _revealAt = at;
        _revealUntil = Environment.TickCount64 + 1500;   // some switches report their new state a moment later
        Toggled?.Invoke();
        if (_on != wasOn) Hop(_on);
        // Bright ripple when something switches on, a soft dark one when it switches off.
        // A switch that changed shows the liquid fill instead; one that didn't (or answers later) still gets a soft ripple.
        if (_on == wasOn) Ripple(at, Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
    }

    private void Ripple(Point at, Color color)
    {
        if (Motion.Still) return;
        var size = Math.Max(ActualWidth, ActualHeight) * 2.4;
        var dot = new Ellipse
        {
            Width = size, Height = size, IsHitTestVisible = false,
            Fill = new RadialGradientBrush(new GradientStopCollection { new(color, 0), new(Color.FromArgb((byte)(color.A / 3), color.R, color.G, color.B), 0.6), new(Color.FromArgb(0, color.R, color.G, color.B), 1) }),
            RenderTransformOrigin = new Point(0.5, 0.5),
        };
        var scale = new ScaleTransform(0.05, 0.05);
        dot.RenderTransform = scale;
        Canvas.SetLeft(dot, at.X - size / 2);
        Canvas.SetTop(dot, at.Y - size / 2);
        _ripples.Children.Add(dot);
        var dur = TimeSpan.FromMilliseconds(560 * Motion.TimeScale);
        var grow = new DoubleAnimation(0.05, 1, dur) { EasingFunction = Motion.Settle };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        var fade = new DoubleAnimation(1, 0, dur) { BeginTime = TimeSpan.FromMilliseconds(80 * Motion.TimeScale), EasingFunction = Motion.EaseOut };
        fade.Completed += (_, _) => _ripples.Children.Remove(dot);
        dot.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>
    /// Pressed: the tile sinks a few pixels (the same depth whatever its size) on a stiff spring, and the pointer
    /// light brightens where the finger is, like glass taking the pressure.
    /// </summary>
    private void Press()
    {
        var to = Physics.PressScale(Math.Max(ActualWidth, ActualHeight), 3.5);
        Springs.To(_scale, ScaleTransform.ScaleXProperty, to, 0.16, 1);
        Springs.To(_scale, ScaleTransform.ScaleYProperty, to, 0.16, 1);
        Springs.To(_light, OpacityProperty, 1, 0.12, 1);
        _lightBrush.RadiusX = 0.55; _lightBrush.RadiusY = 0.8;
    }

    /// <summary>Let go: it springs back past its size and settles, a bigger bounce in the Lively island feel.</summary>
    private void Release()
    {
        var damping = IslandTuning.Feel(Hub.Settings.Island).TapDamping;
        Springs.To(_scale, ScaleTransform.ScaleXProperty, 1, 0.36, damping);
        Springs.To(_scale, ScaleTransform.ScaleYProperty, 1, 0.36, damping);
        _lightBrush.RadiusX = 0.75; _lightBrush.RadiusY = 1.1;
        if (!IsMouseOver) Motion.To(_light, OpacityProperty, 0, 260);
    }

    /// <summary>Switched: the icon bead hops (a little higher when switching on), so the change is felt, not only seen.</summary>
    private void Hop(bool on)
    {
        if (_bead.RenderTransform is not ScaleTransform s)
        {
            _bead.RenderTransformOrigin = new Point(0.5, 0.5);
            _bead.RenderTransform = s = new ScaleTransform(1, 1);
        }
        Springs.Kick(s, ScaleTransform.ScaleXProperty, on ? 1.6 : 0.9, 1, 0.32, 0.5);
        Springs.Kick(s, ScaleTransform.ScaleYProperty, on ? 1.6 : 0.9, 1, 0.32, 0.5);
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
