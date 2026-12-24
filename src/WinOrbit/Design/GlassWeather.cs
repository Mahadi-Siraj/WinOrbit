using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Services;

namespace WinOrbit.Design;

internal enum Sky { None, Snow, Rain }

/// <summary>The inside of the glass: its size and how round its corners are, which is what snow lies on and drops stay within.</summary>
internal readonly record struct Bowl(double Width, double Height, double TopLeft, double TopRight, double BottomRight, double BottomLeft)
{
    internal static Bowl Of(Size size, CornerRadius c)
    {
        var most = Math.Min(size.Width, size.Height) / 2;
        double R(double r) => Math.Clamp(r, 0, most);
        return new(size.Width, size.Height, R(c.TopLeft), R(c.TopRight), R(c.BottomRight), R(c.BottomLeft));
    }

    private static double Rise(double x, double left, double right, double width)
    {
        double r = x < left ? left : x > width - right ? right : 0, d = x < left ? left - x : x - (width - right);
        return r <= 0 ? 0 : r - Math.Sqrt(Math.Max(0, r * r - Math.Min(d, r) * Math.Min(d, r)));
    }

    /// <summary>How far down something can fall at this place: the bottom, which curves up at the ends.</summary>
    internal double Floor(double x) => Height - Rise(Math.Clamp(x, 0, Width), BottomLeft, BottomRight, Width);
    internal double Ceiling(double x) => Rise(Math.Clamp(x, 0, Width), TopLeft, TopRight, Width);
    internal bool Holds(double x, double y, double margin) => x >= margin && x <= Width - margin && y >= Ceiling(x) + margin && y <= Floor(x) - margin;
}

internal struct Speck
{
    public double X, Y, Vx, Vy, R, Phase;
    /// <summary>Snow: how high it lies on what is below it, or -1 while it is in the air. Rain: how far it has grown, 0 to 1.</summary>
    public double At;
    public bool Runs;
}

/// <summary>Snow in a snow globe: it falls, lies where it lands, and whirls up when the globe is moved.</summary>
internal sealed class SnowGlobe
{
    internal const int Most = 46;
    private const double Column = 3, Slope = 1.7;
    private readonly Random _rng;
    private double[] _pile = [];
    private Bowl _bowl;
    private double _time, _each;

    internal Speck[] Flakes { get; } = new Speck[Most];
    internal int InTheAir { get; private set; } = Most;

    internal SnowGlobe(Bowl bowl, Random rng)
    {
        _rng = rng;
        Fit(bowl);
        for (var i = 0; i < Most; i++) Drop(ref Flakes[i], 2.6);
    }

    private void Fit(Bowl bowl)
    {
        _bowl = bowl;
        _pile = new double[Math.Max(1, (int)Math.Ceiling(bowl.Width / Column))];
        // The same flakes make a bank of about the same depth in a small glass and a wide one.
        _each = Math.Min(5, bowl.Height * 0.085) * _pile.Length / Most;
    }

    /// <summary>How deep the snow lies at a place, evened out as snow does by itself.</summary>
    internal double Depth(double x)
    {
        var at = x / Column - 0.5;
        var c = (int)Math.Floor(at);
        double Even(int i) => (P(i - 2) + 2 * P(i - 1) + 3 * P(i) + 2 * P(i + 1) + P(i + 2)) / 9;
        double P(int i) => _pile[Math.Clamp(i, 0, _pile.Length - 1)];
        return Even(c) + (Even(c + 1) - Even(c)) * (at - c);
    }

    private int ColumnOf(double x) => Math.Clamp((int)(x / Column), 0, _pile.Length - 1);

    /// <summary>A new flake, somewhere above the glass, so that they arrive one after another.</summary>
    private void Drop(ref Speck f, double depth)
    {
        f = new Speck { X = _bowl.Width * (0.04 + 0.92 * _rng.NextDouble()), Y = -_bowl.Height * depth * _rng.NextDouble() - 2, R = 0.7 + 1.1 * Math.Pow(_rng.NextDouble(), 1.6), Phase = _rng.NextDouble() * 6.28, At = -1 };
    }

    /// <summary>The glass changed its size: the snow spreads with it.</summary>
    internal void Resize(Bowl bowl)
    {
        if (bowl == _bowl || bowl.Width < 1 || bowl.Height < 1) return;
        var by = bowl.Width / _bowl.Width;
        Fit(bowl);
        InTheAir = 0;
        for (var i = 0; i < Most; i++)
        {
            ref var f = ref Flakes[i];
            f.X *= by;
            if (f.At < 0) { InTheAir++; continue; }
            Land(ref f);
        }
    }

