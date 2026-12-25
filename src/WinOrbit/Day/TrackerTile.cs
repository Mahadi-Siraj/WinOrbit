using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Day;

/// <summary>
/// The picture of a tracker, one for each thing that can be measured. Time is a hill that grows to its goal, "how many" a pile,
/// a tick a stamp over the days of the week, steps a flight of stairs with a flag on top, a value its curve, money what came
/// in and went out. The goal is always drawn as dots, what is there as a line.
/// </summary>
internal sealed class TrackerFace : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(TrackerFace), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty GhostProperty = DependencyProperty.Register("Ghost", typeof(Brush), typeof(TrackerFace), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty LevelProperty = DependencyProperty.Register("Level", typeof(double), typeof(TrackerFace), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The highest a hill gets, where 1 is its goal.</summary>
    internal const double Top = 1.12;
    private const int MostSlabs = 10;

    private TrackerState? _state;

    internal TrackerFace(string ink)
    {
        IsHitTestVisible = false;
        SetResourceReference(InkProperty, ink);
        SetResourceReference(GhostProperty, "T.Text2");
    }

    /// <summary>How far the picture is filled in: a hill may pass its goal a little, and the first minute is already something.</summary>
    internal static double Drawn(TrackerState s) => s.Kind.Measure switch
    {
        Trackers.Time => s.Level <= 0 ? 0 : Math.Clamp(s.Level, 0.04, Trackers.Goal(s.Kind, false) > 0 ? Top : 1),
        Trackers.Tick => s.DayOfWeek >= 0 && s.DayOfWeek < s.Week.Length && s.Week[s.DayOfWeek] ? 1 : 0,
        _ => Math.Clamp(s.Level, 0, 1)
    };

    /// <summary>How many slabs a pile has: one for each when they are few, else each stands for some.</summary>
    internal static int Slabs(double goal) => goal is > 0 and < MostSlabs ? (int)Math.Ceiling(goal) : MostSlabs;

    internal void Show(TrackerState s, bool move)
    {
        _state = s;
        var level = Drawn(s);
        if (!move || Motion.Intensity <= 0.01) { Rest(); SetValue(LevelProperty, level); }
        else Springs.To(this, LevelProperty, level, 0.5, 0.6);
        InvalidateVisual();
    }

    internal void Rest() => Springs.Stop(this, LevelProperty);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 12 || h < 12 || _state is not { } s || GetValue(InkProperty) is not Brush ink || GetValue(GhostProperty) is not Brush ghost) return;
        var level = (double)GetValue(LevelProperty);
        var line = new Pen(ink, Math.Clamp(h / 42, 1.6, 2.4)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        line.Freeze();
        var dots = new Pen(ghost, 1.2) { DashStyle = new DashStyle([0.1, 3.2], 0), DashCap = PenLineCap.Round };
        dots.Freeze();
        switch (s.Kind.Measure)
        {
            case Trackers.Time: Hill(dc, w, h, level, s, ink, line, dots); break;
            case Trackers.Tick: Stamp(dc, w, h, level, s, ink, ghost, line, dots); break;
            case Trackers.Steps: Stairs(dc, w, h, level, ink, line, dots); break;
            case Trackers.Number: Curve(dc, w, h, s, ink, line, dots); break;
            case Trackers.Money: InAndOut(dc, w, h, s, ink, ghost, dots); break;
            default: Pile(dc, w, h, level, s, ink, line, dots); break;
        }
    }

    private static void Faint(DrawingContext dc, double opacity, Action draw) { dc.PushOpacity(opacity); draw(); dc.Pop(); }

    private static StreamGeometry Shape(bool filled, Action<StreamGeometryContext> draw)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) draw(c);
        g.Freeze();
        return g;
    }

    private static StreamGeometry Hill(double w, double floor, double tall) => Shape(true, c =>
    {
        c.BeginFigure(new Point(0, floor), true, false);
        c.BezierTo(new Point(w * 0.24, floor), new Point(w * 0.26, floor - tall), new Point(w * 0.5, floor - tall), true, true);
        c.BezierTo(new Point(w * 0.74, floor - tall), new Point(w * 0.76, floor), new Point(w, floor), true, true);
    });

    private static void Hill(DrawingContext dc, double w, double h, double level, TrackerState s, Brush ink, Pen line, Pen dots)
    {
        // No wider than a hill is.
        var wide = Math.Min(w, h * 1.9);
        dc.PushTransform(new TranslateTransform((w - wide) / 2, 0));
        double floor = h - 1, goal = (h - 3) / Top;
        level = Math.Clamp(level, 0, Top);
        if (level > 0)
        {
            var hill = Hill(wide, floor, goal * level);
            Faint(dc, 0.26, () => dc.DrawGeometry(ink, null, hill));
            dc.DrawGeometry(null, line, hill);
        }
        Faint(dc, 0.8, () =>
        {
            dc.DrawGeometry(null, dots, Hill(wide, floor, goal));
            if (s.Least > 0) dc.DrawGeometry(null, dots, Hill(wide, floor, goal * s.Least));
        });
        dc.Pop();
    }

    /// <summary>A pile that is never quite straight. The newest slab drops onto it.</summary>
    private static void Pile(DrawingContext dc, double w, double h, double level, TrackerState s, Brush ink, Pen line, Pen dots)
    {
        var goal = Trackers.Goal(s.Kind, false);
        var slabs = Slabs(goal);
        double pitch = Math.Min((h - 6) / slabs, h / 6), wide = Math.Min(w * 0.8, h * 0.95), tall = pitch * 0.72, least = s.Least * slabs;
        double On(int n) => h - 2 - pitch * (n + 1) + (pitch - tall);
        double Off(int n) => (n * 5 % 7 - 3) * wide / 60;
        for (var n = 0; n < slabs; n++)
        {
            var here = Math.Clamp(level * slabs - n, 0, 1);
            var r = new Rect((w - wide) / 2 + Off(n), On(n), wide, tall);
            if (goal > 0 && here < 1) Faint(dc, 0.7 * (1 - here), () => dc.DrawRoundedRectangle(null, dots, r, tall / 2, tall / 2));
            if (here <= 0) continue;
            r.Offset(0, -(1 - here) * pitch * 1.6);
            Faint(dc, here, () =>
            {
                Faint(dc, 0.3, () => dc.DrawRoundedRectangle(ink, null, r, tall / 2, tall / 2));
                dc.DrawRoundedRectangle(null, line, r, tall / 2, tall / 2);
            });
        }
        // The least that is still fine.
        if (least > 0) dc.DrawLine(dots, new Point((w - wide) / 2 - 10, h - 2 - pitch * least), new Point((w + wide) / 2 + 10, h - 2 - pitch * least));
    }

    private static void Stamp(DrawingContext dc, double w, double h, double level, TrackerState s, Brush ink, Brush ghost, Pen line, Pen dots)
    {
        double dot = Math.Clamp(h / 40, 1.6, 2.6), foot = dot * 5, r = Math.Max(4, Math.Min(w, h - foot) / 2 - 3);
        var at = new Point(w / 2, r + 3);
        if (level < 1) Faint(dc, 0.8 * (1 - Math.Clamp(level, 0, 1)), () => dc.DrawEllipse(null, dots, at, r, r));
        if (level > 0)
        {
            var size = r * Math.Max(0, level);
            Faint(dc, 0.26, () => dc.DrawEllipse(ink, null, at, size, size));
            dc.DrawEllipse(null, line, at, size, size);
            var check = new Pen(ink, Math.Max(2, r / 7)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, check, Shape(false, c =>
            {
                c.BeginFigure(new Point(at.X - size * 0.4, at.Y + size * 0.03), false, false);
                c.LineTo(new Point(at.X - size * 0.1, at.Y + size * 0.33), true, true);
                c.LineTo(new Point(at.X + size * 0.43, at.Y - size * 0.3), true, true);
            }));
        }
        double gap = Math.Min(dot * 5.2, w / 8), x = w / 2 - gap * 3, y = h - dot - 1.5;
        for (var n = 0; n < s.Week.Length; n++, x += gap)
        {
            if (s.Week[n]) dc.DrawEllipse(ink, null, new Point(x, y), dot, dot);
            else Faint(dc, n > s.DayOfWeek ? 0.35 : 0.75, () => dc.DrawEllipse(ghost, null, new Point(x, y), dot * 0.55, dot * 0.55));
            if (n == s.DayOfWeek) Faint(dc, 0.8, () => dc.DrawEllipse(null, new Pen(ghost, 1), new Point(x, y), dot + 2.2, dot + 2.2));
        }
    }

    private const int Treads = 6;

    /// <summary>Where the stairs are after so much of them (0 to 1), from the bottom left: a tread is flat, between two it goes straight up.</summary>
    internal static Point Tread(double way, double wide, double tall)
    {
        way = Math.Clamp(way, 0, 1);
        return new Point(way * wide, tall * Math.Min(Treads, Math.Floor(way * Treads + 1e-9) + 1) / Treads);
    }

    private static void Stairs(DrawingContext dc, double w, double h, double level, Brush ink, Pen line, Pen dots)
    {
        double flag = h * 0.2, wide = Math.Min(w - 12, h * 1.5), tall = h - flag - 4, x0 = (w - wide) / 2, y0 = h - 2;
        level = Math.Clamp(level, 0, 1);
        StreamGeometry Flight(double from, double to, bool closed) => Shape(closed, c =>
        {
            var p = Tread(from, wide, tall);
            c.BeginFigure(new Point(x0 + p.X, closed || from <= 0 ? y0 : y0 - p.Y), closed, closed);
            c.LineTo(new Point(x0 + p.X, y0 - p.Y), true, true);
            for (var n = (int)Math.Floor(from * Treads + 1e-9) + 1; n < to * Treads - 1e-9; n++)
            {
                c.LineTo(new Point(x0 + wide * n / Treads, y0 - tall * n / Treads), true, true);
                c.LineTo(new Point(x0 + wide * n / Treads, y0 - tall * (n + 1) / Treads), true, true);
            }
            c.LineTo(new Point(x0 + to * wide, y0 - Tread(to - 1e-6, wide, tall).Y), true, true);
            if (closed) c.LineTo(new Point(x0 + to * wide, y0), false, false);
        });
        if (level < 1) Faint(dc, 0.8, () => dc.DrawGeometry(null, dots, Flight(level, 1, false)));
        if (level > 0)
        {
            var done = Flight(0, level, true);
            Faint(dc, 0.26, () => dc.DrawGeometry(ink, null, done));
            dc.DrawGeometry(null, line, Flight(0, level, false));
        }
        var top = new Point(x0 + wide - wide / Treads / 2, y0 - tall);
        void Flag() => dc.DrawGeometry(ink, line, Shape(true, c =>
        {
            c.BeginFigure(top, true, false);
            c.LineTo(new Point(top.X, top.Y - flag), true, true);
            c.LineTo(new Point(top.X + flag * 0.62, top.Y - flag * 0.72), true, true);
            c.LineTo(new Point(top.X, top.Y - flag * 0.44), true, true);
        }));
        if (level >= 1) Flag(); else Faint(dc, 0.45, Flag);
        if (level is > 0 and < 1) dc.DrawEllipse(ink, null, new Point(x0 + level * wide, y0 - Tread(level - 1e-6, wide, tall).Y - 5), 3.4, 3.4);
    }

    /// <summary>The places of the values in a picture, and of what they aim at.</summary>
    internal static (Point[] Points, double? Aim) Plot(IReadOnlyList<double> values, double aim, double w, double h)
    {
        if (values.Count == 0) return ([], null);
        double low = values.Min(), high = values.Max();
        if (aim != 0) (low, high) = (Math.Min(low, aim), Math.Max(high, aim));
        var range = high - low;
        double Y(double v) => range <= 0 ? h / 2 : h - 8 - (v - low) / range * (h - 16);
        var points = values.Select((v, n) => new Point(values.Count == 1 ? w / 2 : 6 + (w - 12) * n / (values.Count - 1), Y(v))).ToArray();
        return (points, aim == 0 ? null : Y(aim));
    }

    private static void Curve(DrawingContext dc, double w, double h, TrackerState s, Brush ink, Pen line, Pen dots)
    {
        var wide = Math.Min(w, h * 2);
        dc.PushTransform(new TranslateTransform((w - wide) / 2, 0));
        var (points, aim) = Plot(s.Values, s.Kind.Goal, wide, h);
        if (points.Length == 0)
        {
            Faint(dc, 0.8, () => dc.DrawGeometry(null, dots, Shape(false, c =>
            {
                c.BeginFigure(new Point(6, h * 0.7), false, false);
                c.BezierTo(new Point(wide * 0.35, h * 0.1), new Point(wide * 0.6, h * 1.1), new Point(wide - 6, h * 0.3), true, true);
            })));
            dc.Pop();
            return;
        }
        if (aim is { } y) Faint(dc, 0.8, () => dc.DrawLine(dots, new Point(0, y), new Point(wide, y)));
        if (points.Length > 1)
        {
            void Along(StreamGeometryContext c)
            {
                for (var n = 1; n < points.Length; n++)
                {
                    var mid = (points[n - 1].X + points[n].X) / 2;
                    c.BezierTo(new Point(mid, points[n - 1].Y), new Point(mid, points[n].Y), points[n], true, true);
                }
            }
            Faint(dc, 0.18, () => dc.DrawGeometry(ink, null, Shape(true, c =>
            {
                c.BeginFigure(new Point(points[0].X, h - 1), true, true);
                c.LineTo(points[0], false, false);
                Along(c);
                c.LineTo(new Point(points[^1].X, h - 1), false, false);
            })));
            dc.DrawGeometry(null, line, Shape(false, c => { c.BeginFigure(points[0], false, false); Along(c); }));
        }
        Faint(dc, 0.3, () => dc.DrawEllipse(ink, null, points[^1], 7.5, 7.5));
        dc.DrawEllipse(ink, null, points[^1], 3.8, 3.8);
        dc.Pop();
    }

    private static void InAndOut(DrawingContext dc, double w, double h, TrackerState s, Brush ink, Brush ghost, Pen dots)
    {
        double wide = Math.Min(w - 4, h * 1.7), x0 = (w - wide) / 2 + 16, room = wide - 16, tall = Math.Min(h * 0.24, 22), most = Math.Max(s.In, s.Out);
        void Bar(double y, double amount, Brush brush, bool plus)
        {
            var sign = new Pen(brush, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            double x = x0 - 11, m = y + tall / 2;
            dc.DrawLine(sign, new Point(x - 4, m), new Point(x + 4, m));
            if (plus) dc.DrawLine(sign, new Point(x, m - 4), new Point(x, m + 4));
            Faint(dc, 0.6, () => dc.DrawRoundedRectangle(null, dots, new Rect(x0, y, room, tall), tall / 2, tall / 2));
            if (most > 0 && amount > 0) Faint(dc, plus ? 0.85 : 0.6, () => dc.DrawRoundedRectangle(brush, null, new Rect(x0, y, Math.Max(tall, room * amount / most), tall), tall / 2, tall / 2));
        }
        Bar(h / 2 - tall - 5, s.In, ink, true);
        Bar(h / 2 + 5, s.Out, ghost, false);
    }
}

