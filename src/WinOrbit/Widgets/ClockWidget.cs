using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>
/// The desktop clock in eighteen styles. Each style builds its own little layout inside a Viewbox (so it scales with
/// the widget) and an update function; the clock then sleeps until the next minute (or second, when seconds are shown).
/// Only fonts that ship with Windows and WinOrbit's own Orbit letters are used, so nothing is downloaded and nothing
/// needs a licence. The skin styles (Orbit, Hairline, Poster…) live in ClockSkins.cs.
/// </summary>
internal sealed partial class ClockWidget : WidgetView
{
    /// <summary>The styles in the order the menu and the gallery show them: (variant, name, the size it looks best at).</summary>
    public static readonly (string Id, string Name, string Size)[] Styles =
    {
        ("", "Minimal", "m"), ("water", "Water", "m"), ("orbit", "Orbit", "w"), ("hairline", "Hairline", "l"), ("poster", "Poster", "l"),
        ("label", "Label", "m"), ("week", "Week", "w"), ("heavy", "Heavy", "m"), ("story", "Story", "w"),
        ("stacked", "Stacked", "m"), ("date", Lang.T("Ambient date"), "m"), ("greeting", "Greeting", "w"), ("spaced", "Spaced", "w"),
        ("outline", "Outline", "m"), ("bigdate", Lang.T("Big date"), "m"), ("script", "Script", "m"), ("mono", "Mono", "m"), ("dots", Lang.T("Dot matrix"), "m"),
    };

    private static readonly FontFamily ScriptFont = new("Segoe Script, Ink Free, Segoe Print, Segoe UI");
    private static readonly FontFamily CondensedFont = new("Bahnschrift Condensed, Bahnschrift, Segoe UI");
    private static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas, Courier New");

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private Action<DateTime> _update = _ => { };
    private bool Seconds => Instance.Opt("seconds") == "1";
    private bool TicksEverySecond => Seconds && Instance.Variant is "" or "minimal" or "mono";

