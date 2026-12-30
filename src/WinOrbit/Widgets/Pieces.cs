using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

// Matching pieces: small text-and-line widgets made to sit beside the clock skins, straight on the wallpaper.
// Each one does its work only while it is on screen.

// =====================================================================================
/// <summary>
/// The battery as a slim outline that fills with the charge, the percentage beside it and one line under it
/// (charging, time left). Windows tells WinOrbit when the charge or the power source changes; nothing is polled.
/// A PC without a battery shows a plug and "AC power".
/// </summary>
internal sealed class BatteryWidget : WidgetView
{
    private readonly Shapes.Rectangle _fill = new() { RadiusX = 1.5, RadiusY = 1.5, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Grid _cell = new() { Width = 16, Height = 28, Margin = new Thickness(0, 0, 12, 0) };
    private readonly TextBlock _plug = Ui.Icon("", 22, "T.Text");   // a lightning bolt: mains power
    private readonly TextBlock _value = WidgetLook.Big(30);
    private readonly TextBlock _line = WidgetLook.Caps("", 10, "T.Text2");

    public BatteryWidget(WidgetInstance i) : base(i)
    {
        Background = Brushes.Transparent;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        // The cell: a cap on top, an outline, and a fill that rises with the charge.
        var cap = new Shapes.Rectangle { Width = 6, Height = 2.5, RadiusX = 1, RadiusY = 1, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
        cap.SetResourceReference(Shapes.Shape.FillProperty, "T.Text");
        var body = new Border { Margin = new Thickness(0, 3.5, 0, 0), BorderThickness = new Thickness(1.4), CornerRadius = new CornerRadius(3.5), Padding = new Thickness(2) };
        body.SetResourceReference(Border.BorderBrushProperty, "T.Text");
        _fill.SetResourceReference(Shapes.Shape.FillProperty, "T.Text");
        body.Child = new Grid { Children = { _fill } };
        _cell.Children.Add(cap); _cell.Children.Add(body);
        _plug.Margin = new Thickness(0, 0, 12, 0);
        _plug.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(_cell); row.Children.Add(_plug);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _value.Text = "—";
        _line.Margin = new Thickness(1, 3, 0, 0);
        text.Children.Add(_value); text.Children.Add(_line);
        row.Children.Add(text);
        Children.Add(row);
        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { Island.IslandWindow.OpenUri("ms-settings:batterysaver"); e.Handled = true; } };
    }

    private void Refresh()
    {
        var s = Native.GetSystemPowerStatus(out var p) ? Describe(p.ACLineStatus, p.BatteryFlag, p.BatteryLifePercent, p.BatteryLifeTime) : Describe(255, 255, 255, -1);
        _cell.Visibility = s.HasBattery ? Visibility.Visible : Visibility.Collapsed;
        _plug.Visibility = s.HasBattery ? Visibility.Collapsed : Visibility.Visible;
        _value.Text = s.Value;
        WidgetLook.SetCaps(_line, s.Line);
        // About 17.7 px of room inside the outline; a sliver stays even when nearly empty, so it never reads as missing.
        _fill.Height = s.Percent is { } pct ? Math.Max(2, 17.7 * pct / 100.0) : 0;
        _fill.SetResourceReference(Shapes.Shape.FillProperty, s.Percent is <= 15 && !s.Charging ? "T.Warn" : "T.Text");
    }

    /// <summary>What the widget shows for Windows' power status: the figure, the line under it, and the fill level.</summary>
    internal static (bool HasBattery, int? Percent, bool Charging, string Value, string Line) Describe(byte acLine, byte flags, byte percent, int secondsLeft)
    {
        // BatteryFlag 128 = no system battery, 255 = unknown; percent 255 = unknown.
        if (flags == 255 && percent == 255 && acLine == 255) return (false, null, false, "—", Lang.T("Power unknown"));
        if ((flags & 128) != 0 || percent > 100) return (false, null, false, "AC", Lang.T("No battery"));
        var mains = acLine == 1;
        var line = mains && percent >= 100 ? Lang.T("Fully charged")
            // Plugged in is not yet charging: a charge limit can hold it where it is. Windows says which in bit 8.
            : mains ? (flags != 255 && (flags & 8) != 0 ? Lang.T("Charging") : Lang.T("Plugged in"))
            : secondsLeft > 0 ? Lang.F($"{Left(TimeSpan.FromSeconds(secondsLeft))} left")
            : Lang.T("On battery");
        return (true, percent, mains, $"{percent}%", line);
    }

    /// <summary>Time left on battery, short: "3 h 10 min", "45 min".</summary>
    internal static string Left(TimeSpan t) => Fmt.Length((int)Math.Max(1, t.TotalMinutes));

    private void OnPower(bool _) => Refresh();
    private void OnPercent(int _) => Refresh();

    protected override void OnStart()
    {
        Refresh();
        if (!Hub.Ready) return;
        Hub.Power.PowerSourceChanged += OnPower;
        Hub.Power.BatteryChanged += OnPercent;
        Hub.Power.StatusChanged += Refresh;
    }

    protected override void OnStop()
    {
        if (!Hub.Ready) return;
        Hub.Power.PowerSourceChanged -= OnPower;
        Hub.Power.BatteryChanged -= OnPercent;
        Hub.Power.StatusChanged -= Refresh;
    }

    public override void BuildMenu(ItemCollection items) => items.Add(Item("Open battery settings", () => Island.IslandWindow.OpenUri("ms-settings:batterysaver")));
}

// =====================================================================================
/// <summary>
/// Drive space as diamonds: each fixed drive gets a small diamond that fills from the bottom as the drive fills,
/// with its letter, the free space and the percentage used beside it in a slanted tag. Read from Windows every
/// five minutes while visible (and when the pointer comes over it); only fixed drives, never network drives.
/// </summary>
internal sealed class DrivesWidget : WidgetView
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(5) };
    private readonly StackPanel _list = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
    private string _shown = "";
    internal const int MaxDrives = 4;

    public DrivesWidget(WidgetInstance i) : base(i)
    {
        Background = Brushes.Transparent;
        // Four drives are taller than the default size: they shrink to fit rather than lose their ends.
        Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = _list });
        _timer.Tick += (_, _) => Refresh();
        MouseEnter += (_, _) => Refresh();
        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { Island.IslandWindow.OpenUri("shell:MyComputerFolder"); e.Handled = true; } };
    }

    internal readonly record struct DriveFacts(string Name, bool Fixed, bool Ready, long Total, long Free);

    /// <summary>The drives worth showing: fixed and ready, with a size, at most <see cref="MaxDrives"/>, in letter order.</summary>
    internal static List<DriveFacts> Pick(IEnumerable<DriveFacts> drives) =>
        drives.Where(d => d.Fixed && d.Ready && d.Total > 0).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Take(MaxDrives).ToList();

    /// <summary>How full a drive is, 0..100.</summary>
    internal static double UsedPercent(long total, long free) => total <= 0 ? 0 : Math.Clamp((total - Math.Clamp(free, 0, total)) * 100.0 / total, 0, 100);

    private static IEnumerable<DriveFacts> Read()
    {
        foreach (var d in DriveInfo.GetDrives())
        {
            DriveFacts f;
            try
            {
                var isFixed = d.DriveType == DriveType.Fixed;
                f = isFixed && d.IsReady ? new DriveFacts(d.Name, true, true, d.TotalSize, d.AvailableFreeSpace) : new DriveFacts(d.Name, isFixed, false, 0, 0);
            }
            catch { continue; }
            yield return f;
        }
    }

    private void Refresh()
    {
        List<DriveFacts> drives;
        try { drives = Pick(Read()); } catch { drives = new(); }
        var key = string.Join("|", drives.Select(d => $"{d.Name}{d.Total}/{d.Free / 104857600}"));   // redraw when free space moves by 100 MB
        if (key == _shown && _list.Children.Count > 0) return;
        _shown = key;
        _list.Children.Clear();
        if (drives.Count == 0) { _list.Children.Add(WidgetLook.Caps("No drives to show", 10.5)); return; }
        foreach (var d in drives) _list.Children.Add(Row(d));
    }

    private static Grid Row(DriveFacts d)
    {
        var used = UsedPercent(d.Total, d.Free);
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // The tag: a slanted plate with the letter and the free space.
        var tag = new Grid { Height = 26, VerticalAlignment = VerticalAlignment.Center };
        var plate = new Shapes.Path { Stretch = Stretch.Fill, Data = Geometry.Parse("M 8,0 L 100,0 L 92,26 L 0,26 Z"), StrokeThickness = 1, Opacity = 0.9 };
        plate.SetResourceReference(Shapes.Shape.StrokeProperty, "T.Text3");
        var plateFill = new Shapes.Path { Stretch = Stretch.Fill, Data = plate.Data, Opacity = 0.12 };
        plateFill.SetResourceReference(Shapes.Shape.FillProperty, "T.Text");
        tag.Children.Add(plateFill); tag.Children.Add(plate);
        var label = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(WidgetLook.Caps(d.Name.TrimEnd('\\'), 10.5, "T.Text").With(t => t.Margin = new Thickness(0, 0, 10, 0)));
        label.Children.Add(WidgetLook.Data(Lang.F($"{Fmt.Size(d.Free)} free"), 11, "T.Text2"));
        tag.Children.Add(label);
        row.Children.Add(tag);

        // The diamond: an outline, filled from the bottom to the share in use, the percentage inside.
        var diamond = new Grid { Width = 34, Height = 34, Margin = new Thickness(-4, 0, 0, 0), ToolTip = Lang.F($"{d.Name.TrimEnd('\\')} {used:0}% used · {Fmt.Size(d.Free)} free of {Fmt.Size(d.Total)}") };
        var shape = Geometry.Parse("M 17,1 L 33,17 L 17,33 L 1,17 Z");
        var fill = new Shapes.Path { Data = shape, Opacity = 0.85 };
        fill.SetResourceReference(Shapes.Shape.FillProperty, used >= 90 ? "T.Warn" : "T.Accent");
        var top = 34 * (1 - used / 100);
        fill.Clip = new RectangleGeometry(new Rect(0, top, 34, 34 - top));
        var back = new Shapes.Path { Data = shape, Opacity = 0.14 };
        back.SetResourceReference(Shapes.Shape.FillProperty, "T.Text");
        var outline = new Shapes.Path { Data = shape, StrokeThickness = 1.2 };
        outline.SetResourceReference(Shapes.Shape.StrokeProperty, "T.Text");
        var pct = WidgetLook.Data($"{used:0}", 9.5, "T.Text").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
        diamond.Children.Add(back); diamond.Children.Add(fill); diamond.Children.Add(outline); diamond.Children.Add(pct);
        Grid.SetColumn(diamond, 1);
        row.Children.Add(diamond);
        return row;
    }

    protected override void OnStart() { Refresh(); _timer.Start(); }
    protected override void OnStop() => _timer.Stop();
    public override void BuildMenu(ItemCollection items) => items.Add(Item("Open This PC", () => Island.IslandWindow.OpenUri("shell:MyComputerFolder")));
}

