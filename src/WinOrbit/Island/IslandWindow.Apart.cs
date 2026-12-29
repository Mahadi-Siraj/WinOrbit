using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// The Control Centre has no pane behind it: every control is its own piece of glass, with the desktop between them.
/// One number, <see cref="Apart"/>, runs from the island's single pane (0) to the separate pieces (1), so opening the
/// tab reads as one body of glass coming apart, and leaving it as the pieces running back together. All pieces sample
/// the same blurred picture, and glass that isn't there samples nothing.
/// </summary>
public partial class IslandWindow
{
    private static readonly DependencyProperty ApartProperty = DependencyProperty.Register("Apart", typeof(double), typeof(IslandWindow),
        new PropertyMetadata(0.0, (d, _) => ((IslandWindow)d).ComeApart()));
    private double Apart => (double)GetValue(ApartProperty);

    private readonly List<GlassSurface> _pieces = [];
    private DispatcherTimer? _piecesRest;

    /// <summary>The app volumes and the tab list are long lists, which read better on one pane.</summary>
    private bool WantsPieces => _expanded && _tab == "controls" && !_mixerOpen && !_editingTabs;

    /// <summary>How much of the one pane and of the pieces is there. They overlap in the middle, so the glass never thins out between the two.</summary>
    internal static (double Pane, double Pieces) Parting(double apart) =>
        (Math.Clamp((1 - apart) / 0.6, 0, 1), Math.Clamp(apart / 0.6, 0, 1));

    /// <summary>Come apart or go back together, whichever the island is showing now.</summary>
    private void Part()
    {
        var to = WantsPieces ? 1.0 : 0;
        Motion.To(this, ApartProperty, to, to > 0 ? 260 : 200, Motion.EaseInOut);
        if (to > 0) SettlePieces();
    }

    private void ComeApart()
    {
        var (pane, pieces) = Parting(Apart);
        Pill.Presence = pane;
        PillDress.Opacity = pane;
        PillDress.Visibility = pane > 0 ? Visibility.Visible : Visibility.Collapsed;
        PillGlow.Visibility = _haloShown && pane > 0.5 ? Visibility.Visible : Visibility.Collapsed;
        // Invisible, but a click in the gaps still belongs to the island instead of going through to the desktop.
        PillCatch.Visibility = pane < 1 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var g in _pieces) g.Presence = pieces;
        PillInside.ClipToBounds = ExpandedHost.ClipToBounds = pieces <= 0;   // they stand free of the pane while it grows and shrinks
        TabsGlass.Presence = ButtonsGlass.Presence = pieces;
        TabWell.Opacity = pane;   // no frame inside a frame
    }

    /// <summary>
    /// The Control Centre opens: its pieces spread out from the capsule they came from while each fades in
    /// (<see cref="IntroQuick"/>). No blur over them all: that would redraw every lens for every frame of it.
    /// </summary>
    private void SpreadPieces(IslandFeel feel)
    {
        Expanded.CacheMode = null;
        Expanded.Effect = null;
        FadeIn(Expanded, 140);
        if (Motion.Still) { Expanded.RenderTransform = Transform.Identity; return; }
        var spread = new ScaleTransform(0.74, 0.74);
        Expanded.RenderTransformOrigin = EdgeOrigin;
        Expanded.RenderTransform = spread;
        Springs.Scale(spread, 1, feel.MorphResponse, feel.MorphDamping);
    }

    /// <summary>The pieces ride in with the panel, so they sample again once everything stands still.</summary>
    private void SettlePieces()
    {
        _piecesRest ??= new DispatcherTimer(DispatcherPriority.Background);
        if (_piecesRest.Tag is null)
        {
            _piecesRest.Tag = this;
            _piecesRest.Tick += (_, _) => { _piecesRest.Stop(); MovePieces(); };
        }
        _piecesRest.Stop();
        _piecesRest.Interval = TimeSpan.FromMilliseconds(900 * Motion.TimeScale);
        _piecesRest.Start();
    }

    /// <summary>The panel moved inside its window: the pieces are over another part of the wallpaper now.</summary>
    private void MovePieces()
    {
        if (Apart <= 0) return;
        foreach (var g in _pieces) g.UpdateBackdrop();
        TabsGlass.UpdateBackdrop();
        ButtonsGlass.UpdateBackdrop();
    }

    private void DressPieces()
    {
        foreach (var g in _pieces.Append(TabsGlass).Append(ButtonsGlass))
        {
            g.UseMaterial(S.Material);
            if (GlassSurface.Material(S.Material) == "Glass") g.SetResourceReference(GlassSurface.TintProperty, "G.TintPiece");
        }
    }
}