    /// <summary>Lies down here, or a little further along where the snow is lower.</summary>
    private void Land(ref Speck f)
    {
        var c = ColumnOf(f.X);
        for (var step = 0; step < 6; step++)
        {
            double here = Top(c), left = c > 0 ? Top(c - 1) : here - 99, right = c < _pile.Length - 1 ? Top(c + 1) : here - 99;
            var to = left > right ? c - 1 : c + 1;
            if (Math.Max(left, right) - here < Slope) break;
            c = to;
        }
        if (c != ColumnOf(f.X)) f.X = Math.Min(_bowl.Width, (c + 0.2 + 0.6 * _rng.NextDouble()) * Column);
        f.At = _pile[c] + f.R * 0.7;
        _pile[c] += _each;
        (f.Vx, f.Vy) = (0, 0);
        f.Y = _bowl.Floor(f.X) - f.At;
    }

    /// <summary>Where the snow's surface is in a column; a bigger number is lower.</summary>
    private double Top(int c) => _bowl.Floor((c + 0.5) * Column) - _pile[c];

    /// <summary>The globe was moved: what lies there is thrown up, and everything is left behind by the movement.</summary>
    /// <param name="dx">How much its speed changed, px/s.</param>
    internal void Push(double dx, double dy)
    {
        var jolt = Math.Sqrt(dx * dx + dy * dy);
        if (jolt < 8) return;
        var lift = Math.Clamp(jolt / 420, 0, 1);
        for (var i = 0; i < Most; i++)
        {
            ref var f = ref Flakes[i];
            if (f.At >= 0)
            {
                if (_rng.NextDouble() > lift * 1.6) continue;
                f.At = -1;
                f.Vy = -(18 + 60 * lift) * (0.4 + _rng.NextDouble());
                f.Vx = (_rng.NextDouble() - 0.5) * 70 * lift;
            }
            f.Vx -= dx * 0.16;
            f.Vy -= dy * 0.16;
        }
        Settle();
    }

    /// <summary>A breath of wind: this share of the snow goes up again.</summary>
    internal void Stir(double share)
    {
        for (var i = 0; i < Most; i++)
        {
            ref var f = ref Flakes[i];
            if (f.At < 0 || _rng.NextDouble() > share) continue;
            f.At = -1;
            f.Vy = -(22 + 34 * _rng.NextDouble());
            f.Vx = (_rng.NextDouble() - 0.5) * 34;
        }
        Settle();
    }

    /// <summary>A few flakes come down from the top once more.</summary>
    internal void Fall(int flakes)
    {
        for (var i = 0; i < Most && flakes > 0; i++)
        {
            var at = _rng.Next(Most);
            if (Flakes[at].At < 0) continue;
            Drop(ref Flakes[at], 1);
            flakes--;
        }
        Settle();
    }

    /// <summary>What still lies there finds its height again, now that some of it is gone.</summary>
    private void Settle()
    {
        Array.Clear(_pile);
        InTheAir = 0;
        for (var i = 0; i < Most; i++)
        {
            ref var f = ref Flakes[i];
            if (f.At < 0) InTheAir++; else Land(ref f);
        }
    }

    internal void Step(double dt)
    {
        _time += dt;
        for (var i = 0; i < Most; i++)
        {
            ref var f = ref Flakes[i];
            if (f.At >= 0) continue;
            // The air slows it down to its own quiet pace; big flakes come down faster and sway less.
            var slow = 1 - Math.Exp(-dt * 2.4);
            f.Vx += (Math.Sin(_time * 1.3 + f.Phase) * (9 - 3 * f.R) - f.Vx) * slow;
            f.Vy += (7 + 6.5 * f.R - f.Vy) * slow;
            f.X += f.Vx * dt;
            f.Y += f.Vy * dt;
            if (f.X < f.R) { f.X = f.R; f.Vx = Math.Abs(f.Vx) * 0.4; }
            else if (f.X > _bowl.Width - f.R) { f.X = _bowl.Width - f.R; f.Vx = -Math.Abs(f.Vx) * 0.4; }
            var roof = _bowl.Ceiling(f.X) + f.R;
            if (f.Vy < 0 && f.Y < roof) { f.Y = roof; f.Vy = 0; }
            if (f.Vy > 0 && f.Y >= Top(ColumnOf(f.X)) - f.R * 0.7) { Land(ref f); InTheAir--; }
        }
    }
}

