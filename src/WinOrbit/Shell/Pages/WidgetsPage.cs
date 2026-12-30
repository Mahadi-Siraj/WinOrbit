using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Shell.Pages;

public sealed class WidgetsPage : PageBase
{
    public override string Title => "Widgets";
    public override string Subtitle => Lang.T("Add glass widgets to your desktop. Drag to move, use the corner grip to resize, right-click any widget for its options. Hold Alt while dragging to ignore the grid.");
    private StackPanel? _placed;
    private Button? _undo;   // of the last tidying
    private static LayoutSettings L => Hub.Settings.Layout;

    private readonly List<WidgetView> _previews = new();

    protected override void Build()
    {
        // Clocks first: the most asked-for desktop widget, in every style, live. Added Bare (straight on the wallpaper).
        foreach (var p in _previews) p.Stop();
        _previews.Clear();

        // Desktop sets: a whole look (clock skin, matching pieces, theme, island glance, liquid glass) in one click.
        var sets = Kit.Gallery();
        foreach (var set in DesktopSets.All) sets.Children.Add(SetCard(set, _previews));
        Children.Add(Kit.Open(Kit.Fold(Glyph.Profiles, "Desktop sets", "A whole look in one click.", "Each brings a clock skin with the pieces made for it, a theme, the island's glance and liquid glass on or off. Using a set replaces the widgets on your desktop; Profiles › Restore previous desktop brings yours back.", Kit.FoldState.None,
            sets,
            Kit.Buttons(
                Kit.Btn("Save my desktop as a set…", () =>
                {
                    if (!Hub.Settings.Widgets.Any(w => w.Visible)) { Dialogs.Message("Nothing to save", "Put a few widgets on your desktop first; a set is made from the ones that are showing."); return; }
                    if (Dialogs.Prompt("Save as a set", "A set keeps the look. Pinned apps, photos, your own quotes, notes and tasks stay out of it; a profile keeps those too. What should it be called?", "My desktop") is { Length: > 0 } name) DesktopSets.SaveCurrentAs(name.Trim());
                }, Glyph.Save),
                Kit.Btn("Import a set…", ImportSet, Glyph.Import)))));

        var clocks = Kit.Gallery();
        foreach (var (id, name, size) in ClockWidget.Styles)
        {
            // Big stages and a thin inset: wide skins (Orbit) and tall ones (Hairline) still read at gallery size.
            var preview = new ClockWidget(new WidgetInstance { Kind = "clock", Variant = id }) { Margin = new Thickness(10) };
            _previews.Add(preview);
            var stage = new Grid { Height = 124, ClipToBounds = true };
            var wash = new Border { Opacity = 0.55 };
            wash.SetResourceReference(Border.BackgroundProperty, "T.WashStrong");
            wash.SetResourceReference(Border.CornerRadiusProperty, "R.Control");
            stage.Children.Add(wash);
            preview.SetResourceReference(EffectProperty, "W.BareShadow");
            stage.Children.Add(preview);
            var sp = new StackPanel();
            sp.Children.Add(stage);
            sp.Children.Add(Ui.Text(Lang.T(name), "Text.Body", 13, FontWeights.SemiBold).With(t => t.Margin = new Thickness(2, 9, 0, 0)));
            var card = new Button { Width = 264, Margin = new Thickness(6), Padding = new Thickness(10, 10, 10, 10), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, ToolTip = Lang.F($"Add the {Lang.T(name)} clock to your desktop"), Content = sp };
            System.Windows.Automation.AutomationProperties.SetName(card, Lang.F($"Add the {Lang.T(name)} clock"));
            card.Click += (_, _) => Hub.Widgets.Add("clock", id, new Dictionary<string, string> { ["style"] = "bare" }, null, size);
            clocks.Children.Add(card);
        }
        Children.Add(Kit.Fold(Glyph.Clock, "Clocks", "Straight on your wallpaper, or on a glass card.", "Date and time as part of your wallpaper. Each one sits straight on the desktop with a soft shadow; right-click it to change the style or size, or to put it on a glass card.", Kit.FoldState.None, clocks));

        // Your day, one part per widget, live.
        var day = Kit.Gallery();
        foreach (var (id, name, about, size, bare) in GlanceWidget.Styles)
        {
            var (w, h) = (WidgetSizes.Of(size).Width, WidgetSizes.Of(size).Height);
            var preview = new GlanceWidget(new WidgetInstance { Kind = "glance", Variant = id, Width = w, Height = h }) { Width = w - WidgetView.Inset * 2, Height = h - WidgetView.Inset * 2, IsHitTestVisible = false };
            _previews.Add(preview);
            var sp = new StackPanel();
            sp.Children.Add(new Viewbox { Height = 112, Stretch = System.Windows.Media.Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = preview });
            sp.Children.Add(Ui.Text(Lang.T(name), "Text.Body", 13, FontWeights.SemiBold).With(t => t.Margin = new Thickness(2, 9, 0, 2)));
            sp.Children.Add(Ui.Text(Lang.T(about), "Text.Caption", 11.5).With(t => { t.Margin = new Thickness(2, 0, 0, 0); t.Height = 32; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            var card = new Button { Width = 264, Margin = new Thickness(6), Padding = new Thickness(10), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, ToolTip = Lang.F($"Add {Lang.T(name)} to your desktop"), Content = sp };
            KeyboardNavigation.SetTabNavigation(sp, KeyboardNavigationMode.None);
            System.Windows.Automation.AutomationProperties.SetName(card, Lang.F($"Add {Lang.T(name)}"));
            card.Click += (_, _) => Hub.Widgets.Add("glance", id, new Dictionary<string, string> { ["style"] = bare ? "bare" : "" }, null, size);
            day.Children.Add(card);
        }
        Children.Add(Kit.Fold(Island.IslandWindow.GlyphDay, "Your day at a glance", "Water, goals, what runs now, your week.", "Small widgets for one part of your day each. They count together with the island's Day tab and the big Day widget: press play on one and all of them know.", Kit.FoldState.None, day));

        // Text-only pieces that go with the clock skins, so the whole desktop reads as one design.
        var matching = Kit.Gallery();
        foreach (var (kindId, variant, name, about, size) in WidgetCatalog.Companions)
        {
            if (WidgetCatalog.Find(kindId) is not { } kind) continue;
            var card = new Button { Width = 196, Margin = new Thickness(6), Padding = new Thickness(16, 14, 16, 14), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, ToolTip = Lang.F($"Add {Lang.T(name)} to your desktop") };
            System.Windows.Automation.AutomationProperties.SetName(card, Lang.F($"Add {kind.Name}"));
            var sp = new StackPanel();
            var head = Ui.Grid("auto,*,auto");
            head.Children.Add(Ui.Icon(kind.Glyph, 15, "T.Accent").With(t => t.VerticalAlignment = VerticalAlignment.Center));
            head.Children.Add(Ui.Icon(Glyph.Add, 12, "T.Text3").At(0, 2));
            sp.Children.Add(head);
            sp.Children.Add(Ui.Text(Lang.T(name), "Text.Body", 13.5, FontWeights.SemiBold).With(t => t.Margin = new Thickness(0, 10, 0, 2)));
            sp.Children.Add(Ui.Text(Lang.T(about), "Text.Caption", 11.5).With(t => { t.Height = 46; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            card.Content = sp;
            card.Click += (_, _) => Hub.Widgets.Add(kindId, variant, new Dictionary<string, string> { ["style"] = "bare" }, null, size);
            matching.Children.Add(card);
        }
        Children.Add(Kit.Fold(Glyph.Edit, "Matching pieces", "Text-only widgets that go with the clocks.", "Text-only widgets made for the clock skins: no card, straight on the wallpaper. With Match the clock's lettering on (below), every widget takes the clock's letters: mono, condensed or airy.", Kit.FoldState.None, matching));

        var gallery = Kit.Gallery();
        foreach (var group in WidgetCatalog.All.Where(k => AddOns.ShowsWidget(k.Id)).GroupBy(k => k.Category))
        foreach (var kind in group)
        {
            var card = new Button { Width = 196, Margin = new Thickness(6), Padding = new Thickness(16, 14, 16, 14), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, ToolTip = Lang.F($"Add {kind.Name}") };
            System.Windows.Automation.AutomationProperties.SetName(card, Lang.F($"Add {kind.Name}"));
            var sp = new StackPanel();
            var head = Ui.Grid("auto,*,auto");
            var badge = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Child = Ui.Icon(kind.Glyph, 15, "T.Accent") };
            badge.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft");
            head.Children.Add(badge);
            head.Children.Add(Ui.Icon(Glyph.Add, 12, "T.Text3").At(0, 2));
            sp.Children.Add(head);
            sp.Children.Add(Ui.Text(kind.Name, "Text.Body", 13.5, FontWeights.SemiBold).With(t => t.Margin = new Thickness(0, 10, 0, 2)));
            sp.Children.Add(Ui.Text(kind.Description, "Text.Caption", 11.5).With(t => { t.Height = 46; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            sp.Children.Add(Ui.Text(kind.Category.ToUpperInvariant(), "Text.Label", 9.5).With(t => t.Margin = new Thickness(0, 6, 0, 0)));
            card.Content = sp;
            card.Click += (_, _) => Hub.Widgets.Add(kind.Id);
            gallery.Children.Add(card);
        }
        Children.Add(Kit.Open(Kit.Fold(Glyph.Add, "Add a widget", "Weather, music, system, notes and more.", "Each widget is its own lightweight window and does no work while hidden.", Kit.FoldState.None, gallery)));

        _placed = new StackPanel();
        Children.Add(Kit.Fold(Glyph.Monitor, "On your desktop", "Show, change or remove what is there now.", null, Kit.FoldState.None, _placed));

        var undo = Kit.Btn("Undo", () => { });
        undo.IsEnabled = Hub.Widgets.CanPutBack;
        undo.Click += (_, _) => { Hub.Widgets.PutBack(); ShowUndo(); };
        _undo = undo;
        Children.Add(Kit.Fold(Glyph.Tiles, "Layout", "Material, grid and how they sit.", null, Kit.FoldState.None,
            Kit.ToggleRow("Show widgets", Lang.F($"Shortcut: {Hub.Settings.General.HotkeyWidgets}"), L.WidgetsVisible, v => { L.WidgetsVisible = v; Hub.Store.Save(); Hub.Widgets.Apply(); }, false),
            Kit.Row("Material", "What widget cards are made of. Glass frosts your wallpaper, Gradient fades from your accent colour into your wallpaper's colours, Smoked is a deep tint, Solid is the theme's colour, Black is true black. Bare widgets stay straight on the wallpaper.",
                Kit.Segmented(GlassSurface.Materials, Math.Max(0, Array.IndexOf(GlassSurface.Materials, GlassSurface.Material(L.WidgetMaterial))), i => { L.WidgetMaterial = GlassSurface.Materials[i]; Hub.Store.Save(); Hub.Widgets.Apply(); }, "Widget material")),
            Kit.Adv(Kit.ToggleRow("Match the clock's lettering", "Widgets take their letters from your clock: mono with Mono and Dot matrix, condensed with Poster, Label, Week, Heavy and Script, airy with Orbit, Hairline, Spaced and Story.", L.MatchClockLettering, v => { L.MatchClockLettering = v; Hub.Store.Save(); Hub.Widgets.RefreshLettering(); })),
            Kit.ToggleRow("Lock layout", "Prevents accidental moving and resizing.", L.Locked, v => { L.Locked = v; Hub.Store.Save(); Hub.Widgets.NotifyChanged(); }),
            Kit.Adv(Kit.ToggleRow("Snap to grid", "Widgets also snap magnetically to the screen margins.", L.SnapToGrid, v => { L.SnapToGrid = v; Hub.Store.Save(); })),
            Kit.Adv(Kit.SliderRow("Grid size", null, 4, 48, L.GridSize, v => { L.GridSize = (int)v; Hub.Store.Save(); }, v => $"{v:0} px", true, 4)),
            Kit.Adv(Kit.SliderRow("Screen margin", "Space kept clear at the edges of the screen.", 0, 96, L.Margin, v => { L.Margin = (int)v; Hub.Store.Save(); }, v => $"{v:0} px", true, 2)),
            Kit.Adv(Kit.SliderRow("Spacing", "Gap between widgets when arranging.", 0, 48, L.Spacing, v => { L.Spacing = (int)v; Hub.Store.Save(); }, v => $"{v:0} px", true, 2)),
            Kit.Row("Tidy up", "Widgets on the same side of the screen get one width, up to the outermost edges, with even gaps between them. Also in the menu when you right-click a widget.",
                Kit.Buttons(Kit.Btn("Tidy up", Hub.Widgets.TidyUp, null, true), undo)),
            Kit.Adv(Kit.Row("Move them all to one side", "In columns along the left or the right of the screen, at the size they have.",
                Kit.Buttons(Kit.Btn("Arrange left", () => Hub.Widgets.Arrange(false)), Kit.Btn("Arrange right", () => Hub.Widgets.Arrange(true)))))));

        Children.Add(GameBarSection());

        Children.Add(Kit.Notice(Glyph.Profiles, "Save layouts as profiles", "Profiles store your complete widget layout together with the theme and island. Restore any of them after a restart or switch between them in one click.", "T.Accent",
            Kit.Btn("Profiles", () => Owner?.Navigate("profiles"))));
        RenderPlaced();
    }

    private static Border GameBarSection()
    {
        var o = Hub.Settings.GameBar;
        var g = Hub.Settings.General;
        void Save() { Hub.Store.Save(); Hub.GameBar.Apply(); }
        var corners = new[] { Lang.T("Top left"), Lang.T("Top right"), Lang.T("Bottom left"), Lang.T("Bottom right") };
        var shortcut = string.IsNullOrWhiteSpace(g.HotkeyGameBar) ? Lang.T("Set a shortcut in Settings › Keyboard shortcuts.") : Lang.F($"Press {g.HotkeyGameBar} to show or hide it any time, in a game or on the desktop.");
        return Kit.Fold(Glyph.Game, "Game bar", "CPU, GPU and RAM in a corner while you play.", "CPU, GPU and RAM load in a corner of the screen while you play, with the graphics card's temperature when its driver reports it. Clicks go straight through to the game, and it measures only while it's showing.", Kit.FoldState.None,
            Kit.ToggleRow("Show in full-screen games", "Appears when a game fills the screen and goes when it closes. Browsers, video players and slide shows don't count. Hide it in a game with the shortcut; the next game shows it again.",
                o.AutoInGames, v => { o.AutoInGames = v; Save(); }, false, ""),
            Kit.Row("Show it now", shortcut, Kit.Btn("Show or hide", () => Hub.GameBar.Toggle())),
            Kit.Row("Corner", null, Kit.Segmented(corners, Math.Max(0, Array.IndexOf(Game.GameBar.Corners, o.Corner)), i => { o.Corner = Game.GameBar.Corners[i]; Save(); }, "Game bar corner")),
            Kit.ToggleRow("GPU", Hub.Monitor.GpuAvailable || !Hub.Monitor.GpuSourceKnown ? "Load from your graphics driver; NVIDIA cards also report their temperature." : "This PC's graphics driver doesn't report its load.", o.ShowGpu, v => { o.ShowGpu = v; Save(); }),
            Kit.ToggleRow("RAM", null, o.ShowRam, v => { o.ShowRam = v; Save(); }),
            Kit.ToggleRow("Clock", null, o.ShowClock, v => { o.ShowClock = v; Save(); }),
            Kit.Adv(Kit.ToggleRow("Show in screenshots, recordings and streams", "Off: Windows leaves the bar out of every capture, so clips stay clean.", o.InCaptures, v => { o.InCaptures = v; Save(); })),
            Kit.Row("Frame rate", "Not shown. Counting a game's frames takes a driver or code running inside the game, and WinOrbit never does either. NVIDIA's overlay or Windows' Game Bar (Win+G) can show it.", new FrameworkElement(), false));
    }

    /// <summary>It can be undone from a widget's menu too, and no longer once the widgets were moved or changed.</summary>
    private void ShowUndo() => _undo?.IsEnabled = Hub.Widgets.CanPutBack;

    private void RenderPlaced()
    {
        if (_placed is not null) Kit.KeepFocus(_placed, FillPlaced);
    }

    private void FillPlaced()
    {
        if (_placed is null) return;
        _placed.Children.Clear();
        var list = Hub.Settings.Widgets;
        if (list.Count == 0)
        {
            _placed.Children.Add(Ui.Text(Lang.T("No widgets yet. Pick one above — it appears on your desktop immediately."), "Text.Muted").With(t => t.Margin = new Thickness(0, 6, 0, 12)));
            return;
        }
        var first = true;
        foreach (var w in list.ToList())
        {
            var kind = WidgetCatalog.Find(w.Kind);
            if (kind is null || !AddOns.ShowsWidget(w.Kind)) continue;
            var mon = Monitors.Find(w.Monitor);
            var controls = Kit.Buttons(
                Kit.Switch(w.Visible, v => { Hub.Widgets.SetVisible(w, v); }, Lang.F($"Show {kind.Name}")),
                Kit.Slider(0.2, 1, w.Opacity, v => { w.Opacity = Math.Round(v, 2); Hub.Widgets.WindowOf(w)?.ApplyAppearance(); Hub.Store.Save(); }, v => $"{v * 100:0}%", 110)
                    .With(s => Kit.NameFromLabel(s, Lang.F($"{kind.Name} opacity"), null)),
                Ui.IconButton(Glyph.Delete, Lang.F($"Remove {kind.Name}"), () => Hub.Widgets.AskRemove(w)));
            var size = WidgetSizes.Match(w.Width, w.Height) is { } sid ? WidgetSizes.All.First(s => s.Id == sid).Name : $"{w.Width:0}×{w.Height:0}";
            var style = kind.Id == "clock" ? Lang.F($" · {Lang.T(ClockWidget.Styles.FirstOrDefault(s => s.Id == w.Variant).Name ?? "Minimal")}") : "";
            _placed.Children.Add(Kit.Row(kind.Name + style, $"{mon.Label} · {size}{(WidgetWindow.IsBare(w) ? Lang.T(" · bare") : "")}{(w.Pinned ? Lang.T(" · always on top") : "")}", controls, !first, kind.Glyph));
            first = false;
        }
    }

    private void ImportSet()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = Lang.T("WinOrbit desktop set") + "|*" + DesktopSets.Extension };
        if (dlg.ShowDialog() != true) return;
        DesktopSet? set;
        try { set = DesktopSets.Import(dlg.FileName); }
        catch (Exception ex) { Log.Error("Import set failed", ex); Dialogs.Message("Couldn’t import the set", ex.Message); return; }
        if (set is null) { Dialogs.Message("Not a desktop set", "That file isn't a WinOrbit desktop set, or none of its widgets are ones WinOrbit has."); return; }
        if (Dialogs.Confirm("Set imported", Lang.F($"“{set.Name}” is with your sets now. Use it?"), "Use it", "Later", "The widgets on your desktop are replaced. Profiles › Restore previous desktop brings them back."))
            DesktopSets.Apply(set);
    }

    private static void ExportSet(DesktopSet set)
    {
        var safe = string.Concat(set.Name.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim();
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = (safe.Length > 0 ? safe : Lang.T("Desktop set")) + DesktopSets.Extension, Filter = Lang.T("WinOrbit desktop set") + "|*" + DesktopSets.Extension };
        if (dlg.ShowDialog() != true) return;
        try { DesktopSets.Export(set, dlg.FileName); }
        catch (Exception ex) { Log.Error("Export set failed", ex); Dialogs.Message("Couldn't save the set", ex.Message); }
    }

    /// <summary>Put a set on the desktop after saying what happens to the widgets there now.</summary>
    internal static bool ConfirmAndApply(DesktopSet set)
    {
        if (Hub.Settings.Widgets.Count > 0 && !Dialogs.Confirm(Lang.F($"Use the {set.Name} set?"), "Your widgets are replaced by the set's, and the theme, the island's glance and liquid glass change with it.", "Use it", "Cancel",
                ProfileService.OwnIsKept ? "Profiles › Restore previous desktop still brings back your own from before the sets." : "Profiles › Restore previous desktop brings back what you have now.")) return false;
        DesktopSets.Apply(set);
        return true;
    }

    /// <summary>A set's card: a live miniature of the desktop it makes, its name, what's in it, and its buttons.</summary>
    private static Border SetCard(DesktopSet set, List<WidgetView> previews)
    {
        var active = Hub.Settings.ActiveSetId == set.Id;
        var sp = new StackPanel();
        var stage = new Button { Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = Lang.F($"Use the {set.Name} set"), Content = SetPreview(set, 372, previews) };
        System.Windows.Automation.AutomationProperties.SetName(stage, Lang.F($"Use the {set.Name} set"));
        stage.Click += (_, _) => ConfirmAndApply(set);
        sp.Children.Add(stage);
        var head = Ui.Grid("*,auto");
        head.Margin = new Thickness(2, 11, 0, 2);
        head.Children.Add(Ui.Text(set.Name, "Text.Body", 14, FontWeights.SemiBold));
        if (active) head.Children.Add(Ui.Text(Lang.T("IN USE"), "Text.Label", 9.5).With(t => { t.SetResourceReference(TextBlock.ForegroundProperty, "T.AccentText"); t.VerticalAlignment = VerticalAlignment.Center; }).At(0, 1));
        sp.Children.Add(head);
        sp.Children.Add(Ui.Text(set.Description, "Text.Caption", 11.5).With(t => { t.Margin = new Thickness(2, 0, 0, 0); t.Height = 48; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
        var theme = set.ThemeId.Length > 0 ? Hub.Theme.Find(set.ThemeId)?.Name : null;
        var facts = string.Join(" · ", new[] { theme, set.LiquidGlass switch { true => Lang.T("liquid glass"), false => Lang.T("no liquid glass"), _ => null }, Lang.F($"{set.Widgets.Count} widgets") }.Where(s => s is not null));
        sp.Children.Add(Ui.Text(facts, "Text.Label", 9.5).With(t => { t.Margin = new Thickness(2, 6, 0, 10); t.TextTrimming = TextTrimming.CharacterEllipsis; }));
        var buttons = new List<UIElement> { Kit.Btn(active ? "Use again" : "Use", () => ConfirmAndApply(set), null, !active) };
        buttons.Add(Ui.IconButton(Glyph.Share, "Share this set as a file", () => ExportSet(set)));
        if (!set.BuiltIn)
            buttons.Add(Ui.IconButton(Glyph.Delete, "Delete this set", () =>
            {
                if (Dialogs.Confirm("Delete this set?", Lang.F($"“{set.Name}” is removed from your sets. Widgets on the desktop stay as they are."), "Delete")) DesktopSets.Delete(set);
            }));
        sp.Children.Add(Kit.Buttons(buttons.ToArray()));
        var card = Kit.Card(sp, new Thickness(12));
        card.Width = 398;
        card.Margin = new Thickness(6);
        if (active) { card.SetResourceReference(Border.BorderBrushProperty, "T.Accent"); card.BorderThickness = new Thickness(1.5); }
        return card;
    }

    /// <summary>
    /// A small picture of the desktop a set makes: your wallpaper with the set's own widgets on it, live, placed the way
    /// <see cref="DesktopSets.Apply"/> places them on your main display and lettered after the set's clock.
    /// </summary>
    internal static FrameworkElement SetPreview(DesktopSet set, double width, List<WidgetView> previews)
    {
        var mon = Monitors.Primary;
        var scale = mon.Scale > 0 ? mon.Scale : 1;
        double dw = Math.Max(320, (mon.Bounds.Right - mon.Bounds.Left) / scale), dh = Math.Max(200, (mon.Bounds.Bottom - mon.Bounds.Top) / scale);
        var work = DesktopSets.WorkArea(mon);
        var workDip = new Rect(work.X / scale, work.Y / scale, work.Width / scale, work.Height / scale);
        var canvas = new Canvas { Width = dw, Height = dh, ClipToBounds = true, IsHitTestVisible = false };
        canvas.SetResourceReference(Panel.BackgroundProperty, "T.WashStrong");
        var wall = new Image { Stretch = Stretch.UniformToFill, Width = dw, Height = dh };
        canvas.Children.Add(wall);
        // The first start can draw this before the wallpaper has been read, so it follows. Bare pieces take light or dark
        // ink from the picture, as they do on the desktop.
        void Paint()
        {
            wall.Source = Hub.Wallpaper.Preview(mon.Device);
            WidgetWindow.PutInk(canvas.Resources, WidgetWindow.LightInk(Hub.Wallpaper.Palette.AverageLuminance));
        }
        Paint();
        wall.Loaded += (_, _) => { Hub.Wallpaper.BackdropsChanged += Paint; Paint(); };
        wall.Unloaded += (_, _) => Hub.Wallpaper.BackdropsChanged -= Paint;

        var keep = WidgetLook.Current;
        WidgetLook.Current = WidgetLook.LetteringFor(WidgetLook.LeadClock(set.Widgets.Select(w => new WidgetInstance { Kind = w.Kind, Variant = w.Variant, Visible = true })));
        try
        {
            var battery = DesktopSets.HasBattery();
            foreach (var w in set.Widgets)
            {
                if (WidgetCatalog.Find(w.Kind) is not { } kind || !AddOns.ShowsWidget(w.Kind) || (w.Kind == "battery" && !battery)) continue;
                WidgetView view;
                try { view = kind.Create(w.Clone()); } catch (Exception ex) { Log.Error($"Set preview: {w.Kind}", ex); continue; }
                view.Width = w.Width;
                view.Height = w.Height;
                if (WidgetWindow.IsBare(w)) view.SetResourceReference(EffectProperty, "W.BareShadow");
                var (x, y) = DesktopSets.ToPixels(w.X, w.Y, w.Width, w.Height, workDip);
                Canvas.SetLeft(view, x);
                Canvas.SetTop(view, y);
                canvas.Children.Add(view);
                previews.Add(view);
            }
        }
        finally { WidgetLook.Current = keep; }

        var height = Math.Round(width * dh / dw);
        var frame = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(10), ClipToBounds = true, BorderThickness = new Thickness(1), Child = new Viewbox { Stretch = Stretch.Uniform, Child = canvas } };
        frame.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        frame.Clip = new RectangleGeometry(new Rect(0, 0, width, height), 10, 10);
        return frame;
    }

    protected override void OnEnter()
    {
        void Again() { Rebuild(); foreach (var p in _previews) p.Start(); }
        Live(() => DesktopSets.Changed += Again, () => DesktopSets.Changed -= Again);
        Live(() => Hub.Widgets.Changed += RenderPlaced, () => Hub.Widgets.Changed -= RenderPlaced);
        Live(() => { Hub.Widgets.Changed += ShowUndo; ShowUndo(); }, () => Hub.Widgets.Changed -= ShowUndo);
        Live(() => Hub.Widgets.Editing = true, () => Hub.Widgets.Editing = false);
        // The previews tick once a minute, and only while this page is open.
        Live(() => { foreach (var p in _previews) p.Start(); }, () => { foreach (var p in _previews) p.Stop(); });
    }
}
