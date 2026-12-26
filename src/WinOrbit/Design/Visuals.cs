using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using WinOrbit.Wallpaper;

namespace WinOrbit.Design;

/// <summary>Glyph codes from Segoe Fluent Icons (falls back to Segoe MDL2 Assets on Windows 10).</summary>
public static class Glyph
{
    public const string Mail = "";
    public const string Usb = "";
    public const string Home = "", Color = "", Personalize = "", Picture = "", More = "", Tiles = "",
        Drop = "", System = "", Profiles = "", Settings = "", Info = "", Play = "", Pause = "",
        Next = "", Previous = "", Volume = "", Mute = "", Clock = "", Calendar = "", Stopwatch = "",
        Add = "", Delete = "", Edit = "", Save = "", Copy = "", Refresh = "", Cancel = "",
        Check = "", Right = "", Left = "", Down = "", Up = "", Lock = "", Folder = "", Download = "", Import = "", Export = "", Search = "", Star = "",
        StarFill = "", Undo = "", Redo = "", View = "", Wifi = "", Bluetooth = "",
        Brightness = "", Moon = "", Note = "", Game = "", Education = "", Work = "", Globe = "",
        Shield = "", Warning = "", Error = "", Link = "", Music = "", List = "", Launch = "",
        Chip = "", Diagnostic = "", Monitor = "", Cloud = "", Page = "",
        Share = "", Photo = "", Ethernet = "", Battery = "", Sound = "", Keyboard = "";
}

public static class Freezing
{
    /// <summary>Freeze and return, so it costs nothing to share and draw.</summary>
    public static T Frozen<T>(this T f) where T : Freezable
    {
        if (!f.IsFrozen) f.Freeze();
        return f;
    }

    /// <summary>A frozen brush of this colour.</summary>
    public static SolidColorBrush Solid(this Color c) => new SolidColorBrush(c).Frozen();

    /// <summary>A frozen brush of this colour at <paramref name="opacity"/> (0–1).</summary>
    public static SolidColorBrush Solid(this Color c, double opacity) => c.Alpha(opacity).Solid();
}

/// <summary>A tiny filled line chart. Redraws only when <see cref="Update"/> is called.</summary>
public sealed class Sparkline : FrameworkElement
{
    private double[] _values = Array.Empty<double>();
    private double _max = 100;

    public Sparkline()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;
    }

    /// <param name="max">Fixed scale, or 0 to scale to the largest sample.</param>
    public void Update(double[] values, double max = 100)
    {
        _values = values;
        _max = max;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_values.Length < 2 || ActualWidth < 4 || ActualHeight < 4) return;
        var max = _max > 0 ? _max : Math.Max(1, _values.Max() * 1.15);
        var stroke = TryFindResource("T.Accent") as Brush ?? Brushes.DodgerBlue;
        double w = ActualWidth, h = ActualHeight - 1, step = w / (_values.Length - 1);
        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var c = line.Open())
        using (var a = area.Open())
        {
            a.BeginFigure(new Point(0, h + 1), true, true);
            for (var i = 0; i < _values.Length; i++)
            {
                var p = new Point(i * step, h - Math.Clamp(_values[i] / max, 0, 1) * (h - 2));
                if (i == 0) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
                a.LineTo(p, false, false);
            }
            a.LineTo(new Point(w, h + 1), false, false);
        }
        line.Freeze(); area.Freeze();
        var fill = stroke.Clone(); fill.Opacity = 0.16; fill.Freeze();
        dc.DrawGeometry(fill, null, area);
        var pen = new Pen(stroke, 1.6) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, line);
    }
}

/// <summary>Circular progress ring.</summary>
public sealed class Ring : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Ring),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(Ring),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(Ring),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>The arc's colour; null uses the theme's accent.</summary>
    public Brush? Ink { get => (Brush?)GetValue(InkProperty); set => SetValue(InkProperty, value); }

    public Ring() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size < 8) return;
        var r = (size - Thickness) / 2;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var track = new Pen(TryFindResource("T.Track") as Brush ?? Brushes.Gray, Thickness);
        dc.DrawEllipse(null, track, c, r, r);
        var v = Math.Clamp(Value, 0, 1);
        if (v <= 0.001) return;
        var pen = new Pen(Ink ?? TryFindResource("T.Accent") as Brush ?? Brushes.DodgerBlue, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (v >= 0.999) { dc.DrawEllipse(null, pen, c, r, r); return; }
        var angle = v * 2 * Math.PI;
        var start = new Point(c.X, c.Y - r);
        var end = new Point(c.X + r * Math.Sin(angle), c.Y - r * Math.Cos(angle));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, v > 0.5, SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }
}

