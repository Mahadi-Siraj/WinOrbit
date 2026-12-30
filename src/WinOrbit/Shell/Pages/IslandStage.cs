using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;

namespace WinOrbit.Shell.Pages;

/// <summary>
/// A small island on the real wallpaper, drawn from the same numbers as the real one: the live preview over the Island and
/// Master pages, and every picture card. It moves on the island's own springs, so a change of motion can be seen here too.
/// </summary>
internal sealed class IslandStage : Grid
{
    internal enum Pose { Closed, Sound, Card, Open }
    internal static readonly string[] Poses = ["Closed", "Sound", "Card", Lang.Key("Open|not closed")];

    private static readonly DependencyProperty WideProperty = Moving("Wide", 200), TallProperty = Moving("Tall", 38),
        RoundProperty = Moving("Round", 19), ZoomProperty = Moving("Zoom", 1);
    private static DependencyProperty Moving(string name, double start) =>
        DependencyProperty.Register(name, typeof(double), typeof(IslandStage), new PropertyMetadata(start, (d, _) => ((IslandStage)d).Queue()));

    private readonly Func<IslandLook> _look;
    private readonly Func<string> _edge;
    private readonly double _size;
    private readonly bool _brief;
    private readonly Image _wall = new() { Stretch = Stretch.UniformToFill };
    private readonly Canvas _layer = new();
    private readonly GlassSurface _pill;
    private readonly Border _halo = new() { IsHitTestVisible = false }, _rim = new() { IsHitTestVisible = false };
    private readonly DayRing _day = new() { Visibility = Visibility.Collapsed };
    private readonly Grid _content = new() { ClipToBounds = true };
    private readonly DispatcherTimer _back = new();
    private ImageBrush? _slice;
    private ImageSource? _blurred;
    private IslandSettings _s = new();
    private bool _queued, _ink;

    private Pose _next;

    internal Pose Now { get; private set; }
    /// <summary>It shows something else now, also when it moved there by itself.</summary>
    internal event Action<Pose>? Posed;

