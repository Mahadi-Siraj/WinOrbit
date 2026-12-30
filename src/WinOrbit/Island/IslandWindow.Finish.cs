using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// How something ends on the island: its ring closes, turns green and becomes a check mark. Also a finish that waits
/// until you can see it, and the cover that travels between the capsule and the player.
/// </summary>
public partial class IslandWindow
{
    private static readonly Color Done = Color.FromRgb(0x30, 0xD1, 0x58);
    /// <summary>Where the ring starts: the last stretch, as if you had been watching it.</summary>
    private const double LastStretch = 0.7;
    /// <summary>The check mark's length in strokes: one dash that slides in to draw it.</summary>
    private const double CheckLength = 8;

    private readonly List<(Action Show, DateTime At, bool Keeps)> _owed = [];

    private void InitFinish() => IsVisibleChanged += (_, _) => { if (IsVisible) PayOwedSoon(); else NextWaiting(); };   // hidden: only noted

    /// <summary>Plays the ending on the card that is on show. <paramref name="from"/> is the colour the thing had while it ran; null clears the last one.</summary>
    private void PlayFinish(Color? from)
    {
        CardRing.BeginAnimation(Ring.ValueProperty, null);
        CardCheck.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, null);
        CardGlyph.BeginAnimation(OpacityProperty, null);
        CardGlyph.Opacity = 1;
        CardRing.Visibility = CardCheck.Visibility = Visibility.Collapsed;
        if (from is not { } start) return;

        var id = _cardId;
        var still = Motion.Still;
        var ink = new SolidColorBrush(still ? Done : start);
        CardRing.Ink = CardGlyph.Foreground = ink;
        CardRing.Value = still ? 1 : LastStretch;
        CardRing.Visibility = Visibility.Visible;
        CardCheck.StrokeDashOffset = CheckLength;
        if (still) { Closed(); return; }
        Motion.To(CardRing, Ring.ValueProperty, 1, 740, new CubicEase { EasingMode = EasingMode.EaseInOut }, Closed);

