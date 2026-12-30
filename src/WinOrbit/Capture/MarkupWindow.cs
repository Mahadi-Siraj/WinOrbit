using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>
/// "Mark up": the picture just taken, with a few things to put on it, and glass to hide what others shouldn't see.
/// Done copies the finished picture and hands it on like any other screenshot; the first one stays as it was.
/// </summary>
internal sealed class MarkupWindow : Window
{
    private const int MaxSide = 7680;   // an 8K screen; anything larger is a photo, and is brought down to this
    private static readonly (MarkKind Kind, string Name, string Tip, Key Key, string Icon)[] Tools =
    [
        (MarkKind.Hide, Lang.T("Hide"), Lang.T("Drag over what nobody should see (H)"), Key.H, "M3.5 12 C6 7.8 9 6 12 6 C15 6 18 7.8 20.5 12 C18 16.2 15 18 12 18 C9 18 6 16.2 3.5 12 Z M5 19.5 L19 4.5"),
        (MarkKind.Arrow, Lang.T("Arrow"), Lang.T("Drag from the tail to the point (A)"), Key.A, "M5 19 L18.5 5.5 M9.5 5.5 H18.5 V14.5"),
        (MarkKind.Box, Lang.T("Box"), Lang.T("Drag a box (B)"), Key.B, "M4 8 A2.5 2.5 0 0 1 6.5 5.5 H17.5 A2.5 2.5 0 0 1 20 8 V16 A2.5 2.5 0 0 1 17.5 18.5 H6.5 A2.5 2.5 0 0 1 4 16 Z"),
        (MarkKind.Pen, Lang.T("Pen"), Lang.T("Draw freely (P)"), Key.P, "M4 17 C7 8 10 8 11 13 C12 18 15 17 20 7"),
        (MarkKind.Marker, Lang.T("Marker"), Lang.T("Draw over words (M)"), Key.M, "M5 19.5 H19 M8 15.5 L15.5 5 L19 7.6 L11.6 16 H8 Z"),
        (MarkKind.Number, Lang.T("Number"), Lang.T("Click to place 1, 2, 3 (N)"), Key.N, "M12 20 A8 8 0 1 0 12 4 A8 8 0 1 0 12 20 Z M10.4 9.6 L12.5 8.4 V15.6"),
        (MarkKind.Text, Lang.T("Text"), Lang.T("Click and type (T)"), Key.T, "M5 6 H19 M12 6 V19 M9 19 H15"),
    ];
    private static readonly string Quiet = Lang.T("Drag, click or draw on the picture · Ctrl+Z takes back · Enter when you are done");

    private readonly BitmapSource _picture;
    private readonly double _thick;
    private readonly Grid _sheet;
    private readonly MarkLayer _layer;
    private readonly Canvas _typing = new();
    private readonly TextBlock _hint;
    private readonly Button _undoButton, _hideButton;
    private readonly List<(MarkKind Kind, RadioButton Button)> _tools = new();
    private readonly List<(Color Colour, RadioButton Button)> _colours = new();
    private readonly Stack<IReadOnlyList<Mark>> _before = new(), _after = new();
    private IReadOnlyList<Mark> _marks = [];
    private MarkKind _tool = MarkKind.Hide;
    private Color _colour = Markup.Colours[0].Colour;
    private List<Point>? _drag;
    private TextBox? _box;
    private bool _finished, _looking, _tabbed;
    private Button _done = null!;

    /// <summary>Open a picture file, such as a screenshot the island has just shown.</summary>
    internal static async void Open(string path)
    {
        try
        {
            var picture = await Task.Run(() => FileShelf.Load(path, MaxSide));
            Open(picture, fromFile: true);
        }
        catch (Exception ex)
        {
            Log.Warn("Mark up: couldn't open the picture — " + ex.GetType().Name);
            Dialogs.Message("Couldn’t open the picture", "It may have been moved or deleted, or another app is still writing it.");
        }
    }

    /// <summary>A cut-out of the frozen screens keeps all of them in memory, with everything on them: this takes its own copy.</summary>
    internal static void OpenCopy(BitmapSource picture)
    {
        var own = new WriteableBitmap(picture);
        own.Freeze();
        Open(own);
    }

    private static void Open(BitmapSource picture, bool fromFile = false)
    {
        var w = new MarkupWindow(picture, fromFile);
        w.Show();
        w.Activate();
    }

