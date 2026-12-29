using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Services;

namespace WinOrbit.Design;

/// <summary>
/// The small shape that moves with the music: bass, voice and treble each on their own, in one of five looks. It runs
/// only while something plays and it can be seen; paused, it settles and costs nothing. With Reduced Motion it stands still.
/// </summary>
public sealed class Equalizer : FrameworkElement
{
    /// <summary>The looks, as they are saved. The first is the default.</summary>
    internal static readonly string[] Looks = ["Bars", "Mirror", "Dots", "Wave", "Liquid"];
    internal const double Tall = 14;

    private readonly StreamGeometry _shape = new();
    private readonly double[] _heard = new double[SoundBands.Count], _now = new double[SoundBands.Count];
    private readonly FrameLoop _loop;
    private bool _running, _listening, _live;
    private double _time;
    private string _look = Looks[0];
    private Color? _first, _second;
    private Brush? _brush;
    private ScrollViewer? _scroller;
    private Window? _window;

    public Equalizer()
    {
        _loop = new FrameLoop(Step);
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => Drive();
        SizeChanged += (_, _) => { _brush = null; Draw(); InvalidateVisual(); };
        Loaded += (_, _) =>
        {
            if (Hub.Ready) { Hub.Theme.Applied -= Repaint; Hub.Theme.Applied += Repaint; Hub.Power.ScreenChanged -= OnScreen; Hub.Power.ScreenChanged += OnScreen; }
            Place(true);
            Repaint();
        };
        Unloaded += (_, _) =>
        {
            if (Hub.Ready) { Hub.Theme.Applied -= Repaint; Hub.Power.ScreenChanged -= OnScreen; }
            Place(false);
            Drive();
        };
    }

    /// <summary>When true, someone else moves it with <see cref="Levels"/> (the microphone's bars).</summary>
    public bool External { get; set; }

    /// <summary>Follow what this PC is really playing; otherwise it moves to a made-up song.</summary>
    internal bool Live { get => _live; set { if (_live == value) return; _live = value; Drive(); } }

    internal string Look
    {
        get => _look;
        set
        {
            value = Array.IndexOf(Looks, value) < 0 ? Looks[0] : value;
            if (_look == value) return;
            _look = value;
            _brush = null;
            InvalidateMeasure();
            Draw();
            InvalidateVisual();
        }
    }

    /// <summary>Set bass, voice and treble (0..1) directly.</summary>
    public void Levels(double a, double b, double c)
    {
        for (var i = 0; i < _now.Length; i++) _now[i] = i < 5 ? a : i < 13 ? b : c;
        Draw();
    }

    /// <summary>Its colours, from the lowest pitch to the highest (e.g. the album cover's); null returns to the theme accent.</summary>
    public void Tint(Color? first, Color? second = null)
    {
        if (_first == first && _second == second) return;
        (_first, _second) = (first, second);
        _brush = null;
        InvalidateVisual();
    }

    /// <summary>Whether it is moving now, by itself.</summary>
    internal bool Moves => _loop.Running;

    public void Set(bool playing)
    {
        if (playing == _running) return;
        _running = playing;
        Drive();
    }

    private void Repaint()
    {
        _brush = null;
        InvalidateVisual();
        Drive();
    }

    private void OnScreen() => Dispatcher.BeginInvoke(Drive);

    /// <summary>On a page it must hear when it is scrolled away, and in any window when that is minimised: neither makes it invisible to WPF.</summary>
    private void Place(bool here)
    {
        if (_scroller is not null) _scroller.ScrollChanged -= OnScrolled;
        if (_window is not null) _window.StateChanged -= OnWindow;
        (_scroller, _window) = (null, null);
        if (!here) return;
        for (DependencyObject? up = this; up is not null && _scroller is null; up = VisualTreeHelper.GetParent(up)) _scroller = up as ScrollViewer;
        _window = Window.GetWindow(this);
        if (_scroller is not null) _scroller.ScrollChanged += OnScrolled;
        if (_window is not null) _window.StateChanged += OnWindow;
    }

    private void OnScrolled(object sender, ScrollChangedEventArgs e) => Drive();
    private void OnWindow(object? sender, EventArgs e) => Drive();