    /// <param name="size">1 draws the island at its real size; the cards use less.</param>
    /// <param name="brief">A short island with only the time in it, so a card can draw it large enough to compare.</param>
    internal IslandStage(Func<IslandLook> look, Func<string> edge, double size = 1, bool brief = false)
    {
        _look = look; _edge = edge; _size = size; _brief = brief;
        ClipToBounds = true;
        IsHitTestVisible = false;
        _pill = new GlassSurface { RenderTransformOrigin = new Point(0.5, 0.5) };
        _pill.Content = new Grid { Children = { _rim, _day, _content } };
        Children.Add(new Border { Background = Brushes.Black });
        Children.Add(_wall);
        Children.Add(_layer);
        _layer.Children.Add(_halo);
        _layer.Children.Add(_pill);
        _back.Tick += (_, _) => { if (_next == Pose.Open) Play(); else Show(Pose.Closed); };
        Loaded += (_, _) => { Hub.Wallpaper.BackdropsChanged += Wallpaper; Hub.Theme.Applied += Refresh; Wallpaper(); };
        Unloaded += (_, _) => { Hub.Wallpaper.BackdropsChanged -= Wallpaper; Hub.Theme.Applied -= Refresh; _back.Stop(); };
        SizeChanged += (_, e) => { Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), 10, 10); if (e.HeightChanged && IsLoaded) Refresh(); Queue(); };
    }

    private void Wallpaper()
    {
        _wall.Source = Hub.Wallpaper.Preview(Monitors.Primary.Device);
        _blurred = Hub.Wallpaper.Backdrop(Monitors.Primary.Device);
        _slice = _blurred is null ? null : new ImageBrush(_blurred) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
        Refresh();
    }

    /// <summary>Read the look again and move to it.</summary>
    internal void Refresh() => To(Now, fill: true, IslandTuning.Feel(Read()), closing: false);

    internal void Show(Pose pose)
    {
        _back.Stop();
        var feel = IslandTuning.Feel(Read());
        To(pose, fill: pose != Now, feel, closing: pose == Pose.Closed);
    }

    /// <summary>Opens and closes once, so a motion can be judged. With motion reduced it shows the two states without moving.</summary>
    internal void Play()
    {
        Show(Pose.Open);
        Next(Pose.Closed, 1.1);
    }

    /// <summary>Plays once a slider has rested for a moment, instead of at every value it passes.</summary>
    internal void PlaySoon()
    {
        if (Motion.Still) return;
        if (Now != Pose.Closed) Show(Pose.Closed);
        Next(Pose.Open, 0.45);
    }

    private void Next(Pose pose, double seconds)
    {
        _back.Stop();
        _next = pose;
        _back.Interval = TimeSpan.FromSeconds(seconds);
        _back.Start();
    }

    private IslandSettings Read()
    {
        _s = new IslandSettings();
        _look().ApplyTo(_s, new GeneralSettings());
        return _s;
    }

    private void To(Pose pose, bool fill, IslandFeel feel, bool closing)
    {
        if (!Hub.Ready) return;
        var changed = pose != Now;
        Now = pose;
        var height = IslandTuning.Get(_s, "height");
        var real = Hub.Settings.Island;
        var (w, h, r, zoom) = pose switch
        {
            Pose.Sound => (252, height, height / 2, 1.0),
            Pose.Card => (290, 64, 32, 1.0),
            Pose.Open => (real.PanelWidth, real.PanelHeight, IslandTuning.PanelRadius(_s), 0.56),
            _ when _brief => (104, height, height / 2, 1.0),
            _ => (Math.Max(188, IslandTuning.Get(_s, "width")), height, height / 2, 1.0),
        };
        double time = closing ? feel.CloseResponse : pose == Pose.Open ? feel.MorphResponse : feel.OpenResponse, damping = closing ? feel.CloseDamping : pose == Pose.Open ? feel.MorphDamping : feel.OpenDamping;
        if (!IsLoaded) time = 0;
        foreach (var (size, to) in new[] { (WideProperty, w * _s.Scale), (TallProperty, h * _s.Scale), (RoundProperty, r * _s.Scale) })
            Springs.To(this, size, to, time, closing ? Springs.Within(damping, (double)GetValue(size) - to, to / 6) : damping);
        if (ActualHeight > 40) zoom = Math.Min(zoom, (ActualHeight / _size - 28) / (h * _s.Scale));   // it all has to fit
        Springs.To(this, ZoomProperty, zoom * _size, time, 1);
        Dress();
        if (fill || _content.Children.Count == 0) Fill(changed);
        Queue();
        if (changed) Posed?.Invoke(pose);
    }

    private void Dress()
    {
        var material = GlassSurface.Material(_s.Material);
        _pill.UseMaterial(material);
        _pill.SampleWallpaper = false;   // not the desktop behind this window: the slice of the picture under it
        _pill.Backdrop = material == "Glass" ? _slice : null;
        _pill.ShadowSize = IslandTuning.Get(_s, "shadow");
        _pill.Opacity = Math.Clamp(_s.Opacity, 0.3, 1);
        var black = material == "Black";
        if (black != _ink)
        {
            _ink = black;
            _pill.Resources.Clear();
            if (black) Widgets.WidgetWindow.PutInk(_pill.Resources, true);
        }
        var colours = RimColours(_s.Rim);
        _day.Visibility = _s.Rim == "Day" ? Visibility.Visible : Visibility.Collapsed;
        _rim.Visibility = colours.Length == 0 || _s.Rim == "Day" ? Visibility.Collapsed : Visibility.Visible;
        _halo.Visibility = colours.Length == 0 || !_s.RimGlow ? Visibility.Collapsed : Visibility.Visible;
        if (colours.Length == 0) return;
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        for (var i = 0; i < colours.Length; i++) brush.GradientStops.Add(new GradientStop(colours[i], (double)i / Math.Max(1, colours.Length - 1)));
        brush.Freeze();
        _rim.BorderBrush = _halo.BorderBrush = brush;
        if (_s.Rim == "Day")
        {
            _day.Look(_edge(), _s.Shape == "Notch", Math.Max(0.6, IslandTuning.Get(_s, "rim") * Math.Sqrt(_size)), colours[1]);
            _day.Tell(DayRing.Share(DateTime.Now.TimeOfDay));
        }
        _halo.Opacity = IslandTuning.Get(_s, "haloLight") / 100;
        if (_s.RimGlow) _halo.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = IslandTuning.Get(_s, "halo") * _size, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance };
    }

    private static Color[] RimColours(string id)
    {
        var rim = IslandWindow.Rims.FirstOrDefault(r => r.Id == id);
        if (rim.Id is null or "Glass") return [];
        if (rim.Colors.Length > 0) return [.. rim.Colors.Select(c => WinOrbit.Wallpaper.ColorMath.Parse(c))];
        var accent = Hub.Theme.Accent;
        return [WinOrbit.Wallpaper.ColorMath.Lerp(accent, Colors.White, 0.35), accent, WinOrbit.Wallpaper.ColorMath.Lerp(accent, Colors.Black, 0.25)];
    }

    private void Queue()
    {
        if (_queued) return;
        _queued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, Place);
    }

    /// <summary>Puts the glass at its edge for the size it has this frame, with the slice of wallpaper that lies under it.</summary>
    private void Place()
    {
        _queued = false;
        if (ActualWidth < 2 || ActualHeight < 2) return;
        double zoom = Math.Max(0.05, (double)GetValue(ZoomProperty)), w = Math.Max(8, (double)GetValue(WideProperty) * zoom), h = Math.Max(4, (double)GetValue(TallProperty) * zoom);
        var edge = IslandWindow.Edges.Contains(_edge()) ? _edge() : "Top";
        var gap = _s.Shape == "Notch" ? 0 : 12 * _size;
        var x = edge switch { "Left" => gap, "Right" => ActualWidth - w - gap, _ => (ActualWidth - w) / 2 };
        var y = edge switch { "Top" => gap, "Bottom" => ActualHeight - h - gap, _ => (ActualHeight - h) / 2 };
        var corners = IslandWindow.CornersFor(_s, Math.Max(0, (double)GetValue(RoundProperty) * zoom), edge);
        foreach (var e in new FrameworkElement[] { _pill, _halo }) { e.Width = w; e.Height = h; Canvas.SetLeft(e, x); Canvas.SetTop(e, y); }
        _pill.CornerRadius = _halo.CornerRadius = _rim.CornerRadius = _day.Corners = corners;
        _halo.BorderThickness = new Thickness(3 * _size);
        _rim.BorderThickness = new Thickness(Math.Max(0.6, IslandTuning.Get(_s, "rim") * Math.Sqrt(_size)));
        _content.LayoutTransform = Math.Abs(zoom - 1) < 0.001 ? Transform.Identity : new ScaleTransform(zoom, zoom);
        if (_slice is null || _blurred is null) return;
        double image = _blurred.Width / _blurred.Height, stage = ActualWidth / ActualHeight, vw = Math.Min(1, stage / image), vh = Math.Min(1, image / stage), vx = (1 - vw) / 2, vy = (1 - vh) / 2;
        _slice.Viewbox = new Rect(Math.Clamp(vx + x / ActualWidth * vw, 0, 1), Math.Clamp(vy + y / ActualHeight * vh, 0, 1), Math.Min(1, w / ActualWidth * vw), Math.Min(1, h / ActualHeight * vh));
    }

    // ----- what the little island shows -----

    private void Fill(bool fade)
    {
        _content.Children.Clear();
        if (_size < 0.4) return;   // too small to read
        var c = Now switch { Pose.Sound => Sound(), Pose.Card => Done(), Pose.Open => Player(), _ => Clock(!_brief) };
        _content.Children.Add(c);
        if (!fade || Motion.Still) return;
        c.Opacity = 0;
        Motion.To(c, OpacityProperty, 1, 220);
    }

    private static TextBlock Words(string text, double size, string brush = "T.Text", bool bold = true)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    private static Border Fill(string brush, double w, double h, double r)
    {
        var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(r) };
        b.SetResourceReference(Border.BackgroundProperty, brush);
        return b;
    }

    private static UIElement Clock(bool date)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        p.Children.Add(Words(DateTime.Now.ToString(Hub.Settings.General.Use24Hour ? "HH:mm" : "h:mm"), 14));
        if (date) p.Children.Add(Words(Fmt.On(DateTime.Now, "ddd d MMM"), 12.5, "T.Text2", false).With(t => t.Margin = new Thickness(10, 1, 0, 0)));
        return p;
    }

    private static UIElement Sound()
    {
        var g = Ui.Grid("auto,*,auto");
        g.Margin = new Thickness(16, 0, 16, 0);
        g.Children.Add(Ui.Icon(Glyph.Volume, 15, "T.Own.sound"));
        g.Children.Add(new Grid
        {
            Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
            Children = { Fill("T.Track", double.NaN, 5, 2.5), Fill("T.Own.sound", 92, 5, 2.5).With(b => b.HorizontalAlignment = HorizontalAlignment.Left) }
        }.At(0, 1));
        g.Children.Add(Words("62", 13).At(0, 2));
        return g;
    }

    private static UIElement Done()
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        p.Children.Add(new Grid { Children = { Fill("T.Card", 40, 40, 13), Ui.Icon(Glyph.Check, 17, "T.Good").With(i => i.HorizontalAlignment = HorizontalAlignment.Center) } });
        var words = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Words(Lang.T("Timer finished"), 14));
        words.Children.Add(Words(Lang.T("25 minutes"), 12, "T.Text2", false));
        p.Children.Add(words);
        return p;
    }

    private static UIElement Player()
    {
        var g = Ui.Grid("auto,*");
        g.Margin = new Thickness(26);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(new Grid { Children = { Fill("T.Own.music", 112, 112, 19), Ui.Icon(Glyph.Music, 40, "T.OnAccent").With(i => i.HorizontalAlignment = HorizontalAlignment.Center) } });
        var right = new StackPanel { Margin = new Thickness(22, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(Words(Lang.T("Your song"), 24));
        right.Children.Add(Words(Lang.T("Your artist"), 17, "T.Text2", false).With(t => t.Margin = new Thickness(0, 4, 0, 18)));
        right.Children.Add(new Grid { Children = { Fill("T.Track", double.NaN, 7, 3.5), Fill("T.Accent", 110, 7, 3.5).With(b => b.HorizontalAlignment = HorizontalAlignment.Left) } });
        g.Children.Add(right.At(0, 1));
        return g;
    }
}

/// <summary>A choice shown as a picture of itself. The chosen one has a frame and a tick, so it doesn't rest on colour alone.</summary>
internal sealed class PictureTile : RadioButton
{
    internal PictureTile(FrameworkElement picture, string name, string about, string group, bool chosen, Action choose, Action? again = null, Action? move = null, double width = 132)
    {
        (name, about) = (Lang.T(name), Lang.T(about));
        SetResourceReference(StyleProperty, "PictureChoice");
        GroupName = group;
        IsChecked = chosen;
        Margin = new Thickness(0, 0, 4, 4);
        AutomationProperties.SetName(this, name);
        AutomationProperties.SetHelpText(this, about);
        picture.Width = width;
        (Content, var mark) = Body(picture, name, about, width, 6);
        void Mark() => mark.Visibility = IsChecked == true ? Visibility.Visible : Visibility.Hidden;
        Mark();
        Checked += (_, _) => { Mark(); if (!_quiet) choose(); };
        Unchecked += (_, _) => Mark();
        Click += (_, _) => again?.Invoke();
        if (move is null) return;
        MouseEnter += (_, _) => move();
        GotKeyboardFocus += (_, _) => move();
    }

    /// <summary>A tile's picture over its name, with the tick beside it, and a line about it where there is one.</summary>
    internal static (StackPanel Stack, TextBlock Mark) Body(FrameworkElement picture, string name, string about, double width, double above)
    {
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, above, 0, 0) };
        title.Children.Add(Ui.Text(name, "Text.Body", 13, FontWeights.SemiBold));
        var mark = Ui.Icon(Glyph.Check, 11, "T.Accent").With(t => { t.Margin = new Thickness(7, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; });
        title.Children.Add(mark);
        var stack = new StackPanel { Width = width };
        stack.Children.Add(picture);
        stack.Children.Add(title);
        if (about.Length > 0) stack.Children.Add(Ui.Text(about, "Text.Caption", 11.5).With(t => t.Margin = new Thickness(2, 1, 0, 0)));
        return (stack, mark);
    }

    private bool _quiet;

    /// <summary>Follow a choice made somewhere else (undo) without making it again.</summary>
    internal void Follow(bool chosen) { _quiet = true; IsChecked = chosen; _quiet = false; }
}