        void Closed()
        {
            if (_cardId != id || !_card) return;
            Motion.Tint(ink, Done, still ? 0 : 160);
            CardTileFill.Background = TileFill(Done);
            Motion.To(CardGlyph, OpacityProperty, 0, 90);
            CardCheck.Visibility = Visibility.Visible;
            Motion.To(CardCheck, System.Windows.Shapes.Shape.StrokeDashOffsetProperty, 0, 260);
            if (Pill.IsLiquid && !still) Pill.Sweep();   // the light goes on round the island's own rim
            if (Feel.IsCalm || still) return;
            Springs.KickScale(CardTileScale, 2.2, 1);
        }
    }

    private static LinearGradientBrush TileFill(Color color)
    {
        var fill = new LinearGradientBrush(Color.FromArgb(0x50, color.R, color.G, color.B), Color.FromArgb(0x24, color.R, color.G, color.B), 90);
        fill.Freeze();
        return fill;
    }

    /// <summary>Shows an ending now, or once the island closes or comes back, so that one you could not see is not lost.</summary>
    internal void ShowOrOwe(Action show, bool keeps = false)
    {
        if (!CanSay) Owe(show, keeps);
        else show();
    }

    internal bool CanSay => !_expanded && IsVisible && !(_card && _cardStays);

    /// <summary>After quiet or hidden time: what there was meanwhile. It is told however late the island comes back.</summary>
    internal void TellMissed(string missed)
    {
        // Never at once: the shortcut that calls the island back opens it in the same breath, and that ends a card.
        Owe(() => ShowCard(Glyph.Info, Lang.T("Meanwhile"), missed, AccentColor(), 7), keeps: true);
        PayOwedSoon();
    }

    private void Owe(Action show, bool keeps = false)
    {
        if (_owed.Count == 4) _owed.RemoveAt(Math.Max(0, _owed.FindIndex(o => !o.Keeps)));
        _owed.Add((show, DateTime.UtcNow, keeps));
    }

    /// <summary>One at a time, oldest first: the end of each card brings the next, and none covers a cover still on its way back.</summary>
    private void PayOwed()
    {
        if (NextWaiting()) return;   // what asks you something goes before news
        _owed.RemoveAll(o => !o.Keeps && !StillNews(DateTime.UtcNow - o.At));
        if (_expanded || !IsVisible || _card || _flying || _owed.Count == 0) return;
        var show = _owed[0].Show;
        _owed.RemoveAt(0);
        show();
    }

    private void PayOwedSoon() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { PayOwed(); TellUse(); });

    /// <summary>A camera, microphone or location use that began while the island was busy is said once it is free again.</summary>
    private void TellUse()
    {
        if (CanSay && !_card && !_flying && !_alertInBubble && CPeek.Visibility != Visibility.Visible && CHud.Visibility != Visibility.Visible) UpdatePrivacyDot();
    }

    /// <summary>An ending is worth showing late for ten minutes; after that it is history.</summary>
    internal static bool StillNews(TimeSpan age) => age >= TimeSpan.Zero && age <= TimeSpan.FromMinutes(10);

    // ------------------------------------------------------------------ the cover between capsule and player
    private static readonly DependencyProperty FlightProperty = DependencyProperty.Register("Flight", typeof(double), typeof(IslandWindow),
        new PropertyMetadata(0.0, (d, _) => ((IslandWindow)d).DrawFlight()));
    private readonly MatrixTransform _flight = new();
    private bool _flying;

    /// <summary>The one cover moves from the capsule into the player, or back. Both ends are read as they move, so it lands right on every edge and size.</summary>
    private void FlyCover(bool open)
    {
        var fits = CoverFlies(_tab, Hub.Media.Art is not null, CMedia.Visibility == Visibility.Visible && CArt.Visibility == Visibility.Visible, MArt.Visibility == Visibility.Visible, Motion.Intensity);
        if (!fits) { LandCover(); return; }
        if (!_flying)
        {
            _flying = true;
            Springs.Stop(this, FlightProperty);
            SetValue(FlightProperty, open ? 0.0 : 1.0);
            MArt.BeginAnimation(OpacityProperty, null);
            CoverFlight.Width = MArt.ActualWidth; CoverFlight.Height = MArt.ActualHeight;
            CoverFlight.CornerRadius = MArt.CornerRadius;
            CoverFlight.Background = MArt.Background;
            CoverFlight.RenderTransform = _flight;
            MArt.Opacity = CArt.Opacity = 0;
            DrawFlight();
            CoverFlight.Visibility = Visibility.Visible;
        }
        Springs.To(this, FlightProperty, open ? 1 : 0, open ? Feel.MorphResponse : Feel.CloseResponse, 0.95, LandCover);
    }

    internal static bool CoverFlies(string tab, bool hasArt, bool inCapsule, bool inPlayer, double intensity) =>
        tab == "media" && hasArt && inCapsule && inPlayer && intensity > 0.01;

    private void DrawFlight()
    {
        if (!_flying || VisualTreeHelper.GetParent(CoverFlight) is not Visual stage || CoverFlight.Width is not > 0) return;
        var a = CArt.TransformToVisual(stage).TransformBounds(new Rect(CArt.RenderSize));
        var b = MArt.TransformToVisual(stage).TransformBounds(new Rect(MArt.RenderSize));
        var at = Between(a, b, (double)GetValue(FlightProperty));
        _flight.Matrix = new Matrix(at.Width / CoverFlight.Width, 0, 0, at.Height / CoverFlight.Height, at.X, at.Y);
    }

    internal static Rect Between(Rect a, Rect b, double t)
    {
        double Mix(double x, double y) => x + (y - x) * t;
        return new Rect(Mix(a.X, b.X), Mix(a.Y, b.Y), Math.Max(1, Mix(a.Width, b.Width)), Math.Max(1, Mix(a.Height, b.Height)));
    }

    private void LandCover()
    {
        if (!_flying) return;
        _flying = false;
        Springs.Stop(this, FlightProperty);
        CoverFlight.Visibility = Visibility.Collapsed;
        CoverFlight.Background = null;
        MArt.Opacity = CArt.Opacity = 1;
        PayOwedSoon();
    }
}
