using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>
/// What plays, as a record: the cover is the sleeve, the record slides out and turns while there is music, and you turn
/// it by hand to move through the song. Loud parts show in its grooves, as they do on a real one.
/// </summary>
internal sealed class RecordWidget : WidgetView
{
    private readonly IPlayer _m;
    private readonly Canvas _deck = new();
    private readonly RecordDisc _disc = new();
    private readonly TranslateTransform _slide = new();
    private readonly Border _sleeve = new() { CornerRadius = new CornerRadius(4), Cursor = Cursors.Hand };
    private readonly StackPanel _words = new();
    private readonly TextBlock _title = Ui.Text("", "Text.Sub", 15.5, FontWeights.SemiBold), _under = Ui.Text("", "Text.Caption", 12.5, null, "T.Text2");
    private readonly StackPanel _controls = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(-7, 5, 0, 0) };
    private readonly Button _play = Ui.IconButton(Glyph.Play, "Play or pause", () => { }, 30);
    private readonly FrameLoop _loop;
    private readonly DispatcherTimer _slow = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
    private Places _places;
    private string? _song;
    private static ImageSource? _blank;
    private bool _changing, _holding;
    private double _speed, _held, _handTurn, _from;
    private Point _at;

    /// <summary>Where everything is: the sleeve's side, how far the record comes out, and the room for words (empty when there is none).</summary>
    internal readonly record struct Places(double Side, double Tucked, double Out, Rect Words);

    public RecordWidget(WidgetInstance i, IPlayer? player = null) : base(i)
    {
        _m = player ?? Hub.Media;
        Background = Brushes.Transparent;
        _title.TextWrapping = TextWrapping.Wrap;
        _title.TextTrimming = _under.TextTrimming = TextTrimming.CharacterEllipsis;
        (_title.LineHeight, _title.LineStackingStrategy, _title.MaxHeight) = (20, LineStackingStrategy.BlockLineHeight, 40);   // two lines
        _under.TextWrapping = TextWrapping.NoWrap;
        _under.Margin = new Thickness(0, 2, 0, 0);
        _play.Click += (_, _) => _m.PlayPause();
        _controls.Children.Add(Ui.IconButton(Glyph.Previous, "Previous track", _m.Previous, 28));
        _controls.Children.Add(_play);
        _controls.Children.Add(Ui.IconButton(Glyph.Next, "Next track", _m.Next, 28));
        foreach (var e in new UIElement[] { _title, _under, _controls }) _words.Children.Add(e);
        _disc.RenderTransform = _slide;
        _deck.Children.Add(_disc);
        _deck.Children.Add(_sleeve);
        _deck.Children.Add(_words);
        Children.Add(_deck);
        _loop = new FrameLoop(Frame);
        _slow.Tick += (_, _) => Needle();
        _disc.MouseLeftButtonDown += Take;
        _disc.MouseMove += Turn;
        _disc.MouseLeftButtonUp += LetGo;
        _disc.LostMouseCapture += (_, _) => { if (_holding) Done(false); };
        SizeChanged += (_, _) => { if (Running && !_holding && !_changing) Show(); else Place(); };
        MouseEnter += (_, _) => Motion.To(_controls, OpacityProperty, 1, 160);
        MouseLeave += (_, _) => Motion.To(_controls, OpacityProperty, 0.55, 220);
        _controls.Opacity = 0.55;
    }

    // ----------------------------------------------------------------- where things go
    /// <summary>The record's width as a share of its sleeve's.</summary>
    private const double Share = 0.94;

    internal static Places Plan(double width, double height)
    {
        const double full = 0.5 + 0.6 + Share / 2, gap = 14;   // sleeve, record out, in sleeves
        if (width >= height * 1.9)
        {
            var side = Math.Min(height, width * 0.36);
            var x = side * full + gap;
            return new Places(side, side * 0.09, side * 0.6, new Rect(x, 0, Math.Max(0, width - x), height));
        }
        if (width >= 200 && height >= 200)
        {
            var side = Math.Min(width / full, height - 98);
            return new Places(side, side * 0.09, side * 0.6, new Rect(0, side + 12, width, Math.Max(0, height - side - 12)));
        }
        var small = Math.Min(height, width / 1.36);
        return new Places(small, small * 0.09, Math.Clamp(width - small * (0.5 + Share / 2), small * 0.09, small * 0.6), Rect.Empty);
    }

    private void Place()
    {
        if (ActualWidth < 20 || ActualHeight < 20) return;
        _places = Plan(ActualWidth, ActualHeight);
        var side = _places.Side;
        var low = _places.Words.IsEmpty || _places.Words.X > 0;
        var top = low ? (ActualHeight - side) / 2 : 0;
        (_sleeve.Width, _sleeve.Height) = (side, side);
        Canvas.SetTop(_sleeve, top);
        (_disc.Width, _disc.Height) = (side * Share, side * Share);
        Canvas.SetLeft(_disc, side * (1 - Share) / 2);
        Canvas.SetTop(_disc, top + side * (1 - Share) / 2);
        _words.Visibility = _places.Words.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        if (!_places.Words.IsEmpty)
        {
            _words.Width = _places.Words.Width;
            var room = new Size(_places.Words.Width, double.PositiveInfinity);
            _controls.Visibility = _m.HasTrack ? Visibility.Visible : Visibility.Collapsed;
            _words.Measure(room);
            if (_words.DesiredSize.Height > _places.Words.Height + 1)   // the smallest sizes: a click on the record plays and pauses
            {
                _controls.Visibility = Visibility.Collapsed;
                _words.Measure(room);
            }
            Canvas.SetLeft(_words, _places.Words.X);
            Canvas.SetTop(_words, low ? Math.Max(0, (ActualHeight - _words.DesiredSize.Height) / 2) : _places.Words.Y);
        }
        Slide(false);
    }

    private bool Playing => _m is { HasTrack: true, IsPlaying: true };
    private double Home => Playing && !_changing || _holding ? _places.Out : _places.Tucked;

    private void Slide(bool glide, Action? done = null)
    {
        // A hand, a new size or the screen cut in while the last record went home: the new one is on at once.
        if (_changing && done is null)
        {
            _changing = false;
            if (Running) { Show(); if (!_holding) Drive(); }
        }
        if (glide) { Springs.To(_slide, TranslateTransform.XProperty, Home, 0.62, 0.86, done); return; }
        Springs.Stop(_slide, TranslateTransform.XProperty);
        _slide.X = Home;
        done?.Invoke();
    }

    // ----------------------------------------------------------------- the song
    /// <summary>The player changed.</summary>
    internal void Tuned()
    {
        if (_holding) return;   // a hand is on the record; what changed shows when it lets go
        var song = Song;
        if (_song is not null && song != _song && !_changing && _slide.X > _places.Tucked + 4 && !Motion.Still)
        {
            // Another song is another record: this one goes back into its sleeve first.
            _changing = true;
            Slide(true, () => { _changing = false; if (Running) { Show(); Drive(); } });
            return;
        }
        if (_changing) return;
        Show();
        Drive();
    }

    private string Song => _m.HasTrack ? _m.Title + "\n" + _m.Artist : "";

    private void Show()
    {
        var has = _m.HasTrack;
        _song = Song;
        _title.Text = has ? _m.DisplayTitle : Lang.T("Nothing playing");
        _under.Text = has ? string.IsNullOrWhiteSpace(_m.Artist) ? _m.Source : _m.Artist : Lang.T("Start music in any app");
        _play.Content = Playing ? Glyph.Pause : Glyph.Play;
        var cover = (has ? Plan(ActualWidth, ActualHeight).Side > 150 ? _m.LargeArt ?? _m.Art : _m.Art : null) ?? (_blank ??= MadeCover.Draw("WinOrbit", "", 512));
        if ((_sleeve.Background as ImageBrush)?.ImageSource != cover)
        {
            var paint = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(paint, BitmapScalingMode.HighQuality);
            _sleeve.Background = paint;
            _disc.Label = paint;
        }
        Needle();
        Place();
        Describe();
    }

    private void Describe() => AutomationProperties.SetName(this, _m.HasTrack
        ? Lang.F($"Record. {_title.Text}, {_under.Text}. {(Playing ? Lang.T("Playing") : Lang.T("Paused"))}") : Lang.T("Record. Nothing playing"));

    private double Share01 => _m.Duration > TimeSpan.Zero ? Math.Clamp((_holding ? _held : _m.Position.TotalSeconds) / _m.Duration.TotalSeconds, 0, 1) : -1;
    private void Needle() => _disc.Show(_m.HasTrack ? Share01 : -1, _m is MediaService && Hub.SongReliefs?.Current is { } shape ? shape : null);

    // ----------------------------------------------------------------- turning
    private const double Spin = 60;        // degrees a second, calmer than a real one
    private const double Step = 0.026;     // seconds; every step redraws the whole see-through window, and this small a label moves a pixel in it
    private double _since;

    private void Drive()
    {
        var seen = Running && Hub.Power.IsScreenShowing;
        var still = Motion.Still;
        if (Running) Slide(seen && !still);
        _loop.Run(seen && !still && (Playing || _speed > 0));
        if (!_loop.Running) _speed = 0;
        _slow.IsEnabled = seen && still && Playing;
    }

    private void Frame(double dt)
    {
        if (!Running) { _loop.Run(false); return; }
        if ((_since += dt) < Step) return;
        (dt, _since) = (_since, 0);
        _speed = _holding ? 0 : FrameLoop.Follow(_speed, Playing ? Spin : 0, dt, 0.5, 0.45);
        if (!_holding) _disc.Angle += _speed * dt;
        if (!Playing && _speed < 1.5) { _speed = 0; if (!_holding) _loop.Run(false); }
        Needle();
    }

    /// <summary>How much of the song one full turn by hand is worth: a short song in six turns, and never more than a minute.</summary>
    internal static double SecondsATurn(double duration) => Math.Clamp(duration / 6, 5, 60);

    /// <summary>The turn from one place to another about a centre, in degrees; clockwise is on through the song.</summary>
    internal static double Swept(Point centre, Point from, Point to)
    {
        Vector a = from - centre, b = to - centre;
        return a.Length < 6 || b.Length < 6 ? 0 : Vector.AngleBetween(a, b);   // at the very middle a hair's breadth is half a turn
    }

    private void Take(object sender, MouseButtonEventArgs e)
    {
        if (!_m.CanSeek || !_m.HasTrack || !_disc.CaptureMouse()) return;   // then it is only a widget to carry or click
        e.Handled = true;
        _at = e.GetPosition(_deck);
        Hold();
    }

    internal void Hold()
    {
        (_holding, _held, _from, _handTurn) = (true, _m.Position.TotalSeconds, _m.Position.TotalSeconds, 0);
        Slide(!Motion.Still);
    }

    private void Turn(object sender, MouseEventArgs e)
    {
        if (!_holding) return;
        var now = e.GetPosition(_deck);
        var centre = new Point(Canvas.GetLeft(_disc) + _disc.Width / 2 + _slide.X, Canvas.GetTop(_disc) + _disc.Height / 2);
        TurnBy(Swept(centre, _at, now));
        _at = now;
    }

    internal void TurnBy(double degrees)
    {
        _handTurn += Math.Abs(degrees);
        _disc.Angle += degrees;
        var length = _m.Duration.TotalSeconds;
        _held = Math.Clamp(_held + degrees / 360 * SecondsATurn(length), 0, Math.Max(0, length - 1));
        if (_handTurn > 4) _under.Text = Lang.F($"{Clock(_held)} of {Clock(length)}");
        Needle();
    }

    private static string Clock(double seconds) => TimeSpan.FromSeconds(seconds) is var t && t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private void LetGo(object sender, MouseButtonEventArgs e)
    {
        if (!_holding) return;
        e.Handled = true;
        Done(true);
    }

    internal async void Done(bool meant)
    {
        _holding = false;
        _disc.ReleaseMouseCapture();
        if (Song != _song) meant = false;   // another song came on under the hand
        if (meant && _handTurn <= 4) _m.PlayPause();
        else if (meant && Math.Abs(_held - _from) > 0.5) await _m.SeekAsync(TimeSpan.FromSeconds(_held));
        if (Running) Tuned();
    }

    protected internal override void Click() { if (_m.HasTrack) _m.PlayPause(); }

    private void OnScreen() => Dispatcher.BeginInvoke(Drive);

    protected override void OnStart()
    {
        _m.Changed += Tuned;
        Hub.Power.ScreenChanged += OnScreen;
        Tuned();
    }

    protected override void OnStop()
    {
        _m.Changed -= Tuned;
        Hub.Power.ScreenChanged -= OnScreen;
        (_changing, _holding) = (false, false);
        _disc.ReleaseMouseCapture();
        Drive();
        Slide(false);
    }

    public override void BuildMenu(ItemCollection items) => MediaWidget.StyleMenu(items, Choice("Style", "variant", MediaWidget.Styles));
}