/// <summary>Rain on the glass: drops gather, and now and then one gets too heavy and runs, taking the ones in its way along.</summary>
internal sealed class RainPane
{
    internal const int Most = 22;
    private readonly Random _rng;
    private Bowl _bowl;

    internal Speck[] Drops { get; } = new Speck[Most];
    /// <summary>Something runs or grows, so there is something to draw.</summary>
    internal bool Busy { get; private set; } = true;

    internal RainPane(Bowl bowl, Random rng)
    {
        (_bowl, _rng) = (bowl, rng);
        for (var i = 0; i < Most; i++) Gather(ref Drops[i], -1.6 * rng.NextDouble());
    }

    /// <param name="at">Below zero it waits first, a second for each unit.</param>
    private void Gather(ref Speck d, double at)
    {
        double x = 0, y = 0, r = 0, heavy = 1.2 + 2.3 * Math.Pow(_rng.NextDouble(), 2.2);
        for (var tries = 0; tries < 12; tries++)
        {
            x = _bowl.Width * _rng.NextDouble();
            y = _bowl.Height * _rng.NextDouble();
            r = Math.Min(heavy, MostAt(y / _bowl.Height));
            if (_bowl.Holds(x, y, r + 1) && !Taken(x, y, r)) break;
            (x, y) = (_bowl.Width / 2, -9);   // no room: not this time
        }
        d = new Speck { X = x, Y = y, R = r, At = at };
        Busy = true;
    }

    /// <summary>The biggest drop at this share of the height: behind the row of words only small ones, so they stay easy to read.</summary>
    internal static double MostAt(double share) => Math.Abs(share - 0.5) < 0.2 ? 1.6 : 3.5;

    private bool Taken(double x, double y, double r)
    {
        foreach (ref var o in Drops.AsSpan())
            if (o.R > 0 && (o.X - x) * (o.X - x) + (o.Y - y) * (o.Y - y) < (o.R + r + 1) * (o.R + r + 1)) return true;
        return false;
    }

    internal void Resize(Bowl bowl)
    {
        if (bowl == _bowl || bowl.Width < 1 || bowl.Height < 1) return;
        double sx = bowl.Width / _bowl.Width, sy = bowl.Height / _bowl.Height;
        _bowl = bowl;
        foreach (ref var d in Drops.AsSpan())
        {
            d.X *= sx;
            d.Y *= sy;
            if (!d.Runs && !bowl.Holds(d.X, d.Y, d.R)) Gather(ref d, 0);
        }
    }

    /// <summary>The heaviest drop lets go.</summary>
    internal void Run()
    {
        var heaviest = -1;
        for (var i = 0; i < Most; i++)
            if (!Drops[i].Runs && Drops[i].At >= 1 && Drops[i].Y < _bowl.Height * 0.6 && Drops[i].Y > 0 && (heaviest < 0 || Drops[i].R > Drops[heaviest].R)) heaviest = i;
        if (heaviest >= 0) Go(ref Drops[heaviest]);
    }

    private void Go(ref Speck d) { d.Runs = true; d.Phase = _rng.NextDouble() * 6.28; Busy = true; }

    /// <summary>The glass was moved: the bigger drops can't hold on and slide the other way.</summary>
    internal void Push(double dx, double dy)
    {
        var jolt = Math.Sqrt(dx * dx + dy * dy);
        if (jolt < 14) return;
        foreach (ref var d in Drops.AsSpan())
        {
            if (d.At < 1 || !d.Runs && d.R * jolt < 60) continue;
            if (!d.Runs) Go(ref d);
            d.Vx -= dx * 0.22;
            d.Vy -= dy * 0.22;
        }
    }

