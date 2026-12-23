using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinOrbit.Design;

/// <summary>
/// A number whose digits roll to their new value, like a counter. Only the digits that changed move, upwards when the
/// number grows and downwards when it shrinks. Every digit takes the same width, so nothing around it shifts.
/// It draws only while digits move.
/// </summary>
public sealed class RollingText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(RollingText),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, e) => ((RollingText)d).Changed((string?)e.OldValue ?? "")));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(RollingText), Look());
    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(RollingText), Look());
    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(RollingText), Look());
    public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(typeof(RollingText), Look());
    private static readonly DependencyProperty RollProperty = DependencyProperty.Register("Roll", typeof(double), typeof(RollingText),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static FrameworkPropertyMetadata Look() => new()
    {
        AffectsMeasure = true, AffectsRender = true, Inherits = true,
        PropertyChangedCallback = (d, _) => { if (d is RollingText r) r._glyphs.Clear(); }
    };

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => (FontWeight)GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    /// <summary>Off: the new number simply appears (a long countdown on the closed island has no need to move every second).</summary>
    public bool Rolls { get; set; } = true;

    private readonly Dictionary<char, FormattedText> _glyphs = [];
    private string _from = "";
    private int _way = 1;

    public RollingText() { ClipToBounds = true; IsHitTestVisible = false; }

    private void Changed(string from)
    {
        _from = from;
        _way = Way(from, Text);
        var roll = Rolls && IsVisible && Motion.Intensity > 0.01 && from.Any(char.IsAsciiDigit);
        BeginAnimation(RollProperty, null);
        SetValue(RollProperty, roll ? 0.0 : 1.0);
        if (roll) Motion.To(this, RollProperty, 1, 280, new CubicEase { EasingMode = EasingMode.EaseOut });
    }

    /// <summary>1 when the number grows (its digits come from below), -1 when it shrinks.</summary>
    internal static int Way(string from, string to) => Number(to) >= Number(from) ? 1 : -1;

    private static long Number(string text)
    {
        long n = 0;
        foreach (var c in text) if (char.IsAsciiDigit(c) && n < long.MaxValue / 100) n = n * 10 + (c - '0');
        return n;
    }

    /// <summary>The digit that rolls out of place <paramref name="i"/>, counted from the right so that 9 → 10 keeps the ones together; null when nothing moves there.</summary>
    internal static char? Leaving(string from, string to, int i)
    {
        var j = from.Length - (to.Length - i);
        return j >= 0 && j < from.Length && from[j] != to[i] && char.IsAsciiDigit(from[j]) && char.IsAsciiDigit(to[i]) ? from[j] : null;
    }

    private FormattedText Glyph(char c)
    {
        if (_glyphs.TryGetValue(c, out var g)) return g;
        return _glyphs[c] = new FormattedText(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal), FontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    private double Cell(char c)
    {
        if (!char.IsAsciiDigit(c)) return Glyph(c).WidthIncludingTrailingWhitespace;
        var widest = 0.0;
        for (var d = '0'; d <= '9'; d++) widest = Math.Max(widest, Glyph(d).WidthIncludingTrailingWhitespace);
        return widest;
    }

    protected override Size MeasureOverride(Size available)
    {
        var width = 0.0;
        foreach (var c in Text) width += Cell(c);
        return new Size(Math.Ceiling(width), Math.Ceiling(Glyph('0').Height));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { _glyphs.Clear(); base.OnDpiChanged(oldDpi, newDpi); }

    protected override void OnRender(DrawingContext dc)
    {
        var text = Text;
        var total = 0.0;
        foreach (var c in text) total += Cell(c);
        var x = Math.Max(0, ActualWidth - total);   // right-aligned, as a level's number is
        var line = Glyph('0').Height;
        var roll = (double)GetValue(RollProperty);
        for (var i = 0; i < text.Length; i++)
        {
            var cell = Cell(text[i]);
            if (roll < 1 && Leaving(_from, text, i) is { } old)
            {
                dc.PushOpacity(1 - roll);
                dc.DrawText(Glyph(old), new Point(x + (cell - Glyph(old).Width) / 2, -_way * roll * line * 0.8));
                dc.Pop();
                dc.PushOpacity(roll);
                dc.DrawText(Glyph(text[i]), new Point(x + (cell - Glyph(text[i]).Width) / 2, _way * (1 - roll) * line * 0.8));
                dc.Pop();
            }
            else dc.DrawText(Glyph(text[i]), new Point(char.IsAsciiDigit(text[i]) ? x + (cell - Glyph(text[i]).Width) / 2 : x, 0));
            x += cell;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>Screen readers read it as the text it shows.</summary>
    private sealed class Peer(RollingText owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(RollingText);
        protected override string GetNameCore() => ((RollingText)Owner).Text;
        protected override bool IsControlElementCore() => true;
    }
}