/// <summary>The record itself. Its grooves are drawn again only when the needle has moved on; the label is what turns.</summary>
internal sealed class RecordDisc : FrameworkElement
{
    private static readonly DependencyProperty NeedleInkProperty = DependencyProperty.Register("NeedleInk", typeof(Brush), typeof(RecordDisc), new FrameworkPropertyMetadata(null, (d, _) => ((RecordDisc)d).Draw()));

    // A record is black on a light and a dark theme.
    private static readonly Brush Vinyl = Solid(0xFF, 0x13, 0x13, 0x16), Hole = Solid(0xFF, 0xE9, 0xE6, 0xDF);
    private static readonly Pen Rim = Line(0x46, 0.8), Lip = Line(0x30, 1);
    private static readonly Pen[] Groove = [.. Enumerable.Range(0, 9).Select(i => Line((byte)(14 + i * 13), 0.8))];
    private static readonly Brush Light = Solid(0x0B, 0xFF, 0xFF, 0xFF);

    private readonly DrawingVisual _body = new(), _label = new();
    private readonly RotateTransform _turn = new();
    private double _needle = -1, _drawn = double.NaN;
    private SongRelief? _shape;
    private int _version = -1;
    private double[] _loud = [];

    internal RecordDisc()
    {
        AddVisualChild(_body);
        AddVisualChild(_label);
        _label.Transform = _turn;
        Cursor = Cursors.Hand;
        SetResourceReference(NeedleInkProperty, "T.Own.music");
        SizeChanged += (_, _) => Draw();
    }