/// <summary>What the Island and Master pages share: one undo history, the live stage and the bar under it.</summary>
internal static class LookDesk
{
    private static readonly LookHistory History = new();
    private static IslandLook? _start, _left;
    /// <summary>The look changed, by a control or by undo.</summary>
    internal static event Action? Changed;

    private static IslandSettings S => Hub.Settings.Island;
    private static GeneralSettings G => Hub.Settings.General;
    internal static IslandLook Now => IslandLook.Of(S, G);

    internal static void Change(string what, Action change)
    {
        _start ??= Now;
        CatchUp();
        History.Before(Now, what, DateTime.UtcNow);
        Apply(change);
    }

    /// <summary>A look changed somewhere else since the last step here is a step of its own, so undo never takes it back unseen.</summary>
    private static void CatchUp()
    {
        if (_left is { } left && !left.Same(Now)) History.Before(left, "elsewhere", DateTime.UtcNow);
    }

    /// <summary>Another desktop, a backup or a reset brought its own look: nothing from before it can be undone.</summary>
    internal static void Forget()
    {
        History.Clear();
        _start = _left = null;
        _comparing = false;
        Changed?.Invoke();
    }

    /// <summary>Something beside the look changed (the edge): save it and let the previews follow. Undo doesn't cover it.</summary>
    internal static void Moved() => Apply(() => { });