    private bool InView => _window?.WindowState != WindowState.Minimized && (_scroller is null || _scroller.IsAncestorOf(this)
        && new Rect(_scroller.RenderSize).IntersectsWith(TransformToAncestor(_scroller).TransformBounds(new Rect(RenderSize))));

    private void Drive()
    {
        if (External) { Draw(); return; }
        var moves = _running && IsVisible && IsLoaded && !Motion.Still && !Pace.Dark && InView;
        var listen = moves && Live && Hub.Ready;
        if (listen != _listening) { _listening = listen; if (listen) MusicEar.Listen(); else MusicEar.Leave(); }
        _loop.Run(moves);
        if (moves) return;
        // Standing still it keeps a shape: fuller while something plays, low while it is paused.
        for (var i = 0; i < _now.Length; i++) _now[i] = _running ? 0.45 + 0.3 * Math.Sin(i * 0.9 + 0.6) : 0.12;
        Draw();
    }

    private void Step(double dt)
    {
        _time += dt;
        if (_listening) MusicEar.Read(_heard); else SoundBands.Pretend(_time, _heard);
        for (var i = 0; i < _now.Length; i++) _now[i] = FrameLoop.Follow(_now[i], _heard[i], dt, 0.035, 0.2);
        Draw();
    }

    // ------------------------------------------------------------------ drawing
    /// <summary>How wide a look is at its usual height of <see cref="Tall"/>.</summary>
    internal static double WideOf(string look) => look switch { "Bars" => 15, "Mirror" => 23, "Dots" => 18, _ => 28 };

    protected override Size MeasureOverride(Size room)
    {
        var height = double.IsNaN(Height) ? Math.Min(Tall, room.Height) : Height;
        return new Size(WideOf(_look) * height / Tall, height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        _brush ??= Paint();
        if (_look == "Wave")
        {
            var pen = new Pen(_brush, 1.9 * ActualHeight / Tall) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, pen, _shape);
        }
        else dc.DrawGeometry(_brush, null, _shape);
    }

    private Brush Paint()
    {
        if (_first is not { } a) return TryFindResource("T.Accent") as Brush ?? Brushes.White;
        if (_second is not { } b || ActualWidth <= 0) return new SolidColorBrush(a).Frozen();
        return new LinearGradientBrush(a, b, new Point(0, 0), new Point(ActualWidth, 0)) { MappingMode = BrushMappingMode.Absolute }.Frozen();
    }