// =====================================================================================
/// <summary>
/// A quote line: a new quote each day from a small built-in set (or your own), the author in the accent colour,
/// and "Next quote" to move on. Everything is on this PC; nothing is fetched.
/// </summary>
internal sealed class QuoteWidget : WidgetView
{
    /// <summary>Short, well-known lines with their usual attribution.</summary>
    internal static readonly (string Text, string Author)[] BuiltIn =
    {
        (Lang.T("The best way to predict the future is to invent it."), Lang.T("Alan Kay")),
        (Lang.T("Simplicity is prerequisite for reliability."), Lang.T("Edsger W. Dijkstra")),
        (Lang.T("Less is more."), Lang.T("Ludwig Mies van der Rohe")),
        (Lang.T("Good design is as little design as possible."), Lang.T("Dieter Rams")),
        (Lang.T("Form follows function."), Lang.T("Louis Sullivan")),
        (Lang.T("Stay hungry. Stay foolish."), Lang.T("Steve Jobs")),
        (Lang.T("Talk is cheap. Show me the code."), Lang.T("Linus Torvalds")),
        (Lang.T("Make it work, make it right, make it fast."), Lang.T("Kent Beck")),
        (Lang.T("Programs must be written for people to read, and only incidentally for machines to execute."), Lang.T("Harold Abelson")),
        (Lang.T("Imagination is more important than knowledge."), Lang.T("Albert Einstein")),
        (Lang.T("The journey of a thousand miles begins with one step."), Lang.T("Lao Tzu")),
        (Lang.T("Well done is better than well said."), Lang.T("Benjamin Franklin")),
        (Lang.T("We are what we repeatedly do."), Lang.T("Will Durant")),
        (Lang.T("Fortune favours the bold."), "Virgil"),
        (Lang.T("Seize the day."), "Horace"),
        (Lang.T("The unexamined life is not worth living."), "Socrates"),
        (Lang.T("I think, therefore I am."), Lang.T("René Descartes")),
        (Lang.T("Hope is the thing with feathers."), Lang.T("Emily Dickinson")),
        (Lang.T("Not all those who wander are lost."), Lang.T("J. R. R. Tolkien")),
        (Lang.T("The only thing we have to fear is fear itself."), Lang.T("Franklin D. Roosevelt")),
        (Lang.T("Dwell on the beauty of life. Watch the stars, and see yourself running with them."), Lang.T("Marcus Aurelius")),
        (Lang.T("The happiness of your life depends upon the quality of your thoughts."), Lang.T("Marcus Aurelius")),
    };

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly TextBlock _text = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap, LineHeight = 21, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
    private readonly TextBlock _author = WidgetLook.Caps("", 10.5, "T.AccentText");
    private int _offset;

