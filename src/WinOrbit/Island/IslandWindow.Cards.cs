using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// Card pop-ups: the capsule swells into a taller card with an icon tile (or artwork), a title, a subtitle, an optional switch, and — for cards about a file — click, drag-out and button actions.
/// </summary>
public partial class IslandWindow
{
    // ------------------------------------------------------------------ card pop-ups
    private const double CardHeight = 64;
    private static readonly Color SwitchOff = Color.FromArgb(0x60, 0x78, 0x78, 0x80);
    private bool _card;
    private int _cardId;
    /// <summary>Which card is on show (a new one replaces the last in place); 0 when there is none.</summary>
    private int CardShowing => _card ? _cardId : 0;
    private DispatcherTimer? _cardTimer, _switchDelay;

    /// <summary>
    /// A larger pop-up for connections, radios and lock keys: the capsule swells into a taller card with an icon
    /// tile, a title and a subtitle. Pieces arrive on their own springs (tile first with a bounce, then the text),
    /// and on/off states get a switch that visibly flips. A new card while one is showing updates it in place.
    /// </summary>
    /// <param name="cap">Show this letter in a key cap instead of an icon (lock keys).</param>
    /// <param name="toggle">Show an on/off switch that flips to this state.</param>
    /// <param name="switchColor">The switch's "on" colour when it differs from the tile (e.g. a grey "off" tile).</param>
    /// <param name="art">Fill the tile with this image (album artwork) instead of an icon.</param>
    /// <param name="onClick">Clicking the card does this (and closes it) instead of opening the island.</param>
    /// <param name="files">Dragging the card drags these files into another app.</param>
    /// <param name="actions">Small icon buttons on the right of the card.</param>
    /// <param name="finishFrom">Something finished: its ring, in this colour, closes and becomes a green check mark.</param>
    /// <param name="picture">Something to look at in the place of the tile, wider than it.</param>
    /// <param name="lines">A card of several lines, in the place of the tile and the words, with the <paramref name="height"/> they need.</param>
    /// <param name="logo">An app's logo, shown whole in the middle of a neutral glass tile (notifications).</param>
    public void ShowCard(string glyph, string title, string subtitle, Color color, double seconds = 3, bool? toggle = null, string? cap = null, Color? switchColor = null, ImageSource? art = null,
        Action? onClick = null, IReadOnlyList<string>? files = null, IReadOnlyList<(string Glyph, string Name, Action Do)>? actions = null, ImageSource? logo = null, Color? finishFrom = null, FrameworkElement? picture = null,
        FrameworkElement? lines = null, double height = CardHeight)
    {
        if (_expanded || !IsVisible) return;
        EndSatellite(true);   // a card takes over the whole island
        var fresh = !_card;
        _card = true;
        _cardId++;
        UpdateEqualizerDrive();
        _cardIsMedia = _cardStays = false;
        _waitCard = 0;
        SetCardActions(onClick, files, actions);
        _hudTimer?.Stop(); _peekTimer.Stop();
        CHud.Visibility = Visibility.Collapsed; CPeek.Visibility = Visibility.Collapsed; CNormal.Visibility = Visibility.Visible;

        var ink = new SolidColorBrush(color); ink.Freeze();
        CardGlyph.Visibility = cap is null ? Visibility.Visible : Visibility.Collapsed;
        CardCap.Visibility = cap is null ? Visibility.Collapsed : Visibility.Visible;
        CardGlyph.Text = glyph; CardCap.Text = cap ?? "";
        CardGlyph.Foreground = ink; CardCap.Foreground = ink;
        CardTileFill.Background = TileFill(finishFrom ?? color);
        PlayFinish(finishFrom);
        // Concentric with the card whatever the island's shape: each tile corner is the card's corner minus the margin.
        var outer = CornersFor(S, CardHeight / 2, Edge);
        static double Inset(double v) => Math.Max(5, v - 10);
        var tile = new CornerRadius(Inset(outer.TopLeft), Inset(outer.TopRight), Inset(outer.BottomRight), Inset(outer.BottomLeft));
        CardTileFill.CornerRadius = tile; CardTileEdge.CornerRadius = tile;
        if (art is not null) SetCardArt(art);
        CardPicture.Child = lines ?? picture;
        CardTile.Visibility = CardPicture.Child is null ? Visibility.Visible : Visibility.Collapsed;
        CardWords.Visibility = lines is null ? Visibility.Visible : Visibility.Collapsed;
        if (lines is not null) Card.IsHitTestVisible = true;   // its lines have buttons
        CardLogo.Visibility = logo is null ? Visibility.Collapsed : Visibility.Visible;
        CardLogo.Source = logo;
        if (logo is not null)
        {
            var glass = new LinearGradientBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF), 90);
            glass.Freeze();
            CardTileFill.Background = glass;
            CardGlyph.Visibility = Visibility.Collapsed;
            CardCap.Visibility = Visibility.Collapsed;
        }
        CardTitle.Text = title;
        CardSub.Text = subtitle;
        CardSub.Visibility = string.IsNullOrWhiteSpace(subtitle) ? Visibility.Collapsed : Visibility.Visible;
        CardSwitch.Visibility = toggle is null ? Visibility.Collapsed : Visibility.Visible;

        Card.Visibility = Visibility.Visible;
        Card.Width = double.NaN;
        Card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = EvenWidth(Card.DesiredSize.Width + 20 + 10, 240, 460);
        // Fixed at its final width and centred: the growing glass reveals it from the middle outwards, and the
        // text never reflows (or truncates) mid-motion.
        Card.Width = width - 20;

        SetAutoHidden(false);
        var feel = Feel;
        var blur = feel.IsCalm && BlurAffordable;
        Motion.To(Compact, OpacityProperty, 0, 90);
        if (blur) BlurPass(Compact, 0, 6, 90);
        // The capsule grows into the card as one body: width, height and corners on the same spring. Lively: just a
        // hint of overshoot (damping 0.8, ~1.5 %) and no slow creep back afterwards. Calm: no visible overshoot.
        Springs.To(Pill, WidthProperty, width, feel.OpenResponse, feel.OpenDamping);
        Springs.To(Pill, HeightProperty, height, feel.OpenResponse, feel.OpenDamping);
        Springs.To(this, RadiusProperty, CardHeight / 2, feel.OpenResponse, feel.OpenDamping);

        if (!Motion.Still)
        {
            if (fresh)
            {
                Pill.Flare();
                // Calm: the card comes into focus a beat after the glass starts to grow.
                if (feel.IsCalm) { FadeIn(Card, 200, 50); if (blur) BlurPass(Card, 6, 0, 260, 50); }
                else { Card.Opacity = 0; Motion.To(Card, OpacityProperty, 1, 180); }
            }
            // The tile lands first (Lively: with a small bounce); the title and subtitle glide in a beat behind it.
            var tileFrom = feel.PopFrom(fresh ? 0.6 : 0.88);
            var tileDamping = feel.IsCalm ? 0.92 : 0.7;
            Springs.From(CardTileScale, ScaleTransform.ScaleXProperty, tileFrom, 1, 0.36, tileDamping);
            Springs.From(CardTileScale, ScaleTransform.ScaleYProperty, tileFrom, 1, 0.36, tileDamping);
            Springs.From(CardTitleShift, TranslateTransform.XProperty, feel.IsCalm ? 4 : 12, 0, 0.42, feel.IsCalm ? 0.95 : 0.85);
            Springs.From(CardSubShift, TranslateTransform.XProperty, feel.IsCalm ? 6 : 20, 0, 0.52, feel.IsCalm ? 0.95 : 0.85);
        }
        else
        {
            Motion.To(Card, OpacityProperty, 1, 0);
            Springs.Scale(CardTileScale, 1, 0);
            Springs.To(CardTitleShift, TranslateTransform.XProperty, 0, 0);
            Springs.To(CardSubShift, TranslateTransform.XProperty, 0, 0);
        }

        if (toggle is { } on) FlipSwitch(on, switchColor ?? color);

        _cardTimer ??= new DispatcherTimer();
        _cardTimer.Stop();
        _cardTimer.Interval = TimeSpan.FromSeconds(IslandTuning.Time(S, "cardTime", seconds));
        _cardTimer.Tick -= OnCardTimer;
        _cardTimer.Tick += OnCardTimer;
        _cardTimer.Start();
    }

    private void OnCardTimer(object? sender, EventArgs e)
    {
        // A card you can act on waits while the pointer rests on it.
        if (CardInteractive && Pill.IsMouseOver) return;
        EndCard();
    }

    private Action? _cardClick;
    private IReadOnlyList<string>? _cardFiles;
    private bool _dragOut;
    private bool CardInteractive => _card && (_cardClick is not null || _cardFiles is not null || CardActions.Children.Count > 0 || _waitCard != 0);

    /// <summary>Whether resting on the capsule opens the panel: not over a card you can act on, which would go before you could click it.</summary>
    internal static bool HoverOpens(bool wanted, bool over, bool open, bool cardToActOn) => wanted && over && !open && !cardToActOn;

    private void SetCardActions(Action? onClick, IReadOnlyList<string>? files, IReadOnlyList<(string Glyph, string Name, Action Do)>? actions)
    {
        _cardClick = onClick;
        _cardFiles = files;
        CardActions.Children.Clear();
        foreach (var (glyph, name, act) in actions ?? Array.Empty<(string, string, Action)>())
        {
            // Without a glyph it is a small button with its name on it.
            var b = glyph.Length == 0
                ? new Button { Content = name, FontSize = 12, Height = 30, Padding = new Thickness(11, 0, 11, 0), Margin = new Thickness(6, 0, 0, 0) }
                : new Button { Content = glyph, FontSize = 14, Width = 32, Height = 32, Margin = new Thickness(2, 0, 0, 0), ToolTip = name };
            if (glyph.Length > 0) b.SetResourceReference(StyleProperty, "Button.Icon");
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => { EndCard(); act(); };
            CardActions.Children.Add(b);
        }
        CardActions.Visibility = CardActions.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Plain cards let every click through to the capsule; cards with buttons take them.
        Card.IsHitTestVisible = CardActions.Children.Count > 0;
    }

    /// <summary>Drag the card's files out into another app (a chat, an email, a folder).</summary>
    private void DragCardFiles(string[] files)
    {
        var card = CardShowing;
        _cardTimer?.Stop();
        _dragOut = true;
        var taken = false;
        void Released(object _, QueryContinueDragEventArgs e) { if ((e.KeyStates & DragDropKeyStates.LeftMouseButton) == 0) _heldCard?.Hold(); }
        Pill.QueryContinueDrag += Released;
        try
        {
            TakeOut(CardTile, [.. files.Take(3).Select(f => ShelfChip(new ShelfItem { Kind = ShelfKind.File, Path = f }))], files.Length);
            taken = DragDrop.DoDragDrop(Pill, new DataObject(DataFormats.FileDrop, files), DragDropEffects.Copy | DragDropEffects.Link) != DragDropEffects.None;
        }
        catch (Exception ex) { Log.Warn("Card drag: " + ex.Message); }
        finally
        {
            Pill.QueryContinueDrag -= Released;
            PutBack(CardTile, taken);
            _dragOut = false;
            if (CardShowing == card) EndCard();   // another card may have arrived during the drag; it keeps its own time
        }
    }

    /// <summary>Artwork fills the tile edge to edge; the icon and key cap step aside.</summary>
    private void SetCardArt(ImageSource art)
    {
        var brush = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        brush.Freeze();
        CardTileFill.Background = brush;
        // Covers read as covers when square-ish: cap the corners at 12 so a capsule's circle tile becomes a rounded square.
        var c = CardTileFill.CornerRadius;
        var square = new CornerRadius(Math.Min(c.TopLeft, 12), Math.Min(c.TopRight, 12), Math.Min(c.BottomRight, 12), Math.Min(c.BottomLeft, 12));
        CardTileFill.CornerRadius = square; CardTileEdge.CornerRadius = square;
        CardGlyph.Visibility = Visibility.Collapsed;
        CardCap.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// The switch starts in the old position and flips once the card has opened, so you see it change. It moves
    /// like a real one: the knob first stretches towards where it is going, slides across while still long, then
    /// rounds off as it lands with a small bounce against the end of the track.
    /// </summary>
    private void FlipSwitch(bool on, Color color)
    {
        const double knob = 20, stretched = 27, travel = 16;   // 40 track − 20 knob − 2 × 2 inset
        var track = new SolidColorBrush(on ? SwitchOff : color);
        CardSwitchTrack.Background = track;
        Springs.Stop(CardKnob, WidthProperty);
        Springs.Stop(CardKnobShift, TranslateTransform.XProperty);
        CardKnob.Width = knob;
        CardKnobShift.X = on ? 0 : travel;
        _switchDelay?.Stop();
        _switchDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(!Motion.Still ? 220 : 0) };
        _switchDelay.Tick += (_, _) =>
        {
            _switchDelay!.Stop();
            var bounce = Feel.TapDamping + 0.04;
            // 1: stretch towards the far side (switching off, the knob's left edge moves left as it grows).
            Springs.To(CardKnob, WidthProperty, stretched, 0.14, 1);
            Springs.To(CardKnobShift, TranslateTransform.XProperty, on ? 0 : travel - (stretched - knob), 0.14, 1, () =>
            {
                // 2: slide across and round off on arrival.
                Springs.To(CardKnobShift, TranslateTransform.XProperty, on ? travel : 0, 0.3, bounce);
                Springs.To(CardKnob, WidthProperty, knob, 0.34, bounce);
            });
            Motion.Tint(track, on ? color : SwitchOff, 200);
        };
        _switchDelay.Start();
    }

    private void EndCard()
    {
        if (!_card) return;
        _card = false;
        _cardIsMedia = _cardStays = false;
        _waitCard = 0;
        SetCardActions(null, null, null);
        _cardTimer?.Stop();
        _switchDelay?.Stop();
        var feel = Feel;
        var blur = feel.IsCalm && BlurAffordable;
        Motion.To(Card, OpacityProperty, 0, 120, null, () => { if (!_card) Card.Visibility = Visibility.Collapsed; });
        if (blur) BlurPass(Card, 0, 6, 120);   // Calm: the card melts away where it is
        if (_expanded) return;   // opening the panel takes over the size
        if (feel.IsCalm) { FadeIn(Compact, 220, 90); if (blur) BlurPass(Compact, 6, 0, 260, 90); }
        else Motion.To(Compact, OpacityProperty, 1, 240);
        // Back to the capsule without dipping below its size (a dip reads as a wobble, and squeezes the text).
        CloseTo(Pill, HeightProperty, CollapsedHeight, feel.CloseResponse, feel);
        CloseTo(this, RadiusProperty, CollapsedRadius, feel.CloseResponse, feel);
        Pop(CNormal, 0.94);
        RefreshCompact();   // springs the width back to the capsule's content
        PayOwedSoon();
    }
}
