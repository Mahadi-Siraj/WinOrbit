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

/// <summary>What a Control Centre switch offers, whether it is a tile or a round button.</summary>
public interface IQuickToggle
{
    bool IsOn { get; set; }
    string Status { get; set; }
    bool IsAvailable { get; set; }
    string Label { get; set; }
    /// <summary>Plays its part in the Control Centre's opening cascade (see <see cref="QuickIntro"/>).</summary>
    void Intro(int index);
    /// <summary>What it looks like when it's on (see <see cref="ControlTint.Look"/>): its fill, null for the accent, and its icon, null for whatever reads on the fill.</summary>
    void Dress(Color? fill, Color? icon);
    /// <summary>The piece of glass it is made of. Not there (Presence 0) until the Control Centre comes apart into its pieces.</summary>
    GlassSurface Glass { get; }
    event Action? Toggled;
    event Action? Secondary;
}

/// <summary>
/// The Control Centre's opening cascade: each control fades in and settles from slightly smaller, one after another
/// in reading order, the way a phone's control centre assembles. Nothing runs with Reduced Motion; the animations stop
/// on their own (FillBehavior.Stop) so presses and springs own the values again afterwards.
/// </summary>
internal static class QuickIntro
{
    /// <summary>Delay before the control at <paramref name="index"/> starts, in milliseconds at normal pace.</summary>
    internal static double DelayMs(int index) => Math.Min(index, 14) * 22;

    internal static void Play(UIElement el, ScaleTransform scale, int index)
    {
        if (Motion.Still) return;
        var k = Motion.TimeScale;
        var delay = TimeSpan.FromMilliseconds(DelayMs(index) * k);
        el.BeginAnimation(UIElement.OpacityProperty, Hold(0, (double)el.GetAnimationBaseValue(UIElement.OpacityProperty), delay, TimeSpan.FromMilliseconds(220 * k), Motion.EaseOut));
        var grow = Hold(0.86, 1, delay, TimeSpan.FromMilliseconds(420 * k), Motion.Spring);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    /// <summary>Holds <paramref name="from"/> through the delay (a plain BeginTime would show the final value meanwhile), then eases to <paramref name="to"/>.</summary>
    private static DoubleAnimationUsingKeyFrames Hold(double from, double to, TimeSpan delay, TimeSpan length, IEasingFunction ease)
    {
        var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(delay)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(delay + length), ease));
        a.Freeze();
        return a;
    }
}

/// <summary>
/// A connectivity switch (Wi-Fi, Bluetooth, Airplane mode, Do not disturb) in one of two shapes: a round piece of glass,
/// or a wide pill of glass with a disc, its name and its state. On, the disc fills. It sinks under the pointer and pops
/// when it switches. Right-click (or the Menu key) opens its settings.
/// </summary>
public sealed class RoundToggle : Grid, IQuickToggle
{
    /// <summary>The space round a wide pill's disc.</summary>
    internal const double Inset = 6;