    private static SolidColorBrush Solid(byte a, byte r, byte g, byte b)
    {
        var s = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        s.Freeze();
        return s;
    }

    private static Pen Line(byte alpha, double width)
    {
        var p = new Pen(Solid(alpha, 0xFF, 0xFF, 0xFF), width);
        p.Freeze();
        return p;
    }

    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int index) => index == 0 ? _body : _label;
    protected override HitTestResult? HitTestCore(PointHitTestParameters p) =>
        (p.HitPoint - new Point(ActualWidth / 2, ActualHeight / 2)).Length <= ActualWidth / 2 ? new PointHitTestResult(this, p.HitPoint) : null;

    internal double Angle { get => _turn.Angle; set => _turn.Angle = value % 360; }

    private ImageBrush? _art;
    internal ImageBrush? Label { get => _art; set { _art = value; Draw(); } }

    /// <param name="needle">Where in the song, 0 to 1, or -1 when nobody knows.</param>
    internal void Show(double needle, SongRelief? shape)
    {
        _needle = needle;
        var other = shape != _shape || shape is not null && shape.Version != _version;
        // Half a pixel along the grooves is the least anyone sees.
        if (!other && Math.Abs(needle - _drawn) * ActualWidth * 0.28 < 0.4) return;
        (_shape, _version) = (shape, shape?.Version ?? -1);
        if (other) _loud = shape?.Heights() ?? [];
        Draw();
    }

    /// <summary>Where the needle is at a moment of the song: from just inside the edge to just outside the label.</summary>
    internal static double Radius(double full, double needle) => full * (0.95 - 0.53 * needle);

    private void Draw()
    {
        double r = ActualWidth / 2;
        if (r < 8) return;
        _drawn = _needle;
        var c = new Point(r, r);
        using (var dc = _body.RenderOpen())
        {
            dc.DrawEllipse(Vinyl, Rim, c, r - 0.5, r - 0.5);
            var n = (int)Math.Clamp(r * 0.53 / 1.5, 10, 70);
            for (var i = 0; i < n; i++)
            {
                var at = (i + 0.5) / n;
                var loud = _loud.Length > 0 ? _loud[(int)(at * _loud.Length)] : 0;
                var tone = loud > 0 ? 1 + (int)Math.Round(loud * (Groove.Length - 2)) : i % 5 == 0 ? 2 : i % 2;
                var g = Radius(r, at);
                dc.DrawEllipse(null, Groove[tone], c, g, g);
            }
            // Light lies across it as two fans, softer towards their sides.
            for (var k = 0; k < 5; k++)
                foreach (var side in new[] { -52.0, 128 }) dc.DrawGeometry(Light, null, Slice(c, r - 1, r * 0.4, side, 9 + k * 5));
            if (_needle >= 0 && GetValue(NeedleInkProperty) is Brush ink)
            {
                var at = Radius(r, _needle);
                dc.DrawEllipse(null, new Pen(ink, Math.Clamp(r * 0.028, 1.3, 2.6)), c, at, at);
            }
        }
        using (var dc = _label.RenderOpen())
        {
            var l = r * 0.36;
            if (_art is not null) dc.DrawEllipse(_art, Lip, c, l, l);
            dc.DrawEllipse(Hole, null, c, r * 0.035, r * 0.035);
        }
        (_turn.CenterX, _turn.CenterY) = (r, r);
    }

    private static Geometry Slice(Point c, double outer, double inner, double angle, double half)
    {
        Point P(double r, double degrees) => new(c.X + r * Math.Cos(degrees * Math.PI / 180), c.Y + r * Math.Sin(degrees * Math.PI / 180));
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(P(outer, angle - half), true, true);
            x.ArcTo(P(outer, angle + half), new Size(outer, outer), 0, false, SweepDirection.Clockwise, false, false);
            x.LineTo(P(inner, angle + half), false, false);
            x.ArcTo(P(inner, angle - half), new Size(inner, inner), 0, false, SweepDirection.Counterclockwise, false, false);
        }
        g.Freeze();
        return g;
    }
}
