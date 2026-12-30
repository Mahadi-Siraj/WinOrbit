using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Design;
using WinOrbit.Interop;

namespace WinOrbit.Island;

public partial class IslandWindow
{
    // ------------------------------------------------------------------ liquid motion
    private double _restScale = 1;

    /// <summary>The scale the pill settles at: 1, or slightly lifted while the pointer is over it.</summary>
    private void SetPillScale(double scale, double response = 0.32, double damping = 0.75)
    {
        _restScale = scale;
        Springs.Scale(PillScale, scale, response, damping);
    }

    /// <summary>
    /// Something new arrived: the glass bulges down and narrows a touch, then wobbles back — like a drop of
    /// liquid that just took on more volume. Strength 1 is a new activity; smaller for an update in place.
    /// </summary>
    private void Droplet(double strength)
    {
        if (_expanded) return;
        // It swells away from its edge (down from the top, sideways from a side) and narrows along it.
        var (outwards, along) = SideEdge ? (ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty) : (ScaleTransform.ScaleYProperty, ScaleTransform.ScaleXProperty);
        // One soft swell that settles in about a third of a second, rather than a wobble that rings on.
        // Calm: a smaller breath with more damping, so it never visibly springs back past its size.
        var feel = Feel;
        strength *= feel.Droplet;
        Springs.Kick(PillScale, outwards, 0.8 * strength, _restScale, 0.34, feel.IsCalm ? 0.8 : 0.58);
        Springs.Kick(PillScale, along, -0.22 * strength, _restScale, 0.34, feel.IsCalm ? 0.85 : 0.65);
        Pill.Flare();   // the rim glints as the glass wobbles (curved glass edges; nothing under Reduced Motion)
    }

    /// <summary>
    /// Content materialises. Lively: grows from slightly small with a soft bounce while fading in. Calm: barely
    /// grows, and comes into focus from a light blur instead, the way Apple's island brings in new content.
    /// </summary>
    /// <param name="cache">Render the content once as a bitmap while it scales (big panels), then go back to crisp live rendering.</param>
    /// <param name="delayMs">Wait before fading in (Calm opens the glass a beat before the content arrives).</param>
    private void Pop(FrameworkElement el, double from = 0.88, double originY = 0.5, bool cache = false, double response = 0.34, double damping = 0.74, double originX = 0.5, int delayMs = 0)
    {
        if (Motion.Still) { el.BeginAnimation(OpacityProperty, null); el.Opacity = 1; return; }
        var feel = Feel;
        from = feel.PopFrom(from);
        if (feel.IsCalm) damping = Math.Max(damping, 0.9);
        var blur = feel.FocusBlur > 0 && BlurAffordable;
        if (blur) cache = false;   // a cached bitmap under a moving blur would be redrawn every frame anyway
        var st = new ScaleTransform(from, from);
        el.RenderTransformOrigin = new Point(originX, originY);
        el.RenderTransform = st;
        if (cache) el.CacheMode = new BitmapCache { RenderAtScale = VisualTreeHelper.GetDpi(el).DpiScaleX, SnapsToDevicePixels = true };
        Springs.Scale(st, 1, response, damping, () => { if (cache) el.CacheMode = null; });
        FadeIn(el, feel.ContentFadeMs, delayMs);
        if (blur) BlurPass(el, feel.FocusBlur, 0, feel.ContentFadeMs + 70, delayMs);
    }

    /// <summary>New content in place of old (a new song): Lively glides it up; Calm barely moves it and brings it into focus.</summary>
    private void Arrive(FrameworkElement el, double offsetY, int ms)
    {
        if (!Feel.IsCalm) { Motion.Enter(el, offsetY, ms); return; }
        Motion.Enter(el, offsetY * 0.3, ms);
        if (BlurAffordable) BlurPass(el, 5, 0, ms);
    }

