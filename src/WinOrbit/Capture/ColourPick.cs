using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>
/// "Pick a colour". The screens freeze, and a glass drop round the pointer shows the pixels under it large, its rim
/// filled with the colour in the middle. A click copies that colour, and the drop flies to the island with it.
/// </summary>
public static class ColourPick
{
    internal const string Icon = "\uEF3C";
    private static readonly List<ColourOverlay> Open = new();
    /// <summary>Colours kept with Shift, over all screens, oldest first.</summary>
    internal static readonly List<Color> Kept = new();
    internal const int Most = 8;

    public static bool Active => Open.Count > 0;

    public static async void Start()
    {
        if (Active) { CloseAll(); return; }
        ReadingLens.CloseNow();
        if (TextGrab.Active) TextGrab.CloseAll();
        if (ScreenCapture.Active) ScreenCapture.CloseAll();
        try
        {
            if (Hub.LiveGlass is { } glass) await glass.ReadyForShot();
            if (Active) return;   // the shortcut twice in a row
            Kept.Clear();
            ColourOverlay? focus = null;
            foreach (var (mon, shot, pointer) in FrozenScreens.Take())
            {
                var overlay = new ColourOverlay(mon, shot);
                Open.Add(overlay);
                overlay.Show();
                if (pointer) focus = overlay;
            }
            focus ??= Open.FirstOrDefault();
            focus?.TakeFocus();
            focus?.Begin();
        }
        catch (Exception ex)
        {
            Log.Error("Pick a colour", ex);
            CloseAll();
        }
    }

    /// <summary>Start after <paramref name="ms"/>, so a menu or the launcher that asked for it has gone from the screen first.</summary>
    public static void StartSoon(int ms = 220)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); Start(); };
        t.Start();
    }

    internal static void CloseAll()
    {
        foreach (var o in Open.ToList()) o.Close();
        Open.Clear();
        // The frozen screens are large pictures: give their memory back once they're gone.
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        t.Tick += (_, _) => { t.Stop(); if (!Active) App.TrimMemory(); };
        t.Start();
    }

    internal static void Forget(ColourOverlay overlay) => Open.Remove(overlay);

    /// <summary>What goes on the clipboard: the kept colours and the last one, a line each and none twice.</summary>
    internal static string Lines(IEnumerable<Color> kept, Color last, string format) =>
        string.Join(Environment.NewLine, kept.Append(last).Distinct().Select(c => ColourName.Write(c, format)));

    internal static void Copied(string text, Color colour)
    {
        CloseAll();
        var many = text.Split(Environment.NewLine).Length;
        Hub.Island?.Card(Icon, many > 1 ? Lang.F($"{many} colours copied") : Lang.F($"{text} copied"), many > 1 ? text.Replace(Environment.NewLine, "  ") : char.ToUpperInvariant(ColourName.Words(colour)[0]) + ColourName.Words(colour)[1..], colour, 3.2, () => { });
    }
}

/// <summary>One screen's frozen picture with the glass drop on it.</summary>
internal sealed class ColourOverlay : FrozenWindow
{
    private const double Size = 172, Rim = 13;
    private static readonly int[] Zooms = [27, 19, 13, 9];   // pixels across the drop, odd so that one is in the middle

