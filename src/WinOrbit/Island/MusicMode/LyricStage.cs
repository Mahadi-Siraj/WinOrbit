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
    protected static readonly Brush White = Frozen(Brushes.White);
    private readonly VisualCollection _visuals;
    private double _wait;

    protected LyricStage()
    {
        _visuals = new VisualCollection(this);
        IsHitTestVisible = true;
        SizeChanged += (_, _) => { Relayout(); Redraw?.Invoke(); };
    }

    protected VisualCollection Visuals => _visuals;
    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    /// <summary>Everything snaps into place: Reduced Motion.</summary>
    internal bool Still { get; set; }
    /// <summary>No glow: on battery, or without a graphics card doing the drawing.</summary>
    internal bool Lite { get; set; }
    /// <summary>The colour the word being sung glows in.</summary>
    internal Color Glow { get; set; } = Colors.White;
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

    /// <summary>Forget what was laid out (another size, song or font).</summary>
    internal abstract void Relayout();
    protected abstract void Draw(double at);

    /// <summary>Draws the moment <paramref name="at"/> and returns the seconds until something moves: 0 while it does.</summary>
    internal double Update(double at)
    {
        _wait = double.PositiveInfinity;
        if (ActualWidth > 0 && ActualHeight > 0) Draw(at);
        return _wait;
    }

    /// <summary>How far a movement is (0 to 1), remembering when it next needs drawing.</summary>
    protected double Phase(double at, double start, double seconds)
    {
        if (at < start) { _wait = Math.Min(_wait, start - at); return 0; }
        if (Still || seconds <= 0 || at >= start + seconds) return 1;
        _wait = 0;
        return (at - start) / seconds;
    }

    protected static double Out(double x) => 1 - Math.Pow(1 - x, 3);
    protected static double Mix(double a, double b, double k) => a + (b - a) * k;
    /// <summary>Arrives a little past the end and settles.</summary>
    protected static double Back(double x) { const double c = 1.4; x -= 1; return 1 + (c + 1) * x * x * x + c * x * x; }

    protected static T Frozen<T>(T f) where T : Freezable { if (!f.IsFrozen) f.Freeze(); return f; }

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
        return Frozen(g);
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

    internal StageWord(string text, FontFamily family, FontWeight weight, double size, double dpi, double tracking = -0.035, FontStyle style = default)
    {
        Size = size = Math.Max(1, size);
        var face = new Typeface(family, style, weight, FontStretches.Normal);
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
