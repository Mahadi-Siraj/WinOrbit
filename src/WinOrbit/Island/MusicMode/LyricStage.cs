using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// The surface lyrics are drawn on. What it shows depends only on the song's position, so jumping, pausing and going
/// back all just work, and it says how long nothing will change so the window can sleep until then.
/// </summary>
internal abstract class LyricStage : FrameworkElement
{
    protected static readonly Brush White = Brushes.White.Frozen();
    private readonly VisualCollection _visuals;
    private double _wait;

    protected LyricStage()
    {
        _visuals = new VisualCollection(this);
        IsHitTestVisible = true;
        SizeChanged += (_, _) => { Relayout(); Redraw?.Invoke(); };
    }

    protected VisualCollection Visuals => _visuals;
    protected override int VisualChildrenCount => _visuals.Count + (_count is null ? 0 : 1);
    protected override Visual GetVisualChild(int index) => index < _visuals.Count ? _visuals[index] : _count!;
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    /// <summary>Everything snaps into place: Reduced Motion.</summary>
    internal bool Still { get; set; }
    /// <summary>No glow: on battery, or without a graphics card doing the drawing.</summary>
    internal bool Lite { get; set; }
    /// <summary>The colour the word being sung glows in.</summary>
    internal Color Glow { get; set; } = Colors.White;
    /// <summary>The cover's main colour as it is, for looks that paint with it.</summary>
    internal Color Accent { get; set; } = Color.FromRgb(0x8F, 0xA2, 0xFF);
    /// <summary>The cover, for looks that show it.</summary>
    internal ImageSource? Art { get; set; }
    /// <summary>Where the song card stands, for looks that need to keep clear of it.</summary>
    internal virtual Rect Card { get; set; }
    /// <summary>The top of the row of buttons, or 0 where there are none.</summary>
    internal double Floor { get; set; }
    /// <summary>Asks the window to draw the current moment again.</summary>
    internal event Action? Redraw;
    protected void Ask() => Redraw?.Invoke();

    protected double Unit => ConstellationMap.Unit(ActualWidth, ActualHeight);
    protected FontFamily Family => TryFindResource("F.Family") as FontFamily ?? new FontFamily("Segoe UI Variable Display, Segoe UI");
    protected double Dpi => VisualTreeHelper.GetDpi(this).PixelsPerDip;

    /// <summary>What a screen reader reads here: the line being sung, or all of the words when they have no times.</summary>
    internal string Spoken
    {
        get => _spoken;
        set
        {
            if (_spoken == value) return;
            var old = _spoken;
            _spoken = value;
            UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, old, value);
        }
    }
    private string _spoken = "";

    protected override AutomationPeer OnCreateAutomationPeer() => new WordsPeer(this);

    private sealed class WordsPeer(LyricStage stage) : FrameworkElementAutomationPeer(stage)
    {
        protected override string GetNameCore() => stage.Spoken;
        protected override string GetClassNameCore() => "Lyrics";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
    }

    /// <summary>The song's words.</summary>
    protected IReadOnlyList<SungLine> Lines { get; private set; } = [];
    internal void Show(IReadOnlyList<SungLine> lines) { Lines = lines; Load(); Relayout(); }
    /// <summary>New words: plan when things happen.</summary>
    protected virtual void Load() { }

    /// <summary>The words that may fall when the song is paused (<see cref="LetGo"/>), each drawn around its own middle, with its size there.</summary>
    internal virtual IEnumerable<(ContainerVisual Word, double Width, double Height)> Loose() => [];
    /// <summary>How tall capital letters are drawn, for a word of this size.</summary>
    protected static double Tall(StageWord word) => word.Size * 0.74;

    /// <summary>Forget what was laid out (another size, song or font).</summary>
    internal abstract void Relayout();
    protected abstract void Draw(double at);

    /// <summary>Draws the moment <paramref name="at"/> and returns the seconds until something moves: 0 while it does.</summary>
    internal double Update(double at)
    {
        _wait = double.PositiveInfinity;
        if (ActualWidth > 0 && ActualHeight > 0) { Draw(at); CountIn(at); }
        return _wait;
    }

    /// <summary>Something moves on its own: draw the next frame too.</summary>
    protected void Moving() => _wait = 0;

    /// <summary>Whether what is shown now reaches up to where the clock is.</summary>
    internal virtual bool Covers => false;

    // ----- the count-in -----

    private ContainerVisual? _count;
    private readonly ScaleTransform[] _dots = [new(), new(), new()];
    /// <summary>Whether this look shows the usual three dots in a long pause.</summary>
    protected virtual bool Counts => true;
    protected virtual Color CountInk => Colors.White;

    /// <summary>In a long pause between lines three dots wait, and light up one a second before the singing starts again.</summary>
    private void CountIn(double at)
    {
        var line = Counts ? LyricTiming.LineAt(Lines, at) : -1;
        if (line < 0 || LyricTiming.Pause(Lines, line) is not { } pause) { if (_count is not null) _count.Opacity = 0; return; }
        var shown = Phase(at, pause.From, 0.4) * (1 - Phase(at, pause.Next - 0.15, 0.15));
        if (shown <= 0 && _count is null) return;
        if (_count is null)
        {
            _count = new ContainerVisual();
            foreach (var _ in _dots) _count.Children.Add(new DrawingVisual());
            AddVisualChild(_count);
        }
        _count.Opacity = shown;
        double r = Unit * 7, gap = Unit * 34;
        if (_countAt != (ActualWidth, ActualHeight, Floor))
        {
            _countAt = (ActualWidth, ActualHeight, Floor);
            var y = Math.Min(ActualHeight * 0.87, Floor > 0 ? Floor - 24 * Unit : ActualHeight);
            for (var i = 0; i < _dots.Length; i++)
            {
                var dot = (DrawingVisual)_count.Children[i];
                using (var dc = dot.RenderOpen()) dc.DrawEllipse(new SolidColorBrush(CountInk).Frozen(), null, default, r, r);
                dot.Transform = new TransformGroup { Children = { _dots[i], new TranslateTransform(ActualWidth / 2 + (i - 1) * gap, y) } };
            }
        }
        for (var i = 0; i < _dots.Length; i++)
        {
            var lit = Phase(at, pause.Next - _dots.Length + i, 0.22);
            ((DrawingVisual)_count.Children[i]).Opacity = Mix(0.3, 1, lit);
            _dots[i].ScaleX = _dots[i].ScaleY = Mix(0.7, 1.1, lit <= 0 ? 0 : Back(lit));
        }
    }
    private (double, double, double) _countAt;

    /// <summary>How far a movement is (0 to 1), remembering when it next needs drawing.</summary>
    protected double Phase(double at, double start, double seconds)
    {
        if (at < start) { _wait = Math.Min(_wait, start - at); return 0; }
        if (Still || seconds <= 0 || at >= start + seconds) return 1;
        _wait = 0;
        return (at - start) / seconds;
    }

    /// <summary>The rings of a word that is sung again. None with Reduced Motion, and none in Lite.</summary>
    protected void Echo(EchoRings rings, double at, double start) => rings.Set(start, (from, seconds) => Phase(at, from, seconds));

    protected static double Out(double x) => Physics.EaseOut(x);
    /// <summary>On a whole device pixel.</summary>
    protected static double Snap(double x, double dpi) => Math.Round(x * dpi) / dpi;
    protected static double Mix(double a, double b, double k) => a + (b - a) * k;
    /// <summary>Arrives a little past the end and settles.</summary>
    protected static double Back(double x) { const double c = 1.4; x -= 1; return 1 + (c + 1) * x * x * x + c * x * x; }

    /// <summary>The same number for the same words every time, so a chorus looks the same each time it comes.</summary>
    internal static uint Hash(string text)
    {
        var h = 2166136261u;
        foreach (var c in text) h = (h ^ char.ToLowerInvariant(c)) * 16777619u;
        return h ^ (h >> 15);
    }

    /// <summary>Four points, pinched at the waist.</summary>
    internal static Geometry Star(double r)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (var i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4, q = i % 2 == 1 ? r * 0.2 : r;
                var p = new Point(Math.Sin(a) * q, -Math.Cos(a) * q);
                if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, false);
            }
        return g.Frozen();
    }

    /// <summary>Arabic, Hebrew and their relatives read from right to left.</summary>
    internal static bool RightToLeft(string text)
    {
        foreach (var c in text)
            if (char.IsLetter(c)) return c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC';
        return false;
    }
}