    private readonly Grid _drop = new() { Width = Size, Height = Size, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly TranslateTransform _place = new();
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly SolidColorBrush _colour = new();
    private readonly Image _pixels = new() { Stretch = Stretch.Fill };
    private readonly Border _aim = new() { BorderBrush = Brushes.White, BorderThickness = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _label;
    private readonly TextBlock _code, _words, _reads;
    private readonly StackPanel _kept = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TranslateTransform _labelPlace = new();
    private int _zoom = 1, _x, _y;
    private Point? _pointer;
    private Color _now;
    private bool _done;

    private static CaptureSettings Options => Hub.Settings.Capture;

    public ColourOverlay(MonitorInfo mon, BitmapSource shot) : base(mon, shot, Lang.T("Pick a colour"), Lang.T("Pick a colour"), ColourPick.Icon)
    {
        Cursor = Cursors.None;
        Hint();

        RenderOptions.SetBitmapScalingMode(_pixels, BitmapScalingMode.NearestNeighbor);
        var glass = Size - Rim * 2;
        _pixels.Width = _pixels.Height = glass;
        _pixels.Clip = new EllipseGeometry(new Point(glass / 2, glass / 2), glass / 2, glass / 2);
        _drop.Children.Add(new Ellipse { Fill = _colour, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 5, Direction = 270, Opacity = 0.42, Color = Colors.Black } });
        _drop.Children.Add(_pixels);
        _drop.Children.Add(new Border { Child = _aim, Background = null });
        // The glass: a thin bright edge outside and in, and light falling on it from above.
        _drop.Children.Add(new Ellipse { Stroke = Light(0.9, 0.25), StrokeThickness = 1.5 });
        _drop.Children.Add(new Ellipse { Stroke = Light(0.25, 0.7), StrokeThickness = 1.5, Margin = new Thickness(Rim - 1) });
        _drop.Children.Add(new Ellipse
        {
            Margin = new Thickness(Rim),
            Fill = new RadialGradientBrush(new GradientStopCollection { new(Colors.Transparent, 0.72), new(Color.FromArgb(0x38, 255, 255, 255), 0.94), new(Color.FromArgb(0x10, 255, 255, 255), 1) }) { GradientOrigin = new Point(0.5, 0.62), Center = new Point(0.5, 0.56) },
        });
        _drop.RenderTransformOrigin = new Point(0.5, 0.5);
        _drop.RenderTransform = new TransformGroup { Children = { _scale, _place } };

        _code = Ui.Text("", "Text.Body", 15, FontWeights.SemiBold, "T.Text");
        _words = Ui.Text("", "Text.Caption", 12, null, "T.Text2");
        _reads = Ui.Text("", "Text.Caption", 12, null, "T.Text2");
        _reads.Visibility = Visibility.Collapsed;
        foreach (var t in new[] { _code, _words, _reads }) t.HorizontalAlignment = HorizontalAlignment.Center;
        _kept.HorizontalAlignment = HorizontalAlignment.Center;
        _label = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 8, 16, 10), BorderThickness = new Thickness(1), MinWidth = Size, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, RenderTransform = _labelPlace,
            Child = new StackPanel { Children = { _code, _words, _kept, _reads } },
        };
        _label.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
        _label.SetResourceReference(Border.BorderBrushProperty, "T.Rim");
        AutomationProperties.SetLiveSetting(_code, AutomationLiveSetting.Polite);
        Room.Children.Insert(1, _label);
        Room.Children.Insert(2, _drop);
        MouseLeave += (_, _) => { if (!_done) Hide(true); };
        Closed += (_, _) => ColourPick.Forget(this);
    }

    private static LinearGradientBrush Light(double top, double bottom) =>
        new(Color.FromArgb((byte)(255 * top), 255, 255, 255), Color.FromArgb((byte)(255 * bottom), 255, 255, 255), 90);

    private void Hint() => Say(Lang.F($"Click to copy · [Shift] keep several · [F] {Options.ColourFormat.ToUpperInvariant()} · [Wheel] closer · [Esc] cancel"));

    /// <summary>Show the drop where the pointer is, before it has moved.</summary>
    internal void Begin()
    {
        var p = Mouse.GetPosition(this);
        _pointer = p;
        Aim(p.X >= 0 && p.X < ActualWidth && p.Y >= 0 && p.Y < ActualHeight ? p : new Point(ActualWidth / 2, ActualHeight / 2));
        Swell(0.3);
    }

    /// <summary>The drop springs back to its size from <paramref name="from"/> of it.</summary>
    private void Swell(double from)
    {
        if (Motion.Intensity <= 0.01) return;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            _scale.BeginAnimation(p, null);
            _scale.SetValue(p, from);
            Springs.To(_scale, p, 1, 0.4, 0.6);
        }
    }

    private void Aim(Point p)
    {
        var px = ToPixels(p);
        (_x, _y) = ((int)px.X, (int)px.Y);
        Show(false);
    }

    private void Hide(bool hide) => _drop.Visibility = _label.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;

    private void Show(bool say)
    {
        if (Shot is null || _done) return;
        (_x, _y) = (Math.Clamp(_x, 0, ShotWidth - 1), Math.Clamp(_y, 0, ShotHeight - 1));
        Hide(false);
        var across = Zooms[_zoom];
        var around = Around(Shot, _x, _y, across);
        var middle = around[across * across / 2];
        _now = Color.FromRgb((byte)(middle >> 16), (byte)(middle >> 8), (byte)middle);
        _pixels.Source = BitmapSource.Create(across, across, 96, 96, PixelFormats.Bgr32, null, around, across * 4);
        _colour.Color = _now;
        _aim.Width = _aim.Height = _pixels.Width / across + 3;
        _aim.BorderBrush = Wallpaper.ColorMath.Contrast(_now, Colors.White) >= 2 ? Brushes.White : Brushes.Black;
        _code.Text = ColourName.Write(_now, Options.ColourFormat);
        _words.Text = ColourName.Words(_now);
        ShowKept();
        AutomationProperties.SetName(_code, _code.Text + ", " + _words.Text);
        if (say) (UIElementAutomationPeer.FromElement(_code) ?? UIElementAutomationPeer.CreatePeerForElement(_code))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

        var at = new Point((_x + 0.5) / PixelsPerDip, (_y + 0.5) / PixelsPerDip);
        (_place.X, _place.Y) = (at.X - Size / 2, at.Y - Size / 2);
        _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var label = LabelAt(at, _label.DesiredSize, new Size(ActualWidth, ActualHeight), Size / 2 + 10);
        (_labelPlace.X, _labelPlace.Y) = (label.X, label.Y);
    }

    /// <summary>Below the drop, or above it near the bottom of the screen, and never over the sides.</summary>
    internal static Point LabelAt(Point drop, Size label, Size screen, double away)
    {
        var below = drop.Y + away + label.Height <= screen.Height - 8;
        return new(Math.Clamp(drop.X - label.Width / 2, 8, Math.Max(8, screen.Width - label.Width - 8)), below ? drop.Y + away : drop.Y - away - label.Height);
    }

    /// <summary>The square of pixels round one, row by row; black beyond the edge of the screen.</summary>
    internal static int[] Around(BitmapSource picture, int x, int y, int across)
    {
        var all = new int[across * across];
        int left = x - across / 2, top = y - across / 2;
        var part = Int32Rect.Empty;
        int x0 = Math.Max(0, left), y0 = Math.Max(0, top), x1 = Math.Min(picture.PixelWidth, left + across), y1 = Math.Min(picture.PixelHeight, top + across);
        if (x1 <= x0 || y1 <= y0) return all;
        part = new Int32Rect(x0, y0, x1 - x0, y1 - y0);
        BitmapSource bgr = new CroppedBitmap(picture, part);
        if (bgr.Format != PixelFormats.Bgr32) bgr = new FormatConvertedBitmap(bgr, PixelFormats.Bgr32, null, 0);
        bgr.CopyPixels(new Int32Rect(0, 0, part.Width, part.Height), all, across * 4, (y0 - top) * across + (x0 - left));
        return all;
    }

    private void ShowKept()
    {
        var kept = ColourPick.Kept;
        _kept.Visibility = _reads.Visibility = kept.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (kept.Count == 0) return;
        _reads.Text = Lang.F($"On the last one {ColourName.Reads(_now, kept[^1])}");
        if (_kept.Children.Count == kept.Count) return;
        _kept.Children.Clear();
        foreach (var c in kept)
        {
            var dot = new Ellipse { Width = 16, Height = 16, Margin = new Thickness(2, 0, 2, 0), Fill = new SolidColorBrush(c), StrokeThickness = 1 };
            dot.SetResourceReference(Shape.StrokeProperty, "T.Stroke");
            _kept.Children.Add(dot);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (_done || p == _pointer) return;   // the arrow keys may have gone on from here
        _pointer = p;
        if (!IsActive) TakeFocus();   // over to another screen: the keys come along
        Aim(p);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        _zoom = Math.Clamp(_zoom + Math.Sign(e.Delta), 0, Zooms.Length - 1);
        Show(false);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Take();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        e.Handled = true;
        ColourPick.CloseAll();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var far = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
        switch (e.Key)
        {
            case Key.Escape: ColourPick.CloseAll(); break;
            case Key.Enter or Key.Space: Take(); break;
            case Key.Left: _x -= far; Show(true); break;
            case Key.Right: _x += far; Show(true); break;
            case Key.Up: _y -= far; Show(true); break;
            case Key.Down: _y += far; Show(true); break;
            case Key.F:
                Options.ColourFormat = ColourName.Next(Options.ColourFormat);
                Hub.Store.Save();
                Hint();
                Show(true);
                break;
            default: return;
        }
        e.Handled = true;
    }

    private async void Take()
    {
        if (_done || Shot is null || !_drop.IsVisible) return;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            if (ColourPick.Kept.Contains(_now) || ColourPick.Kept.Count >= ColourPick.Most) return;
            ColourPick.Kept.Add(_now);
            Show(false);
            Swell(0.86);
            return;
        }
        _done = true;
        var (text, colour) = (ColourPick.Lines(ColourPick.Kept, _now, Options.ColourFormat), _now);
        if (!await CaptureClipboard.CopyAsync(() => Clipboard.SetText(text), () => IsLoaded))
        {
            _done = false;
            if (IsLoaded) Say(Lang.T("Couldn't reach the clipboard — try again"));
            return;
        }
        if (Motion.Intensity > 0.01 && Hub.Island?.CapsuleOn(Mon.Device) is { } island) await FlyTo(PointFromScreen(island));
        if (IsLoaded) ColourPick.Copied(text, colour);
    }

    /// <summary>The drop closes over its colour and falls into the island.</summary>
    private Task FlyTo(Point island)
    {
        _label.Visibility = Visibility.Collapsed;
        Motion.To(_pixels, OpacityProperty, 0, 120);
        _aim.Visibility = Visibility.Collapsed;
        _drop.Children.Insert(1, new Ellipse { Fill = _colour, Margin = new Thickness(1) });
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Motion.To(_scale, p, 0.1, 380);
        Motion.To(_place, TranslateTransform.XProperty, island.X - Size / 2, 380);
        Motion.To(_place, TranslateTransform.YProperty, island.Y - Size / 2, 380);
        return Task.Delay(330);
    }
}