    internal static void Use(IslandLook look) => Change("look:" + look.Name, () => look.ApplyTo(S, G));

    private static void Apply(Action change, bool keep = true)
    {
        var colours = G.SubjectColours.ToDictionary();
        change();
        if (keep) { _left = Now; Hub.Store.Save(); }
        // Rebuilding the theme's colours is the slow part, so a slider that moves no colour skips it.
        if (colours.Count != G.SubjectColours.Count || G.SubjectColours.Any(c => colours.GetValueOrDefault(c.Key) != c.Value)) Hub.Theme.Apply();
        Hub.Island.Apply();
        Changed?.Invoke();
    }

    /// <summary>The preview, what it shows, and undo, redo and compare.</summary>
    internal static UIElement Stage(out IslandStage stage)
    {
        var s = stage = new IslandStage(() => Now, () => S.Edge) { Height = 150 };
        AutomationProperties.SetName(s, Lang.T("Preview of your island"));
        var pose = Kit.Segmented(IslandStage.Poses, 0, i => s.Show((IslandStage.Pose)i), "What the preview shows");
        var segments = ((Panel)pose.Child).Children.OfType<Panel>().SelectMany(p => p.Children.OfType<RadioButton>()).ToArray();
        s.Posed += p => segments[(int)p].IsChecked = true;
        var undo = Kit.Btn("Undo", () => Step(History.Undo), Glyph.Undo, tooltip: "Take back the last change of look");
        var redo = Kit.Btn("Redo", () => Step(History.Redo), Glyph.Redo, tooltip: "Put it back");
        var compare = Compare();
        void Say() { undo.IsEnabled = History.CanUndo; redo.IsEnabled = History.CanRedo; compare.IsEnabled = _start is { } a && !a.Same(Now); }
        void Follow() { s.Refresh(); if (!_comparing) Say(); }
        Say();
        var right = Kit.WrapButtons(undo, redo, compare);
        var bar = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        bar.Children.Add(pose.With(p => p.Margin = new Thickness(0, 0, 14, 8)));
        bar.Children.Add(right);
        var all = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        all.Children.Add(s);
        all.Children.Add(bar);
        // In a short window the controls need the room more than the picture does.
        void Fit(object? _, SizeChangedEventArgs? e) => s.Height = Math.Clamp((Window.GetWindow(all)?.ActualHeight ?? 780) * 0.2, 90, 200);
        Window? window = null;
        all.Loaded += (_, _) => { Changed += Follow; Follow(); window = Window.GetWindow(all); if (window is not null) window.SizeChanged += Fit; Fit(null, null); };
        all.Unloaded += (_, _) => { Changed -= Follow; if (window is not null) window.SizeChanged -= Fit; };
        return all;
    }