    /// <summary>Fades an element in from nothing, optionally after a pause (time stretches with the theme's animation speed).</summary>
    private static void FadeIn(UIElement el, int ms, int delayMs = 0)
    {
        Springs.Stop(el, OpacityProperty);
        el.BeginAnimation(OpacityProperty, null);
        // The resting value is 1, so anything that later clears the animation finds the element visible, not gone.
        el.Opacity = 1;
        if (Motion.Still) return;
        var k = Motion.TimeScale;
        var wait = TimeSpan.FromMilliseconds(Math.Max(0, delayMs) * k);
        var end = wait + TimeSpan.FromMilliseconds(ms * k);
        // Held at 0 for the pause, then eased in: one animation, so nothing can show the element early.
        var a = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { Duration = end };
        a.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(wait)));
        a.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(end), Motion.EaseOut));
        el.BeginAnimation(OpacityProperty, a, System.Windows.Media.Animation.HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>
    /// Blurs <paramref name="el"/> from one radius to another over <paramref name="ms"/> (after <paramref name="delayMs"/>,
    /// holding the first radius meanwhile), then takes the blur off again: it costs a pass on the graphics card only
    /// while it moves. Nothing under Reduced Motion.
    /// </summary>
    private static void BlurPass(UIElement el, double from, double to, double ms, int delayMs = 0)
    {
        if (Motion.Still) return;
        var fx = new System.Windows.Media.Effects.BlurEffect { Radius = from, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance };
        el.Effect = fx;
        var k = Motion.TimeScale;   // the same pace as fades and springs, so they stay in step
        var a = new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms * k))
        {
            BeginTime = TimeSpan.FromMilliseconds(Math.Max(0, delayMs) * k),
            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
        };
        a.Completed += (_, _) => { if (ReferenceEquals(el.Effect, fx)) el.Effect = null; };
        fx.BeginAnimation(System.Windows.Media.Effects.BlurEffect.RadiusProperty, a);
    }

    /// <summary>
    /// The glass moves in sub-pixel steps (no snapping, so slow motion stays smooth), but it must come to rest on
    /// whole pixels or centred text would sit half a pixel off and look soft. An even width centres exactly.
    /// </summary>
    private static double EvenWidth(double width, double min, double max) => Math.Round(Math.Clamp(width, min, max) / 2) * 2;

    // ------------------------------------------------------------------ expand / collapse
    public void Toggle(bool keyboard, string? tab = null)
    {
        if (Closes(_expanded, _tab, tab, ActiveTabs())) Collapse();
        else if (tab is null) Expand(keyboard);
        else ExpandOn(tab, keyboard);
    }

    /// <summary>A second press closes the island, unless the shortcut is for a tab you keep and another one is open: then it goes there.</summary>
    internal static bool Closes(bool open, string on, string? wanted, IReadOnlyCollection<string> tabs) =>
        open && (wanted is null || wanted == on || !tabs.Contains(wanted));

    public void Expand(bool keyboard)
    {
        if (_expanded || !IsVisible) { if (keyboard && _expanded) SetInteractive(true); return; }
        EndSatellite(true);
        _expanded = true;
        UpdateGlanceLife();   // the eyes and the status row rest while the island is open
        _peekTimer.Stop();
        if (_card) { _card = false; _cardTimer?.Stop(); SetCardActions(null, null, null); Card.Visibility = Visibility.Collapsed; Card.Opacity = 0; }
        CPeek.Visibility = Visibility.Collapsed; CNormal.Visibility = Visibility.Visible;
        _hudTimer?.Stop(); CHud.Visibility = Visibility.Collapsed;
        SetAutoHidden(false);
        UpdateEqualizerDrive();
        UpdateCallDrive();
        Pill.Cursor = Cursors.Arrow;
        Compact.IsHitTestVisible = false;
        // Fill and lay out the panel BEFORE anything moves. Doing this mid-motion is what made the first frames
        // of opening late (25–50 ms); now the motion starts only once the heavy work is done.
        Expanded.Opacity = 0;
        Expanded.Visibility = Visibility.Visible;
        if (AgentsWaiting && ActiveTabs().Contains("agents")) _tab = "agents";   // open where the waiting session is
        Expanded.Height = HeightFor(_tab) - 24;
        ShowTab(_tab);
        Expanded.UpdateLayout();
        var feel = Feel;
        var blur = BlurAffordable;
        // The capsule's content leaves first: Calm blurs it away where it stands (as Apple's island does), Lively fades it.
        Motion.To(Compact, OpacityProperty, 0, feel.IsCalm ? 90 : 110);
        if (feel.IsCalm && blur) BlurPass(Compact, 0, 6, 90);
        // The capsule swells into the panel on one shared spring, so width, height and corners move as one body.
        // Lively (damping 0.82): a ~1.5 % overshoot that reads as weight, like a bubble popping open. Calm (0.9):
        // a fraction of a pixel, so it opens without any bounce. The content moves on the same response and damping,
        // so glass and content arrive together instead of wobbling out of step.
        SetPillScale(1, 0.4, feel.IsCalm ? 0.9 : 0.7);
        Springs.To(Pill, WidthProperty, ExpandedWidth, feel.MorphResponse, feel.MorphDamping);
        Springs.To(Pill, HeightProperty, HeightFor(_tab), feel.MorphResponse, feel.MorphDamping);
        Springs.To(this, RadiusProperty, IslandTuning.PanelRadius(S), feel.MorphResponse, feel.MorphDamping);
        // The content grows out of the capsule as it opens (Calm: it comes into focus a beat after the glass moves).
        Pop(Expanded, 0.94, EdgeOrigin.Y, cache: true, response: feel.MorphResponse, damping: feel.MorphDamping, originX: EdgeOrigin.X, delayMs: feel.ContentDelayMs);
        if (Pill.IsLiquid)
        {
            // Liquid glass: light runs round the rim as the drop swells, and the content comes into focus through it.
            Pill.Sweep();
            if (!feel.IsCalm && blur) BlurPass(Expanded, 9, 0, 280);   // Calm's Pop already focuses it
        }
        FlyCover(true);
        if (keyboard) SetInteractive(true);
        ArmCollapse();   // the short count applies only once the pointer has been inside and left
    }

    public void Collapse(bool immediate = false)
    {
        if (!_expanded) return;
        CloseTabEdit();
        CloseControlEdit();
        _expanded = false;
        Frost();
        SetPinned(false);
        _collapseTimer.Stop();
        _mediaTick.Stop();
        UpdateMonitorSubscription();
        SetInteractive(false);
        Pill.Cursor = Cursors.Hand;
        Compact.IsHitTestVisible = true;
        // Drawing back in: nearly critically damped, so the capsule lands on its size without a visible dip (a dip
        // squeezed the clock for a few frames at the very end) and without crawling over the last pixels.
        var feel = Feel;
        var response = immediate ? 0 : feel.CloseResponse;
        Motion.To(Expanded, OpacityProperty, 0, immediate ? 0 : feel.IsCalm ? 110 : 120, null, () => { if (!_expanded) Expanded.Visibility = Visibility.Hidden; });   // Hidden keeps it laid out for the next open
        if (!immediate && BlurAffordable && (Pill.IsLiquid || feel.IsCalm))
            BlurPass(Expanded, 0, feel.IsCalm ? 8 : 6, feel.IsCalm ? 110 : 120);   // the content melts into the glass as it draws back
        if (Pill.IsLiquid && !immediate) Pill.Sweep(0.6);
        CloseTo(Pill, HeightProperty, CollapsedHeight, response, feel);
        CloseTo(this, RadiusProperty, CollapsedRadius, response, feel);
        if (immediate || !feel.IsCalm) Motion.To(Compact, OpacityProperty, 1, immediate ? 0 : 260);
        else
        {
            // Calm: the capsule's content comes back into focus once the glass has mostly drawn in, not over the panel.
            FadeIn(Compact, feel.ContentFadeMs, feel.CompactDelayMs);
            if (BlurAffordable) BlurPass(Compact, 6, 0, feel.ContentFadeMs + 40, feel.CompactDelayMs);
        }
        RefreshCompact();
        Compact.Measure(new Size(double.PositiveInfinity, CollapsedHeight));
        CloseTo(Pill, WidthProperty, EvenWidth(Compact.DesiredSize.Width + 4, IslandTuning.Get(S, "width"), 500), response, feel);
        if (immediate) LandCover(); else FlyCover(false);
        PayOwedSoon();
        if (!immediate && !Pill.IsMouseOver) SetPillScale(1);
    }

    /// <summary>Draws one size back in, with the chosen bounce but never dipping by more than a sixth of where it ends.</summary>
    private static void CloseTo(FrameworkElement target, DependencyProperty property, double to, double response, IslandFeel feel) =>
        Springs.To(target, property, to, response, Springs.Within(feel.CloseDamping, (double)target.GetValue(property) - to, to / 6));

    /// <summary>
    /// Shrink back after a few seconds without interaction (default 6 s), or 2.5 s after the pointer leaves.
    /// Any pointer movement, click, scroll or key press restarts the count.
    /// </summary>
    private void ArmCollapse(bool leaving = false)
    {
        _collapseTimer.Stop();
        if (!_expanded || _pinned || S.AutoCollapseSeconds <= 0) return;
        var seconds = Math.Max(1, S.AutoCollapseSeconds);
        _collapseTimer.Interval = TimeSpan.FromSeconds(leaving ? Math.Min(2.5, seconds) : seconds);
        _collapseTimer.Start();
    }

    private void Poke() { if (_expanded) ArmCollapse(); }

    // A pointer resting on the open island (reading the weather, say) keeps it open; leaving starts the short count.
    private bool BusyInside => _pinned || _menuOpen || _dragging || _seekDragging || Pill.IsMouseOver || _editingControls && IsActive || NotesBox.IsKeyboardFocusWithin || CalAdd.IsKeyboardFocusWithin || _day?.Box?.IsKeyboardFocusWithin == true || _dayMenu is not null
        || (_tab == "ai" && (Hub.AiChat.Busy || TabAi.IsKeyboardFocusWithin));   // typing to the AI, or its answer is still coming

    /// <summary>Keyboard interaction is opt-in: only then does the island accept focus.</summary>
    private void SetInteractive(bool on)
    {
        if (_interactive == on || _hwnd == IntPtr.Zero) return;
        _interactive = on;
        if (on)
        {
            var front = Native.GetForegroundWindow();
            _typedIn = front == _hwnd ? IntPtr.Zero : front;
            Native.RemoveExStyle(_hwnd, Native.WS_EX_NOACTIVATE);
            Activate();
            Focus();
            Keyboard.Focus(this);
        }
        else
        {
            // Give the keyboard back to where you were typing, unless you have clicked somewhere else since.
            if (_typedIn != IntPtr.Zero && Native.GetForegroundWindow() == _hwnd && Native.IsWindow(_typedIn)) Native.SetForegroundWindow(_typedIn);
            _typedIn = IntPtr.Zero;
            Native.AddExStyle(_hwnd, Native.WS_EX_NOACTIVATE);
        }
    }

    private IntPtr _typedIn;

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!_expanded) return;
        var typing = Keyboard.FocusedElement is TextBox;
        if (e.Key == Key.Escape && Keyboard.FocusedElement is WeatherThread { Holding: true }) return;   // it lets go of its hour first
        if (e.Key == Key.Escape) { if (_editingTabs) ShowTab(_tab); else if (_editingControls) CloseControlEdit(); else Collapse(); e.Handled = true; return; }
        if (_editingControls)
        {
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) { UndoControls(); e.Handled = true; }
            return;
        }
        if (typing) return;
        var tabs = ActiveTabs();
        var i = Math.Max(0, tabs.IndexOf(_tab));
        if (e.Key is Key.Right or Key.Left && Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is not (Slider or PillSlider or Day.DayLine or WeatherThread or Press)
            && !(_tab == "focus" && TabFocus.IsKeyboardFocusWithin && Keyboard.FocusedElement is RadioButton))
        {
            var next = tabs[(i + (e.Key == Key.Right ? 1 : tabs.Count - 1)) % tabs.Count];
            ShowTab(next);
            e.Handled = true;
        }
        else if (e.Key == Key.Space && _tab == "media" && Keyboard.FocusedElement is not ButtonBase) { Hub.Media.PlayPause(); e.Handled = true; }
        else if (e.Key == Key.Space && _tab == "focus" && Keyboard.FocusedElement is not ButtonBase) { Hub.Timers.Toggle(); e.Handled = true; }
        else if (e.Key is >= Key.D1 and <= Key.D9 && Keyboard.Modifiers == ModifierKeys.None)
        {
            var n = e.Key - Key.D1;   // 1–9 pick a module
            if (n < tabs.Count) { ShowTab(tabs[n]); e.Handled = true; }
        }
    }
}
