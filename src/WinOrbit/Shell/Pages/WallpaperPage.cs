using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using WinOrbit.WindowsIntegration;

namespace WinOrbit.Shell.Pages;

public sealed class WallpaperPage : PageBase
{
    private static string FitName(WallpaperFit fit) => fit switch
    {
        WallpaperFit.Center => Lang.T("Center"), WallpaperFit.Tile => Lang.T("Tile"), WallpaperFit.Stretch => Lang.T("Stretch"),
        WallpaperFit.Fit => Lang.T("Fit"), WallpaperFit.Fill => Lang.T("Fill"), _ => Lang.T("Span")
    };

    public override string Title => Lang.T("Wallpaper & Gradients");
    public override string Subtitle => Lang.T("WinOrbit reads your wallpaper locally, extracts its colours and blends every surface into it.");

    private Border? _gradientPreview;
    private StackPanel? _stops;

    protected override void Build()
    {
        var top = Ui.Grid("3*,16,2*", "auto");
        top.Margin = new Thickness(0, 0, 0, 16);
        var img = new Image { Stretch = Stretch.UniformToFill, Source = Hub.Wallpaper.Preview(Monitors.Primary.Device) };
        var frame = new Border { Height = 250, CornerRadius = new CornerRadius(18), Child = img, BorderThickness = new Thickness(1), ClipToBounds = true };
        frame.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        frame.SizeChanged += (_, _) => frame.Clip = new RectangleGeometry(new Rect(0, 0, frame.ActualWidth, frame.ActualHeight), 18, 18);
        top.Children.Add(frame);

        var info = new StackPanel();
        var path = Hub.Wallpaper.CurrentPath;
        info.Children.Add(Ui.Text(Lang.T("CURRENT WALLPAPER"), "Text.Label"));
        var liveName = Hub.Wallpaper.UsingLiveCapture ? Lang.F($"{Hub.Wallpaper.LiveApp} (live)") : null;
        info.Children.Add(Ui.Text(liveName ?? (string.IsNullOrEmpty(path) ? Lang.T("Solid colour") : Path.GetFileName(path)), "Text.Sub", 15).With(t => { t.Margin = new Thickness(0, 4, 0, 2); t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
        info.Children.Add(Ui.Text((Hub.Wallpaper.Palette.AverageLuminance > 0.5 ? Lang.F($"{(Hub.Wallpaper.UsingLiveCapture ? Lang.F($"Snapshot {Hub.Wallpaper.LastCapture:HH:mm} · ") : Lang.F($"Fit: {FitName(Hub.Wallpaper.Fit)} · "))}bright image{(Monitors.All().Count > 1 ? Lang.F($" · {Monitors.All().Count} displays") : "")}") : Lang.F($"{(Hub.Wallpaper.UsingLiveCapture ? Lang.F($"Snapshot {Hub.Wallpaper.LastCapture:HH:mm} · ") : Lang.F($"Fit: {FitName(Hub.Wallpaper.Fit)} · "))}dark image{(Monitors.All().Count > 1 ? Lang.F($" · {Monitors.All().Count} displays") : "")}")), "Text.Caption", 12));
        info.Children.Add(Ui.Text(Lang.T("EXTRACTED PALETTE"), "Text.Label").With(t => t.Margin = new Thickness(0, 18, 0, 8)));
        info.Children.Add(HomePage.PaletteStrip(30, c => ThemeSpread.Change(() => Hub.Theme.Edit(x => { x.AccentFromWallpaper = false; x.AccentDark = ColorMath.Hex(ColorMath.ForMode(c, true)); x.AccentLight = ColorMath.Hex(ColorMath.ForMode(c, false)); }))));
        info.Children.Add(Ui.Text(Lang.T("Click a colour to use it as your accent."), "Text.Caption", 11.5));
        info.Children.Add(Kit.Buttons(
            Kit.Btn("Change wallpaper", () => Island.IslandWindow.OpenUri("ms-settings:personalization-background"), Glyph.Picture),
            Kit.Btn("Re-scan", async () => { await Hub.Wallpaper.RefreshAsync(true); Rebuild(); }, Glyph.Refresh)).With(b => b.Margin = new Thickness(0, 16, 0, 0)));
        top.Children.Add(Kit.Card(info, new Thickness(20, 16, 20, 18)).At(0, 2));
        Children.Add(top);

        Children.Add(Kit.Open(Kit.Fold(Glyph.Picture, "Wallpaper awareness", "Colours that follow your wallpaper.", null, Kit.FoldState.None,
            Kit.ToggleRow("Extract colours from my wallpaper", "When off, WinOrbit uses a neutral built-in palette. Glass still shows your wallpaper, and text still adapts to how bright it is.", Hub.Settings.WallpaperAutoExtract, v =>
            {
                Hub.Settings.WallpaperAutoExtract = v; Hub.Store.Save(); Hub.Theme.Apply();
            }, false),
            Kit.ToggleRow("Match live wallpapers", Hub.Wallpaper.LiveApp is { } app
                    ? Lang.F($"{app} is drawing your desktop. WinOrbit takes an in-memory snapshot of just the wallpaper layer every few minutes (paused during fullscreen apps) so the glass matches what you see. Nothing is saved to disk.")
                    : "For Wallpaper Engine and Lively Wallpaper. Takes an in-memory snapshot of just the wallpaper layer every few minutes; never captures other windows.",
                Hub.Settings.LiveWallpaperCapture, async v => { Hub.Settings.LiveWallpaperCapture = v; Hub.Store.Save(); await Hub.Wallpaper.RefreshAsync(true); Rebuild(); }),
            Kit.Row("Updates", "Changes are detected the moment Windows reports a new wallpaper or slideshow image — no polling.", Kit.Chip("Automatic", "T.Good", Glyph.Check)))));

        // ---------------- gradient editor ----------------
        var g = Hub.Theme.Current.Gradient;
        _gradientPreview = new Border { Height = 120, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 4, 0, 14), BorderThickness = new Thickness(1) };
        _gradientPreview.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        _stops = new StackPanel();
        var custom = new StackPanel { Visibility = g.FromWallpaper ? Visibility.Collapsed : Visibility.Visible };
        custom.Children.Add(Kit.Row("Colour stops", "Two to six stops; offset is the position along the gradient.", Kit.Btn("Add stop", AddStop, Glyph.Add)));
        custom.Children.Add(_stops);
        var editor = new StackPanel();
        editor.Children.Add(_gradientPreview);
        editor.Children.Add(Kit.ToggleRow("Generate from wallpaper", "Keep the gradient in step with the wallpaper automatically.", g.FromWallpaper, v =>
        {
            Hub.Theme.Edit(t =>
            {
                t.Gradient.FromWallpaper = v;
                if (!v && t.Gradient.Stops.Count < 2) t.Gradient.Stops = Hub.Wallpaper.Palette.ToGradientStops();
            });
            custom.Visibility = v ? Visibility.Collapsed : Visibility.Visible;
            RenderStops();
        }, false));
        editor.Children.Add(Kit.Row("Type", null, Kit.Segmented(new[] { "Linear", "Radial" }, g.Kind == GradientKind.Linear ? 0 : 1, i => Edit(t => t.Gradient.Kind = i == 0 ? GradientKind.Linear : GradientKind.Radial))));
        editor.Children.Add(Kit.SliderRow("Angle", "Direction of a linear gradient.", 0, 360, g.Angle, v => Edit(t => t.Gradient.Angle = Math.Round(v)), v => $"{v:0}°"));
        editor.Children.Add(Kit.SliderRow("Strength", "How strongly the gradient washes through glass surfaces.", 0, 1, g.Opacity, v => Edit(t => t.Gradient.Opacity = v), v => $"{v * 100:0}%"));
        editor.Children.Add(Kit.SliderRow("Saturation", null, 0, 2, g.Saturation, v => Edit(t => t.Gradient.Saturation = v), v => $"{v * 100:0}%"));
        editor.Children.Add(custom);
        Children.Add(Kit.Section("Gradient", "The gradient tints the island, widgets and this window so they feel cut from the same material as your desktop.", editor));

        // presets
        var presets = Kit.Gallery();
        foreach (var (name, stops) in GradientPresets)
        {
            var def = new GradientDef { FromWallpaper = false, Angle = 135, Stops = stops.Select((c, i) => new GradientStopDef(c, i / (double)(stops.Length - 1))).ToList() };
            var b = new Press { Width = 132, Height = 76, Margin = new Thickness(6), CornerRadius = new CornerRadius(12), Background = ThemeEngine.BuildGradient(def, def.Stops, 1), ToolTip = Lang.F($"Use {Lang.T(name)}") };
            b.Child = Ui.Text(Lang.T(name), "Text.Caption", 11.5, FontWeights.SemiBold).With(t => { t.Foreground = Brushes.White; t.VerticalAlignment = VerticalAlignment.Bottom; t.Margin = new Thickness(10, 0, 0, 8); });
            System.Windows.Automation.AutomationProperties.SetName(b, Lang.T(name));
            b.Pressed += () =>
            {
                Hub.Theme.Edit(t => { t.Gradient.FromWallpaper = false; t.Gradient.Stops = def.Stops.Select(s => new GradientStopDef(s.Color, s.Offset)).ToList(); });
                Rebuild();
            };
            presets.Children.Add(b);
        }
        Children.Add(Kit.Fold(Glyph.Star, "Gradient presets", "Starting points. Click to use one.", null, Kit.FoldState.None, presets));

        Children.Add(Kit.Fold(Glyph.Photo, "Gradient wallpaper", "Make a wallpaper from the gradient.", null, Kit.FoldState.None,
            Kit.Row("Use this gradient as my wallpaper", "Renders the gradient at your screen resolution and sets it as the desktop background. Your current wallpaper is remembered and restored by “Revert all” on Windows Tweaks.",
                Kit.Btn("Apply as wallpaper", ApplyAsWallpaper, Glyph.Picture), false)));
        RenderStops();
    }

    private static readonly (string, string[])[] GradientPresets =
    {
        ("Aurora", new[] { "#5EE7DF", "#4F7CFF", "#7B3FE4" }), ("Dusk", new[] { "#FF9A8B", "#FF6A88", "#7A3C8F" }),
        ("Ocean", new[] { "#2BC0E4", "#1E5FAF", "#0B1E3F" }), ("Ember", new[] { "#FFC371", "#FF5F6D", "#5A1F3D" }),
        ("Forest", new[] { "#A8E063", "#2E8B57", "#0F3B2E" }), ("Graphite", new[] { "#8E9EAB", "#4B5763", "#1C2128" }),
        ("Lavender", new[] { "#E0C3FC", "#8EC5FC", "#5B6CD8" }), ("Sunset", new[] { "#FDE38A", "#F6A15B", "#B0466D" }),
    };

    private void Edit(Action<Theme> a) { Hub.Theme.Edit(a); UpdatePreview(); }

    private void UpdatePreview()
    {
        if (_gradientPreview is null) return;
        var g = Hub.Theme.Current.Gradient;
        var stops = g.FromWallpaper || g.Stops.Count < 2 ? Hub.Wallpaper.Palette.ToGradientStops() : g.Stops;
        _gradientPreview.Background = ThemeEngine.BuildGradient(g, stops, 1);
    }

    private void RenderStops()
    {
        UpdatePreview();
        if (_stops is null) return;
        _stops.Children.Clear();
        var list = Hub.Theme.Current.Gradient.Stops;
        for (var i = 0; i < list.Count; i++)
        {
            var index = i;
            var field = new ColorField(ColorMath.Parse(list[i].Color), Lang.F($"Stop {i + 1} colour"));
            field.Changed += c => Edit(t => t.Gradient.Stops[index].Color = ColorMath.Hex(c));
            var row = Kit.Buttons(field,
                Kit.Slider(0, 1, list[i].Offset, v => Edit(t => t.Gradient.Stops[index].Offset = Math.Round(v, 3)), v => $"{v * 100:0}%", 180)
                    .With(s => Kit.NameFromLabel(s, Lang.F($"Stop {index + 1} position"), null)),
                Ui.IconButton(Glyph.Delete, "Remove stop", () => { if (Hub.Theme.Current.Gradient.Stops.Count <= 2) return; Edit(t => t.Gradient.Stops.RemoveAt(index)); RenderStops(); }));
            row.Margin = new Thickness(0, 4, 0, 4);
            _stops.Children.Add(row);
        }
    }

    private void AddStop()
    {
        if (Hub.Theme.Current.Gradient.Stops.Count >= 6) return;
        Edit(t => t.Gradient.Stops.Add(new GradientStopDef(ColorMath.Hex(Hub.Wallpaper.Palette.Complement), 1)));
        RenderStops();
    }

    private void ApplyAsWallpaper()
    {
        if (!Dialogs.Confirm("Change your wallpaper?", "Your desktop background will be replaced with this gradient. Your current wallpaper is backed up and can be restored from Windows Tweaks › Revert all.", "Set wallpaper")) return;
        var g = Hub.Theme.Current.Gradient;
        var stops = g.FromWallpaper || g.Stops.Count < 2 ? Hub.Wallpaper.Palette.ToGradientStops() : g.Stops;
        var mon = Monitors.Primary;
        try { Tweaks.ApplyGradientWallpaper(ThemeEngine.BuildGradient(g, stops, 1), mon.Bounds.Width, mon.Bounds.Height); }
        catch (Exception ex) { Dialogs.Message("Couldn’t change wallpaper", ex.Message); }
    }
}
