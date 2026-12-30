using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Shell.Pages;

public sealed class StudioPage : PageBase
{
    public override string Title => Lang.T("Liquid Glass Editor");
    public override string Subtitle => Lang.T("Shape the glass material itself. The preview uses your real wallpaper; the island and widgets update live as you drag.");

    private bool _editDark = Hub.Theme.IsDark;
    private StackPanel? _sliders;
    private Button? _undo, _redo;
    private TextBlock? _name;

    protected override void Build()
    {
        var layout = Ui.Grid("*,18,360", "auto");

        // ----- preview -----
        var left = new StackPanel();
        var stage = new PreviewStage { Height = 380 };
        var island = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var eq = new Equalizer { Margin = new Thickness(0, 0, 7, 0) };
        var status = Ui.Text(Lang.T("Focus"), "Text.Body", 12, FontWeights.SemiBold);
        island.Children.Add(eq);
        island.Children.Add(status);
        var pill = stage.AddGlass(0.32, 0.05, 0.36, 0.095, island, 19);
        var panel = new StackPanel { Margin = new Thickness(15), Width = 165 };
        panel.Children.Add(Ui.Text(Lang.T("Motion preview"), "Text.Title", 17));
        var message = Ui.Text(Lang.T("Try a focus session here."), "Text.Caption", 12);
        message.Margin = new Thickness(0, 4, 0, 12);
        panel.Children.Add(message);
        var progress = new ProgressBar { Maximum = 1, Height = 5 };
        System.Windows.Automation.AutomationProperties.SetName(progress, Lang.T("Preview progress"));
        panel.Children.Add(progress);
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var advance = new Button { FontSize = 12, Padding = new Thickness(12, 6, 12, 6) };
        advance.SetResourceReference(StyleProperty, "Button.Accent");
        var reset = new Button { Content = Lang.T("Reset"), FontSize = 12, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(8, 0, 0, 0) };
        chips.Children.Add(advance);
        chips.Children.Add(reset);
        panel.Children.Add(chips);
        var pane = stage.AddGlass(0.055, 0.24, 0.5, 0.51, new Viewbox { Child = panel, StretchDirection = StretchDirection.DownOnly });
        var widget = new StackPanel { Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center };
        var now = DateTime.Now;
        widget.Children.Add(Ui.Text(Fmt.Clock(now), "Text.Display", 34).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        widget.Children.Add(Ui.Text(Fmt.On(now, "ddd, d MMM"), "Text.Caption", 12).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        stage.AddGlass(0.6, 0.24, 0.34, 0.27, new Viewbox { Child = widget, StretchDirection = StretchDirection.DownOnly });
        var ring = new Grid { Margin = new Thickness(8) };
        var arc = new Ring { Thickness = 4 };
        var time = Ui.Text("", "Text.Sub", 13);
        System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        ring.Children.Add(arc);
        ring.Children.Add(new Viewbox { Margin = new Thickness(8), StretchDirection = StretchDirection.DownOnly, Child = time });
        var dial = stage.AddGlass(0.6, 0.56, 0.16, 0.26, ring);
        var step = Ui.IconButton(Glyph.Play, "Advance focus preview", () => advance.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), 32);
        stage.AddGlass(0.78, 0.56, 0.16, 0.26, step);
        // An isolated, interactive sample. Never start a real timer, change a profile or request audio.
        int phase = 0;
        void Preview(int next, bool animate = true)
        {
            phase = next;
            var running = next == 1;
            var done = next == 2;
            double value = done ? 1 : running ? 0.6 : 0;
            status.Text = done ? Lang.T("Complete") : running ? Lang.T("Focusing") : Lang.T("Focus");
            message.Text = done ? Lang.T("Session complete.") : running ? Lang.T("10 minutes left.") : Lang.T("Try a focus session here.");
            advance.Content = done ? Lang.T("Replay") : running ? Lang.T("Finish|be done") : Lang.T("Start");
            reset.IsEnabled = next != 0;
            step.Content = running ? Glyph.Check : Glyph.Play;
            time.Text = done ? "00:00" : running ? "10:00" : "25:00";
            eq.Set(running);
            var period = animate ? SurfaceTokens.Lift.Period : 0;
            Springs.To(arc, Ring.ValueProperty, value, period, Springs.Smooth);
            Springs.To(progress, ProgressBar.ValueProperty, value, period, Springs.Smooth);
            if (!animate) return;
            pill.Flare();
            pane.Flare();
            dial.Flare();
            Motion.Enter(status, 4, 220);
        }
        advance.Click += (_, _) => Preview(phase == 1 ? 2 : 1);
        reset.Click += (_, _) => Preview(0);
        Preview(0, false);
        var stageCard = new Border { CornerRadius = new CornerRadius(20), Child = stage, BorderThickness = new Thickness(1) };
        stageCard.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        stageCard.SizeChanged += (_, _) => stageCard.Clip = new RectangleGeometry(new Rect(0, 0, stageCard.ActualWidth, stageCard.ActualHeight), 20, 20);
        left.Children.Add(stageCard);

        // toolbar under the preview
        var bar = Ui.Grid("*,auto", "auto");
        bar.Margin = new Thickness(0, 14, 0, 0);
        var nameSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        nameSp.Children.Add(Ui.Text(Lang.T("EDITING"), "Text.Label"));
        _name = Ui.Text(Hub.Theme.Current.Shown, "Text.Sub", 15);
        _name.TextWrapping = TextWrapping.NoWrap; _name.TextTrimming = TextTrimming.CharacterEllipsis;
        nameSp.Children.Add(_name);
        bar.Children.Add(nameSp);
        _undo = Ui.IconButton(Glyph.Undo, "Undo (Ctrl+Z)", Undo);
        _redo = Ui.IconButton(Glyph.Redo, "Redo (Ctrl+Y)", Redo);
        var tools = Kit.Buttons(_undo, _redo,
            Kit.Btn("Reset", () => { if (Dialogs.Confirm("Reset to default?", "This returns the glass, colours and shape to the original built-in values. You can undo it.", "Reset")) { Hub.Theme.ResetToBase(); RefreshAll(); } }, Glyph.Refresh),
            Kit.Btn("Save as…", SaveAs, Glyph.Save),
            Kit.Btn("More", ShowMore, Glyph.More));
        bar.Children.Add(tools.At(0, 1));
        left.Children.Add(bar);
        left.Children.Add(Kit.Notice(Glyph.Info, "Edits are saved automatically",
            "Built-in themes are never changed — your first edit creates a custom copy you can rename, export or delete.", "T.Accent").With(n => n.Margin = new Thickness(0, 16, 0, 0)));
        layout.Children.Add(left);

        // ----- controls -----
        var right = new StackPanel();
        right.Children.Add(Kit.Segmented(new[] { Lang.T("Dark glass"), Lang.T("Light glass") }, _editDark ? 0 : 1, i => { _editDark = i == 0; BuildSliders(); }, "Edit dark or light glass")
            .With(s => s.Margin = new Thickness(0, 0, 0, 12)));
        _sliders = new StackPanel();
        right.Children.Add(_sliders);
        layout.Children.Add(right.At(0, 2));
        Children.Add(layout);
        BuildSliders();
    }

    private void BuildSliders()
    {
        if (_sliders is null) return;
        _sliders.Children.Clear();
        var g = _editDark ? Hub.Theme.Current.Dark : Hub.Theme.Current.Light;
        void E(Action<GlassParams> a) => Hub.Theme.Edit(t => a(_editDark ? t.Dark : t.Light));
        StackPanel S(string label, string hint, double min, double max, double val, Action<double> set, Func<double, string> fmt)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var head = Ui.Grid("*,auto");
            head.Children.Add(Ui.Text(Lang.T(label), "Text.Body", 13.5));
            sp.Children.Add(head);
            var slider = Kit.Slider(min, max, val, set, fmt, 260);
            Kit.NameFromLabel(slider, label, hint);
            sp.Children.Add(slider);
            sp.ToolTip = Lang.T(hint);
            return sp;
        }
        var tint = new ColorField(ColorMath.Parse(g.Tint), Lang.T("Glass tint"));
        tint.Changed += c => E(p => p.Tint = ColorMath.Hex(c));
        var material = new StackPanel();
        material.Children.Add(Kit.Row("Tint colour", null, tint, false));
        material.Children.Add(S("Tint strength", "How much colour fills the glass. Higher is more opaque and more readable.", 0.05, 1, g.TintOpacity, v => E(p => p.TintOpacity = v), v => $"{v * 100:0}%"));
        material.Children.Add(S("Blur", "How strongly the wallpaper behind the glass is diffused.", 0, 90, g.Blur, v => E(p => p.Blur = v), v => $"{v:0}"));
        material.Children.Add(S("Backdrop saturation", "Colour intensity of what shows through the glass.", 0.5, 2, g.BackdropSaturation, v => E(p => p.BackdropSaturation = v), v => $"{v * 100:0}%"));
        material.Children.Add(S("Refraction", "A subtle lens magnification of the backdrop.", 0, 0.2, g.Refraction, v => E(p => p.Refraction = v), v => $"{v * 100:0}%"));
        material.Children.Add(S("Liquid lens", "A thick, rounded rim that bends the wallpaper round the glass's edges and moves when the glass does. Off (0%) keeps the classic thin curved edge. Needs Curved glass edges on and a graphics card with pixel shader 3.0.", 0, 1, g.Liquid, v => E(p => p.Liquid = v), v => v < 0.01 ? Lang.T("Off") : $"{v * 100:0}%"));
        _sliders.Children.Add(Kit.Section("Material", null, material));

        var light = new StackPanel();
        light.Children.Add(S("Rim light", "The thin illuminated border around every glass edge.", 0, 1.2, g.BorderIntensity, v => E(p => p.BorderIntensity = v), v => $"{v * 100:0}%"));
        light.Children.Add(S("Specular highlight", "Soft light falling across the top of the glass.", 0, 1.2, g.HighlightIntensity, v => E(p => p.HighlightIntensity = v), v => $"{v * 100:0}%"));
        light.Children.Add(S("Accent glow", "A breath of accent colour pooled at the bottom of surfaces.", 0, 1, g.Glow, v => E(p => p.Glow = v), v => $"{v * 100:0}%"));
        light.Children.Add(S("Shadow depth", "How far surfaces float above the desktop.", 0, 1, g.ShadowIntensity, v => E(p => p.ShadowIntensity = v), v => $"{v * 100:0}%"));
        _sliders.Children.Add(Kit.Section("Light & depth", null, light));

        var t = Hub.Theme.Current;
        var shape = new StackPanel();
        shape.Children.Add(S("Corner radius", "", 0, 36, t.CornerRadius, v => Hub.Theme.Edit(x => x.CornerRadius = Math.Round(v)), v => $"{v:0} px"));
        shape.Children.Add(S("Wallpaper wash", "Strength of the wallpaper-coloured gradient inside glass.", 0, 1, t.Gradient.Opacity, v => Hub.Theme.Edit(x => x.Gradient.Opacity = v), v => $"{v * 100:0}%"));
        _sliders.Children.Add(Kit.Section("Shape & colour", null, shape));
        UpdateHistory();
    }

