using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>
/// Physical behaviour for the standard controls, switched on from their templates in Controls.xaml
/// (<c>d:Touch.Switch="True"</c>, <c>d:Touch.Slider="True"</c>). Everything moves on <see cref="Springs"/>, so it
/// keeps momentum when interrupted, follows the theme's animation pace and snaps instantly under Reduced Motion.
/// <list type="bullet">
/// <item>Switch: the knob widens under your finger, can be dragged and flicked, travels with a small bounce and
/// bulges for a moment when it is toggled from the keyboard.</item>
/// <item>Check box: the box dips under the pointer and pops as the tick lands.</item>
/// <item>Slider: the bead stretches with the speed you drag it, the whole slider stretches with rubber-band
/// resistance when you pull past either end, and it springs back (or bumps) when you let go or hit an end.</item>
/// </list>
/// </summary>
public static class Touch
{
    public static readonly DependencyProperty SwitchProperty = DependencyProperty.RegisterAttached(
        "Switch", typeof(bool), typeof(Touch), new PropertyMetadata(false, (d, e) => { if ((bool)e.NewValue && d is FrameworkElement f) Attach(f, root => SwitchFeel.Create(root)); }));
    public static void SetSwitch(DependencyObject d, bool v) => d.SetValue(SwitchProperty, v);
    public static bool GetSwitch(DependencyObject d) => (bool)d.GetValue(SwitchProperty);

    public static readonly DependencyProperty SliderProperty = DependencyProperty.RegisterAttached(
        "Slider", typeof(bool), typeof(Touch), new PropertyMetadata(false, (d, e) => { if ((bool)e.NewValue && d is FrameworkElement f) Attach(f, root => SliderFeel.Create(root)); }));
    public static void SetSlider(DependencyObject d, bool v) => d.SetValue(SliderProperty, v);
    public static bool GetSlider(DependencyObject d) => (bool)d.GetValue(SliderProperty);

    public static readonly DependencyProperty CheckProperty = DependencyProperty.RegisterAttached(
        "Check", typeof(bool), typeof(Touch), new PropertyMetadata(false, (d, e) => { if ((bool)e.NewValue && d is FrameworkElement f) Attach(f, root => CheckFeel.Create(root)); }));
    public static void SetCheck(DependencyObject d, bool v) => d.SetValue(CheckProperty, v);
    public static bool GetCheck(DependencyObject d) => (bool)d.GetValue(CheckProperty);

    private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached("State", typeof(object), typeof(Touch));

    /// <summary>Wire the behaviour once, the first time the template root is loaded (it may load again on every page visit).</summary>
    private static void Attach(FrameworkElement root, Func<FrameworkElement, object?> create)
    {
        void Loaded(object? s, RoutedEventArgs e)
        {
            if (root.GetValue(StateProperty) is not null) return;
            root.SetValue(StateProperty, create(root) ?? new object());
        }
        root.Loaded += Loaded;
    }

    // ------------------------------------------------------------------ switch
    private sealed class SwitchFeel
    {
        private const double Knob = 16, Wide = 22, Travel = 18, Slop = 3;
        private readonly ToggleButton _button;
        private readonly FrameworkElement _knob, _on;
        private readonly TranslateTransform _x;
        private bool _down, _dragged, _touched;
        private double _grab, _from, _speed, _lastX;
        private readonly Stopwatch _clock = new();

        public static SwitchFeel? Create(FrameworkElement root)
        {
            if (root.TemplatedParent is not ToggleButton b) return null;
            if (b.Template.FindName("knob", b) is not FrameworkElement knob || b.Template.FindName("on", b) is not FrameworkElement on) return null;
            return new SwitchFeel(b, knob, on);
        }

        private SwitchFeel(ToggleButton b, FrameworkElement knob, FrameworkElement on)
        {
            _button = b; _knob = knob; _on = on;
            // Its own transform: one written in a template is shared between every switch and frozen.
            _x = new TranslateTransform();
            knob.RenderTransform = _x;
            Snap();
            b.Checked += (_, _) => Settle();
            b.Unchecked += (_, _) => Settle();
            b.PreviewMouseLeftButtonDown += OnDown;
            b.PreviewMouseMove += OnMove;
            b.PreviewMouseLeftButtonUp += OnUp;
            b.LostMouseCapture += (_, _) => { if (_down) { _down = false; Settle(); } };
        }

