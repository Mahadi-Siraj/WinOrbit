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
/// The measures of the Control Centre's grid (<see cref="ControlLayout"/> says what stands where): equal units with the
/// same gap everywhere, so every edge lines up with another.
/// </summary>
internal static class ControlGrid
{
    internal const double Gap = 10;

    /// <summary>How long this many units are, with the gaps between them.</summary>
    internal static double Span(int units, double unit) => units * unit + (units - 1) * Gap;

    /// <summary>One unit's length when this many share a side.</summary>
    internal static double Unit(double length, int units) => Math.Max(1, (length - (units - 1) * Gap) / units);

    /// <summary>The unit something nearest to this distance from the grid's edge stands on.</summary>
    internal static int At(double distance, double unit) => (int)Math.Round(distance / (unit + Gap));

    /// <summary>Corners for something this many units tall: half a unit, so big and small pieces turn the same curve.</summary>
    internal static double Radius(double height, int units) => (height - (units - 1) * Gap) / units / 2;

    /// <summary>The names in the pills grow a little with a bigger panel.</summary>
    internal static double NameSize(double height) => Math.Clamp(10 + height / 30, 11.5, 14);

    /// <summary>The quiet fill with its fine lit edge that everything in the grid stands on.</summary>
    internal static Border Cell()
    {
        var cell = new Border { BorderThickness = new Thickness(1), IsHitTestVisible = false };
        cell.SetResourceReference(Border.BackgroundProperty, "T.Cell");
        cell.SetResourceReference(Border.BorderBrushProperty, "T.CellRim");
        return cell;
    }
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
/// A Control Centre switch in one of its shapes: a round button or an upright one, with the name under it, a pill two
/// units wide with a disc, its name and its state, or a block two by two with the same things in its corners. On, the disc turns
/// white (or its colour) and nothing else changes. Without text every shape is one button that lights up whole. It sinks under the pointer and pops when it switches. Right-click (or the Menu key) opens its
/// settings.
/// </summary>
public sealed class QuickSwitch : Grid
{
    private readonly ControlSize _size;
    private readonly bool _wide, _named;   // wide: with its words inside; named: with its name under it
    private readonly Border _cell = ControlGrid.Cell(), _hover = new() { Opacity = 0, IsHitTestVisible = false }, _fill = new() { Opacity = 0, IsHitTestVisible = false };
    private readonly Border? _well;   // the disc's place in a pill while it's off
    private readonly Grid _body, _disc = new() { IsHitTestVisible = false };
    private readonly TextBlock _label;
    private readonly TextBlock? _state;
    private FrameworkElement _icon;
    private readonly ScaleTransform _scale = new(1, 1), _fillScale = new(1, 1);
    private bool _on, _available = true, _down;
    private string _name, _status = "";
    private Color? _fillColour, _iconColour;
    private long _userUntil;

    public event Action? Toggled;
    public event Action? Secondary;

    /// <param name="named">With its text: under a button, inside a pill or a block.</param>
    internal QuickSwitch(string glyph, string label, ControlSize size = ControlSize.Small, bool named = false)
    {
        _size = size;
        var wide = _wide = named && size is ControlSize.Medium or ControlSize.Large;
        _named = named && !wide;
        _name = label;
        Focusable = true;
        FocusVisualStyle = Ui.FocusRing(60);
        Cursor = Cursors.Hand;
        Background = Brushes.Transparent;   // the whole cell takes the click
        _hover.SetResourceReference(Border.BackgroundProperty, "T.Cell");
        _fill.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        _fill.RenderTransformOrigin = new Point(0.5, 0.5);
        _fill.RenderTransform = _fillScale;
        _icon = Icon(glyph, 20);
        if (wide)
        {
            _well = new Border { IsHitTestVisible = false };
            _well.SetResourceReference(Border.BackgroundProperty, "T.Track");
            _disc.Children.Add(_well);
        }
        _disc.Children.Add(_fill);
        _disc.Children.Add(_icon);
        // What sinks and pops: the name under a round button stays where it is.
        _body = new Grid { RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _scale, IsHitTestVisible = false, Children = { _cell, _hover, _disc } };
        Children.Add(_body);
        _label = new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
        _label.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        if (wide)
        {
            _label.FontSize = 12.5;
            _state = new TextBlock { FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis };
            _state.SetResourceReference(TextBlock.ForegroundProperty, "T.CellText2");
            _body.Children.Add(_words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Shrinks(_label, HorizontalAlignment.Left), _state } });
        }
        else if (_named)
        {
            _label.FontSize = 10.5;
            Children.Add(_under = Shrinks(_label, HorizontalAlignment.Center).With(v => { v.VerticalAlignment = VerticalAlignment.Top; v.MaxHeight = NameHeight; }));
        }
        AutomationProperties.SetName(this, label);
        IsOn = false;

