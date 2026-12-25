using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Island;

namespace WinOrbit.Design;

/// <summary>The focus minutes of the last seven days as seven small bars, today last and strongest.</summary>
internal sealed class FocusBars : FrameworkElement
{
    internal const int Days = 7;
    private const double Bar = 6, Gap = 5, Tall = 28;

    public static readonly DependencyProperty InkProperty = Of(nameof(Ink), null);
    public static readonly DependencyProperty TrackProperty = Of(nameof(Track), null);
    /// <summary>How far the bars have come up, from 0 to 1.</summary>
    internal static readonly DependencyProperty RisenProperty = Of("Risen", 1.0);

    private static DependencyProperty Of(string name, object? start) => DependencyProperty.Register(name, start is double ? typeof(double) : typeof(Brush), typeof(FocusBars),
        new FrameworkPropertyMetadata(start, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? Ink { get => (Brush?)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    private int[] _minutes = new int[Days];

    /// <summary>The minutes of each of the last seven days, today last.</summary>
    internal static int[] Count(IEnumerable<FocusSession> sessions, DateTime today)
    {
        var minutes = new int[Days];
        foreach (var s in sessions)
        {
            var ago = (today.Date - s.Start.Date).Days;
            if (ago is >= 0 and < Days) minutes[Days - 1 - ago] += Math.Clamp(s.Minutes, 0, 24 * 60);
        }
        return minutes;
    }

    /// <summary>How full a bar is. An hour fills one at least, so a single short block does not look like a full day.</summary>
    internal static double Full(int minutes, int most) => minutes <= 0 ? 0 : (double)minutes / Math.Max(60, most);

    internal static string Words(int[] minutes, DateTime today, CultureInfo culture) => string.Join('\n', minutes.Select((m, i) =>
        $"{(i == Days - 1 ? Lang.T("Today") : today.AddDays(i - Days + 1).ToString("dddd", culture))}: {(m == 0 ? Lang.T("none") : LeaveBy.Length(m))}"));

    internal void Show(int[] minutes, DateTime today)
    {
        var words = Words(minutes, today, CultureInfo.GetCultureInfo("en-US"));
        if (words.Equals(ToolTip)) return;
        ToolTip = words;
        AutomationProperties.SetName(this, Lang.F($"Focus in the last seven days. {words.Replace("\n", ", ")}"));
        _minutes = minutes;
        InvalidateVisual();
    }

    /// <summary>The bars come up from the ground, when the page opens.</summary>
    internal void Rise()
    {
        Springs.Stop(this, RisenProperty);
        SetValue(RisenProperty, 0.0);
        Springs.To(this, RisenProperty, 1, 0.55, 0.8);
    }

    protected override Size MeasureOverride(Size room) => new(Days * Bar + (Days - 1) * Gap, Tall);

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(FocusBars owner) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(owner)
    {
        protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.Image;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));     // the tooltip also in the gaps
        var most = _minutes.Max();
        var risen = Math.Max(0, (double)GetValue(RisenProperty));
        for (var i = 0; i < Days; i++)
        {
            var x = i * (Bar + Gap);
            dc.DrawRoundedRectangle(Track, null, new Rect(x, 0, Bar, Tall), Bar / 2, Bar / 2);
            if (_minutes[i] <= 0) continue;
            var tall = Math.Clamp(Tall * Full(_minutes[i], most) * risen, Bar, Tall);
            if (i < Days - 1) dc.PushOpacity(0.7);
            dc.DrawRoundedRectangle(Ink, null, new Rect(x, Tall - tall, Bar, tall), Bar / 2, Bar / 2);
            if (i < Days - 1) dc.Pop();
        }
    }
}