/// <summary>Three animated bars shown while music plays. Stops completely when paused.</summary>
public sealed class Equalizer : StackPanel
{
    private readonly ScaleTransform[] _scales = new ScaleTransform[3];
    private bool _running;

    public Equalizer()
    {
        Orientation = Orientation.Horizontal;
        IsVisibleChanged += (_, _) => RefreshBars();
        Loaded += (_, _) =>
        {
            if (Hub.Ready) Hub.Theme.Applied += RefreshBars;
            RefreshBars();
        };
        Unloaded += (_, _) =>
        {
            if (Hub.Ready) Hub.Theme.Applied -= RefreshBars;
            RefreshBars();
        };
        Height = 14;
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
        for (var i = 0; i < 3; i++)
        {
            _scales[i] = new ScaleTransform(1, 0.35);
            var bar = new Rectangle { Width = 3, Height = 14, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(1, 0, 1, 0), RenderTransformOrigin = new Point(0.5, 1), RenderTransform = _scales[i] };
            bar.SetResourceReference(Shape.FillProperty, "T.Accent");
            Children.Add(bar);
        }
    }

    /// <summary>When true, bar heights come from <see cref="Levels"/> (real audio) instead of the built-in loop.</summary>
    public bool External { get; set; }

    /// <summary>Set the three bar heights (0..1) directly — used for audio-reactive bars.</summary>
    public void Levels(double a, double b, double c)
    {
        _scales[0].ScaleY = Math.Clamp(a, 0.18, 1);
        _scales[1].ScaleY = Math.Clamp(b, 0.18, 1);
        _scales[2].ScaleY = Math.Clamp(c, 0.18, 1);
    }

    /// <summary>Colour the bars (e.g. from album art); null returns to the theme accent.</summary>
    public void Tint(Color? color)
    {
        foreach (var bar in Children.OfType<Rectangle>())
        {
            if (color is { } c) bar.Fill = new SolidColorBrush(c);
            else bar.SetResourceReference(Shape.FillProperty, "T.Accent");
        }
    }

    public void Set(bool playing)
    {
        if (playing == _running) return;
        _running = playing;
        RefreshBars();
    }

    private void RefreshBars()
    {
        var playing = _running && IsVisible && IsLoaded;
        if (External)
        {
            for (var i = 0; i < 3; i++) { _scales[i].BeginAnimation(ScaleTransform.ScaleYProperty, null); _scales[i].ScaleY = 0.3; }
            return;
        }
        ReadOnlySpan<int> durations = [520, 380, 640];
        for (var i = 0; i < 3; i++)
        {
            if (playing && !Motion.Still)
            {
                var a = new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(durations[i] * Motion.TimeScale)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.EaseInOut };
                Timeline.SetDesiredFrameRate(a, Services.PcFit.Saving ? 30 : 60);
                _scales[i].BeginAnimation(ScaleTransform.ScaleYProperty, a);
            }
            else
            {
                _scales[i].BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _scales[i].ScaleY = playing ? 0.7 : 0.35;
            }
        }
    }
}

/// <summary>Month calendar grid with today highlighted. Follows the user's regional first day of week.</summary>
public sealed class MonthView : Grid
{
    private readonly UniformGrid _days = new() { Columns = 7, Rows = 6 };
    private readonly UniformGrid _header = new() { Columns = 7, Rows = 1 };
    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    public double CellSize { get; set; } = 26;

    /// <summary>The picked day (ringed); null when nothing is picked.</summary>
    public DateTime? Selected { get; set; }

    /// <summary>Days that get a small dot beneath the number (e.g. days with events).</summary>
    public Func<DateTime, bool>? Marked { get; set; }

    /// <summary>A day was clicked. Days are only clickable while someone listens.</summary>
    public event Action<DateTime>? DayClicked;

    public MonthView()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var top = new Grid { Margin = new Thickness(4, 0, 0, 6) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _title.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        top.Children.Add(_title);
        var nav = new StackPanel { Orientation = Orientation.Horizontal };
        nav.Children.Add(NavButton(Glyph.Left, -1, Lang.T("Previous month")));
        nav.Children.Add(NavButton(Glyph.Right, 1, Lang.T("Next month")));
        SetColumn(nav, 1);
        top.Children.Add(nav);
        Children.Add(top);

        SetRow(_header, 1);
        Children.Add(_header);
        SetRow(_days, 2);
        Children.Add(_days);
        // One stop for Tab; the arrows go from day to day.
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(_days, System.Windows.Input.KeyboardNavigationMode.Once);
        System.Windows.Input.KeyboardNavigation.SetDirectionalNavigation(_days, System.Windows.Input.KeyboardNavigationMode.Contained);
        Loaded += (_, _) => Build();
    }