        SizeChanged += (_, e) => Fit(e.NewSize);
        MouseEnter += (_, _) => Motion.To(_hover, OpacityProperty, 0.7, 120);
        MouseLeave += (_, _) =>
        {
            Motion.To(_hover, OpacityProperty, 0, 200);
            if (_down) { _down = false; Release(); }
        };
        MouseLeftButtonDown += (_, e) => { _down = true; Press(); e.Handled = true; };
        MouseLeftButtonUp += (_, e) => { if (!_down) return; _down = false; Release(); e.Handled = true; Activate(); };
        MouseRightButtonUp += (_, e) => { e.Handled = true; Secondary?.Invoke(); };
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter) { e.Handled = true; if (!e.IsRepeat) Activate(); }
            else if (e.Key == Key.Apps) { e.Handled = true; Secondary?.Invoke(); }
        };

        // A long name gets a little smaller before it is cut.
        static Viewbox Shrinks(TextBlock text, HorizontalAlignment side) => new() { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = side, Child = text };
    }

    private readonly StackPanel? _words;
    private readonly Viewbox? _under;
    private const double NameHeight = 15;

    /// <summary>The disc in a pill of this size, and the space round it: the same above, below and beside. Never so big that the words have no room.</summary>
    internal static (double Disc, double Inset) DiscIn(double width, double height)
    {
        var inset = Math.Round(Math.Max(height * 0.16, (height - width * 0.36) / 2));
        return (Math.Max(0, height - 2 * inset), inset);
    }

    private void Fit(Size size)
    {
        var (w, h) = (size.Width, _named ? Math.Max(1, size.Height - NameHeight - 3) : size.Height);
        double disc;
        if (_wide && _size == ControlSize.Large)
        {
            // The disc in the top left corner, the words in the bottom left one, both as far in as the corner is round.
            var corner = ControlGrid.Radius(Math.Min(w, h), 2);
            var inset = Math.Round(corner * 0.45);
            disc = Math.Round(Math.Min(w, h) * 0.38);
            _disc.HorizontalAlignment = HorizontalAlignment.Left;
            _disc.VerticalAlignment = VerticalAlignment.Top;
            _disc.Margin = new Thickness(inset, inset, 0, 0);
            _disc.Width = _disc.Height = disc;
            _label.FontSize = ControlGrid.NameSize(h / 2) + 1;
            _state!.FontSize = _label.FontSize - 2;
            _words!.VerticalAlignment = VerticalAlignment.Bottom;
            _words.Margin = new Thickness(inset + 3, 0, inset, inset + 1);
            _cell.CornerRadius = _hover.CornerRadius = new CornerRadius(corner);
        }
        else if (_wide)
        {
            (disc, var inset) = DiscIn(w, h);
            _disc.HorizontalAlignment = HorizontalAlignment.Left;
            _disc.Margin = new Thickness(inset, 0, 0, 0);
            _disc.Width = _disc.Height = disc;
            _label.FontSize = ControlGrid.NameSize(h);
            _state!.FontSize = _label.FontSize - 2;
            _words!.Margin = new Thickness(inset + disc + 8, 0, 9, 1);
        }
        else if (_named)
        {
            // Under a name only a true circle looks right, or an upright capsule.
            disc = Math.Min(w, h);
            _body.VerticalAlignment = VerticalAlignment.Top;
            _body.Width = disc;
            var tall = _body.Height = _size == ControlSize.Tall ? h : disc;
            // The name keeps close to its button, however tall the panel is.
            var top = Math.Max(0, (h - tall) / 2);
            _body.Margin = new Thickness(0, top, 0, 0);
            _under!.Margin = new Thickness(0, top + tall + 3, 0, 0);
            FocusVisualStyle = Ui.FocusRing(60, disc, top, tall);
        }
        else
        {
            // A true circle where the unit is nearly square; a capsule in a stretched panel.
            disc = Math.Min(w, h);
            _body.Width = _body.Height = NearlySquare(w, h) ? disc : double.NaN;
        }
        var room = _words is { } words ? w - words.Margin.Left - words.Margin.Right : w;
        _label.MaxWidth = Cuts ? Math.Max(0, room) : Math.Max(room, _words is null ? 100 : 130);
        if (_size != ControlSize.Large) _cell.CornerRadius = _hover.CornerRadius = new CornerRadius(Math.Min(_named ? disc : w, h) / 2);
        else if (!_wide) _cell.CornerRadius = _hover.CornerRadius = new CornerRadius(ControlGrid.Radius(disc, 2));
        _fill.CornerRadius = _size == ControlSize.Large && !_wide ? _cell.CornerRadius : new CornerRadius(disc / 2);
        if (_well is not null) _well.CornerRadius = _fill.CornerRadius;
        if (_picture is not null) _picture.CornerRadius = _shade.CornerRadius = _fill.CornerRadius;
        FitIcon(_icon, Math.Round(disc * (_wide ? 0.5 : _size == ControlSize.Large ? 0.26 : _named ? 0.4 : 0.36)));
    }

    /// <summary>A name that can be any length (a song) is cut off with dots; the fixed ones get a little smaller instead.</summary>
    internal bool Cuts { get; init; }

    private Border? _picture;
    private readonly Border _shade = new() { Background = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)).Frozen() };

    /// <summary>A picture on the disc (the song's cover), dimmed so the white icon on it always reads. Null takes it off.</summary>
    internal void Show(ImageSource? picture)
    {
        if (picture is null)
        {
            if (_picture is null) return;
            _disc.Children.Remove(_picture);
            _picture = null;
        }
        else
        {
            if (_picture is null) _disc.Children.Insert(_disc.Children.IndexOf(_fill), _picture = new Border { Child = _shade });
            _picture.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill }.With(b => RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality));
        }
        if (ActualHeight > 0) Fit(RenderSize);
        Ink();
    }

    internal static bool NearlySquare(double width, double height) => Math.Max(width, height) < Math.Min(width, height) * 1.15;

    public string Label
    {
        get => _name;
        set { _name = value; AutomationProperties.SetName(this, value); Say(); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; if (_state is not null) _state.Text = value; Say(); AutomationProperties.SetItemStatus(this, value); }
    }

    /// <summary>While it's on, the name under the round button gives way to its state: the minutes left, the power mode.</summary>
    internal bool TellsState { get; init; }

    /// <summary>Takes over from the same switch in another size, with nothing to be seen of the change but the size.</summary>
    internal void Follow(QuickSwitch before)
    {
        (_on, Status, IsAvailable) = (before._on, before.Status, before.IsAvailable);
        Label = before.Label;
        _fill.Opacity = _on ? 1 : 0;
        Ink();
    }

    private void Say()
    {
        _label.Text = _named && TellsState && _on && _status.Length > 0 ? _status : _name;
        ToolTip = _status.Length > 0 ? $"{_name} · {_status}" : _name;
    }

    /// <summary>A Segoe Fluent glyph, or SVG-style path data in a 24×24 box (starts with "M") for a line icon.</summary>
    public string Glyph
    {
        set
        {
            _disc.Children.Remove(_icon);
            _disc.Children.Add(_icon = Icon(value, 20));
            if (ActualHeight > 0) Fit(RenderSize);
            Ink();
        }
    }

    public bool IsOn
    {
        get => _on;
        set
        {
            var was = _on;
            _on = value;
            if (was != value && UIElementAutomationPeer.FromElement(this) is SwitchPeer peer)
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
            Ink();
            Say();
        }
    }

    private void Ink()
    {
        if (_picture is not null) Paint(_icon, Brushes.White);
        else if (_on && (_iconColour ?? (_fillColour is { } on ? ControlTint.GlyphOn(on) : null)) is { } ink) Paint(_icon, new SolidColorBrush(ink).Frozen());
        else Recolour(_icon, _on ? "T.OnAccent" : "T.Text");
    }

    /// <summary>What it looks like when it's on (see <see cref="ControlTint.Look"/>): its fill, null for the accent, and its icon, null for whatever reads on the fill.</summary>
    public void Dress(Color? fill, Color? icon)
    {
        (_fillColour, _iconColour) = (fill, icon);
        if (fill is { } c) _fill.Background = new SolidColorBrush(c).Frozen();
        else _fill.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        Ink();
    }

    /// <summary>False when the feature doesn't exist on this PC; clicking then opens Settings instead.</summary>
    public bool IsAvailable
    {
        get => _available;
        set { _available = value; Opacity = value ? 1 : 0.5; }
    }

    /// <summary>A panel is invisible to screen readers, so the switch announces itself as a toggle button with its status as help text.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new SwitchPeer(this);

    private sealed class SwitchPeer(QuickSwitch owner) : FrameworkElementAutomationPeer(owner), IToggleProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => nameof(QuickSwitch);
        protected override string GetHelpTextCore() => owner.Status.Length > 0 ? owner.Status : base.GetHelpTextCore();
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
            var kick = _size == ControlSize.Small ? 1 : 0.3;   // the same few pixels on something big as on a disc
            Springs.KickScale(_scale, 1 + (_on ? 0.1 : -0.06) * kick, 1, 0.34, 0.5);
        }
    }

    private void Press() => Springs.Scale(_scale, Physics.PressScale(Math.Max(1, _body.ActualWidth), 3.5), 0.16, 1);

    private void Release() => Springs.Scale(_scale, 1, 0.36, IslandTuning.Feel(Hub.Settings.Island).TapDamping);

    /// <summary>A Segoe Fluent glyph, or a 24×24 line icon (path data starting with "M").</summary>
    internal static FrameworkElement Icon(string glyph, double size)
    {
        FrameworkElement icon;
        if (glyph.StartsWith('M'))
        {
            var path = new Path { Data = Geometry.Parse(glyph), StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            icon = new Viewbox { Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
        }
        else
        {
            icon = new TextBlock { Text = glyph };
            icon.SetResourceReference(StyleProperty, "Icon");
        }
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.IsHitTestVisible = false;
        FitIcon(icon, size);
        Recolour(icon, "T.Text");
        return icon;
    }

    private static void FitIcon(FrameworkElement icon, double size)
    {
        if (icon is TextBlock t) t.FontSize = Math.Max(1, size * 0.92);
        else icon.Width = icon.Height = size;
    }

    private static void Paint(FrameworkElement icon, Brush brush)
    {
        if (icon is TextBlock t) t.Foreground = brush;
        else if (icon is Viewbox { Child: Canvas { Children: [Path p] } }) p.Stroke = brush;
    }

    private static void Recolour(FrameworkElement icon, string brush)
    {
        if (icon is TextBlock t) t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        else if (icon is Viewbox { Child: Canvas { Children: [Path p] } }) p.SetResourceReference(Shape.StrokeProperty, brush);
    }
}

/// <summary>
/// Volume or brightness. Lying down it is a pill with its name over a thin track. Upright, or without text, the whole
/// piece is the track and fills up. Press on the thin track to go there; drag anywhere else and the level follows your
/// movement from where it is, so grabbing it never makes it jump. Scroll on it, use the arrow keys, or tap it (volume:
/// tap to mute). The knob and the number show only while you're there.
/// </summary>
public sealed class PillSlider : Grid
{
    private const double KnobWidth = 18, NameHeight = 18;

    private readonly bool _upright;
    private readonly Border _cell = ControlGrid.Cell(), _filled = new();
    private readonly Border? _knob;
    private readonly FrameworkElement _track;   // what the level is measured on
    private readonly RectangleGeometry? _lit;   // the part of the whole piece that is filled
    private readonly List<TextBlock> _values = [], _icons = [];
    private TextBlock? _inkIcon, _inkValue;     // those lying on the filled part
    private readonly TranslateTransform _knobAt = new();
    private readonly ScaleTransform _scale = new(1, 1);
    private double _level, _startLevel;
    private Point _start;
    private bool _dragging, _moved;
    private readonly string _name;

    /// <summary>The level changed by the user (0–100).</summary>
    public event Action<double>? ValueChanged;
    /// <summary>A tap without dragging.</summary>
    public event Action? Tapped;
    /// <summary>A right-click or the Menu key.</summary>
    public event Action? Secondary;
    /// <summary>What else it does, under the level in its tooltip.</summary>
    internal string? Hint { get; init; }

    public static readonly DependencyProperty ShownProperty = DependencyProperty.Register(nameof(Shown), typeof(double), typeof(PillSlider),
        new PropertyMetadata(0.0, (d, _) => ((PillSlider)d).Layout()));
    /// <summary>The level being drawn (animates towards <see cref="Value"/>).</summary>
    public double Shown { get => (double)GetValue(ShownProperty); set => SetValue(ShownProperty, value); }

    /// <param name="named">With its name: over the track, or under an upright one.</param>
    /// <param name="end">What stands at the far end of a thin track: a bigger icon, or a round button of its own. A short one has nothing there.</param>
    internal PillSlider(string glyph, string name, bool upright, bool named, FrameworkElement? end = null)
    {
        _name = name;
        _upright = upright;
        Focusable = true;
        FocusVisualStyle = Ui.FocusRing(60);
        Cursor = Cursors.Hand;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _scale;
        Background = Brushes.Transparent;
        AutomationProperties.SetName(this, name);
        if (upright || !named) (_track, _lit) = Whole(glyph, named);
        else (_track, _knob) = Thin(glyph, end);

        _track.SizeChanged += (_, _) => Layout();
        MouseEnter += (_, _) => Touch(true);
        MouseLeave += (_, _) => { if (!_dragging) Touch(false); };
        MouseLeftButtonDown += (_, e) =>
        {
            if (!IsEnabled) return;
            CaptureMouse();
            _dragging = true; _moved = false;
            _start = e.GetPosition(this);
            var at = e.GetPosition(_track);
            if (_knob is not null && OnTrack(at.X, at.Y - _track.ActualHeight / 2, _track.ActualWidth))
            {
                _moved = true;   // a press there is no tap
                Set(at.X / _track.ActualWidth * 100, true);
            }
            _startLevel = _level;
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (!_dragging || Length < 1) return;
            var by = e.GetPosition(this) - _start;
            if (!_moved && by.Length < 3) return;   // across it is no tap either
            var along = _upright ? -by.Y : by.X;
            _moved = true;
            if (along != 0 || _level != _startLevel) Set(DragLevel(_startLevel, along, Length), true, instant: true);
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_dragging) return;
            ReleaseMouseCapture();
            if (!_moved) { Tapped?.Invoke(); if (!Motion.Still) Springs.KickScale(_scale, 0.985, 1, 0.3, 0.6); }
            e.Handled = true;
        };
        // Also when something takes the pointer away in the middle of a drag.
        LostMouseCapture += (_, _) => { _dragging = false; if (!IsMouseOver) Touch(false); };
        MouseRightButtonUp += (_, e) => { if (Secondary is null) return; e.Handled = true; Secondary(); };
        MouseWheel += (_, e) => { if (IsEnabled) { Set(_level + e.Delta / 30.0, true); e.Handled = true; } };
        KeyDown += (_, e) =>
        {
            if (!IsEnabled || e.OriginalSource != this) return;   // the button at its end has keys of its own
            var step = e.Key switch { Key.Up or Key.Right => 5, Key.Down or Key.Left => -5, Key.PageUp => 20, Key.PageDown => -20, _ => 0 };
            if (step != 0) { Set(_level + step, true); e.Handled = true; }
            else if (e.Key is Key.Space or Key.Enter) { Tapped?.Invoke(); e.Handled = true; }
            else if (e.Key == Key.Apps && Secondary is not null) { Secondary(); e.Handled = true; }
        };
        IsKeyboardFocusedChanged += (_, _) => Touch(IsKeyboardFocused || IsMouseOver);
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.45;
    }

    /// <summary>The name over a thin track, with a knob while you're there.</summary>
    private (FrameworkElement, Border) Thin(string glyph, FrameworkElement? end)
    {
        var track = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), VerticalAlignment = VerticalAlignment.Center };
        track.SetResourceReference(Border.BackgroundProperty, "T.Track");
        (_filled.Height, _filled.CornerRadius, _filled.VerticalAlignment, _filled.HorizontalAlignment) = (5, new CornerRadius(2.5), VerticalAlignment.Center, HorizontalAlignment.Left);
        var knob = new Border
        {
            Width = KnobWidth, Height = 12, CornerRadius = new CornerRadius(6), Opacity = 0, Background = Brushes.White, BorderThickness = new Thickness(0.5), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)).Frozen(),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _knobAt,
        };
        var icon = Glyphs(glyph, 15);
        icon.Margin = new Thickness(0, 0, 8, 0);
        var label = Ui.Text(_name, "Text.Body", 12, FontWeights.SemiBold).With(t => t.TextTrimming = TextTrimming.CharacterEllipsis);
        var value = Number();
        value.SetResourceReference(TextBlock.ForegroundProperty, "T.CellText2");
        value.VerticalAlignment = VerticalAlignment.Center;
        var head = Ui.Grid("*,auto", "*");
        head.Children.Add(label);
        head.Children.Add(value.At(0, 1));
        var bar = Ui.Grid("auto,*", "18");
        bar.Margin = new Thickness(0, 3, 0, 0);
        bar.Children.Add(icon);
        bar.Children.Add(new Grid { Children = { track, _filled, knob } }.At(0, 1));
        var isButton = end is QuickSwitch;
        var content = Ui.Grid("*,auto", "*,auto,auto,*");
        content.Children.Add(head.At(1, 0));
        content.Children.Add(bar.At(2, 0));
        if (end is not null) content.Children.Add(isButton ? end.At(0, 1, 4) : end.At(2, 1));
        Children.Add(_cell);
        Children.Add(content);
        SizeChanged += (_, e) =>
        {
            var h = e.NewSize.Height;
            _cell.CornerRadius = new CornerRadius(Math.Min(e.NewSize.Width, h) / 2);
            label.FontSize = ControlGrid.NameSize(h) - 0.5;
            var (disc, inset) = QuickSwitch.DiscIn(e.NewSize.Width, h);
            if (isButton) { end!.Width = end.Height = disc; end.Margin = new Thickness(12, 0, 0, 0); }
            else if (end is not null) end.Margin = new Thickness(9, 3, 0, 0);
            content.Margin = new Thickness(inset + 9, 0, isButton ? inset : inset + 7, 1);
        };
        return (track, knob);
    }

    /// <summary>The whole piece fills up, from the bottom or from the left. What stands on it is there twice, once for each side of the level, so it reads on both.</summary>
    private (FrameworkElement, RectangleGeometry) Whole(string glyph, bool named)
    {
        var lit = new RectangleGeometry();
        var on = Face(out _inkIcon, out _inkValue);
        on.Children.Insert(0, _filled);
        on.Clip = lit;
        var body = new Grid { IsHitTestVisible = false, Children = { _cell, Face(out var icon, out var value), on } };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        value.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        Children.Add(body);
        if (named)
        {
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(NameHeight) });
            var label = Ui.Text(_name, "Text.Body", 10.5, FontWeights.SemiBold);
            Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Bottom, MaxHeight = 15, IsHitTestVisible = false, Child = label }.At(1, 0));
        }
        body.SizeChanged += (_, e) =>
        {
            var side = Math.Min(e.NewSize.Width, e.NewSize.Height);
            _cell.CornerRadius = _filled.CornerRadius = new CornerRadius(side / 2);
            foreach (var i in _icons) { i.FontSize = Math.Max(1, Math.Round(side * 0.36)); i.Margin = _upright ? new Thickness(0, 0, 0, side * 0.3) : new Thickness(side * 0.36, 0, 0, 0); }
            foreach (var v in _values) v.Margin = _upright ? new Thickness(0, side * 0.32, 0, 0) : new Thickness(0, 0, side * 0.4, 0);
        };
        return (body, lit);

        Grid Face(out TextBlock icon, out TextBlock value)
        {
            icon = Glyphs(glyph, 18);
            value = Number();
            (icon.HorizontalAlignment, icon.VerticalAlignment) = _upright ? (HorizontalAlignment.Center, VerticalAlignment.Bottom) : (HorizontalAlignment.Left, VerticalAlignment.Center);
            (value.HorizontalAlignment, value.VerticalAlignment) = _upright ? (HorizontalAlignment.Center, VerticalAlignment.Top) : (HorizontalAlignment.Right, VerticalAlignment.Center);
            return new Grid { Children = { icon, value } };
        }
    }

    private TextBlock Glyphs(string glyph, double size)
    {
        var icon = (TextBlock)QuickSwitch.Icon(glyph, size);
        _icons.Add(icon);
        return icon;
    }

    private TextBlock Number()
    {
        var value = Ui.Text("", "Text.Caption", 11);
        value.Opacity = 0;
        _values.Add(value);
        return value;
    }

    private double Length => _upright ? _track.ActualHeight : _track.ActualWidth;

    /// <summary>The knob and the number come while the pointer or the keyboard is on it.</summary>
    private void Touch(bool on)
    {
        on &= IsEnabled;
        if (_knob is not null) Motion.To(_knob, OpacityProperty, on ? 1 : 0, on ? 120 : 220);
        foreach (var value in _values) Motion.To(value, OpacityProperty, on ? 1 : 0, on ? 120 : 220);
    }

    /// <summary>A press on the thin track, or near enough to have meant it (measured from its left end and its middle).</summary>
    internal static bool OnTrack(double x, double y, double length) => length >= 1 && x >= -6 && x <= length + 6 && Math.Abs(y) <= 10;

    /// <summary>Dragging follows the hand: the level moves by the distance dragged over the track's length.</summary>
    internal static double DragLevel(double startLevel, double dragged, double length) =>
        length <= 0 ? startLevel : Math.Clamp(startLevel + dragged / length * 100, 0, 100);

    /// <summary>The colour of the filled part: null follows the theme's own colour of that name.</summary>
    internal void Dress(string key, Color? fill)
    {
        if (fill is { } c) _filled.Background = new SolidColorBrush(c).Frozen();
        else _filled.SetResourceReference(Border.BackgroundProperty, key);
        if (_inkIcon is null || _inkValue is null) return;
        foreach (var text in new[] { _inkIcon, _inkValue })
            if ((fill ?? (key == "T.Accent" ? null : (TryFindResource(key) as SolidColorBrush)?.Color)) is { } ground) text.Foreground = new SolidColorBrush(ControlTint.GlyphOn(ground)).Frozen();
            else text.SetResourceReference(TextBlock.ForegroundProperty, "T.OnAccent");
    }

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
        protected override string GetClassNameCore() => nameof(PillSlider);
        protected override AutomationOrientation GetOrientationCore() => owner._upright ? AutomationOrientation.Vertical : AutomationOrientation.Horizontal;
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

    public void SetGlyph(string glyph) { foreach (var icon in _icons) icon.Text = glyph; }

    private void Set(double level, bool byUser, bool instant = false)
    {
        level = Math.Clamp(level, 0, 100);
        _level = level;
        foreach (var value in _values) value.Text = $"{level:0}";
        AutomationProperties.SetItemStatus(this, $"{level:0}%");
        if (instant || Motion.Still || !IsLoaded) { Springs.Stop(this, ShownProperty); Shown = level; }
        else Springs.To(this, ShownProperty, level, 0.32, 0.92);
        if (byUser) ValueChanged?.Invoke(level);
    }

    private void Layout()
    {
        if (Length < 1) return;
        var filled = Length * Math.Clamp(Shown, 0, 100) / 100;
        if (_lit is not null) _lit.Rect = _upright ? new Rect(0, Length - filled, _track.ActualWidth, filled) : new Rect(0, 0, filled, _track.ActualHeight);
        else _filled.Width = filled;
        _knobAt.X = Math.Clamp(filled - KnobWidth / 2, 0, Math.Max(0, Length - KnobWidth));
        ToolTip = $"{_name} {_level:0}%" + (Hint is null ? "" : "\n" + Hint);
    }
}