    private void RefreshAll()
    {
        if (_name is not null) _name.Text = Hub.Theme.Current.Shown;
        BuildSliders();
    }

    private void UpdateHistory()
    {
        if (_undo is not null) _undo.IsEnabled = Hub.Theme.CanUndo;
        if (_redo is not null) _redo.IsEnabled = Hub.Theme.CanRedo;
        if (_name is not null) _name.Text = Hub.Theme.Current.Shown;
    }

    protected override void OnEnter()
    {
        Live(() => Hub.Theme.HistoryChanged += UpdateHistory, () => Hub.Theme.HistoryChanged -= UpdateHistory);
        UpdateHistory();
    }

    private void Undo()
    {
        if (Hub.Theme.CanUndo) ThemeSpread.Change(() => { Hub.Theme.Undo(); RefreshAll(); }, closing: true);
    }

    private void Redo()
    {
        if (Hub.Theme.CanRedo) ThemeSpread.Change(() => { Hub.Theme.Redo(); RefreshAll(); });
    }

    public override void OnKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBox) return;
        if (e.Key == Key.Z) { Undo(); e.Handled = true; }
        else if (e.Key == Key.Y) { Redo(); e.Handled = true; }
    }

    private void SaveAs()
    {
        var name = Dialogs.Prompt("Save theme", "Name for the new theme.", Lang.F($"{Hub.Theme.Current.Name.Replace(" (custom)", "")} copy"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var t = Hub.Theme.SaveAsNew(Hub.Theme.Current, name);
        Hub.Theme.Use(t.Id);
        RefreshAll();
    }

    private void ShowMore()
    {
        var menu = new ContextMenu();
        MenuItem I(string h, Action a, bool enabled = true) { var m = new MenuItem { Header = h, IsEnabled = enabled }; m.Click += (_, _) => a(); return m; }
        var cur = Hub.Theme.Current;
        menu.Items.Add(I(Lang.T("Rename…"), () =>
        {
            if (Dialogs.Prompt("Rename theme", "New name.", cur.Name) is { Length: > 0 } n) { Hub.Theme.Edit(t => t.Name = n); RefreshAll(); }
        }, !cur.BuiltIn));
        menu.Items.Add(I(Lang.T("Duplicate"), () => { var t = Hub.Theme.SaveAsNew(cur, Lang.F($"{cur.Name.Replace(" (custom)", "")} copy")); Hub.Theme.Use(t.Id); RefreshAll(); }));
        menu.Items.Add(new Separator());
        menu.Items.Add(I(Lang.T("Export theme…"), () => ThemeIO.Export(cur)));
        menu.Items.Add(I(Lang.T("Import theme…"), () => { if (ThemeIO.Import() is { } t) { Hub.Theme.Use(t.Id); RefreshAll(); } }));
        menu.Items.Add(new Separator());
        menu.Items.Add(I(Lang.T("Delete this theme"), () =>
        {
            if (!Dialogs.Confirm("Delete theme?", Lang.F($"“{cur.Name}” will be removed. Built-in themes are not affected."), "Delete")) return;
            Hub.Theme.Delete(cur);
            Hub.Theme.Use(cur.BasedOn.Length > 0 ? cur.BasedOn : Presets.All[0].Id);
            RefreshAll();
        }, !cur.BuiltIn));
        menu.IsOpen = true;
    }
}
