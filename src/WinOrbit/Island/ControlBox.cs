using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// One control's place on the Control Centre's grid. Day to day it is only a frame round the control. While you edit, it
/// takes the pointer and the keyboard instead: drag it to move it, pull its corner to change its size, press the minus
/// to take it out. It says what was asked for; the island decides what comes of it (IslandWindow.ControlEdit.cs).
/// </summary>
internal sealed class ControlBox : Grid
{
    private readonly TranslateTransform _shift = new();
    private readonly ScaleTransform _scale = new(1, 1);
    private FrameworkElement? _content;
    private bool _contentFocusable;
    private Cover? _cover;

    internal string Id { get; }
    internal Placed Place { get; private set; }

    internal ControlBox(string id)
    {
        Id = id;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _scale, _shift } };
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Local);
        SizeChanged += (_, _) => Shape();
        GotKeyboardFocus += (_, e) => { if (_cover is not null && e.NewFocus == this) Picked?.Invoke(); };
        KeyDown += OnKey;
    }

    /// <summary>Stands on these units from now on; the tab key follows the reading order.</summary>
    internal void Put(Placed place)
    {
        Place = place;
        this.At(place.Row * 2, place.Column * 2);
        SetRowSpan(this, place.Tall * 2 - 1);
        SetColumnSpan(this, place.Wide * 2 - 1);
        KeyboardNavigation.SetTabIndex(this, place.Row * ControlLayout.Columns + place.Column);
        Name();
    }

    internal void Fill(FrameworkElement content)
    {
        if (_content is QuickSwitch before && content is QuickSwitch now) now.Follow(before);
        Children.Remove(_content);
        Children.Insert(0, _content = content);
        _contentFocusable = content.Focusable;
        Rest();
    }

    internal void Intro(int index)
    {
        if (_content is QuickSwitch s) s.Intro(index);
        else if (_content is PillSlider p) p.Intro(index);
        else QuickIntro.Play(this, _scale, index);
    }

    /// <summary>It already stands in its new place; let it be seen to travel there.</summary>
    internal void Slide(Vector from)
    {
        Springs.From(_shift, TranslateTransform.XProperty, _shift.X + from.X, 0, 0.34, 0.82);
        Springs.From(_shift, TranslateTransform.YProperty, _shift.Y + from.Y, 0, 0.34, 0.82);
    }

    /// <summary>In the hand: off its place by this much, with no lag at all.</summary>
    internal void Carry(Vector off)
    {
        Springs.Stop(_shift, TranslateTransform.XProperty);
        Springs.Stop(_shift, TranslateTransform.YProperty);
        (_shift.X, _shift.Y) = (off.X, off.Y);
    }

    private void Lift(bool up)
    {
        Panel.SetZIndex(this, up ? 10 : 0);
        Springs.Scale(_scale, up ? 1.04 : 1, 0.26, 0.8);
        Motion.To(this, OpacityProperty, up ? 0.92 : 1, 120);
    }

    // ------------------------------------------------------------------ while editing

    internal event Action? Picked, Dropped, LetGo, NextSize, Removed;
    /// <summary>Dragged this far from where it was taken.</summary>
    internal event Action<Vector>? Carried;
    /// <summary>Its corner has been pulled to make it this wide and tall.</summary>
    internal event Action<Size>? Pulled;
    /// <summary>An arrow key: this many rows and columns.</summary>
    internal event Action<int, int>? Stepped;

    private sealed class Cover(Border frame, Button minus, Border corner)
    {
        internal Border Frame => frame;
        internal Button Minus => minus;
        internal Border Corner => corner;
        internal bool Picked;
    }

    internal bool Editing => _cover is not null;

    internal void Edit(bool on)
    {
        if (on == Editing) return;
        Focusable = on;
        FocusVisualStyle = null;   // the frame shows which one is picked
        if (on)
        {
            var frame = new Border { Background = Brushes.Transparent, BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Margin = new Thickness(-3), Cursor = Cursors.SizeAll };
            var minus = Ui.IconButton("", "Remove", () => Removed?.Invoke(), 20);
            (minus.HorizontalAlignment, minus.VerticalAlignment, minus.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(-6));
            (minus.IsTabStop, minus.Focusable, minus.Template) = (false, false, MinusLook);
            var corner = new Border
            {
                Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Brushes.White, BorderThickness = new Thickness(3), Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-4), Cursor = Cursors.SizeNWSE,
            };
            corner.SetResourceReference(Border.BorderBrushProperty, "T.Accent");
            Children.Add(frame);
            Children.Add(minus);
            Children.Add(corner);
            _cover = new Cover(frame, minus, corner);
            Hook(frame, corner);
            Shape();
            if (!Motion.Still) { minus.Opacity = 0; Motion.To(minus, OpacityProperty, 1, 200); }
        }
        else if (_cover is { } c)
        {
            _cover = null;
            foreach (var part in new UIElement[] { c.Frame, c.Minus, c.Corner }) { part.ReleaseMouseCapture(); Children.Remove(part); }
            Lift(false);
        }
        Rest();
        Name();
    }

    /// <summary>The control itself does nothing while it is being moved about.</summary>
    private void Rest()
    {
        if (_content is null) return;
        _content.IsHitTestVisible = !Editing;
        _content.Focusable = _contentFocusable && !Editing;
        KeyboardNavigation.SetTabNavigation(_content, Editing ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue);
    }

    internal void Pick(bool on)
    {
        if (_cover is not { } c || c.Picked == on) return;
        c.Picked = on;
        if (on) c.Frame.SetResourceReference(Border.BorderBrushProperty, "T.Accent");
        else c.Frame.BorderBrush = Brushes.Transparent;
        ShowCorner(on || IsMouseOver);
    }

    private void ShowCorner(bool on)
    {
        if (_cover is not { } c) return;
        c.Corner.IsHitTestVisible = on;
        Motion.To(c.Corner, OpacityProperty, on ? 1 : 0, on ? 100 : 180);
    }

    private void Shape()
    {
        if (_cover is null || ActualHeight < 1) return;
        var side = Math.Min(ActualWidth, ActualHeight);
        _cover.Frame.CornerRadius = new CornerRadius((Place.Size == ControlSize.Large && !Place.IsSlider ? ControlGrid.Radius(side, 2) : Place.Units > 1 ? side / 2 : Math.Min(20, side / 2)) + 3);
    }

    private void Hook(Border frame, Border corner)
    {
        Point start = default;
        var origin = new Vector();   // from the pointer to the corner it pulls
        bool held = false, moving = false;
        UIElement Ground() => (UIElement)Parent;

        frame.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Focus();
            Picked?.Invoke();
            start = e.GetPosition(Ground());
            held = frame.CaptureMouse();
        };
        frame.MouseMove += (_, e) =>
        {
            if (!held) return;
            var by = e.GetPosition(Ground()) - start;
            if (!moving && by.Length < 4) return;
            if (!moving) { moving = true; Lift(true); }
            Carried?.Invoke(by);
        };
        corner.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Focus();
            Picked?.Invoke();
            origin = new Point(ActualWidth, ActualHeight) - e.GetPosition(this);
            held = corner.CaptureMouse();
        };
        corner.MouseMove += (_, e) =>
        {
            if (!held) return;
            moving = true;
            var to = e.GetPosition(this) + origin;
            Pulled?.Invoke(new Size(Math.Max(0, to.X), Math.Max(0, to.Y)));
        };
        foreach (var part in new[] { frame, corner })
        {
            part.MouseLeftButtonUp += (_, e) =>
            {
                if (!held) return;
                e.Handled = true;
                var moved = moving;
                (held, moving) = (false, false);
                part.ReleaseMouseCapture();
                Lift(false);
                if (moved) Dropped?.Invoke();
            };
            // Something else took the pointer: nothing was dropped.
            part.LostMouseCapture += (_, _) =>
            {
                if (!held) return;
                var moved = moving;
                (held, moving) = (false, false);
                Lift(false);
                if (moved) LetGo?.Invoke();
            };
        }
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); ShowCorner(true); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); if (_cover is { Picked: false }) ShowCorner(false); }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_cover is null || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: Stepped?.Invoke(0, -1); break;
            case Key.Right: Stepped?.Invoke(0, 1); break;
            case Key.Up: Stepped?.Invoke(-1, 0); break;
            case Key.Down: Stepped?.Invoke(1, 0); break;
            case Key.Space or Key.Enter: if (!e.IsRepeat) NextSize?.Invoke(); break;
            case Key.Delete or Key.Back: if (!e.IsRepeat) Removed?.Invoke(); break;
            default: e.Handled = false; break;
        }
    }

    private new void Name()
    {
        if (!Editing) { AutomationProperties.SetName(this, ""); return; }
        var name = ControlLayout.Of(Id).Name;
        AutomationProperties.SetName(this, Lang.F($"{name}, {SizeName(Place.Size)}, row {Place.Row + 1}, column {Place.Column + 1}"));
        AutomationProperties.SetHelpText(this, Lang.T("Arrow keys move it, Space changes its size, Delete removes it."));
        AutomationProperties.SetName(_cover!.Minus, Lang.F($"Remove {name}"));
        _cover.Minus.ToolTip = Lang.F($"Remove {name}");
    }

    internal static string SizeName(ControlSize size) => size switch { ControlSize.Small => Lang.T("Small"), ControlSize.Medium => Lang.T("Medium"), ControlSize.Tall => Lang.T("Upright"), _ => Lang.T("Large") };

    /// <summary>A white disc with a dark minus, on every theme, like the knob of a slider.</summary>
    private static readonly ControlTemplate MinusLook = MakeMinus();

    private static ControlTemplate MakeMinus()
    {
        var line = new FrameworkElementFactory(typeof(Border));
        line.SetValue(WidthProperty, 8.0);
        line.SetValue(HeightProperty, 2.0);
        line.SetValue(Border.CornerRadiusProperty, new CornerRadius(1));
        line.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2E)).Frozen());
        line.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        line.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        var disc = new FrameworkElementFactory(typeof(Border));
        disc.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        disc.SetValue(Border.BackgroundProperty, Brushes.White);
        disc.SetValue(Border.BorderThicknessProperty, new Thickness(0.5));
        disc.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)).Frozen());
        disc.AppendChild(line);
        var look = new ControlTemplate(typeof(Button)) { VisualTree = disc };
        look.Seal();
        return look;
    }

    // ------------------------------------------------------------------ screen readers

    protected override AutomationPeer OnCreateAutomationPeer() => new BoxPeer(this);

    /// <summary>Day to day only the control inside counts. While editing it is one button that can also be moved, with its minus.</summary>
    private sealed class BoxPeer(ControlBox owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider, ITransformProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => owner.Editing ? AutomationControlType.Button : AutomationControlType.Group;
        protected override string GetClassNameCore() => nameof(ControlBox);
        protected override bool IsControlElementCore() => owner.Editing;
        protected override bool IsContentElementCore() => owner.Editing;
        protected override List<AutomationPeer> GetChildrenCore() =>
            owner._cover is { } c ? [CreatePeerForElement(c.Minus)] : base.GetChildrenCore();
        public override object? GetPattern(PatternInterface pattern) =>
            owner.Editing && pattern is PatternInterface.Invoke or PatternInterface.Transform && owner.Editing ? this : base.GetPattern(pattern);

        public void Invoke() => owner.NextSize?.Invoke();
        public bool CanMove => owner.Editing;
        public bool CanResize => false;
        public bool CanRotate => false;
        public void Resize(double width, double height) => throw new InvalidOperationException();
        public void Rotate(double degrees) => throw new InvalidOperationException();

        /// <summary>To the units nearest to this point of the screen.</summary>
        public void Move(double x, double y)
        {
            if (!owner.Editing || owner.Parent is not UIElement ground) return;
            owner.Picked?.Invoke();
            owner.Carried?.Invoke(ground.PointFromScreen(new Point(x, y)) - owner.TranslatePoint(new Point(), ground));
            owner.Dropped?.Invoke();
        }
    }
}