    private readonly bool _wide;
    private readonly TextBlock? _state;
    private readonly Grid _disc;
    private readonly Grid _fill;
    private readonly Ellipse _colour;
    public GlassSurface Glass { get; } = new() { Presence = 0, CastShadow = false };
    private readonly TextBlock _label;
    private readonly ContentControl _icon = new() { IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ScaleTransform _scale = new(1, 1);
    private bool _on, _available = true, _down;
    private string _status = "";
    private Color? _fillColour, _iconColour;
    private readonly ScaleTransform _fillScale = new(1, 1);
    private long _userUntil;

    public event Action? Toggled;
    public event Action? Secondary;

    /// <param name="size">The round button's width, or the wide pill's height.</param>
    public RoundToggle(string glyph, string label, double size, bool wide = false)
    {
        _wide = wide;
        var across = wide ? size - 2 * Inset : size;
        Focusable = true;
        FocusVisualStyle = Ui.FocusRing(60, wide ? double.NaN : size);   // round its disc, not its name
        Cursor = Cursors.Hand;
        HorizontalAlignment = wide ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Background = Brushes.Transparent;
        Glass.CornerRadius = new CornerRadius(size / 2);
        _disc = new Grid { Width = across, Height = across };
        var body = wide ? this : _disc;   // what sinks and pops
        body.RenderTransformOrigin = new Point(0.5, 0.5);
        body.RenderTransform = _scale;
        _colour = new Ellipse();
        _colour.SetResourceReference(Shape.FillProperty, "T.Accent");
        _fill = new Grid { Opacity = 0, IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _fillScale };
        var sheen = new Ellipse
        {
            IsHitTestVisible = false,
            Fill = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.5), new(Color.FromArgb(0x12, 0, 0, 0), 1),
            }, 90).Frozen(),
        };
        var rim = new Ellipse { StrokeThickness = 1, IsHitTestVisible = false, Stroke = new LinearGradientBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), 90).Frozen() };
        _icon.Content = Icon(glyph, across * (wide ? 0.54 : 0.42));
        _fill.Children.Add(_colour);
        _fill.Children.Add(sheen);
        _fill.Children.Add(rim);
        if (wide)
        {
            var well = new Ellipse { IsHitTestVisible = false };   // the disc's place while it's off
            well.SetResourceReference(Shape.FillProperty, "T.Track");
            _disc.Children.Add(well);
        }
        else _disc.Children.Add(Glass);
        _disc.Children.Add(_fill);
        _disc.Children.Add(_icon);
        if (wide)
        {
            Height = size;
            Children.Add(Glass);
            _disc.IsHitTestVisible = false;
            _label = new TextBlock { Text = label, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _label.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
            _state = new TextBlock { FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis };
            _state.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 12, 1), Children = { _label, _state } };
            var row = new Grid { IsHitTestVisible = false, Margin = new Thickness(Inset, 0, 0, 0), ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() }, Children = { _disc, words } };
            SetColumn(words, 1);
            Children.Add(row);
        }
        else
        {
            var stack = new StackPanel { Children = { _disc } };
            Children.Add(stack);
            _label = new TextBlock { Text = label, FontSize = 10.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0), MaxWidth = size + 30 };
            _label.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
            _label.MaxWidth = 100;
            stack.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, Child = _label });   // a long name gets a little small
        }
        AutomationProperties.SetName(this, label);
        IsOn = false;

        MouseLeftButtonDown += (_, e) => { _down = true; Press(); e.Handled = true; };
        MouseLeftButtonUp += (_, e) => { if (!_down) return; _down = false; Release(); e.Handled = true; Activate(); };
        MouseLeave += (_, _) => { if (_down) { _down = false; Release(); } };
        MouseRightButtonUp += (_, e) => { e.Handled = true; Secondary?.Invoke(); };
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter) { e.Handled = true; if (!e.IsRepeat) Activate(); }
            else if (e.Key == Key.Apps) { e.Handled = true; Secondary?.Invoke(); }
        };
    }

    public string Label { get => _label.Text; set { _label.Text = value; AutomationProperties.SetName(this, value); } }

    /// <summary>The name under the disc; hidden in icons-only mode (it stays in the tooltip and for screen readers).</summary>
    public bool ShowLabel { get => _label.Visibility == Visibility.Visible; set => _label.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    public string Status
    {
        get => _status;
        set { _status = value; if (_state is not null) _state.Text = value; ToolTip = $"{Label} · {value}"; AutomationProperties.SetItemStatus(this, value); }
    }

    public bool IsOn
    {
        get => _on;
        set
        {
            var was = _on;
            _on = value;
            if (was != value && UIElementAutomationPeer.FromElement(this) is TogglePeer peer)
                peer.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, was ? ToggleState.On : ToggleState.Off, value ? ToggleState.On : ToggleState.Off);
            if (was != value && value && Environment.TickCount64 < _userUntil && !Motion.Still)
            {
                // Switched on by hand: the colour blooms out from the middle of the disc like a drop spreading.
                Springs.Stop(_fillScale, ScaleTransform.ScaleXProperty);
                Springs.Stop(_fillScale, ScaleTransform.ScaleYProperty);
                _fillScale.ScaleX = _fillScale.ScaleY = 0.3;
                Springs.Scale(_fillScale, 1, 0.38, 0.72);
                Motion.To(_fill, OpacityProperty, 1, 140);
            }
            else Motion.To(_fill, OpacityProperty, value ? 1 : 0, 260, Motion.Settle);
            if (_icon.Content is not FrameworkElement icon) return;
            if (value && (_iconColour ?? (_fillColour is { } on ? ControlTint.GlyphOn(on) : null)) is { } ink) Paint(icon, new SolidColorBrush(ink).Frozen());
            else Recolour(icon, value ? "T.OnAccent" : "T.Text");
        }
    }

    public void Dress(Color? fill, Color? icon)
    {
        (_fillColour, _iconColour) = (fill, icon);
        if (fill is { } c) _colour.Fill = new SolidColorBrush(c).Frozen();
        else _colour.SetResourceReference(Shape.FillProperty, "T.Accent");
        IsOn = _on;
    }

    public bool IsAvailable
    {
        get => _available;
        set { _available = value; Opacity = value ? 1 : 0.5; }
    }

    /// <summary>A panel is invisible to screen readers, so the switch announces itself as a toggle button with its status as help text.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new TogglePeer(this);

    private sealed class TogglePeer(RoundToggle owner) : FrameworkElementAutomationPeer(owner), IToggleProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => "RoundToggle";
        protected override string GetHelpTextCore() => base.GetHelpTextCore() is { Length: > 0 } help ? help : owner.Status;
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Toggle ? this : base.GetPattern(pattern);
        public ToggleState ToggleState => owner.IsOn ? ToggleState.On : ToggleState.Off;
        public void Toggle() => owner.Activate();
    }

    public void Intro(int index) => QuickIntro.Play(this, _scale, index);

    private void Activate()
    {
        if (!_available) { Secondary?.Invoke(); return; }
        var was = _on;
        _userUntil = Environment.TickCount64 + 1500;   // the real state may arrive a moment later (radios answer asynchronously)
        Toggled?.Invoke();
        if (_on != was && !Motion.Still)
        {
            var kick = _wide ? 0.3 : 1;   // the same few pixels on a wide pill as on a disc
            Springs.KickScale(_scale, 1 + (_on ? 0.1 : -0.06) * kick, 1, 0.34, 0.5);
        }
    }

    private void Press()
    {
        var to = Physics.PressScale(_wide ? Math.Max(1, ActualWidth) : _disc.Width, 3.5);
        Springs.Scale(_scale, to, 0.16, 1);
        Glass.Press(true);
    }

    private void Release()
    {
        var damping = IslandTuning.Feel(Hub.Settings.Island).TapDamping;
        Springs.Scale(_scale, 1, 0.36, damping);
        Glass.Press(false);
    }

    /// <summary>A Segoe Fluent glyph, or a 24×24 line icon (path data starting with "M").</summary>
    internal static FrameworkElement Icon(string glyph, double size)
    {
        if (glyph.StartsWith('M'))
        {
            var path = new Path { Data = Geometry.Parse(glyph), StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            path.SetResourceReference(Shape.StrokeProperty, "T.Text");
            return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
        }
        var t = new TextBlock { Text = glyph, FontSize = size * 0.92, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(StyleProperty, "Icon");
        t.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        return t;
    }

    internal static void Paint(FrameworkElement icon, Brush brush)
    {
        if (icon is TextBlock t) t.Foreground = brush;
        else if (icon is Viewbox { Child: Canvas { Children: [Path p] } }) p.Stroke = brush;
    }

    internal static void Recolour(FrameworkElement icon, string brush)
    {
        if (icon is TextBlock t) t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        else if (icon is Viewbox { Child: Canvas { Children: [Path p] } }) p.SetResourceReference(Shape.StrokeProperty, brush);
    }
}

/// <summary>
/// A tall glass pill that fills from the bottom, like the volume and brightness controls on a phone. Drag anywhere
/// on it (it follows your movement, so grabbing it never makes the level jump), scroll on it, use the arrow keys, or
/// tap it (volume: tap to mute). The fill glides on a spring when the level changes from elsewhere.
/// </summary>
public sealed class PillSlider : Grid
{
    private readonly Border _fill, _clip;
    private readonly TextBlock _value;
    private readonly FrameworkElement _icon, _lit;   // _lit: the icon again, in the colour that reads on the fill, seen only where the fill is
    private readonly RectangleGeometry _filled = new();
    private bool _painted;
    private Color? _coveredTint;

    public GlassSurface Glass { get; } = new() { Presence = 0, CastShadow = false };

    /// <summary>The fill: white, the accent, or a colour chosen for this subject in Master mode, and the icon's colour where the fill covers it (null reads on the fill).</summary>
    internal void Dress(string key, Color? fill, Color? covered)
    {
        _fillKey = key;
        _coveredTint = covered ?? (fill is { } on ? ControlTint.GlyphOn(on) : null);
        if (fill is { } c) _fill.Background = new SolidColorBrush(c).Frozen();
        else _fill.SetResourceReference(Border.BackgroundProperty, key);
        _painted = false;
        Layout();
    }
    private string _fillKey = "T.Accent";

    private readonly ScaleTransform _scale = new(1, 1);
    private double _level, _startLevel;
    private Point _start;
    private bool _dragging, _moved;
    private readonly string _name;

    /// <summary>The level changed by the user (0–100).</summary>
    public event Action<double>? ValueChanged;
    /// <summary>A tap without dragging.</summary>
    public event Action? Tapped;

    public static readonly DependencyProperty ShownProperty = DependencyProperty.Register(nameof(Shown), typeof(double), typeof(PillSlider),
        new PropertyMetadata(0.0, (d, _) => ((PillSlider)d).Layout()));
    /// <summary>The level being drawn (animates towards <see cref="Value"/>).</summary>
    public double Shown { get => (double)GetValue(ShownProperty); set => SetValue(ShownProperty, value); }

    public PillSlider(string glyph, string name)
    {
        _name = name;
        Focusable = true;
        FocusVisualStyle = Ui.FocusRing(60);
        Cursor = Cursors.Hand;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _scale;
        AutomationProperties.SetName(this, name);

        Background = Brushes.Transparent;   // clickable before its glass is there
        Children.Add(Glass);
        _fill = new Border { VerticalAlignment = VerticalAlignment.Bottom };
        _fill.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        _fill.Child = new Border
        {
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.35), new(Color.FromArgb(0x12, 0, 0, 0), 1),
            }, 90).Frozen(),
        };
        _clip = new Border { ClipToBounds = true, IsHitTestVisible = false, Child = _fill };
        _icon = Mark(glyph);
        Children.Add(_icon);   // under the fill
        Children.Add(_clip);
        _lit = Mark(glyph);
        Children.Add(new Grid { IsHitTestVisible = false, Clip = _filled, Children = { _lit } });
        _value = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 0, 0), IsHitTestVisible = false, Opacity = 0.85 };
        _value.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        Children.Add(_value);

        SizeChanged += (_, e) =>
        {
            var r = Radius(e.NewSize.Width);
            Glass.CornerRadius = _clip.CornerRadius = new CornerRadius(r);
            _clip.Clip = new RectangleGeometry(new Rect(e.NewSize), r, r);
            Layout();
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (!IsEnabled) return;
            _dragging = true; _moved = false;
            _start = e.GetPosition(this); _startLevel = _level;
            CaptureMouse();
            Springs.To(_scale, ScaleTransform.ScaleXProperty, 1.04, 0.2, 0.9);
            Springs.To(_scale, ScaleTransform.ScaleYProperty, 0.985, 0.2, 0.9);
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (!_dragging || ActualHeight < 1) return;
            var p = e.GetPosition(this);
            if (!_moved && Math.Abs(p.Y - _start.Y) < 3) return;
            _moved = true;
            Set(DragLevel(_startLevel, _start.Y - p.Y, ActualHeight - 8), true, instant: true);
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_dragging) return;
            ReleaseMouseCapture();
            if (!_moved) Tapped?.Invoke();
            e.Handled = true;
        };
        // Also when something takes the pointer away in the middle of a drag.
        LostMouseCapture += (_, _) =>
        {
            _dragging = false;
            var damping = IslandTuning.Feel(Hub.Settings.Island).TapDamping;
            Springs.Scale(_scale, 1, 0.34, damping);
        };
        MouseWheel += (_, e) => { if (IsEnabled) { Set(_level + e.Delta / 30.0, true); e.Handled = true; } };
        KeyDown += (_, e) =>
        {
            if (!IsEnabled) return;
            var step = e.Key switch { Key.Up or Key.Right => 5, Key.Down or Key.Left => -5, Key.PageUp => 20, Key.PageDown => -20, _ => 0 };
            if (step != 0) { Set(_level + step, true); e.Handled = true; }
            else if (e.Key is Key.Space or Key.Enter) { Tapped?.Invoke(); e.Handled = true; }
        };
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.45;
    }

    private static FrameworkElement Mark(string glyph)
    {
        var icon = RoundToggle.Icon(glyph, 20);
        icon.VerticalAlignment = VerticalAlignment.Bottom;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 0, 14);
        icon.IsHitTestVisible = false;
        return icon;
    }

    /// <summary>Phone-like corners: generous, but the pill stays a rounded rectangle, not a capsule.</summary>
    internal static double Radius(double width) => Math.Min(22, width * 0.4);

    /// <summary>Dragging follows the finger: the level moves by the distance dragged over the pill's height.</summary>
    internal static double DragLevel(double startLevel, double draggedUp, double height) =>
        height <= 0 ? startLevel : Math.Clamp(startLevel + draggedUp / height * 100, 0, 100);

    public double Value
    {
        get => _level;
        set => Set(value, false);
    }

    /// <summary>A Grid is invisible to screen readers, so the pill announces itself as a 0-100 slider that Narrator can read and set.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new SliderPeer(this);

    private sealed class SliderPeer(PillSlider owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        protected override string GetClassNameCore() => "PillSlider";
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        public double Value => Math.Round(owner._level);
        public double Minimum => 0;
        public double Maximum => 100;
        public double SmallChange => 2;
        public double LargeChange => 10;
        public bool IsReadOnly => !owner.IsEnabled;
        public void SetValue(double value) => owner.Set(value, true);
    }

    public void Intro(int index) => QuickIntro.Play(this, _scale, index);

    public void SetGlyph(string glyph)
    {
        foreach (var icon in new[] { _icon, _lit }) if (icon is TextBlock t) t.Text = glyph;
    }

    private void Set(double level, bool byUser, bool instant = false)
    {
        level = Math.Clamp(level, 0, 100);
        _level = level;
        _value.Text = $"{level:0}";
        AutomationProperties.SetItemStatus(this, $"{level:0}%");
        if (instant || Motion.Still || !IsLoaded) { Springs.Stop(this, ShownProperty); Shown = level; }
        else Springs.To(this, ShownProperty, level, 0.32, 0.92);
        if (byUser) ValueChanged?.Invoke(level);
    }

    private void Layout()
    {
        if (ActualHeight < 1) return;
        _fill.Height = ActualHeight * Math.Clamp(Shown, 0, 100) / 100;
        _filled.Rect = new Rect(0, ActualHeight - _fill.Height, ActualWidth, _fill.Height);
        ToolTip = $"{_name} {_level:0}%";
        if (_painted) return;
        _painted = true;
        if (_coveredTint is { } tint) RoundToggle.Paint(_lit, new SolidColorBrush(tint).Frozen());
        else if (_fillKey != "T.Accent" && TryFindResource(_fillKey) is SolidColorBrush fill) RoundToggle.Paint(_lit, new SolidColorBrush(ControlTint.GlyphOn(fill.Color)).Frozen());
        else RoundToggle.Recolour(_lit, "T.OnAccent");
    }
}