        private bool On => _button.IsChecked == true;

        private void Snap()
        {
            _knob.Width = Knob;
            _x.X = On ? Travel : 0;
            _on.Opacity = On ? 1 : 0;
        }

        /// <summary>Where the knob's left edge goes for a state and a knob width (the knob grows towards the middle).</summary>
        private static double Spot(bool on, double width) => on ? Travel - (width - Knob) : 0;

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            _down = true; _dragged = false; _touched = true; _speed = 0;
            _grab = _lastX = e.GetPosition(_button).X;
            _from = Spot(On, Wide);
            _clock.Restart();
            // Pressed: the knob widens towards the other side, as if it is about to slide over.
            Springs.To(_knob, FrameworkElement.WidthProperty, Wide, 0.2, 0.9);
            Springs.To(_x, TranslateTransform.XProperty, _from, 0.2, 0.9);
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_down || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(_button).X;
            if (!_dragged && Math.Abs(p - _grab) < Slop) return;
            _dragged = true;
            _speed = Physics.Velocity(_speed, p - _lastX, _clock.Elapsed.TotalSeconds);
            _clock.Restart();
            _lastX = p;
            // The knob follows the pointer and stretches a little past either end of the track.
            var x = Physics.Resist(_from + p - _grab, 0, Travel - (Wide - Knob), 3);
            Springs.Stop(_x, TranslateTransform.XProperty);
            Springs.Stop(_on, UIElement.OpacityProperty);
            _x.X = x;
            _on.Opacity = Math.Clamp(x / (Travel - (Wide - Knob)), 0, 1) * 0.85 + (On ? 0.15 : 0);
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_down) return;
            _down = false;
            if (!_dragged)
            {
                // A plain click: the button toggles itself and Checked/Unchecked settle the knob. Released outside
                // the switch it doesn't toggle, so the widened knob still has to round off.
                var was = On;
                _button.Dispatcher.BeginInvoke(() => { if (On == was && !_down) Settle(); }, System.Windows.Threading.DispatcherPriority.Input);
                return;
            }
            // A drag decides by where the knob was let go (or which way it was flicked), not by the click.
            e.Handled = true;
            _button.ReleaseMouseCapture();
            var lands = Physics.SwitchLands(_x.X / (Travel - (Wide - Knob)), _speed);
            if (lands != On) _button.SetCurrentValue(ToggleButton.IsCheckedProperty, lands);
            else Settle();
        }

        private void Settle()
        {
            if (_down) return;   // still held: it settles on release
            var to = On ? Travel : 0;
            // Width and position spring together so the knob slides over and rounds off as it arrives, with
            // a small bounce off the end of the track.
            Springs.To(_knob, FrameworkElement.WidthProperty, Knob, 0.34, 0.62);
            Springs.To(_x, TranslateTransform.XProperty, to, 0.34, 0.68);
            Springs.To(_on, UIElement.OpacityProperty, On ? 1 : 0, 0.26, 1);
            // Toggled without a press (keyboard, or a setting changed elsewhere): a quick bulge shows it moved.
            if (!_touched) Springs.Kick(_knob, FrameworkElement.WidthProperty, 60, Knob, 0.3, 0.6);
            _touched = _dragged = false;
        }
    }

    // ------------------------------------------------------------------ check box
    /// <summary>The box dips when pressed and pops a little bigger as the tick lands (and when it is cleared, less).</summary>
    private sealed class CheckFeel
    {
        public static CheckFeel? Create(FrameworkElement box)
            => box.TemplatedParent is ToggleButton b ? new CheckFeel(b, box) : null;

        private CheckFeel(ToggleButton b, FrameworkElement box)
        {
            var s = new ScaleTransform(1, 1);
            box.RenderTransformOrigin = new Point(0.5, 0.5);
            box.RenderTransform = s;
            void To(double v, double response, double damping)
            {
                Springs.To(s, ScaleTransform.ScaleXProperty, v, response, damping);
                Springs.To(s, ScaleTransform.ScaleYProperty, v, response, damping);
            }
            b.PreviewMouseLeftButtonDown += (_, _) => To(0.86, 0.14, 1);
            b.LostMouseCapture += (_, _) => To(1, 0.34, 0.5);
            b.Checked += (_, _) => { Springs.Kick(s, ScaleTransform.ScaleXProperty, 2.2, 1, 0.3, 0.45); Springs.Kick(s, ScaleTransform.ScaleYProperty, 2.2, 1, 0.3, 0.45); };
            b.Unchecked += (_, _) => { Springs.Kick(s, ScaleTransform.ScaleXProperty, 1, 1, 0.3, 0.55); Springs.Kick(s, ScaleTransform.ScaleYProperty, 1, 1, 0.3, 0.55); };
        }
    }

    // ------------------------------------------------------------------ slider
    private sealed class SliderFeel
    {
        private const double Band = 14;
        private readonly Slider _slider;
        private readonly FrameworkElement _root;
        private readonly Track _track;
        private readonly Thumb _thumb;
        private readonly ScaleTransform _stretch = new(1, 1);
        private readonly ScaleTransform? _bead;
        private double _grab, _speed, _last;
        private Point _trackAt;
        private bool _dragging;
        private readonly Stopwatch _clock = new();

        public static SliderFeel? Create(FrameworkElement root)
        {
            if (root.TemplatedParent is not Slider s) return null;
            if (s.Template.FindName("PART_Track", s) is not Track { Thumb: { } thumb } track) return null;
            return new SliderFeel(s, root, track, thumb);
        }

        private SliderFeel(Slider slider, FrameworkElement root, Track track, Thumb thumb)
        {
            _slider = slider; _root = root; _track = track; _thumb = thumb;
            root.RenderTransform = _stretch;
            thumb.ApplyTemplate();
            _bead = thumb.Template?.FindName("grow", thumb) as ScaleTransform;
            if (_bead is { IsFrozen: true } && VisualTreeHelper.GetChildrenCount(thumb) > 0 && VisualTreeHelper.GetChild(thumb, 0) is UIElement body)
                body.RenderTransform = _bead = new ScaleTransform(1, 1);   // shared from the template: give this one its own
            thumb.MouseEnter += (_, _) => { if (!_dragging) Bead(1.14, 1.14, 0.24, 1); };
            thumb.MouseLeave += (_, _) => { if (!_dragging) Bead(1, 1, 0.3, 1); };
            thumb.DragStarted += OnStart;
            thumb.DragDelta += OnDelta;
            thumb.DragCompleted += OnEnd;
            slider.PreviewKeyDown += OnKey;
        }

        private bool Vertical => _slider.Orientation == Orientation.Vertical;
        private double Length => Vertical ? _track.ActualHeight : _track.ActualWidth;
        private double ThumbLength => Vertical ? _thumb.ActualHeight : _thumb.ActualWidth;

        // Measured against the slider itself, whose own transform never changes: the track sits inside the part
        // that stretches, so measuring against it would shrink the pull while the slider is stretched.
        private double Pointer() { var p = Mouse.GetPosition(_slider); return Vertical ? p.Y - _trackAt.Y : p.X - _trackAt.X; }
        private double ThumbCentre() { var c = _thumb.TranslatePoint(new Point(_thumb.ActualWidth / 2, _thumb.ActualHeight / 2), _track); return Vertical ? c.Y : c.X; }

        /// <summary>Scale the bead: along the track and across it (swapped on a vertical slider).</summary>
        private void Bead(double along, double across, double response, double damping)
        {
            if (_bead is null) return;
            Springs.To(_bead, Vertical ? ScaleTransform.ScaleYProperty : ScaleTransform.ScaleXProperty, along, response, damping);
            Springs.To(_bead, Vertical ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty, across, response, damping);
        }

        private void OnStart(object sender, DragStartedEventArgs e)
        {
            _dragging = true;
            _speed = 0;
            SetStretch(1, 1, immediate: true);
            _trackAt = _track.TranslatePoint(new Point(0, 0), _slider);
            _last = Pointer();
            _grab = _last - ThumbCentre();
            _clock.Restart();
            // Picked up: the bead swells and flattens a touch, like a drop pressed under a fingertip.
            Bead(1.32, 0.9, 0.2, 0.85);
        }

        private void OnDelta(object sender, DragDeltaEventArgs e)
        {
            var p = Pointer();
            _speed = Physics.Velocity(_speed, p - _last, _clock.Elapsed.TotalSeconds);
            _clock.Restart();
            _last = p;
            // Faster drags stretch the bead along the track.
            var (along, across) = Physics.Stretch(_speed, 0.22);
            Bead(1.32 * along, 0.9 * across, 0.14, 1);

            // Past either end the slider itself stretches after the pointer, from its other end, with rubber-band
            // resistance; the value stays at its limit.
            var half = ThumbLength / 2;
            var wanted = p - _grab;
            var over = wanted - Math.Clamp(wanted, half, Math.Max(half, Length - half));
            Pull(Physics.RubberBand(over, Band));
        }

        /// <summary>Stretch the whole slider by <paramref name="band"/> px towards the side being pulled (0 = rest).</summary>
        private void Pull(double band)
        {
            var size = Vertical ? _root.ActualHeight : _root.ActualWidth;
            if (size < 1) return;
            var origin = band >= 0 ? 0.0 : 1.0;   // anchored at the far end, so only the pulled end moves
            _root.RenderTransformOrigin = Vertical ? new Point(0.5, origin) : new Point(origin, 0.5);
            var along = 1 + Math.Abs(band) / size;
            var across = 1 - (along - 1) * 2.5;   // and a little thinner, as stretched material is
            SetStretch(along, Math.Max(0.85, across), immediate: true);
        }

        private void SetStretch(double along, double across, bool immediate, double response = 0.4, double damping = 0.5)
        {
            var (a, b) = Vertical ? (ScaleTransform.ScaleYProperty, ScaleTransform.ScaleXProperty) : (ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty);
            if (immediate)
            {
                Springs.Stop(_stretch, a); Springs.Stop(_stretch, b);
                _stretch.SetValue(a, along); _stretch.SetValue(b, across);
                return;
            }
            Springs.To(_stretch, a, along, response, damping);
            Springs.To(_stretch, b, across, response, damping);
        }

        private void OnEnd(object sender, DragCompletedEventArgs e)
        {
            _dragging = false;
            // Let go: a stretched slider snaps back with a small bounce, and the bead wobbles back to round.
            SetStretch(1, 1, immediate: false, 0.42, 0.5);
            var over = _thumb.IsMouseOver;
            Bead(over ? 1.14 : 1, over ? 1.14 : 1, 0.42, 0.42);
        }

        /// <summary>Arrow keys against an end: the slider bumps into it instead of silently doing nothing.</summary>
        private void OnKey(object sender, KeyEventArgs e)
        {
            var up = e.Key is Key.Right or Key.Up or Key.PageUp or Key.End;
            var down = e.Key is Key.Left or Key.Down or Key.PageDown or Key.Home;
            if (_slider.IsDirectionReversed) (up, down) = (down, up);
            var atEnd = (up && _slider.Value >= _slider.Maximum) || (down && _slider.Value <= _slider.Minimum);
            if (!atEnd) return;
            var size = Vertical ? _root.ActualHeight : _root.ActualWidth;
            if (size < 1) return;
            // On screen, "up" on a vertical slider is towards the top (the start of its axis).
            var towardsStart = Vertical ? up : down;
            _root.RenderTransformOrigin = Vertical ? new Point(0.5, towardsStart ? 1 : 0) : new Point(towardsStart ? 1 : 0, 0.5);
            var prop = Vertical ? ScaleTransform.ScaleYProperty : ScaleTransform.ScaleXProperty;
            Springs.Kick(_stretch, prop, 120 / size, 1, 0.3, 0.45);   // a few pixels, whatever the slider's length
        }
    }
}