    public ClockWidget(WidgetInstance i) : base(i)
    {
        var box = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both };
        box.Child = Instance.Variant switch
        {
            "stacked" => BuildStacked(),
            "date" => BuildAmbientDate(box),
            "greeting" => BuildGreeting(box),
            "spaced" => BuildSpaced(),
            "outline" => BuildOutline(),
            "bigdate" => BuildBigDate(box),
            "script" => BuildScript(),
            "mono" => BuildMono(box),
            "dots" => BuildDots(),
            "orbit" => BuildOrbit(),
            "water" => BuildWater(),
            "hairline" => BuildHairline(),
            "poster" => BuildPoster(),
            "label" => BuildLabel(),
            "week" => BuildWeek(),
            "heavy" => BuildHeavy(),
            "story" => BuildStory(),
            _ => BuildMinimal()
        };
        Children.Add(box);
        _timer.Tick += (_, _) => Tick();
    }

    // ----------------------------------------------------------------- shared helpers
    private static TextBlock T(double size, FontWeight weight, string brush = "T.Text", FontFamily? family = null)
    {
        var t = new TextBlock { FontSize = size, FontWeight = weight };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        if (family is not null) t.FontFamily = family;
        return t;
    }

    /// <summary>Tight lines for big numerals: the line box is the size of the digits, not the font's tall default.</summary>
    private static TextBlock Tight(TextBlock t, double lineHeight)
    {
        t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        t.LineHeight = lineHeight;
        return t;
    }

    private static Shapes.Rectangle Rule(double width, double height, Thickness margin)
    {
        var r = new Shapes.Rectangle { Width = width, Height = height, Margin = margin, SnapsToDevicePixels = true };
        r.SetResourceReference(Shapes.Shape.FillProperty, "T.Text3");
        return r;
    }

    private static CultureInfo Ci => CultureInfo.CurrentCulture;
    private static bool H24 => Hub.Settings.General.Use24Hour;

    /// <summary>
    /// Letter-spacing for WPF, which has none: a gap between every letter ("F R I D A Y"). Hair spaces give a light
    /// tracking, thin spaces a wide one, ordinary spaces the very wide look. Surrogate pairs and accents stay whole.
    /// </summary>
    internal static string Track(string text, string gap)
    {
        if (text.Length < 2 || gap.Length == 0) return text;
        var parts = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext()) parts.Add(e.GetTextElement());
        return string.Join(gap, parts);
    }

    internal const string Hair = " ", Thin = " ";

    /// <summary>"Good morning" from 5:00, "Good afternoon" from 12:00, "Good evening" from 18:00, "Good night" after midnight.</summary>
    internal static string Greeting(DateTime now) => now.Hour switch { < 5 => Lang.T("Good night"), < 12 => Lang.T("Good morning"), < 18 => Lang.T("Good afternoon"), _ => Lang.T("Good evening") };

    /// <summary>How much of today has gone, 0–100.</summary>
    internal static int DayPercent(DateTime now) => (int)Math.Clamp(Math.Floor(now.TimeOfDay.TotalMinutes / 14.4), 0, 100);

    /// <summary>12- or 24-hour hours as two digits, the way stacked clocks show them ("09", "21").</summary>
    internal static string Hours(DateTime now, bool h24) => now.ToString(h24 ? "HH" : "hh", CultureInfo.InvariantCulture);

    // ----------------------------------------------------------------- the styles
    private FrameworkElement BuildMinimal()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var time = T(58, FontWeights.SemiBold);
        var tail = T(22, FontWeights.SemiBold, "T.Accent");
        tail.VerticalAlignment = VerticalAlignment.Bottom; tail.Margin = new Thickness(6, 0, 0, 11);
        var date = T(14, FontWeights.Normal, "T.Text2");
        date.HorizontalAlignment = HorizontalAlignment.Center; date.Margin = new Thickness(0, -4, 0, 0);
        line.Children.Add(time); line.Children.Add(tail);
        sp.Children.Add(line); sp.Children.Add(date);
        _update = now =>
        {
            time.Text = Fmt.Time(now, H24);
            tail.Text = Seconds ? now.ToString("ss", Ci) : H24 ? "" : now.ToString("tt", Ci);
            tail.Visibility = tail.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            date.Text = Fmt.On(now, "dddd, d MMMM");
        };
        return sp;
    }

    private FrameworkElement BuildStacked()
    {
        var g = Ui.Grid("auto,auto", "auto,auto");
        var hh = Tight(T(62, FontWeights.Bold), 58);
        var mm = Tight(T(62, FontWeights.Light, "T.Accent"), 58);
        var side = T(13, FontWeights.Normal, "T.Text2");
        side.Margin = new Thickness(16, 6, 0, 0); side.VerticalAlignment = VerticalAlignment.Center; side.LineHeight = 20;
        g.Children.Add(hh); g.Children.Add(mm.At(1, 0)); g.Children.Add(side.At(0, 1, 2));
        _update = now =>
        {
            hh.Text = Hours(now, H24); mm.Text = now.ToString("mm", Ci);
            side.Text = now.ToString("dddd", Ci) + "\n" + Fmt.On(now, "d MMMM");
        };
        return g;
    }

    private FrameworkElement BuildAmbientDate(Viewbox box)
    {
        var sp = new StackPanel();
        var day = T(13, FontWeights.SemiBold, "T.AccentText");
        var num = T(64, FontWeights.SemiBold);
        num.Margin = new Thickness(-3, -10, 0, -8);
        var rest = T(15, FontWeights.Normal, "T.Text2");
        sp.Children.Add(day); sp.Children.Add(num); sp.Children.Add(rest);
        box.HorizontalAlignment = HorizontalAlignment.Left;
        _update = now =>
        {
            day.Text = now.ToString("dddd", Ci).ToUpper(Ci); num.Text = now.Day.ToString(Ci);
            rest.Text = now.ToString("MMMM yyyy", Ci) + "  ·  " + Fmt.Time(now, H24);
        };
        return sp;
    }

    /// <summary>A spaced-caps greeting, the weekday in a light display weight, then the date and time between thin rules.</summary>
    private FrameworkElement BuildGreeting(Viewbox box)
    {
        var sp = new StackPanel();
        var hello = T(12, FontWeights.SemiBold, "T.Text2");
        var day = T(46, FontWeights.Light);
        day.Margin = new Thickness(-2, 0, 0, 0);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var date = T(15, FontWeights.Normal, "T.Text2");
        var time = T(15, FontWeights.SemiBold);
        line.Children.Add(date);
        line.Children.Add(Rule(1, 14, new Thickness(12, 2, 12, 0)));
        line.Children.Add(time);
        sp.Children.Add(hello);
        sp.Children.Add(day);
        sp.Children.Add(Rule(double.NaN, 1, new Thickness(0, 6, 0, 9)).With(r => r.HorizontalAlignment = HorizontalAlignment.Stretch));
        sp.Children.Add(line);
        box.HorizontalAlignment = HorizontalAlignment.Left;
        _update = now =>
        {
            hello.Text = Track(Greeting(now).ToUpper(Ci), Thin);
            day.Text = now.ToString("dddd", Ci);
            date.Text = Fmt.On(now, "d MMMM");
            time.Text = Fmt.Time(now, H24);
        };
        return sp;
    }

    /// <summary>The weekday in very wide caps, the date under it, then the time between dashes. Centred.</summary>
    private FrameworkElement BuildSpaced()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var day = T(34, FontWeights.Light);
        var date = T(12.5, FontWeights.Normal, "T.Text2");
        var time = T(16, FontWeights.SemiBold);
        foreach (var t in new[] { day, date, time }) { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextAlignment = TextAlignment.Center; }
        date.Margin = new Thickness(0, 2, 0, 6);
        sp.Children.Add(day); sp.Children.Add(date); sp.Children.Add(time);
        _update = now =>
        {
            day.Text = Track(now.ToString("dddd", Ci).ToUpper(Ci), " ");
            date.Text = Track(Fmt.On(now, "d MMMM yyyy").ToUpper(Ci), Hair);
            time.Text = "—   " + Fmt.Time(now, H24) + "   —";
        };
        return sp;
    }

    /// <summary>Hours solid over minutes drawn as an outline, with the weekday and date beside them.</summary>
    private FrameworkElement BuildOutline()
    {
        var g = Ui.Grid("auto,auto", "auto,auto");
        var hh = new Shapes.Path { Margin = new Thickness(0, 0, 0, 8) };
        hh.SetResourceReference(Shapes.Shape.FillProperty, "T.Text");
        var mm = new Shapes.Path { StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
        mm.SetResourceReference(Shapes.Shape.StrokeProperty, "T.Text");
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };
        var day = T(15, FontWeights.SemiBold);
        var date = T(13, FontWeights.Normal, "T.Text2");
        var ampm = T(12, FontWeights.SemiBold, "T.AccentText");
        ampm.Margin = new Thickness(0, 6, 0, 0);
        side.Children.Add(day); side.Children.Add(date); side.Children.Add(ampm);
        g.Children.Add(hh); g.Children.Add(mm.At(1, 0)); g.Children.Add(side.At(0, 1, 2));
        _update = now =>
        {
            var family = TryFindResource("F.Family") as FontFamily ?? new FontFamily("Segoe UI");
            hh.Data = Numerals(Hours(now, H24), family, FontWeights.Bold, 70);
            mm.Data = Numerals(now.ToString("mm", Ci), family, FontWeights.Bold, 70);
            day.Text = Track(now.ToString("ddd", Ci).ToUpper(Ci), Thin);
            date.Text = Fmt.On(now, "d MMM");
            ampm.Text = H24 ? "" : now.ToString("tt", Ci);
            ampm.Visibility = ampm.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        };
        return g;
    }

    /// <summary>Digits as a shape (for outlines), moved so the shape starts at its own top-left corner.</summary>
    private static Geometry Numerals(string text, FontFamily family, FontWeight weight, double size)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.Black, 1.0);
        var geo = ft.BuildGeometry(new Point(0, 0));
        var b = geo.Bounds;
        if (b.IsEmpty) return Geometry.Empty;
        geo.Transform = new TranslateTransform(-b.X, -b.Y);
        geo.Freeze();
        return geo;
    }

    /// <summary>A huge day number in the accent colour, with the month and weekday laid over its lower half.</summary>
    private FrameworkElement BuildBigDate(Viewbox box)
    {
        var g = new Grid();
        var num = Tight(T(150, FontWeights.Bold, "T.Accent"), 118);
        num.Opacity = 0.92;
        var over = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(34, 0, 0, -6) };
        var month = T(34, FontWeights.SemiBold);
        var rest = T(15, FontWeights.Normal, "T.Text2");
        over.Children.Add(month); over.Children.Add(rest);
        g.Children.Add(num); g.Children.Add(over);
        box.HorizontalAlignment = HorizontalAlignment.Left;
        _update = now =>
        {
            num.Text = now.Day.ToString("00", Ci);
            month.Text = Track(now.ToString("MMMM", Ci).ToUpper(Ci), Hair);
            rest.Text = now.ToString("dddd", Ci) + "  ·  " + Fmt.Time(now, H24);
        };
        return g;
    }

    /// <summary>A handwritten weekday in the accent colour over a tall, condensed time, and the date in spaced caps.</summary>
    private FrameworkElement BuildScript()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var day = T(30, FontWeights.Normal, "T.Accent", ScriptFont);
        day.HorizontalAlignment = HorizontalAlignment.Center;
        day.Margin = new Thickness(0, 0, 0, -14);   // tucks into the top of the digits without hiding them
        day.RenderTransform = new RotateTransform(-5);
        day.RenderTransformOrigin = new Point(0.5, 0.5);
        Panel.SetZIndex(day, 1);
        var time = Tight(T(86, FontWeights.Bold, "T.Text", CondensedFont), 84);
        time.HorizontalAlignment = HorizontalAlignment.Center;
        var date = T(11.5, FontWeights.SemiBold, "T.Text2");
        date.HorizontalAlignment = HorizontalAlignment.Center;
        date.Margin = new Thickness(0, 4, 0, 0);
        sp.Children.Add(day); sp.Children.Add(time); sp.Children.Add(date);
        _update = now =>
        {
            day.Text = now.ToString("dddd", Ci);
            time.Text = Fmt.Time(now, H24);
            date.Text = Track(Fmt.On(now, "d MMMM yyyy").ToUpper(Ci), Thin);
        };
        return sp;
    }

    /// <summary>A terminal-style clock in a monospaced font, and a bar showing how much of the day has gone.</summary>
    private FrameworkElement BuildMono(Viewbox box)
    {
        var sp = new StackPanel();
        var time = T(54, FontWeights.Light, "T.Text", MonoFont);
        time.Margin = new Thickness(-2, 0, 0, 0);
        var date = T(13, FontWeights.Normal, "T.Text2", MonoFont);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var cells = new List<Shapes.Rectangle>();
        for (var k = 0; k < 10; k++)
        {
            var cell = new Shapes.Rectangle { Width = 14, Height = 6, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center };
            cells.Add(cell);
            bar.Children.Add(cell);
        }
        var pct = T(11.5, FontWeights.Normal, "T.Text2", MonoFont);
        pct.Margin = new Thickness(7, 0, 0, 0); pct.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(pct);
        sp.Children.Add(time); sp.Children.Add(date); sp.Children.Add(bar);
        box.HorizontalAlignment = HorizontalAlignment.Left;
        _update = now =>
        {
            time.Text = now.ToString(H24 ? "HH:mm" : "hh:mm", Ci) + (Seconds ? now.ToString(":ss", Ci) : "");
            date.Text = now.ToString("ddd dd.MM.yyyy", Ci).ToLower(Ci) + (H24 ? "" : "  " + now.ToString("tt", Ci).ToLower(Ci));
            var p = DayPercent(now);
            for (var k = 0; k < cells.Count; k++) cells[k].SetResourceReference(Shapes.Shape.FillProperty, k < p / 10 ? "T.Accent" : "T.Track");
            pct.Text = Lang.F($"{p}% of today");
        };
        return sp;
    }

    /// <summary>
    /// The time on a dot-matrix display: every dot of the grid is drawn, the lit ones bright and the rest faint, like
    /// an LED panel. Two shapes in all (lit and unlit dots), rebuilt once a minute.
    /// </summary>
    private FrameworkElement BuildDots()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var panel = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        var off = new Shapes.Path();
        off.SetResourceReference(Shapes.Shape.FillProperty, "T.Track");
        var on = new Shapes.Path();
        on.SetResourceReference(Shapes.Shape.FillProperty, "T.Text");
        panel.Children.Add(off); panel.Children.Add(on);
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        var date = T(13, FontWeights.SemiBold, "T.Text2", MonoFont);
        var ampm = T(13, FontWeights.SemiBold, "T.AccentText", MonoFont);
        ampm.Margin = new Thickness(12, 0, 0, 0);
        line.Children.Add(date); line.Children.Add(ampm);
        sp.Children.Add(panel); sp.Children.Add(line);
        _update = now =>
        {
            var (lit, unlit) = DotShapes(Hours(now, H24) + ":" + now.ToString("mm", CultureInfo.InvariantCulture), 7, 3);
            on.Data = lit; off.Data = unlit;
            date.Text = Track(Fmt.On(now, "ddd d MMM").ToUpper(Ci), " ");
            ampm.Text = H24 ? "" : now.ToString("tt", Ci).ToUpper(Ci);
            ampm.Visibility = ampm.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        };
        return sp;
    }

    /// <summary>5 × 7 dot-matrix figures, top row first ("1" = a lit dot). The colon is one dot wide.</summary>
    private static readonly Dictionary<char, string[]> DotFont = new()
    {
        ['0'] = new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" },
        ['1'] = new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" },
        ['2'] = new[] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" },
        ['3'] = new[] { "11111", "00010", "00100", "00010", "00001", "10001", "01110" },
        ['4'] = new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" },
        ['5'] = new[] { "11111", "10000", "11110", "00001", "00001", "10001", "01110" },
        ['6'] = new[] { "00110", "01000", "10000", "11110", "10001", "10001", "01110" },
        ['7'] = new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" },
        ['8'] = new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" },
        ['9'] = new[] { "01110", "10001", "10001", "01111", "00001", "00010", "01100" },
        [':'] = new[] { "0", "0", "1", "0", "1", "0", "0" },
    };

    internal static string[]? DotGlyph(char c) => DotFont.TryGetValue(c, out var g) ? g : null;

    /// <summary>Every dot position of <paramref name="text"/> on the grid, lit or not, with one blank column between figures. Unknown characters leave a gap.</summary>
    internal static List<(int X, int Y, bool On)> DotLayout(string text)
    {
        var dots = new List<(int, int, bool)>();
        var x = 0;
        foreach (var c in text)
        {
            if (DotGlyph(c) is not { } g) { x += 3; continue; }
            var w = g[0].Length;
            for (var row = 0; row < g.Length; row++)
                for (var col = 0; col < w; col++) dots.Add((x + col, row, g[row][col] == '1'));
            x += w + 1;
        }
        return dots;
    }

    private static (Geometry Lit, Geometry Unlit) DotShapes(string text, double dot, double gap)
    {
        var lit = new GeometryGroup();
        var unlit = new GeometryGroup();
        var r = dot / 2;
        foreach (var (x, y, on) in DotLayout(text))
            (on ? lit : unlit).Children.Add(new EllipseGeometry(new Point(x * (dot + gap) + r, y * (dot + gap) + r), r, r));
        lit.Freeze(); unlit.Freeze();
        return (lit, unlit);
    }

    private void Tick()
    {
        var now = DateTime.Now;
        _update(now);
        // Sleep until the next change: one wake-up a minute unless seconds are shown.
        _timer.Interval = TicksEverySecond ? TimeSpan.FromMilliseconds(1000 - now.Millisecond + 5) : TimeSpan.FromSeconds(60 - now.Second) + TimeSpan.FromMilliseconds(30);
    }

    /// <summary>Re-colours what a style paints from the accent itself (Story's gradient month); the rest follows the theme by resource.</summary>
    private Action _retint = () => { };
    private void OnThemeApplied() => _retint();

    protected override void OnStart() { Tick(); _timer.Start(); if (Hub.Ready) Hub.Theme.Applied += OnThemeApplied; }
    protected override void OnStop() { _timer.Stop(); _water?.Settle(); if (Hub.Ready) Hub.Theme.Applied -= OnThemeApplied; }

    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Choice("Style", "variant", Styles.Select(s => (s.Name, s.Id)).ToArray()));
        if (Instance.Variant is "" or "minimal" or "mono")
            items.Add(Item("Show seconds", () => { Instance.Options["seconds"] = Seconds ? "0" : "1"; Save(); Host?.Rebuild(); }, Seconds));
    }
}
