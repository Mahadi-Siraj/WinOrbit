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
    /// <summary>Phone-style colour for when it's on (see <see cref="ControlTint"/>); null uses the accent.</summary>
    Color? Tint { get; set; }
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
/// A round glass button with its name underneath, for the connectivity block (Wi-Fi, Bluetooth, Airplane mode,
/// Do not disturb), the way phones group them. Frosted when off, filled with the accent when on; it sinks under the
/// pointer and pops when it switches. Right-click (or the Menu key) opens its settings.
/// </summary>
public sealed class RoundToggle : StackPanel, IQuickToggle
{
    private readonly Grid _disc;
    private readonly Ellipse _fill, _glass;
    private readonly TextBlock _label;
    private readonly ContentControl _icon = new() { IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ScaleTransform _scale = new(1, 1);
    private bool _on, _available = true, _down;
    private string _status = "";
    private Color? _tint;
    private readonly ScaleTransform _fillScale = new(1, 1);
    private long _userUntil;

    public event Action? Toggled;
    public event Action? Secondary;

    public RoundToggle(string glyph, string label, double size)
    {
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Background = Brushes.Transparent;
        _disc = new Grid { Width = size, Height = size, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _scale };
        _glass = new Ellipse();
        _glass.SetResourceReference(Shape.FillProperty, "T.Input");
        _fill = new Ellipse { Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _fillScale };
        _fill.SetResourceReference(Shape.FillProperty, "T.Accent");
        var sheen = new Ellipse
        {
            IsHitTestVisible = false,
            Fill = Frozen(new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.5), new(Color.FromArgb(0x1E, 0, 0, 0), 1),
            }, 90)),
        };
        var rim = new Ellipse { StrokeThickness = 1, IsHitTestVisible = false, Stroke = Frozen(new LinearGradientBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), 90)) };
        _icon.Content = Icon(glyph, size * 0.4);
        _disc.Children.Add(_glass);
        _disc.Children.Add(_fill);
        _disc.Children.Add(sheen);
        _disc.Children.Add(rim);
        _disc.Children.Add(_icon);
        Children.Add(_disc);
        _label = new TextBlock { Text = label, FontSize = 10.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0), MaxWidth = size + 30 };
        _label.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        _label.MaxWidth = 100;
        Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, Child = _label });   // a long name gets a little small
        AutomationProperties.SetName(this, label);
        IsOn = false;

        MouseLeftButtonDown += (_, e) => { _down = true; Press(); e.Handled = true; };
        MouseLeftButtonUp += (_, e) => { if (!_down) return; _down = false; Release(); e.Handled = true; Activate(); };
        MouseLeave += (_, _) => { if (_down) { _down = false; Release(); } };
        MouseRightButtonUp += (_, e) => { e.Handled = true; Secondary?.Invoke(); };
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter) { e.Handled = true; Activate(); }
            else if (e.Key == Key.Apps) { e.Handled = true; Secondary?.Invoke(); }
        };
    }

    public string Label { get => _label.Text; set { _label.Text = value; AutomationProperties.SetName(this, value); } }

    /// <summary>The name under the disc; hidden in icons-only mode (it stays in the tooltip and for screen readers).</summary>
    public bool ShowLabel { get => _label.Visibility == Visibility.Visible; set => _label.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    public string Status
    {
        get => _status;
        set { _status = value; ToolTip = $"{Label} · {value}"; AutomationProperties.SetItemStatus(this, value); }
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
                Springs.To(_fillScale, ScaleTransform.ScaleXProperty, 1, 0.38, 0.72);
                Springs.To(_fillScale, ScaleTransform.ScaleYProperty, 1, 0.38, 0.72);
                Motion.To(_fill, OpacityProperty, 1, 140);
            }
            else Motion.To(_fill, OpacityProperty, value ? 1 : 0, 260, Motion.Settle);
            if (_icon.Content is not FrameworkElement icon) return;
            if (value && _tint is { } tint) Paint(icon, Frozen(new SolidColorBrush(ControlTint.GlyphOn(tint))));
            else Recolour(icon, value ? "T.OnAccent" : "T.Text");
        }
    }

    /// <summary>Its own colour when on (Wi-Fi blue, Airplane orange); null fills with the accent.</summary>
    public Color? Tint
    {
        get => _tint;
        set
        {
            _tint = value;
            if (value is { } c) _fill.Fill = Frozen(new SolidColorBrush(c));
            else _fill.SetResourceReference(Shape.FillProperty, "T.Accent");
            IsOn = _on;
        }
    }

    public bool IsAvailable
    {
        get => _available;
        set { _available = value; Opacity = value ? 1 : 0.5; }
    }

    /// <summary>A StackPanel is invisible to screen readers, so the disc announces itself as a toggle button with its status as help text.</summary>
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
            Springs.Kick(_scale, ScaleTransform.ScaleXProperty, _on ? 1.1 : 0.94, 1, 0.34, 0.5);
            Springs.Kick(_scale, ScaleTransform.ScaleYProperty, _on ? 1.1 : 0.94, 1, 0.34, 0.5);
        }
    }

    private void Press()
    {
        var to = Physics.PressScale(_disc.Width, 3.5);
        Springs.To(_scale, ScaleTransform.ScaleXProperty, to, 0.16, 1);
        Springs.To(_scale, ScaleTransform.ScaleYProperty, to, 0.16, 1);
    }

    private void Release()
    {
        var damping = IslandTuning.Feel(Hub.Settings.Island).TapDamping;
        Springs.To(_scale, ScaleTransform.ScaleXProperty, 1, 0.36, damping);
        Springs.To(_scale, ScaleTransform.ScaleYProperty, 1, 0.36, damping);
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

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}