    public QuoteWidget(WidgetInstance i) : base(i)
    {
        Background = Brushes.Transparent;
        _text.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
        _offset = int.TryParse(Instance.Opt("offset"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var o) ? o : 0;
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var mark = new TextBlock { Text = "“", FontSize = 30, FontWeight = FontWeights.Bold, LineHeight = 22, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Margin = new Thickness(0, 0, 10, -8), VerticalAlignment = VerticalAlignment.Center };
        mark.SetResourceReference(TextBlock.ForegroundProperty, "T.Accent");
        // A button, so the widget doesn't take the press for a drag.
        var next = new Button { Content = WidgetLook.Caps("› Next quote", 10, "T.Text2"), Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(-6, 0, 0, 0), MinHeight = 0, VerticalAlignment = VerticalAlignment.Center };
        next.SetResourceReference(StyleProperty, "Button.Ghost");
        System.Windows.Automation.AutomationProperties.SetName(next, Lang.T("Next quote"));
        next.Click += (_, _) => Next();
        head.Children.Add(mark); head.Children.Add(next);
        sp.Children.Add(head);
        sp.Children.Add(_text);
        _author.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(_author);
        Children.Add(sp);
        _timer.Tick += (_, _) => Show();
    }

    private List<(string Text, string Author)> Quotes()
    {
        var mine = Parse(Instance.Opt("mine"));
        return Instance.Opt("only") == "1" && mine.Count > 0 ? mine : BuiltIn.Concat(mine).ToList();
    }

    /// <summary>Your own quotes, stored one per line as "text<tab>author".</summary>
    internal static List<(string Text, string Author)> Parse(string stored) =>
        stored.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split('\t') is var p && p.Length > 1 ? (p[0].Trim(), p[1].Trim()) : (l, ""))
            .Where(q => q.Item1.Length > 0).ToList();

