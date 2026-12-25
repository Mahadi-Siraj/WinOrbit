using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>
/// Big numerals with water in them. The pointer stirs it, carrying the widget makes it slosh, and each new minute a drop
/// falls in. Drawn frame by frame only while the water moves, which is a few seconds at a time; then nothing runs.
/// </summary>
internal sealed class WaterType : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(WaterType), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty WaterProperty = DependencyProperty.Register("Water", typeof(Brush), typeof(WaterType), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((WaterType)d)._deep = null));
    private static readonly Pen Shine = MakeShine();

    internal const int Columns = 64;
    internal const double Highest = 7;   // how far the surface may leave its level, in units of this drawing
    private readonly double[] _height = new double[Columns], _speed = new double[Columns];
    private readonly FrameLoop _loop;
    private readonly double _size;
    private Geometry _digits = Geometry.Empty;
    private Brush? _deep;
    private string _text = "";
    private double _level, _shown;
    private double? _drop;
    private double _fall;
    private Point? _pointer, _spot;
    private Window? _window;

    internal WaterType(double size)
    {
        _size = size;
        _loop = new FrameLoop(Frame);
        SetResourceReference(InkProperty, "T.Text");
        SetResourceReference(WaterProperty, "T.Own.water");
        MouseMove += (_, e) => Stir(e.GetPosition(this));
        MouseLeave += (_, _) => _pointer = null;
        IsVisibleChanged += (_, _) => { if (!IsVisible) Settle(); };
        Loaded += (_, _) => { _window = Window.GetWindow(this); if (_window is not null) _window.LocationChanged += Carried; };
        Unloaded += (_, _) => { if (_window is not null) _window.LocationChanged -= Carried; _window = null; Settle(); };
    }

    private static Pen MakeShine()
    {
        var p = new Pen(new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)), 1.3);
        p.Freeze();
        return p;
    }

    private static bool Still => Motion.Intensity <= 0.01;
    internal bool Moving => _loop.Running;

    /// <summary>The time, and how full the numerals are (0 to 1).</summary>
    internal void Show(string text, double level)
    {
        if (text != _text)
        {
            var first = _text.Length == 0;
            _text = text;
            var type = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), _size, Brushes.Black, 1.0);
            var shape = type.BuildGeometry(default);
            var b = shape.Bounds;
            shape = shape.Clone();
            shape.Transform = new TranslateTransform(-b.X, -b.Y);
            shape.Freeze();
            _digits = shape;
            AutomationProperties.SetName(this, text);
            InvalidateMeasure();
            if (!first && !Still && IsVisible) { _drop = -10; _fall = 0; }
        }
        _level = Math.Clamp(level, 0, 1);
        if (Still || !IsVisible) _shown = _level;
        else _loop.Run(true);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size available) => _digits.IsEmpty() ? new(1, 1) : _digits.Bounds.Size;
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    private sealed class Peer(WaterType owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(WaterType);
    }

    // ----------------------------------------------------------------- what moves it
    private void Stir(Point at)
    {
        if (_pointer is { } from && ActualWidth > 0) Push(at.X / ActualWidth, at.X - from.X);
        _pointer = at;
    }

    /// <summary>A hand moving through the water: it rises in front of it and falls behind it.</summary>
    internal void Push(double where, double by)
    {
        if (Still) return;
        Stroke(_speed, where, by);
        _loop.Run(true);
    }

    internal static void Stroke(double[] speed, double where, double by)
    {
        by = Math.Clamp(by, -14, 14);
        var c = where * (speed.Length - 1);
        for (var i = 0; i < speed.Length; i++)
        {
            var d = (i - c) / 4;
            speed[i] += by * 9 * d * Math.Exp(-d * d);   // as much up as down, so no water is made
        }
    }

    private void Carried(object? sender, EventArgs e)
    {
        if (_window is null) return;
        var now = new Point(_window.Left, _window.Top);
        if (_spot is { } was && !Still && IsVisible)
        {
            Slosh(_speed, now.X - was.X);
            _loop.Run(true);
        }
        _spot = now;
    }

    /// <summary>Carried to the right, the water stays behind and climbs on the left.</summary>
    internal static void Slosh(double[] speed, double by)
    {
        by = Math.Clamp(by, -20, 20);
        for (var i = 0; i < speed.Length; i++) speed[i] -= by * 3.2 * (2.0 * i / (speed.Length - 1) - 1);
    }

    // ----------------------------------------------------------------- the water
    private void Frame(double dt)
    {
        var tall = Math.Max(1, ActualHeight);
        _shown = FrameLoop.Follow(_shown, _level, dt, 0.5, 0.45);
        if (Math.Abs(_shown - _level) < 0.001) _shown = _level;
        if (_drop is { } y)
        {
            _fall += 420 * dt;
            y += _fall * dt;
            _drop = y;
            if (y >= tall * (1 - _shown))
            {
                _drop = null;
                Splash(_speed, DropAt);
            }
        }
        var moving = Step(_height, _speed, dt);
        InvalidateVisual();
        if (!moving && _drop is null && _shown == _level) _loop.Run(false);
    }

    /// <summary>Over the last numeral, the one that has just changed.</summary>
    private const double DropAt = 0.88;

    internal static void Splash(double[] speed, double where)
    {
        var c = where * (speed.Length - 1);
        double sum = 0;
        for (var i = 0; i < speed.Length; i++) { var d = (i - c) / 2.4; var push = 120 * Math.Exp(-d * d); speed[i] -= push; sum += push; }
        for (var i = 0; i < speed.Length; i++) speed[i] += sum / speed.Length;
    }

    /// <summary>One moment of a row of joined springs. False once it lies still.</summary>
    internal static bool Step(double[] height, double[] speed, double dt)
    {
        const double pull = 1500, home = 26, drag = 1.7, slice = 1 / 120.0;
        var n = height.Length;
        for (var left = Math.Clamp(dt, 0, 0.1); left > 1e-6; left -= slice)
        {
            var t = Math.Min(slice, left);
            for (var i = 0; i < n; i++)
            {
                double a = height[Math.Max(0, i - 1)], b = height[Math.Min(n - 1, i + 1)];
                speed[i] += ((a + b - 2 * height[i]) * pull - height[i] * home - speed[i] * drag) * t;
            }
            for (var i = 0; i < n; i++)
            {
                height[i] += speed[i] * t;
                if (Math.Abs(height[i]) > Highest) { height[i] = Math.Sign(height[i]) * Highest; speed[i] *= -0.2; }
            }
        }
        for (var i = 0; i < n; i++)
            if (Math.Abs(height[i]) > 0.06 || Math.Abs(speed[i]) > 0.6) return true;
        Array.Clear(height);
        Array.Clear(speed);
        return false;
    }

    /// <summary>At rest at once, at its level.</summary>
    internal void Settle()
    {
        _loop.Run(false);
        _drop = null;
        _pointer = _spot = null;
        Array.Clear(_height);
        Array.Clear(_speed);
        _shown = _level;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_digits.IsEmpty() || GetValue(InkProperty) is not Brush ink) return;
        double w = _digits.Bounds.Width, h = _digits.Bounds.Height;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // the pointer is felt between the strokes too
        dc.DrawGeometry(ink, null, _digits);
        if (GetValue(WaterProperty) is not SolidColorBrush water) return;
        if (_deep is null)
        {
            _deep = new LinearGradientBrush(water.Color, Wallpaper.ColorMath.Lerp(water.Color, Color.FromRgb(0x06, 0x3A, 0x8C), 0.45), 90);
            _deep.Freeze();
        }
        var surface = h * (1 - _shown);
        if (_shown > 0.002)
        {
            StreamGeometry body = new(), top = new();
            using (var c = body.Open())
            using (var s = top.Open())
            {
                c.BeginFigure(new Point(0, h + 1), true, true);
                for (var i = 0; i < Columns; i++)
                {
                    var p = new Point(w * i / (Columns - 1), surface - _height[i]);
                    c.LineTo(p, false, true);
                    if (i == 0) s.BeginFigure(p, false, false); else s.LineTo(p, true, true);
                }
                c.LineTo(new Point(w, h + 1), false, false);
            }
            body.Freeze(); top.Freeze();
            dc.PushClip(_digits);
            dc.DrawGeometry(_deep, null, body);
            dc.DrawGeometry(null, Shine, top);
            dc.Pop();
        }
        if (_drop is { } y) dc.DrawEllipse(water, null, new Point(w * DropAt, y), 2.6, 3.4);
    }
}