    private Button NavButton(string glyph, int delta, string name)
    {
        var b = new Button { Content = glyph, Width = 26, Height = 26, FontSize = 11, ToolTip = name };
        b.SetResourceReference(StyleProperty, "Button.Icon");
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => { _month = _month.AddMonths(delta); Build(); };
        return b;
    }

    public void ShowToday()
    {
        _month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Build();
    }

    /// <summary>Pick a day (turning the page to its month) and redraw.</summary>
    public void Select(DateTime day)
    {
        Selected = day.Date;
        _month = new DateTime(day.Year, day.Month, 1);
        Build();
    }

    public void Build()
    {
        var culture = CultureInfo.CurrentCulture;
        var first = culture.DateTimeFormat.FirstDayOfWeek;
        _title.Text = _month.ToString("MMMM yyyy", culture);

        _header.Children.Clear();
        for (var i = 0; i < 7; i++)
        {
            var day = (DayOfWeek)(((int)first + i) % 7);
            var t = new TextBlock { Text = culture.DateTimeFormat.GetShortestDayName(day), FontSize = 10.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "T.Text3");
            _header.Children.Add(t);
        }

        var hadFocus = _days.IsKeyboardFocusWithin;
        _days.Children.Clear();
        var offset = ((int)_month.DayOfWeek - (int)first + 7) % 7;
        var start = _month.AddDays(-offset);
        for (var i = 0; i < 42; i++)
        {
            var date = start.AddDays(i);
            var inMonth = date.Month == _month.Month;
            var cell = new Grid { Width = CellSize, Height = CellSize, HorizontalAlignment = HorizontalAlignment.Center };
            var text = new TextBlock { Text = date.Day.ToString(culture), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (date == DateTime.Today)
            {
                var dot = new Ellipse();
                dot.SetResourceReference(Shape.FillProperty, "T.Accent");
                cell.Children.Add(dot);
                text.FontWeight = FontWeights.SemiBold;
                text.SetResourceReference(TextBlock.ForegroundProperty, "T.OnAccent");
            }
            else text.SetResourceReference(TextBlock.ForegroundProperty, inMonth ? "T.Text" : "T.Text3");
            if (!inMonth) text.Opacity = 0.55;
            if (Selected == date && date != DateTime.Today)
            {
                var ring = new Ellipse { StrokeThickness = 1.5 };
                ring.SetResourceReference(Shape.StrokeProperty, "T.Accent");
                cell.Children.Add(ring);
            }
            cell.Children.Add(text);
            if (Marked?.Invoke(date) == true)
            {
                var mark = new Ellipse { Width = 4, Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 1.5), IsHitTestVisible = false };
                mark.SetResourceReference(Shape.FillProperty, date == DateTime.Today ? "T.OnAccent" : "T.Accent");
                cell.Children.Add(mark);
            }
            if (DayClicked is null) { _days.Children.Add(cell); continue; }
            var press = new Press { Child = cell, HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new CornerRadius(CellSize / 2) };
            System.Windows.Automation.AutomationProperties.SetName(press, date.ToString("D", culture));
            press.Pressed += () => DayClicked?.Invoke(date);
            _days.Children.Add(press);
            if (hadFocus && date == (Selected ?? DateTime.Today)) Dispatcher.BeginInvoke(() => press.Focus());
        }
    }
}

/// <summary>Small UI construction helpers for code-built views.</summary>
public static class Ui
{
    /// <summary>The theme's accent colour as the app's own resources have it.</summary>
    internal static Color Accent => (Application.Current?.TryFindResource("T.Accent") as SolidColorBrush)?.Color ?? Color.FromRgb(0x5B, 0x9B, 0xF8);

