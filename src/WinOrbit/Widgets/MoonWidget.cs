using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Widgets;

/// <summary>Tonight's moon as it looks, and the month ahead as a row of small moons: slide along them and the shadow moves over the big one.</summary>
internal sealed class MoonWidget : WidgetView
{
    internal const double Narrow = 230, Low = 230;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(20) };
    private readonly Grid _body = new();
    private readonly MoonDisc _disc = new();
    private MoonRow? _row;
    private TextBlock? _name, _part, _first, _second;
    private bool _south;
    private double _look = -1;     // days from now, -1 = not looking

    public MoonWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_body);
        _timer.Tick += (_, _) => Fill();
        SizeChanged += (_, _) => { if (Running) Build(); };
        Build();
    }

    protected override void OnStart() { Build(); _timer.Start(); }
    protected override void OnStop() => _timer.Stop();

    private void Build()
    {
        _body.Children.Clear();
        _body.RowDefinitions.Clear();
        _body.ColumnDefinitions.Clear();
        (_row, _first, _second, _look) = (null, null, null, -1);
        _south = Instance.Opt("half") switch { "n" => false, "s" => true, _ => MoonMath.FromSouth(Here.Place?.Lat, TimeZoneInfo.Local.Id) };
        bool narrow = Across < Narrow, tall = Down >= Low;
        _name = WidgetLook.Caps("", 10.5, "T.Text");
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _part = narrow ? WidgetLook.Data("", 11) : WidgetLook.Big(tall ? 34 : 28);
        if (narrow)
        {
            Rows(new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto);
            _disc.Margin = new Thickness(0, 0, 0, 6);
            foreach (var t in new[] { _name, _part }) t.HorizontalAlignment = HorizontalAlignment.Center;
            _body.Children.Add(_disc.At(0, 0));
            _body.Children.Add(_name.At(1, 0));
            _body.Children.Add(_part.At(2, 0));
        }
        else
        {
            _first = WidgetLook.Data("", 11);
            _second = WidgetLook.Data("", 11);
            _row = new MoonRow { South = _south };
            _row.Looking += Look;
            if (tall)
            {
                Rows(new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto);
                _disc.Margin = new Thickness(0, 0, 0, 12);
                _body.Children.Add(_disc.At(0, 0));
                var line = new Grid();
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                _first.Margin = new Thickness(0, 4, 0, 0);
                foreach (var t in new[] { _name, _first, _second }) words.Children.Add(t);
                line.Children.Add(words);
                _part.HorizontalAlignment = HorizontalAlignment.Right;
                _part.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(_part);
                _body.Children.Add(line.At(1, 0));
                _row.Margin = new Thickness(0, 10, 0, 0);
                _body.Children.Add(_row.At(2, 0));
            }
            else
            {
                var side = Math.Min(Down - 2 * Inset, Across * (Down < 130 ? 0.3 : 0.38));
                _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(side) });
                _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                _disc.Margin = new Thickness(0);
                _body.Children.Add(_disc.At(0, 0));
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };
                _part.Margin = new Thickness(0, 5, 0, 3);
                _row.Margin = new Thickness(0, 8, 0, 0);
                foreach (var e in Down < 130 ? new UIElement[] { _name, _part, _row } : [_name, _part, _first, _second, _row]) words.Children.Add(e);
                _body.Children.Add(words.At(0, 1));
            }
        }
        Fill();

        void Rows(params GridLength[] heights) { foreach (var h in heights) _body.RowDefinitions.Add(new RowDefinition { Height = h }); }
    }

    /// <param name="days">How many days ahead, or -1 to let go.</param>
    internal void Look(double days)
    {
        if (_look == days) return;
        _look = days;
        Fill();
    }

    private void Fill()
    {
        var now = DateTime.UtcNow;
        var utc = _look > 0 ? now.AddDays(_look) : now;
        var ahead = MoonMath.Ahead(utc);
        var name = MoonMath.Name(MoonMath.Phase(ahead));
        var lit = $"{Math.Round(MoonMath.Lit(ahead) * 100)} %";
        DateTime full = MoonMath.Next(now, 180).ToLocalTime(), dark = MoonMath.Next(now, 0).ToLocalTime(), today = now.ToLocalTime();
        var soon = full < dark ? Lang.F($"Full moon {MoonMath.When(full, today)}") : Lang.F($"New moon {MoonMath.When(dark, today)}");
        WidgetLook.SetCaps(_name!, name);
        _part!.Text = _first is null ? soon : lit;
        if (_first is not null && _second is not null)
        {
            if (_look > 0)
            {
                _first.Text = Day(utc.ToLocalTime());
                _second.Text = MoonMath.When(utc.ToLocalTime(), today);
            }
            else
            {
                var fullLine = Lang.F($"Full {Day(full)}, {Fmt.Said(full, Hub.Settings.General.Use24Hour)}");
                var newLine = Lang.F($"New  {Day(dark)}, {Fmt.Said(dark, Hub.Settings.General.Use24Hour)}");
                (_first.Text, _second.Text) = full < dark ? (fullLine, newLine) : (newLine, fullLine);
            }
        }
        _disc.Show(ahead, _south, _look >= 0);
        _row?.Show(now, _look);
        AutomationProperties.SetName(this, Lang.F($"Moon. {name}, {lit} lit{(_look > 0 ? Lang.F($" on {Day(utc.ToLocalTime())}") : $". {soon}")}"));
    }

    private static string Day(DateTime t) => Fmt.On(t, "ddd d MMM");

    public override void BuildMenu(ItemCollection items) =>
        items.Add(Choice("Seen from", "half", ("Automatic", ""), (Lang.T("The northern half of the world"), "n"), (Lang.T("The southern half of the world"), "s")));
}

