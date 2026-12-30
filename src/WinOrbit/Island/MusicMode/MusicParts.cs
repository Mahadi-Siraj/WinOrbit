using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>The buttons, labels and bars of Music Mode: white on the song's own dark colours, whatever the theme.</summary>
internal static class MusicParts
{
    internal static readonly SolidColorBrush White = Paint(255, 255, 255, 255), MarkInk = Paint(0xA0, 255, 255, 255), Ink = Paint(255, 0x10, 0x10, 0x14),
        Veil = Paint(0x26, 255, 255, 255), VeilOver = Paint(0x40, 255, 255, 255), Sheet = Paint(0xE6, 0x12, 0x12, 0x16), Edge = Paint(0x2E, 255, 255, 255);

    /// <summary>The serif of the clock and of the looks that are set like print.</summary>
    internal static readonly FontFamily Serif = new("Sitka Display, Constantia, Georgia");

    internal static SolidColorBrush Paint(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    internal static TextBlock Label(string text, double size, FontWeight weight, double opacity = 1) => new()
    {
        Text = text, FontSize = size, FontWeight = weight, Foreground = White, Opacity = opacity, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    internal static TextBlock Icon(string glyph, double size, double opacity = 1)
    {
        var t = new TextBlock { Text = glyph, FontSize = size, Foreground = White, Opacity = opacity, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        return t;
    }

    /// <summary>A round or pill button. Lights up under the pointer, has a ring when reached with the keyboard, and sinks when pressed.</summary>
    internal static Button Button(object content, string name, Action click, double height = 40, double width = double.NaN, bool solid = false, string? tip = null, double? radius = null)
    {
        var rest = solid ? White : Brushes.Transparent;
        var b = new Button
        {
            Content = content, Height = height, Width = width, Cursor = Cursors.Hand, ToolTip = tip ?? name, Foreground = solid ? Ink : White, Background = rest,
            Padding = new Thickness(double.IsNaN(width) ? 14 : 0, 0, double.IsNaN(width) ? 14 : 0, 0), FocusVisualStyle = null, FontSize = 13, FontWeight = FontWeights.SemiBold,
            Template = Template(radius ?? height / 2), RenderTransformOrigin = new(0.5, 0.5),
        };
        if (content is TextBlock t) t.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { Source = b });
        AutomationProperties.SetName(b, name);
        var press = new ScaleTransform(1, 1);
        b.RenderTransform = press;
        void Press(double to) { Springs.Scale(press, to, 0.24, 0.6); }
        b.PreviewMouseLeftButtonDown += (_, _) => Press(0.92);
        b.PreviewMouseLeftButtonUp += (_, _) => Press(1);
        b.MouseLeave += (_, _) => Press(1);
        b.IsEnabledChanged += (_, _) => b.Opacity = b.IsEnabled ? 1 : 0.35;
        b.Click += (_, _) => click();
        return b;
    }

    private static ControlTemplate Template(double radius)
    {
        var over = new FrameworkElementFactory(typeof(Border), "Over");
        over.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        over.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        over.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        content.SetBinding(FrameworkElement.MarginProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
        over.AppendChild(content);
        var back = new FrameworkElementFactory(typeof(Border));
        back.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        back.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
        back.AppendChild(over);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = back };
        template.Triggers.Add(new Trigger { Property = UIElement.IsMouseOverProperty, Value = true, Setters = { new Setter(Border.BackgroundProperty, Veil, "Over") } });
        template.Triggers.Add(new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true, Setters = { new Setter(Border.BorderBrushProperty, White, "Over") } });
        template.Seal();
        return template;
    }

    /// <summary>One choice out of a few, side by side in a pill.</summary>
    internal sealed class Choice : Border
    {
        private readonly List<(string Id, Button Button)> _all = new();

        internal Choice(Action<string> picked, params (string Id, string Name)[] options)
        {
            CornerRadius = new CornerRadius(20);
            Background = Veil;
            Padding = new Thickness(3);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (id, name) in options)
            {
                var b = MusicParts.Button(name, name, () => { Pick(id); picked(id); }, 34);
                _all.Add((id, b));
                row.Children.Add(b);
            }
            Child = row;
        }

        internal void Pick(string id)
        {
            foreach (var (other, b) in _all)
            {
                b.Background = other == id ? White : Brushes.Transparent;
                b.Foreground = other == id ? Ink : White;
                AutomationProperties.SetItemStatus(b, other == id ? Lang.T("Selected") : "");
            }
        }
    }