    /// <summary>Today's quote: one per day in turn, moved on by "Next quote".</summary>
    internal static int Pick(int count, DateTime day, int offset) =>
        count <= 0 ? -1 : (int)(((day.Date - new DateTime(2024, 1, 1)).Days + (long)offset) % count + count) % count;

    private void Show()
    {
        var all = Quotes();
        var now = DateTime.Now;
        var i = Pick(all.Count, now, _offset);
        if (i < 0) { _text.Text = ""; _author.Text = ""; return; }
        _text.Text = all[i].Text;
        WidgetLook.SetCaps(_author, all[i].Author);
        _author.Visibility = all[i].Author.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _timer.Interval = now.Date.AddDays(1) - now + TimeSpan.FromSeconds(2);   // the next one at midnight
    }

    private void Next()
    {
        _offset++;
        Instance.Options["offset"] = _offset.ToString(CultureInfo.InvariantCulture);
        Save();
        Show();
    }

    protected override void OnStart() { Show(); _timer.Start(); }
    protected override void OnStop() => _timer.Stop();

    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Item("Next quote", Next));
        items.Add(Item("Add my own quote…", () =>
        {
            if (Dialogs.Prompt("Add a quote", "The quote. It stays on this PC.", "") is not { Length: > 0 } text) return;
            var author = Dialogs.Prompt("Add a quote", "Who said it? (Leave empty for none.)", "") ?? "";
            var line = text.Replace('\t', ' ').Replace('\n', ' ').Trim() + "\t" + author.Replace('\t', ' ').Replace('\n', ' ').Trim();
            var mine = Instance.Opt("mine");
            Instance.Options["mine"] = mine.Length > 0 ? mine + "\n" + line : line;
            // Show the new one next.
            var all = Quotes();
            _offset += (all.Count - 1 - Pick(all.Count, DateTime.Now, _offset) + all.Count) % all.Count;
            Instance.Options["offset"] = _offset.ToString(CultureInfo.InvariantCulture);
            Save(); Show();
        }));
        var hasMine = Parse(Instance.Opt("mine")).Count > 0;
        items.Add(Item("Only my quotes", () => { Instance.Options["only"] = Instance.Opt("only") == "1" ? "0" : "1"; Save(); Show(); }, Instance.Opt("only") == "1").With(m => m.IsEnabled = hasMine));
        items.Add(Item("Remove my quotes…", () =>
        {
            if (!Dialogs.Confirm("Remove your quotes?", "The quotes you added to this widget are removed. The built-in ones stay.", "Remove")) return;
            Instance.Options.Remove("mine"); Instance.Options.Remove("only"); Save(); Show();
        }).With(m => m.IsEnabled = hasMine));
    }
}