/// <summary>The big moon. Going to another phase the shadow moves there; coming back from a look it glides home.</summary>
internal sealed class MoonDisc : FrameworkElement
{
    private static readonly DependencyProperty AheadProperty = DependencyProperty.Register("Ahead", typeof(double), typeof(MoonDisc), new PropertyMetadata(double.NaN, (d, _) => ((MoonDisc)d).Paint()));
    private readonly WriteableBitmap _picture = new(MoonFace.Side, MoonFace.Side, 96, 96, PixelFormats.Pbgra32, null);
    private readonly int[] _pixels = new int[MoonFace.Side * MoonFace.Side];
    private bool _south, _looking;
    private double _painted = double.NaN;

    public MoonDisc()
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    internal void Show(double ahead, bool south, bool looking)
    {
        var from = (double)GetValue(AheadProperty);
        if (_south != south) { _south = south; _painted = double.NaN; }
        var home = _looking && !looking && !double.IsNaN(from);
        _looking = looking;
        if (home)
        {
            // The month goes round: home is always back the way it came.
            BeginAnimation(AheadProperty, null);
            SetValue(AheadProperty, from < ahead ? from + 360 : from);
            Motion.To(this, AheadProperty, ahead, 420);
            return;
        }
        BeginAnimation(AheadProperty, null);
        SetValue(AheadProperty, ahead);
        Paint();
    }

    private void Paint()
    {
        var ahead = (double)GetValue(AheadProperty);
        // A third of a degree moves the shadow by less than a pixel.
        if (double.IsNaN(ahead) || Math.Abs(ahead - _painted) < 0.33) return;
        if (!MoonFace.Ready(() => Dispatcher.BeginInvoke(Paint))) return;
        _painted = ahead;
        MoonFace.Light(_pixels, ahead, _south);
        _picture.WritePixels(new Int32Rect(0, 0, MoonFace.Side, MoonFace.Side), _pixels, MoonFace.Side * 4, 0);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (double.IsNaN(_painted)) return;
        var side = Math.Min(ActualWidth, ActualHeight);
        if (side < 16) return;
        dc.DrawImage(_picture, new Rect((ActualWidth - side) / 2, (ActualHeight - side) / 2, side, side));
    }
}

/// <summary>The month from tonight as small moons. Pointing along them asks for that day.</summary>
internal sealed class MoonRow : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(MoonRow), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private DateTime _utc;
    private double _look = -1;

    internal bool South;
    /// <summary>Days ahead (whole days), or -1 when the pointer has left.</summary>
    internal event Action<double>? Looking;

    public MoonRow()
    {
        Height = 20;
        SetResourceReference(InkProperty, "T.Text");
    }

    internal void Show(DateTime utc, double look) { (_utc, _look) = (utc, look); InvalidateVisual(); }

    /// <summary>How many small moons fit, each at least <paramref name="room"/> wide: a month never needs more than one a day.</summary>
    internal static int Count(double width, double room = 17) => Math.Clamp((int)(width / room), 2, 30);

    /// <summary>The lit part of a disc of radius <paramref name="r"/>: half a circle on the sun's side, closed by the edge of the night.</summary>
    internal static Geometry Shape(Point c, double r, double ahead, bool south)
    {
        var lit = MoonMath.Lit(ahead);
        if (lit > 0.985) return new EllipseGeometry(c, r, r);
        var right = ahead < 180 != south;
        Point top = new(c.X, c.Y - r), foot = new(c.X, c.Y + r);
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(top, true, true);
            x.ArcTo(foot, new Size(r, r), 0, false, right ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, false, false);
            // The night's edge is half an ellipse: bulging to the lit side before the quarter, away from it after.
            x.ArcTo(top, new Size(Math.Abs(1 - 2 * lit) * r, r), 0, false, right == lit > 0.5 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, false, false);
        }
        g.Freeze();
        return g;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (ActualWidth < 40 || e.LeftButton == MouseButtonState.Pressed) return;   // being carried
        Looking?.Invoke(Math.Round(Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1) * 29));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Looking?.Invoke(-1);

    /// <summary>Whether this text colour is a light one, the kind that goes on something dark.</summary>
    internal static bool LightText(Color ink) => !WidgetWindow.LightInk(ColorMath.Luminance(ink));

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, y = ActualHeight / 2;
        if (w < 40 || GetValue(InkProperty) is not Brush ink) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        // The lit part is always the light one: on light glass that is white on a dark disc, not the dark ink.
        // Whether it is dark is told by the ink: a widget on the wallpaper or in black glass has its own, whatever the theme.
        var dark = ink is SolidColorBrush s ? LightText(s.Color) : Hub.Theme?.IsDark ?? true;
        var (light, shade) = dark ? (ink, 0.2) : (Brushes.White, 0.5);
        const double r = 4.6;
        var n = Count(w);
        var near = _look < 0 ? -1 : (int)Math.Round(_look / 29 * (n - 1));
        for (var i = 0; i < n; i++)
        {
            var days = 29.0 * i / (n - 1);
            var c = new Point(r + 1 + (w - 2 * r - 2) * i / (n - 1), y);
            var size = i == near ? r + 2 : r;
            dc.PushOpacity(near < 0 || i == near ? shade : shade * 0.7); dc.DrawEllipse(ink, null, c, size, size); dc.Pop();
            dc.PushOpacity(near < 0 || i == near ? 0.95 : 0.6);
            dc.DrawGeometry(light, null, Shape(c, size, MoonMath.Ahead(_utc.AddDays(i == near ? _look : days)), South));
            dc.Pop();
        }
    }
}