    /// <summary>A slim white bar to click, drag or move with the arrow keys: the song's position, or the volume.</summary>
    internal sealed class Bar : Grid
    {
        private readonly Border _track, _fill;
        private readonly double _thin;
        private double _value;
        private IReadOnlyList<(double From, double To)> _marks = [];
        private readonly SongLine.Outline _outline = new();
        /// <summary>The song's own shape instead of a plain bar.</summary>
        internal bool OfSong { get; init; }
        internal bool IsDragging { get; private set; }
        internal bool Interactive { get; set; } = true;
        internal event Action<double>? Dragging;
        internal event Action<double>? Committed;

        internal Bar(string name, double thin = 4)
        {
            _thin = thin;
            Height = 18;
            Focusable = true;
            FocusVisualStyle = null;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            AutomationProperties.SetName(this, name);
            _track = new Border { CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, Background = Paint(0x48, 255, 255, 255) };
            _fill = new Border { CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Background = White };
            Children.Add(_track);
            Children.Add(_fill);
            Thicken();
            SizeChanged += (_, _) => Fill();
            MouseEnter += (_, _) => Thicken();
            MouseLeave += (_, _) => Thicken();
            GotKeyboardFocus += (_, _) => Thicken();
            LostKeyboardFocus += (_, _) => Thicken();
            LostMouseCapture += (_, _) => { IsDragging = false; Thicken(); };
        }

        /// <summary>Stretches of the song to point out, as shares of it: thin lines under the bar.</summary>
        internal IReadOnlyList<(double From, double To)> Marks
        {
            get => _marks;
            set { if (_marks.SequenceEqual(value)) return; _marks = value; InvalidateVisual(); }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var shape = OfSong ? Hub.SongReliefs?.Current : null;
            _track.Visibility = _fill.Visibility = shape is null ? Visibility.Visible : Visibility.Hidden;
            if (shape is not null)
            {
                const double tall = 12;   // the chorus marks lie right under it
                dc.PushTransform(new TranslateTransform(0, (ActualHeight - tall) / 2));
                _outline.Draw(dc, shape, ActualWidth, tall, _track.Height, 0, _value, White, Faint);
                dc.Pop();
            }
            foreach (var (from, to) in _marks)
                dc.DrawRoundedRectangle(MarkInk, null, new Rect(from * ActualWidth, ActualHeight / 2 + 6, Math.Max(3, (to - from) * ActualWidth), 2), 1, 1);
        }

        private static readonly Brush Faint = Paint(0x48, 255, 255, 255);

        private void Thicken()
        {
            _track.Height = _fill.Height = Interactive && (IsMouseOver || IsDragging || IsKeyboardFocused) ? 7 : _thin;
            if (OfSong) InvalidateVisual();
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;   // never drags the window
            if (!Interactive) return;
            IsDragging = CaptureMouse();
            Set(e.GetPosition(this).X);
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (IsDragging) Set(e.GetPosition(this).X); }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!IsDragging) return;
            e.Handled = true;
            ReleaseMouseCapture();
            Committed?.Invoke(_value);
        }

        internal void Step(double by)
        {
            if (!Interactive) return;
            Value = _value + by;
            Committed?.Invoke(_value);
        }

        internal double Value
        {
            get => _value;
            set { if (IsDragging) return; _value = Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1); Fill(); }
        }

        private void Set(double x)
        {
            _value = ActualWidth > 0 ? Math.Clamp(x / ActualWidth, 0, 1) : 0;
            Fill();
            Dragging?.Invoke(_value);
        }

        private void Fill()
        {
            _fill.Width = Math.Max(_thin, ActualWidth * _value);
            if (OfSong) InvalidateVisual();
        }

        /// <summary>Screen readers see a slider from 0 to 100.</summary>
        private sealed class Peer(Bar bar) : FrameworkElementAutomationPeer(bar), IRangeValueProvider
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
            protected override string GetClassNameCore() => "Slider";
            public override object GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
            public double Value => Math.Round(bar._value * 100);
            public bool IsReadOnly => !bar.Interactive;
            public double Maximum => 100;
            public double Minimum => 0;
            public double SmallChange => 5;
            public double LargeChange => 10;
            public void SetValue(double value) { if (!IsReadOnly) { bar.Value = value / 100; bar.Committed?.Invoke(bar._value); } }
        }
    }
}