    private static void Step(Func<IslandLook, IslandLook?> move)
    {
        CatchUp();
        if (move(Now) is { } look) Apply(() => look.ApplyTo(S, G));
    }

    private static bool _comparing;

    /// <summary>Held down, by pointer or Space, it shows the look from before the first change; let go and the new one is back.</summary>
    private static Button Compare()
    {
        var b = Kit.Btn("Hold to compare", () => { }, Glyph.View, tooltip: "Hold it down to see how the island looked before you started changing it");
        IslandLook? mine = null;
        IslandSettings? of = null;
        void Pressed(object? sender, EventArgs e)
        {
            if (b.IsPressed && mine is null && _start is { } start)
            {
                mine = Now; of = S; _comparing = true;
                Apply(() => start.ApplyTo(S, G), keep: false);
            }
            else if (!b.IsPressed && mine is { } back)
            {
                mine = null; _comparing = false;
                Apply(() => back.ApplyTo(S, G));
            }
        }
        // The descriptor keeps whatever listens to it alive, so it only listens while the button is on screen.
        var press = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, typeof(Button));
        b.Loaded += (_, _) => { press.RemoveValueChanged(b, Pressed); press.AddValueChanged(b, Pressed); };
        b.Unloaded += (_, _) =>
        {
            press.RemoveValueChanged(b, Pressed);
            if (mine is not { } back) return;
            mine = null; _comparing = false;   // the page went away under the finger
            if (ReferenceEquals(of, S)) Apply(() => back.ApplyTo(S, G));   // else another profile is on, with a look of its own
        };
        return b;
    }
}