// =====================================================================================
/// <summary>
/// A thin line that moves with the music: the loudness of what is playing, newest in the middle and travelling out to
/// both sides. It reads Windows' output level 20 times a second and glides on every frame, only while something is
/// playing and the widget is on screen; otherwise (and with Reduce motion on) it rests as a flat line and costs
/// nothing. The level is one number for all sound, so the line shows loudness, not separate frequencies.
/// </summary>
internal sealed class VisualiserWidget : WidgetView
{
    internal const int History = 48;
    private readonly FrameLoop _loop;
    private readonly LineTrace _trace = new();
    private readonly double[] _history = new double[History];
    private readonly Point[] _points = new Point[History * 2 + 1];
    private readonly Random _rng = new();
    private double _level, _along;
    private int _ticks;

    public VisualiserWidget(WidgetInstance i) : base(i)
    {
        _trace.SetResourceReference(LineTrace.StrokeProperty, "T.Text");
        Children.Add(_trace);
        _loop = new FrameLoop(Step);
        Show();
    }

    private bool ShouldRun => Running && Hub.Ready && Hub.Media.IsPlaying && !Motion.Still;

    private void Drive()
    {
        _loop.Run(ShouldRun && Hub.Power.IsScreenShowing);
        if (_loop.Running) return;
        Array.Clear(_history);
        _level = _along = 0;
        Show();
    }