/// <summary>
/// One word in big, tightly spaced letters, centred on the origin. WPF has no letter spacing, so simple alphabets are
/// set by hand; the others (Arabic, Hindi, Japanese…) are shaped by WPF as they come.
/// </summary>
internal sealed class StageWord
{
    private readonly GlyphRun? _run;
    private readonly FormattedText? _text;
    internal double Width { get; }
    internal double Size { get; }

    internal StageWord(string text, FontFamily family, FontWeight weight, double size, double dpi, double tracking = -0.035, FontStyle style = default, FontStretch? stretch = null)
    {
        Size = size = Math.Max(1, size);
        var face = new Typeface(family, style, weight, stretch ?? FontStretches.Normal);
        if (Simple(text) && face.TryGetGlyphTypeface(out var glyphs))
        {
            var indices = new ushort[text.Length];
            var advances = new double[text.Length];
            var known = true;
            for (var i = 0; i < text.Length && known; i++)
            {
                known = glyphs.CharacterToGlyphMap.TryGetValue(text[i], out indices[i]);
                if (known) Width += advances[i] = glyphs.AdvanceWidths[indices[i]] * size + (i < text.Length - 1 ? tracking * size : 0);
            }
            if (known)
            {
                _run = new GlyphRun(glyphs, 0, false, size, (float)dpi, indices, new Point(-Width / 2, size * 0.35), advances, null, text.ToCharArray(), null, null, null, null);
                return;
            }
        }
        _text = new FormattedText(text, CultureInfo.CurrentUICulture, LyricStage.RightToLeft(text) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, face, size, Brushes.White, dpi);
        Width = _text.WidthIncludingTrailingWhitespace;
    }

    private static bool Simple(string text)
    {
        if (text.Length == 0) return false;
        foreach (var c in text) if (c >= 0x530 && c is < '\u2000' or > '\u206F' || c is >= '\u0300' and <= '\u036F') return false;
        return true;
    }

    /// <summary>The outline of the letters, for looks that draw round them.</summary>
    internal Geometry Shape()
    {
        var shape = _run?.BuildGeometry() ?? _text!.BuildGeometry(new Point(_text.FlowDirection == FlowDirection.RightToLeft ? Width / 2 : -Width / 2, Size * 0.35 - _text.Baseline));
        if (shape.CanFreeze) shape.Freeze();
        return shape;
    }

    internal void Draw(DrawingContext dc, Brush? ink = null)
    {
        if (_run is not null) dc.DrawGlyphRun(ink ?? Brushes.White, _run);
        else
        {
            if (ink is not null) _text!.SetForegroundBrush(ink);
            // A right-to-left text is drawn leftwards from its origin.
            dc.DrawText(_text!, new Point(_text!.FlowDirection == FlowDirection.RightToLeft ? Width / 2 : -Width / 2, Size * 0.35 - _text.Baseline));
            if (ink is not null) _text.SetForegroundBrush(Brushes.White);
        }
    }
}