    private void Draw()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        using var c = _shape.Open();   // one shape, only changed, so a frame lays nothing out again
        Trace(c, _look, ActualWidth, ActualHeight, _now, _time);
    }

    private static void Trace(StreamGeometryContext c, string look, double w, double h, ReadOnlySpan<double> bands, double time)
    {
        var u = h / Tall;
        switch (look)
        {
            case "Mirror":
            {
                // Thin bars both ways from the middle line, the bass in the centre and higher pitch towards the ends.
                Span<double> four = stackalloc double[4];
                SoundBands.Group(bands, four);
                for (var i = 0; i < 7; i++)
                {
                    var tall = Math.Max(2 * u, h * (0.16 + 0.84 * four[Math.Abs(i - 3)]) * (1 - 0.07 * Math.Abs(i - 3)));
                    Pill(c, i * 3.5 * u, (h - tall) / 2, 2 * u, tall);
                }
                break;
            }
            case "Dots":
            {
                // A little display: columns of dots that light up from below. The next dot grows in, so nothing blinks.
                Span<double> five = stackalloc double[5];
                SoundBands.Group(bands, five);
                double cell = 3.6 * u, full = 1.45 * u;
                for (var i = 0; i < 5; i++)
                    for (var row = 0; row < 4; row++)
                    {
                        var lit = Math.Clamp(five[i] * 4.4 - row, row == 0 ? 0.55 : 0.24, 1);
                        Dot(c, (i + 0.5) * cell, h - full - row * cell, full * lit);
                    }
                break;
            }
            case "Wave":
            {
                Span<double> three = stackalloc double[3];
                SoundBands.Group(bands, three);
                const int steps = 28;
                var last = At(0, three);
                c.BeginFigure(last, false, false);
                for (var i = 1; i <= steps; i++)
                {
                    var here = At((double)i / steps, three);
                    c.QuadraticBezierTo(last, new Point((last.X + here.X) / 2, (last.Y + here.Y) / 2), true, true);
                    last = here;
                }
                c.LineTo(last, true, true);
                break;
                Point At(double x, ReadOnlySpan<double> t) => new(u + x * (w - 2 * u), h / 2 - (h / 2 - u) * WaveAt(x, time, t[0], t[1], t[2]));
            }
            case "Liquid":
            {
                // Three drops on one thread, for bass, voice and treble. They swell, lean towards each other and run together.
                Span<double> three = stackalloc double[3];
                SoundBands.Group(bands, three);
                const int steps = 32;
                Span<double> thick = stackalloc double[steps + 1];
                for (var i = 0; i <= steps; i++) thick[i] = h / 2 * Drops((double)i / steps, time, three[0], three[1], three[2]);
                var last = new Point(0, h / 2);
                c.BeginFigure(last, true, true);
                for (var i = 1; i < 2 * steps; i++)
                {
                    var k = i <= steps ? i : 2 * steps - i;
                    var here = new Point(w * k / steps, h / 2 + (i <= steps ? -thick[k] : thick[k]));
                    c.QuadraticBezierTo(last, new Point((last.X + here.X) / 2, (last.Y + here.Y) / 2), true, true);
                    last = here;
                }
                break;
            }
            default:
            {
                Span<double> three = stackalloc double[3];
                SoundBands.Group(bands, three);
                for (var i = 0; i < 3; i++)
                {
                    var tall = h * (0.24 + 0.76 * three[i]);
                    Pill(c, (1 + i * 5) * u, h - tall, 3 * u, tall);
                }
                break;
            }
        }
    }

    /// <summary>The wave's height at a place (0 to 1) along it, -1 to 1: the bass as a long swell, the voice as a shorter wave, treble as ripples. Its ends rest.</summary>
    internal static double WaveAt(double x, double time, double bass, double voice, double treble)
    {
        var ends = Math.Sin(Math.PI * x);
        // The bend of Tanh lets a middling song fill the height while a loud one never leaves it.
        return ends * Math.Tanh(1.5 * bass * Math.Sin(2 * Math.PI * (1.1 * x - 0.55 * time))
                              + 1.0 * voice * Math.Sin(2 * Math.PI * (2.1 * x + 0.8 * time))
                              + 0.45 * treble * Math.Sin(2 * Math.PI * (4.6 * x - 1.3 * time)));
    }

    /// <summary>How thick the liquid is at a place (0 to 1) along it, 0 to 1.</summary>
    internal static double Drops(double x, double time, double bass, double voice, double treble)
    {
        var body = One(0.2 + 0.05 * Math.Sin(time * 1.3), 0.14, bass) + One(0.52 + 0.06 * Math.Sin(time * 0.9 + 2), 0.125, voice) + One(0.82 + 0.04 * Math.Sin(time * 1.7 + 4), 0.1, treble);
        var ends = Math.Sqrt(Math.Clamp(Math.Min(x, 1 - x) / 0.05, 0, 1));
        return ends * Math.Min(1, 0.1 + 0.95 * body);
        double One(double centre, double wide, double level) { var d = Math.Abs(x - centre) / wide; return (0.12 + 0.88 * level) * Math.Exp(-d * d * d); }
    }

    private static void Pill(StreamGeometryContext c, double x, double y, double w, double h)
    {
        var r = w / 2;
        if (h <= w) { Dot(c, x + r, y + h / 2, h / 2); return; }
        var round = new Size(r, r);
        c.BeginFigure(new Point(x, y + r), true, true);
        c.ArcTo(new Point(x + w, y + r), round, 0, false, SweepDirection.Clockwise, true, false);
        c.LineTo(new Point(x + w, y + h - r), true, false);
        c.ArcTo(new Point(x, y + h - r), round, 0, false, SweepDirection.Clockwise, true, false);
    }

    internal static void Dot(StreamGeometryContext c, double x, double y, double r)
    {
        var round = new Size(r, r);
        c.BeginFigure(new Point(x - r, y), true, true);
        c.ArcTo(new Point(x + r, y), round, 0, false, SweepDirection.Clockwise, true, false);
        c.ArcTo(new Point(x - r, y), round, 0, false, SweepDirection.Clockwise, true, false);
    }
}