internal enum TileSize { Widget, Large, Low }

/// <summary>
/// One tracker to look at and to press: the picture, the number, its name. What a press does goes with what is measured
/// (start and stop, one more, done), and where it needs a number it asks for one.
/// </summary>
internal sealed class TrackerTile : Button
{
    private readonly TileSize _size;
    private readonly TrackerFace? _face;
    private readonly GlassFace? _glass;
    private readonly TextBlock _icon, _big, _name, _under;
    private readonly Button _less;
    private readonly string _key;
    private TrackerState? _shown;
    private DateTime _day = DateTime.Today;

    internal DayKind Kind { get; }

    /// <summary>It needs a number: a value, or money.</summary>
    internal Action<DayKind>? Ask { get; init; }
    /// <summary>Fills the menu; without it there is none.</summary>
    internal Action<ContextMenu, DayKind>? MenuFor { init { ContextMenu = new ContextMenu(); ContextMenuOpening += (_, _) => { ContextMenu.Items.Clear(); value?.Invoke(ContextMenu, Kind); }; } }

    internal TrackerTile(DayKind kind, TileSize size)
    {
        Kind = kind;
        _size = size;
        _key = DayLine.ColourKey(kind.Id);
        SetResourceReference(StyleProperty, "Button.Ghost");
        MinWidth = 0;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        var (big, name, under) = size switch { TileSize.Large => (19.0, 11.5, 12.0), TileSize.Low => (16, 11, 0), _ => (14, 9.5, 0) };
        FrameworkElement picture = kind.Id == Trackers.Water ? _glass = new GlassFace() : _face = new TrackerFace(_key);
        _icon = Ui.Icon(Glyph.Play, size == TileSize.Widget ? 9 : 10.5, _key);
        _icon.VerticalAlignment = VerticalAlignment.Center;
        _icon.Margin = new Thickness(0, 0, 6, 0);
        _big = WidgetLook.Data("", big, "T.Text");
        _big.TextTrimming = TextTrimming.CharacterEllipsis;
        _name = WidgetLook.Caps("", name);
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _under = Ui.Text("", "Text.Caption", Math.Max(1, under), null, "T.Text2");
        _under.TextWrapping = TextWrapping.NoWrap;
        _under.TextTrimming = TextTrimming.CharacterEllipsis;
        _less = Ui.IconButton("\uE738", Lang.F($"Take one back from {Hub.Day.Name(kind.Id)}"), () => { Hub.Day.Note(Kind, -1, _day); Focus(); }, 24);
        _less.FontSize = 10;
        _less.Margin = new Thickness(-30, -6, 6, -6);   // hangs out to the left, so the number stays in the middle
        _less.Visibility = Visibility.Collapsed;
        var value = Ui.Grid("auto,auto,*");
        value.Children.Add(_less);
        value.Children.Add(_icon.At(0, 1));
        // In a small widget a tile is narrower than most amounts: they get smaller rather than cut.
        value.Children.Add((size == TileSize.Widget ? new Viewbox { Child = _big, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left } : (FrameworkElement)_big).At(0, 2));

        if (size == TileSize.Low)
        {
            // Two rows of them: the picture beside the words.
            Padding = new Thickness(8, 6, 8, 6);
            picture.Width = 64;
            picture.Margin = new Thickness(0, 0, 14, 0);
            if (_glass is not null) { _glass.Width = 42; _glass.Height = 52; _glass.Margin = new Thickness(11, 0, 25, 0); }
            var g = Ui.Grid("auto,*");
            g.Children.Add(picture);
            g.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { value, _name.With(n => n.Margin = new Thickness(0, 4, 0, 0)) } }.At(0, 1));
            Content = g;
        }
        else
        {
            Padding = new Thickness(6, 4, 6, 6);
            if (_glass is not null)
            {
                _glass.HorizontalAlignment = HorizontalAlignment.Center;
                _glass.SizeChanged += (_, e) => _glass.Width = Math.Max(20, e.NewSize.Height * 0.8);
                _glass.Width = 60;
            }
            var g = new Grid();
            foreach (var row in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = row });
            g.Children.Add(picture);
            value.HorizontalAlignment = HorizontalAlignment.Center;
            value.Margin = new Thickness(0, 6, 0, 1);
            _name.HorizontalAlignment = _under.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(value.At(1, 0));
            g.Children.Add(_name.At(2, 0));
            _under.Margin = new Thickness(0, 2, 0, 0);
            if (under > 0) g.Children.Add(_under.At(3, 0));
            Content = g;
        }
        // The minus is a button inside this one, and its click comes by here too.
        Click += (_, e) => { if (ReferenceEquals(e.OriginalSource, this) && !Hub.Day.Press(Kind, _day)) Ask?.Invoke(Kind); };
        KeyDown += (_, e) => { if (Counts && e.Key is Key.Subtract or Key.OemMinus or Key.Back) { if (Counts) Hub.Day.Note(Kind, -1, _day); e.Handled = true; } };
    }

    /// <summary>Too narrow for its name and its sign; the picture, the amount and the tooltip say it.</summary>
    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (_size != TileSize.Widget || info.NewSize.Width < 76 == _narrow) return;
        _narrow = !_narrow;
        _name.Visibility = _narrow ? Visibility.Collapsed : Visibility.Visible;
        if (_shown is not null) Show(_day);
    }

    private bool _narrow;
    private bool Counts => Kind.Measure is Trackers.Count or Trackers.Steps;

    internal void Show(DateTime day)
    {
        var today = day.Date == DateTime.Today;
        var move = _shown is not null && _day == day.Date && IsVisible;
        _day = day.Date;
        var s = Hub.Day.State(Kind, _day);
        // Time and water belong to the moment; the rest can be put right later.
        IsEnabled = today || _day < DateTime.Today && Kind.Measure != Trackers.Time && Kind.Id != Trackers.Water;
        if (_glass is not null) _glass.Fill(s.Level, move && _shown!.Big != s.Big); else _face!.Show(s, move);
        _shown = s;
        _big.Text = s.Big;
        WidgetLook.SetCaps(_name, s.Name);
        _name.SetResourceReference(TextBlock.ForegroundProperty, s.Running ? _key : "T.Text2");
        _under.Text = s.Under;
        _under.Visibility = s.Under.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        var (icon, act) = Act(s);
        _icon.Text = icon;
        _icon.Visibility = icon.Length > 0 && !_narrow && (IsEnabled || s.Done) ? Visibility.Visible : Visibility.Collapsed;
        _less.Visibility = Counts && _size == TileSize.Large && IsEnabled && Hub.Day.CanTake(Kind, _day) ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(this, IsEnabled ? $"{s.Say}. {act}" : s.Say);
        ToolTip = IsEnabled ? $"{s.Say}\n{Lang.Capital(act)}" : s.Say;
    }

    /// <summary>The sign beside the number, and what a press does, in words.</summary>
    internal static (string Icon, string Words) Act(TrackerState s) => s.Kind.Measure switch
    {
        Trackers.Time => s.Running ? ("\uE71A", Lang.T("running. Press to stop")) : (s.Done ? Glyph.Check : Glyph.Play, Lang.T("press to start")),
        Trackers.Tick => (s.Done ? Glyph.Check : "", s.Week is { Length: > 0 } week && s.DayOfWeek is >= 0 and < 7 && week[s.DayOfWeek] ? Lang.T("press to take it back") : Lang.T("press when it is done")),
        Trackers.Count or Trackers.Steps when Trackers.Single(s.Kind) => (s.Done ? Glyph.Check : Glyph.Add, Lang.T("press for one more")),
        Trackers.Money => (Glyph.Add, Lang.T("press to write down money")),
        _ => (Glyph.Add, Lang.T("press to write one down"))
    };

    internal void Rest() { _face?.Rest(); _glass?.Rest(); }
}