    internal void Step(double dt)
    {
        var busy = false;
        for (var i = 0; i < Most; i++)
        {
            ref var d = ref Drops[i];
            if (!d.Runs)
            {
                if (d.At < 1) { d.At = Math.Min(1, d.At + dt * (d.At < 0 ? 1 : 1.8)); busy = true; }
                continue;
            }
            busy = true;
            d.Phase += dt * 9;
            // It sticks and slips on its way down.
            var pace = (20 + 20 * d.R) * (0.55 + 0.45 * Math.Sin(d.Phase));
            var slow = 1 - Math.Exp(-dt * 5);
            d.Vx += (Math.Sin(d.Phase * 0.37) * 5 - d.Vx) * slow;
            d.Vy += (pace - d.Vy) * slow;
            d.X += d.Vx * dt;
            d.Y += d.Vy * dt;
            for (var o = 0; o < Most; o++)
            {
                ref var other = ref Drops[o];
                if (o == i || other.At <= 0 || Math.Abs(other.X - d.X) > d.R + other.R || Math.Abs(other.Y - d.Y) > d.R + other.R) continue;
                d.R = Math.Min(3.6, Math.Sqrt(d.R * d.R + other.R * other.R * 0.5));
                Gather(ref other, -0.4 * _rng.NextDouble());
            }
            if (d.Y > _bowl.Floor(d.X) + d.R || d.X < -d.R || d.X > _bowl.Width + d.R || d.Y < -4 * _bowl.Height) Gather(ref d, -0.2 * _rng.NextDouble());
        }
        Busy = busy;
    }
}

/// <summary>
/// Snow or rain inside the island's glass. It draws only while something moves; settled snow and resting drops cost nothing.
/// With Reduced Motion the snow has already fallen and the drops are already there, and both stay still.
/// </summary>
internal sealed class GlassWeather : FrameworkElement
{
    private readonly DrawingVisual _drawing = new();
    private readonly DispatcherTimer _next;
    private readonly FrameLoop _loop;
    private readonly Random _rng = new();
    private SnowGlobe? _snow;
    private RainPane? _rain;
    private Brush _ink = Brushes.White, _shine = Brushes.White;
    private Pen? _rim;
    private CornerRadius _corners;
    private double _vx, _vy;
    private bool _awake, _resized;

    public GlassWeather()
    {
        AddVisualChild(_drawing);
        IsHitTestVisible = false;
        ClipToBounds = true;
        _loop = new FrameLoop(Frame);
        _next = new DispatcherTimer(DispatcherPriority.Background);
        _next.Tick += (_, _) => { Wait(); _rain?.Run(); Wake(); };
        SizeChanged += (_, _) => Fit();
        IsVisibleChanged += (_, _) => Live(_awake);
        Unloaded += (_, _) => { _loop.Run(false); _next.Stop(); };
    }

    internal Sky Sky { get; private set; }
    internal bool Moving => _loop.Running;
    internal bool Awake => _awake;
    /// <summary>Drawn for the size it has now.</summary>
    internal bool Fits => !_resized;

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _drawing;

    private static bool Still => Motion.Intensity <= 0.01 || PcFit.Level == Effort.Light;
    private Bowl Bowl => Bowl.Of(RenderSize, _corners);
    private bool HasRoom => RenderSize is { Width: >= 24, Height: >= 12 };

    internal void Show(Sky sky)
    {
        if (sky == Sky) return;
        Sky = sky;
        (_snow, _rain) = (null, null);
        Visibility = sky == Sky.None ? Visibility.Collapsed : Visibility.Visible;
        Begin();
    }

    /// <summary>It starts over: the first flakes fall, the first drops gather.</summary>
    private void Begin()
    {
        if (Sky == Sky.None || !HasRoom) { Live(_awake); Draw(); return; }
        if (Sky == Sky.Snow) _snow = new SnowGlobe(Bowl, _rng); else _rain = new RainPane(Bowl, _rng);
        if (Still) Finish();
        Live(_awake);
        Draw();
    }

    /// <summary>Straight to the end of the movement.</summary>
    private void Finish()
    {
        for (var i = 0; i < 2400 && Busy; i++) Advance(1 / 30.0);
    }

    private bool Busy => _snow?.InTheAir > 0 || _rain?.Busy == true;
    private void Advance(double dt) { _snow?.Step(dt); _rain?.Step(dt); }

    /// <summary>Whether anyone can see it: not under the open panel, behind a game or on a dark screen.</summary>
    internal void Live(bool on)
    {
        _awake = on;
        if (on && _resized) { Fit(); return; }
        if (on && Still && Busy) { Finish(); Draw(); }
        var run = on && IsVisible && Sky != Sky.None && !Still;
        _loop.Run(run && Busy);
        if (run && Sky == Sky.Rain) { if (!_next.IsEnabled) { Wait(); _next.Start(); } } else _next.Stop();
    }

    private void Wait() => _next.Interval = TimeSpan.FromSeconds(10 + 14 * _rng.NextDouble());
    private void Wake() => Live(_awake);

    private void Frame(double dt)
    {
        Advance(dt);
        Draw();
        if (!Busy) _loop.Run(false);
    }