    internal MarkupWindow(BitmapSource picture, bool fromFile)
    {
        (_picture, _fromFile) = (picture, fromFile);
        int w = picture.PixelWidth, h = picture.PixelHeight;
        _thick = Markup.Thick(w, h);
        Title = Lang.T("Mark up the screenshot");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanMinimize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "F.Family");
        SetResourceReference(ForegroundProperty, "T.Text");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        var image = new Image { Source = picture, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        _layer = new MarkLayer(_thick) { IsHitTestVisible = false };
        // The sheet is as large as the picture and drawn smaller, so everything on it is in the picture's own pixels.
        _sheet = new Grid { Width = w, Height = h, ClipToBounds = true, Background = Brushes.Transparent, Cursor = Cursors.Cross, Children = { image, _layer, _typing } };
        AutomationProperties.SetName(_sheet, Lang.T("The screenshot"));
        // The window opens in the middle of the screen the pointer is on.
        Native.GetCursorPos(out var at);
        FitTo(Monitors.FromPoint(at.X, at.Y));
        DpiChanged += (_, _) => FitTo(Monitors.FromWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle));
        var frame = new Border { Child = _sheet, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center };
        frame.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");

        var tools = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var t in Tools)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.LineIcon(t.Icon, 17, "T.Text", 1.8), Ui.Text(t.Name, "Text.Body", 12.5, FontWeights.SemiBold, "T.Text").With(x => { x.Margin = new Thickness(7, 0, 0, 0); x.VerticalAlignment = VerticalAlignment.Center; }) } };
            var (holder, b) = Choice(row, t.Name, t.Tip, "tool", new Thickness(9, 6, 11, 6), 13);
            b.Checked += (_, _) => { _tool = t.Kind; EndText(true); };
            _tools.Add((t.Kind, b));
            tools.Children.Add(holder);
        }

        var second = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var (name, colour) in Markup.Colours)
        {
            var dot = new Ellipse { Width = 16, Height = 16, Fill = new SolidColorBrush(colour), StrokeThickness = 1 };
            dot.SetResourceReference(Shape.StrokeProperty, "T.Stroke");
            var (holder, b) = Choice(dot, name, name, "colour", new Thickness(5), 15);
            b.Checked += (_, _) => _colour = colour;
            _colours.Add((colour, b));
            second.Children.Add(holder);
        }
        _hideButton = Plain(Lang.T("Hide private details"), Lang.T("Looks for email addresses, phone and card numbers, passwords and keys in the picture and hides them"));
        _hideButton.Margin = new Thickness(12, 0, 0, 0);
        _hideButton.Click += async (_, _) => await HidePrivate();
        _undoButton = Plain(Lang.T("Undo"), Lang.T("Takes the last mark back (Ctrl+Z)"));
        _undoButton.IsEnabled = false;
        _undoButton.Click += (_, _) => Undo();
        var cancel = Plain(Lang.T("Cancel"), Lang.T(fromFile ? "Closes without keeping the marks (Esc)" : "Keeps the plain screenshot, without the marks (Esc)"));
        cancel.Click += (_, _) => Leave();
        var done = _done = Plain(Lang.T("Done"), Lang.T("Copies the finished picture (Enter)"));
        done.SetResourceReference(StyleProperty, "Button.Accent");
        done.Click += (_, _) => Finish();
        foreach (var b in new[] { _hideButton, _undoButton, cancel, done }) second.Children.Add(b);

        _hint = Ui.Text(fromFile ? Lang.T("The finished picture is a new one. The first screenshot stays in its folder as it was.") : Quiet, "Text.Caption", 12, null, "T.Text2");
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.TextAlignment = TextAlignment.Center;
        _hint.Margin = new Thickness(0, 10, 0, 0);
        AutomationProperties.SetLiveSetting(_hint, AutomationLiveSetting.Polite);

        var card = new GlassSurface { Margin = new Thickness(30), CornerRadius = new CornerRadius(22), SampleWallpaper = true, AllowLive = false, ShadowSize = 34 };
        var frost = new Border { CornerRadius = new CornerRadius(22), IsHitTestVisible = false };
        frost.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
        card.Content = new Grid { Children = { frost, new StackPanel { Margin = new Thickness(22, 22, 22, 16), MinWidth = 640, Children = { frame, tools, second, _hint } } } };
        Content = card;
        card.MouseLeftButtonDown += (_, e) => { if (!e.Handled && e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch (InvalidOperationException) { /* let go in the meantime */ } } };
        Loaded += (_, _) => Motion.Enter(card, 14, 260);
        Closed += (_, _) =>
        {
            // A frozen 4K screen is a large picture: give its memory back.
            App.TrimMemorySoon();
        };

        _sheet.MouseLeftButtonDown += Down;
        _sheet.MouseMove += Moved;
        _sheet.MouseLeftButtonUp += Up;
        _sheet.LostMouseCapture += (_, _) => { if (_drag is not null) { _drag = null; _layer.Show(_marks, null); } };
        PreviewMouseDown += (_, _) => _tabbed = false;
        _tools[0].Button.IsChecked = true;
        _colours[0].Button.IsChecked = true;
    }

    private void FitTo(MonitorInfo screen)
    {
        var fit = Fit(_sheet.Width, _sheet.Height, screen.Work.Width / screen.Scale - 120, screen.Work.Height / screen.Scale - 250, screen.Scale);
        _sheet.LayoutTransform = new ScaleTransform(fit, fit);
    }

    /// <summary>How much smaller (or, for a tiny cut-out, larger) the picture is drawn, in DIPs per pixel.</summary>
    internal static double Fit(double width, double height, double roomX, double roomY, double dpi)
    {
        var most = Math.Min(Math.Max(100, roomX) / width, Math.Max(100, roomY) / height);
        var own = 1 / dpi;
        var small = Math.Max(width, height) * own < 320;
        return Math.Min(most, small ? own * 2 : own);
    }

    private static Button Plain(string text, string tip) => new() { Content = text, ToolTip = tip, MinWidth = 0, Padding = new Thickness(14, 0, 14, 0), Height = 32, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

    /// <summary>One of several to choose from, tinted while it is the one.</summary>
    private static (Border Holder, RadioButton Button) Choice(FrameworkElement content, string name, string tip, string group, Thickness padding, double round)
    {
        var b = new RadioButton { Content = content, GroupName = group, ToolTip = tip, Padding = padding };
        b.SetResourceReference(StyleProperty, "Segment");
        AutomationProperties.SetName(b, name);
        var holder = new Border { CornerRadius = new CornerRadius(round), BorderThickness = new Thickness(1.5), BorderBrush = Brushes.Transparent, Margin = new Thickness(1, 0, 1, 0), Child = b };
        b.Checked += (_, _) => { holder.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft"); holder.SetResourceReference(Border.BorderBrushProperty, "T.Accent"); };
        b.Unchecked += (_, _) => { holder.Background = Brushes.Transparent; holder.BorderBrush = Brushes.Transparent; };
        return (holder, b);
    }

    // ------------------------------------------------------------------ drawing

    private Point At(MouseEventArgs e)
    {
        var p = e.GetPosition(_sheet);
        return new Point(Math.Clamp(p.X, 0, _sheet.Width), Math.Clamp(p.Y, 0, _sheet.Height));
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var typing = _box is not null;
        EndText(true);
        var p = At(e);
        if (_tool == MarkKind.Text) { if (!typing) StartText(p); return; }   // a click beside the words only finishes them
        if (_tool == MarkKind.Number) { Add(new Mark(MarkKind.Number, _colour, [p])); return; }
        _drag = [p];
        _sheet.CaptureMouse();
    }

    private void Moved(object sender, MouseEventArgs e)
    {
        if (_drag is null) return;
        Drag(_drag, _tool, At(e), (Keyboard.Modifiers & ModifierKeys.Shift) != 0, _thick);
        _layer.Show(_marks, new Mark(_tool, _colour, _drag));
    }

    /// <summary>Take the next point of a drag: a freehand line keeps them all, a shape only its two ends.</summary>
    internal static void Drag(List<Point> drag, MarkKind tool, Point p, bool straight, double thick)
    {
        if (tool is MarkKind.Pen or MarkKind.Marker && !straight)
        {
            if ((p - drag[^1]).Length >= thick * 0.6) drag.Add(p);
            return;
        }
        if (straight && tool is MarkKind.Arrow or MarkKind.Pen or MarkKind.Marker)
            p = Math.Abs(p.X - drag[0].X) >= Math.Abs(p.Y - drag[0].Y) ? new Point(p.X, drag[0].Y) : new Point(drag[0].X, p.Y);
        if (drag.Count > 1) drag.RemoveRange(1, drag.Count - 1);
        drag.Add(p);
    }

    private void Up(object sender, MouseButtonEventArgs e)
    {
        if (_drag is not { } drag) return;
        _drag = null;
        _sheet.ReleaseMouseCapture();
        if (Finished(_picture, _tool, _colour, drag, _thick) is { } mark) Add(mark);
        else _layer.Show(_marks, null);
    }

    /// <summary>The mark a drag makes, or null when it was too small to mean anything.</summary>
    internal static Mark? Finished(BitmapSource picture, MarkKind tool, Color colour, IReadOnlyList<Point> drag, double thick)
    {
        var mark = new Mark(tool, colour, drag);
        // The marker has flat ends: a mere click would leave a sliver nobody sees. The pen's click is a dot.
        if (tool == MarkKind.Marker && drag.All(p => (p - drag[0]).Length < thick * 0.6)) return null;
        if (tool is MarkKind.Pen or MarkKind.Marker) return mark;
        if (drag.Count < 2) return null;
        if (tool == MarkKind.Arrow) return (mark.To - mark.From).Length < thick * 3 ? null : mark;
        if (mark.Area.Width < 4 || mark.Area.Height < 4) return null;
        return tool == MarkKind.Hide ? Hidden(picture, mark.Area) : mark;
    }

    internal static Mark? Hidden(BitmapSource picture, Rect area)
    {
        var px = Markup.Pixels(area, picture.PixelWidth, picture.PixelHeight);
        if (px.Width < 1 || px.Height < 1) return null;
        return new Mark(MarkKind.Hide, Colors.Gray, [new Point(px.X, px.Y), new Point(px.X + px.Width, px.Y + px.Height)]) { Frost = Markup.Frost(picture, px) };
    }

    // ------------------------------------------------------------------ steps back and forth

    private void Add(params Mark[] marks) => Set([.. _marks, .. marks]);

    private void Set(IReadOnlyList<Mark> marks)
    {
        _before.Push(_marks);
        _after.Clear();
        Show(marks);
    }

    private void Undo()
    {
        if (_box is not null) { EndText(false); return; }
        if (_before.Count == 0) return;
        _after.Push(_marks);
        Show(_before.Pop());
    }

    private void Redo()
    {
        if (_after.Count == 0) return;
        _before.Push(_marks);
        Show(_after.Pop());
    }

    private void Show(IReadOnlyList<Mark> marks)
    {
        _marks = marks;
        _undoButton.IsEnabled = _before.Count > 0;
        _layer.Show(_marks, null);
        Tell(Quiet);
    }

    private void Tell(string text)
    {
        if (_hint.Text == text) return;
        _hint.Text = text;
        System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(_hint)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    // ------------------------------------------------------------------ words

    private void StartText(Point p)
    {
        var box = new TextBox { MinWidth = _thick * 14, FontSize = Markup.TextSize(_thick), FontWeight = FontWeights.SemiBold, Padding = new Thickness(_thick * 1.6, _thick * 0.9, _thick * 1.6, _thick * 0.9), MaxLength = 200, BorderThickness = new Thickness(Math.Max(1, _thick * 0.4)) };
        box.SetResourceReference(StyleProperty, "TextBox.Bare");
        box.Background = new SolidColorBrush(_colour);
        box.Foreground = box.CaretBrush = new SolidColorBrush(SurfaceTokens.OnAccent(_colour));
        AutomationProperties.SetName(box, Lang.T("Words on the picture"));
        Canvas.SetLeft(box, p.X);
        Canvas.SetTop(box, p.Y);
        _box = box;
        _typing.Children.Add(box);
        box.Loaded += (_, _) => box.Focus();
        box.LostKeyboardFocus += (_, _) => { if (IsActive) EndText(true); };   // another app in front may be where the words come from
        Tell(Lang.T("Type, then Enter · Esc drops the words"));
    }

    private void EndText(bool keep)
    {
        if (_box is not { } box) return;
        _box = null;
        _typing.Children.Remove(box);
        var text = box.Text.Trim();
        if (keep && text.Length > 0) Add(new Mark(MarkKind.Text, ((SolidColorBrush)box.Background).Color, [new Point(Canvas.GetLeft(box), Canvas.GetTop(box))], text));
        else Tell(Quiet);
    }

    // ------------------------------------------------------------------ private details

    private async Task HidePrivate()
    {
        EndText(true);
        _looking = true;
        _hideButton.IsEnabled = _done.IsEnabled = false;   // a picture that is done now would leave with nothing hidden
        Tell(Lang.T("Looking for private details…"));
        var (outcome, lines) = await PictureText.ReadLinesAsync(_picture, Int32Rect.Empty, ScreenText.CloseReadScale(_picture.PixelWidth, _picture.PixelHeight, PictureText.MaxSide));
        _looking = false;
        if (!IsLoaded || _finished) return;
        _hideButton.IsEnabled = _done.IsEnabled = true;
        if (outcome == PictureText.Outcome.NoLanguage) { Tell(Lang.T("Windows has no text-recognition language. Add one in Settings › Time & language, or drag with Hide.")); return; }
        if (outcome == PictureText.Outcome.Failed) { Tell(Lang.T("Couldn’t read the picture. Drag with Hide over what nobody should see.")); return; }
        var boxes = NotYetHidden(PrivateBits.Find(lines, _picture), _marks, _picture.PixelWidth, _picture.PixelHeight);
        var hidden = boxes.Select(b => Hidden(_picture, b)).OfType<Mark>().ToArray();
        if (hidden.Length > 0) Add(hidden);
        Tell(hidden.Length switch
        {
            0 => Lang.T("Found nothing that looks private. Names, faces and pictures aren’t looked for, so check the rest yourself."),
            1 => Lang.T("Hid 1 private detail. It can miss some, so look the rest over."),
            var n => Lang.F($"Hid {n} private details. It can miss some, so look the rest over."),
        });
    }

    /// <summary>
    /// The found boxes no Hide mark covers yet. A box by the edge reaches outside the picture and a stored mark never
    /// does, so only what is inside is compared.
    /// </summary>
    internal static List<Rect> NotYetHidden(IEnumerable<Rect> found, IReadOnlyList<Mark> marks, int width, int height) =>
        [.. found.Select(b => Rect.Intersect(b, new Rect(0, 0, width, height)))
            .Where(b => !b.IsEmpty && !marks.Any(m => m.Kind == MarkKind.Hide && m.Area.Contains(b)))];

    // ------------------------------------------------------------------ keys, done, away

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (_box is not null)
        {
            if (e.Key == Key.Enter) EndText(true);
            else if (e.Key == Key.Escape) EndText(false);
            else return;
            e.Handled = true;
            return;
        }
        switch (e.Key)
        {
            case Key.Escape: Leave(); break;
            case Key.Tab: _tabbed = true; return;
            // A button that was clicked still has the focus; only one reached with Tab is pressed again.
            case Key.Enter when !(_tabbed && Keyboard.FocusedElement is Button): if (!e.IsRepeat) Finish(); break;
            case Key.C or Key.S when ctrl: Finish(); break;
            case Key.Z when ctrl && (Keyboard.Modifiers & ModifierKeys.Shift) != 0: Redo(); break;
            case Key.Z when ctrl: Undo(); break;
            case Key.Y when ctrl: Redo(); break;
            default:
                if (Keyboard.Modifiers != ModifierKeys.None || Array.FindIndex(Tools, t => t.Key == e.Key) is not (>= 0 and var tool)) return;
                _tools[tool].Button.IsChecked = true;
                break;
        }
        e.Handled = true;
    }

    private void Leave() => Close();
    private readonly bool _fromFile;

    /// <summary>Without marks it is still a screenshot, and what it shows may be gone from the screen.</summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (!_finished && !_fromFile && !App.Exiting) ScreenCapture.FinishPhoto(_picture);
    }

    /// <summary>However it is closed, marks aren't thrown away without a question.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_finished || _marks.Count == 0 || App.Exiting) return;
        if (!Dialogs.Confirm("Drop the marks?", "The marks on this picture aren’t kept anywhere.", "Drop them", "Go on marking")) e.Cancel = true;
    }

    private void Finish()
    {
        if (_finished) return;
        if (_looking) { Tell(Lang.T("Still looking for private details…")); return; }
        EndText(true);
        _finished = true;
        var done = _marks.Count == 0 ? _picture : Markup.Render(_picture, _marks);
        Close();
        ScreenCapture.FinishPhoto(done);
    }

    /// <summary>The marks and the one being made, drawn in one pass.</summary>
    private sealed class MarkLayer(double thick) : FrameworkElement
    {
        private IReadOnlyList<Mark> _marks = [];
        private Mark? _now;

        public void Show(IReadOnlyList<Mark> marks, Mark? now) { (_marks, _now) = (marks, now); InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            if (_now is null) { Markup.Draw(dc, _marks, thick); return; }
            Markup.Draw(dc, [.. _marks, _now], thick);
            if (_now.Kind != MarkKind.Hide) return;
            var line = new Pen(new SolidColorBrush(Colors.White), Math.Max(1.5, thick * 0.4));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xB0, 0x80, 0x86, 0x90)), line, _now.Area);
        }
    }
}