/// <summary>
/// A tall glass pill that fills from the bottom, like the volume and brightness controls on a phone. Drag anywhere
/// on it (it follows your movement, so grabbing it never makes the level jump), scroll on it, use the arrow keys, or
/// tap it (volume: tap to mute). The fill glides on a spring when the level changes from elsewhere.
/// </summary>
public sealed class PillSlider : Grid
{
    private readonly Border _track, _fill, _clip;
    private readonly TextBlock _value;
    private readonly FrameworkElement _icon;
    private bool? _covered;
    private Color? _paintedTint, _coveredTint;

    /// <summary>The brush of the fill: the accent, or a colour chosen for this subject in Master mode.</summary>
    internal void Fill(string key)
    {
        _fillKey = key;
        _fill.SetResourceReference(Border.BackgroundProperty, key);
        _covered = null;
        Layout();
    }
    private string _fillKey = "T.Accent";

    /// <summary>The icon's colour once the fill covers it (the brightness sun turns golden on a white fill); null reads on the accent.</summary>
    public Color? CoveredTint { get => _coveredTint; set { _coveredTint = value; Layout(); } }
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
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _scale;
        AutomationProperties.SetName(this, name);

        _track = new Border();
        _track.SetResourceReference(Border.BackgroundProperty, "T.Input");
        _fill = new Border { VerticalAlignment = VerticalAlignment.Bottom };
        _fill.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        _fill.Child = new Border
        {
            Background = Frozen(new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.35), new(Color.FromArgb(0x22, 0, 0, 0), 1),
            }, 90)),
        };
        _clip = new Border { ClipToBounds = true, Child = new Grid { Children = { _track, _fill } } };
        Children.Add(_clip);
        Children.Add(new Border
        {
            IsHitTestVisible = false, BorderThickness = new Thickness(1),
            BorderBrush = Frozen(new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF), 0.5), new(Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF), 1),
            }, 90)),
        }.With(b => SizeChanged += (_, e) => b.CornerRadius = new CornerRadius(Radius(e.NewSize.Width))));
        _icon = RoundToggle.Icon(glyph, 20);
        _icon.VerticalAlignment = VerticalAlignment.Bottom;
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _icon.Margin = new Thickness(0, 0, 0, 14);
        _icon.IsHitTestVisible = false;
        Children.Add(_icon);
        _value = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 0, 0), IsHitTestVisible = false, Opacity = 0.85 };
        _value.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        Children.Add(_value);

        SizeChanged += (_, e) =>
        {
            var r = Radius(e.NewSize.Width);
            _clip.CornerRadius = new CornerRadius(r);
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
            Springs.To(_scale, ScaleTransform.ScaleXProperty, 1, 0.34, damping);
            Springs.To(_scale, ScaleTransform.ScaleYProperty, 1, 0.34, damping);
        };
        MouseWheel += (_, e) => { if (IsEnabled) { Set(_level + Math.Sign(e.Delta) * 4, true); e.Handled = true; } };
        KeyDown += (_, e) =>
        {
            if (!IsEnabled) return;
            var step = e.Key switch { Key.Up or Key.Right => 5, Key.Down or Key.Left => -5, Key.PageUp => 20, Key.PageDown => -20, _ => 0 };
            if (step != 0) { Set(_level + step, true); e.Handled = true; }
            else if (e.Key is Key.Space or Key.Enter) { Tapped?.Invoke(); e.Handled = true; }
        };
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.45;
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
        if (_icon is TextBlock t) t.Text = glyph;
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
        // The icon sits in the fill once the level covers it: switch it to the colour that reads on the accent.
        var covered = _fill.Height > 14 + 20 * 0.7;
        if (covered == _covered && _paintedTint == CoveredTint) { ToolTip = $"{_name} {_level:0}%"; return; }
        _covered = covered; _paintedTint = CoveredTint;
        if (covered && CoveredTint is { } tint) RoundToggle.Paint(_icon, Frozen(new SolidColorBrush(tint)));
        else if (covered && _fillKey != "T.Accent" && TryFindResource(_fillKey) is SolidColorBrush fill) RoundToggle.Paint(_icon, Frozen(new SolidColorBrush(ControlTint.GlyphOn(fill.Color))));
        else RoundToggle.Recolour(_icon, covered ? "T.OnAccent" : "T.Text");
        ToolTip = $"{_name} {_level:0}%";
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