    /// <summary>Do <paramref name="act"/> once, that much later, on the UI thread.</summary>
    public static void After(int ms, Action act)
    {
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); act(); };
        t.Start();
    }

    public static TextBlock Text(string text, string style = "Text.Body", double? size = null, FontWeight? weight = null, string? brush = null)
    {
        var t = new TextBlock { Text = text };
        t.SetResourceReference(FrameworkElement.StyleProperty, style);
        if (size is { } s) t.FontSize = s;
        if (weight is { } w) t.FontWeight = w;
        if (brush is not null) t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    public static TextBlock Icon(string glyph, double size = 16, string brush = "T.Text")
    {
        var t = new TextBlock { Text = glyph, FontSize = size };
        t.SetResourceReference(FrameworkElement.StyleProperty, "Icon");
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    /// <summary>A <see cref="LineIcons"/> drawing (24×24 path data) at the given size, in a theme brush.</summary>
    public static FrameworkElement LineIcon(string pathData, double size = 16, string brush = "T.Text", double stroke = 1.7)
    {
        var path = LinePath(pathData, stroke);
        path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, brush);
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }

    /// <summary>Same, in a fixed colour (the system monitor gives each metric its own).</summary>
    public static FrameworkElement LineIcon(string pathData, double size, Brush brush, double stroke = 1.7)
    {
        var path = LinePath(pathData, stroke);
        path.Stroke = brush;
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }

    private static System.Windows.Shapes.Path LinePath(string data, double stroke) => new()
    {
        Data = Geometry.Parse(data),
        StrokeThickness = stroke,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
    };

    /// <summary>Per-metric icon colours for the system monitor (soft, readable on dark and light glass).</summary>
    public static Brush MetricBrush(string id)
    {
        var c = id switch
        {
            "cpu" => Color.FromRgb(0x4C, 0xC9, 0xF0),
            "ram" => Color.FromRgb(0xF5, 0xB8, 0x3D),
            "gpu" => Color.FromRgb(0xFF, 0x7A, 0x7A),
            "net" => Color.FromRgb(0x5E, 0xEA, 0xD4),
            "disk" => Color.FromRgb(0xA7, 0x8B, 0xFA),
            _ => Color.FromRgb(0x7D, 0xD3, 0xFC),
        };
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static string MetricIcon(string id) => id switch
    {
        "cpu" => LineIcons.Cpu,
        "ram" => LineIcons.Memory,
        "gpu" => LineIcons.Gpu,
        "net" => LineIcons.Network,
        "disk" => LineIcons.Disk,
        _ => LineIcons.Clock,
    };

    public static Button IconButton(string glyph, string tooltip, Action click, double size = 34, string style = "Button.Icon")
    {
        tooltip = Lang.T(tooltip);
        var b = new Button { Content = glyph, ToolTip = tooltip, Width = size, Height = size, FontSize = Math.Max(11, size * 0.42) };
        b.SetResourceReference(FrameworkElement.StyleProperty, style);
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Button(string text, Action click, string? style = null)
    {
        var b = new Button { Content = Lang.T(text) };
        if (style is not null) b.SetResourceReference(FrameworkElement.StyleProperty, style);
        b.Click += (_, _) => click();
        return b;
    }

    public static T With<T>(this T element, Action<T> configure) where T : DependencyObject
    {
        configure(element);
        return element;
    }

    /// <summary>Put <paramref name="e"/> in a new row under the ones there are.</summary>
    public static void AddRow(this Grid g, UIElement e, GridLength height)
    {
        g.RowDefinitions.Add(new RowDefinition { Height = height });
        System.Windows.Controls.Grid.SetRow(e, g.RowDefinitions.Count - 1);
        g.Children.Add(e);
    }

    public static T At<T>(this T element, int row, int column, int rowSpan = 1, int columnSpan = 1) where T : UIElement
    {
        System.Windows.Controls.Grid.SetRow(element, row); System.Windows.Controls.Grid.SetColumn(element, column);
        if (rowSpan > 1) System.Windows.Controls.Grid.SetRowSpan(element, rowSpan);
        if (columnSpan > 1) System.Windows.Controls.Grid.SetColumnSpan(element, columnSpan);
        return element;
    }

    public static Grid Grid(string columns = "*", string rows = "*")
    {
        var g = new Grid();
        foreach (var c in columns.Split(',')) g.ColumnDefinitions.Add(new ColumnDefinition { Width = Length(c) });
        foreach (var r in rows.Split(',')) g.RowDefinitions.Add(new RowDefinition { Height = Length(r) });
        return g;
    }

    private static GridLength Length(string s)
    {
        s = s.Trim();
        if (s.Equals("auto", StringComparison.OrdinalIgnoreCase)) return GridLength.Auto;
        if (s.EndsWith('*')) return new GridLength(s.Length == 1 ? 1 : double.Parse(s[..^1], CultureInfo.InvariantCulture), GridUnitType.Star);
        return new GridLength(double.Parse(s, CultureInfo.InvariantCulture));
    }
}