    private void Show() { Shape(_history, _ticks, _along, _points); _trace.Show(_points); }

    private void Step(double dt)
    {
        if (!ShouldRun) { Drive(); return; }
        for (_along += dt / LevelBars.Every; _along >= 1; _along--)
        {
            _level = FrameLoop.Follow(_level, Math.Sqrt(Hub.Audio.Peak()), LevelBars.Every, 0.036, 0.22);   // as we hear it: quiet passages still move
            Array.Copy(_history, 0, _history, 1, History - 1);
            _history[0] = _level * (0.55 + 0.45 * _rng.NextDouble());
            _ticks = (_ticks + 1) & 0xFFFF;
        }
        Show();
    }

    /// <summary>
    /// The line's points, x from 0 to 1 across the width and y the height (-1 to 1, positive up). The newest level rises
    /// in the middle; the older ones travel out to both sides, fading to nothing at the ends. Every other one dips a
    /// little below the line, like a trace.
    /// </summary>
    /// <param name="tick">Counts the readings taken, so each keeps its direction as it travels.</param>
    /// <param name="along">How far (0 to 1) the line has moved towards the next reading.</param>
    internal static void Shape(IReadOnlyList<double> history, int tick, double along, Point[] into)
    {
        int n = history.Count, middle = n;
        double Height(int i) => history[i] * (((tick - i) & 1) == 0 ? 1 : -0.22);
        for (var i = 1; i < n; i++)
        {
            var out_ = (i - 1 + along) / (n - 1);   // 0 in the middle, 1 at the end
            var y = Math.Clamp(Height(i) * (1 - out_ * out_), -1, 1);
            into[middle - i] = new Point(0.5 - out_ / 2, y);
            into[middle + i] = new Point(0.5 + out_ / 2, y);
        }
        into[middle] = new Point(0.5, Math.Clamp(Height(1) + (Height(0) - Height(1)) * along, -1, 1));
        into[0] = new Point(0, 0);
        into[2 * n] = new Point(1, 0);
    }

    private void OnMedia() => Drive();
    private void OnScreen() => Dispatcher.BeginInvoke(Drive);
    protected override void OnStart() { if (Hub.Ready) { Hub.Media.Changed += OnMedia; Hub.Power.ScreenChanged += OnScreen; } Drive(); }
    protected override void OnStop() { if (Hub.Ready) { Hub.Media.Changed -= OnMedia; Hub.Power.ScreenChanged -= OnScreen; } Drive(); }

    /// <summary>Draws the trace: a smooth line through the points, resting on a baseline two thirds of the way down.</summary>
    internal sealed class LineTrace : FrameworkElement
    {
        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(LineTrace),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
        private Point[] _points = [];
        /// <summary>One shape, drawn once and then only changed, so a frame lays nothing out again.</summary>
        private readonly StreamGeometry _line = new();

        public LineTrace() { IsHitTestVisible = false; SizeChanged += (_, _) => Trace(); }

        public void Show(Point[] points) { _points = points; Trace(); }

        private void Trace()
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 4 || h < 4 || _points.Length < 2) return;
            Point At(int k) => new(_points[k].X * w, h * (0.66 - 0.6 * _points[k].Y));
            using var c = _line.Open();
            var prev = At(0);
            c.BeginFigure(prev, false, false);
            for (var k = 1; k < _points.Length; k++)
            {
                var here = At(k);
                c.QuadraticBezierTo(prev, new Point((prev.X + here.X) / 2, (prev.Y + here.Y) / 2), true, true);
                prev = here;
            }
            c.LineTo(prev, true, true);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var pen = new Pen(Stroke, 1.6) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, _line);
        }
    }
}