    internal void Corners(CornerRadius corners) { if (corners != _corners) { _corners = corners; Fit(); } }

    private void Fit()
    {
        // Out of sight it waits, so that opening the panel doesn't draw it anew in every frame.
        _resized = !_awake;
        if (!_awake || Sky == Sky.None || !HasRoom) return;
        if (_snow is null && _rain is null) { Begin(); return; }
        _snow?.Resize(Bowl);
        _rain?.Resize(Bowl);
        if (Still) Finish();
        Draw();
        Wake();
    }

    /// <summary>How fast the island goes now, in px/s on the screen.</summary>
    internal void Carried(double vx, double vy)
    {
        var (dx, dy) = (vx - _vx, vy - _vy);
        (_vx, _vy) = (vx, vy);
        if (Still || Sky == Sky.None || dx == 0 && dy == 0) return;
        _snow?.Push(dx, dy);
        _rain?.Push(dx, dy);
        Wake();
    }

    internal void Stir(double share) { if (!Still && _snow is not null) { _snow.Stir(share); Wake(); } }
    internal void Again(int flakes) { if (!Still && _awake && IsVisible && _snow is { InTheAir: 0 }) { _snow.Fall(flakes); Wake(); } }

    /// <summary>White. On light glass white alone would not show, so there it has an ice blue rim.</summary>
    internal void Colours(bool dark)
    {
        Brush F(Brush b) { b.Freeze(); return b; }
        var ice = Color.FromRgb(0x5B, 0x93, 0xC4);
        if (Sky == Sky.Rain)
        {
            // A drop is a small lens: dark where the sky should be, with the light gathered at its foot.
            var (foot, head) = dark ? (Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x50, 0x06, 0x0C, 0x16)) : (Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xB0, ice.R, ice.G, ice.B));
            var middle = Color.FromArgb(0x28, foot.R, foot.G, foot.B);
            _ink = F(new RadialGradientBrush(new GradientStopCollection { new(foot, 0), new(middle, 0.55), new(head, 1) }) { Center = new Point(0.54, 0.82), GradientOrigin = new Point(0.56, 0.9), RadiusX = 0.72, RadiusY = 0.86 });
            _shine = F(new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)));
        }
        else
        {
            _ink = F(new SolidColorBrush(Color.FromArgb(dark ? (byte)0xD8 : (byte)0xFF, 0xFF, 0xFF, 0xFF)));
            _rim = dark ? null : new Pen(F(new SolidColorBrush(Color.FromArgb(0xA0, ice.R, ice.G, ice.B))), 0.9);
            _rim?.Freeze();
        }
        Draw();
    }

    /// <summary>The snow that lies there: along the bottom of the glass and back over the drifts.</summary>
    private static StreamGeometry Bank(SnowGlobe snow, Bowl bowl)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            const double step = 2.5;
            c.BeginFigure(new Point(0, bowl.Floor(0)), true, true);
            for (var x = step; x < bowl.Width; x += step) c.LineTo(new Point(x, bowl.Floor(x)), false, false);
            c.LineTo(new Point(bowl.Width, bowl.Floor(bowl.Width)), false, false);
            for (var x = bowl.Width; x >= 0; x -= step) c.LineTo(new Point(x, bowl.Floor(x) - snow.Depth(x)), false, true);
        }
        g.Freeze();
        return g;
    }

    private void Draw()
    {
        using var dc = _drawing.RenderOpen();
        if (_snow is not null)
        {
            if (_snow.InTheAir < SnowGlobe.Most) dc.DrawGeometry(_ink, _rim, Bank(_snow, Bowl));
            foreach (ref readonly var f in _snow.Flakes.AsSpan())
                if (f.At < 0 && f.Y > -3) dc.DrawEllipse(_ink, _rim, new Point(f.X, f.Y), f.R, f.R);
        }
        else if (_rain is not null)
        {
            foreach (ref readonly var d in _rain.Drops.AsSpan())
            {
                if (d.At <= 0 || d.Y < -8) continue;
                var r = d.R * (d.Runs ? 1 : d.At);
                var tall = d.Runs ? 1 + Math.Min(0.6, Math.Abs(d.Vy) / 90) : 1.08;
                dc.DrawEllipse(_ink, null, new Point(d.X, d.Y), r, r * tall);
                if (r > 1.2) dc.DrawEllipse(_shine, null, new Point(d.X - r * 0.32, d.Y - r * tall * 0.42), r * 0.2, r * 0.2);
            }
        }
    }
}
