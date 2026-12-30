using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Shell.Pages;

public sealed class AppearancePage : PageBase
{
    public override string Title => "Appearance";
    public override string Subtitle => Lang.T("Choose a theme, set dark and light behaviour, accent colours, typography and motion. Changes apply instantly.");

    private static readonly string[] Fonts = { "Segoe UI Variable Display", "Segoe UI Variable Text", "Segoe UI", "Bahnschrift", "Cascadia Code", "Inter", "Aptos", "Selawik" };

    protected override void Build()
    {
        Children.Add(Kit.Open(Kit.Fold(Glyph.Color, "Themes", "The whole look in one click.", "Built-in themes are tuned for both dark and light. Editing one makes your own copy, so the originals are always available.", Kit.FoldState.None, ThemeGallery(palettes: false))));
        Children.Add(Kit.Fold(Glyph.Education, "Colour palettes", "The ones people know from code editors.", "Each has its own background, text and accent. Most switch to their light flavour with Windows.", Kit.FoldState.None, ThemeGallery(palettes: true)));

        var t = Hub.Theme.Current;
        var modes = new[] { ThemeMode.Auto, ThemeMode.Dark, ThemeMode.Light, ThemeMode.Scheduled };
        var schedule = Kit.Buttons(
            Ui.Text(Lang.T("Light at"), "Text.Caption").With(x => x.VerticalAlignment = VerticalAlignment.Center),
            TimeBox("Light at", t.LightAt, v => Hub.Theme.Edit(x => x.LightAt = v)),
            Ui.Text(Lang.T("Dark at"), "Text.Caption").With(x => { x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new Thickness(14, 0, 0, 0); }),
            TimeBox("Dark at", t.DarkAt, v => Hub.Theme.Edit(x => x.DarkAt = v)));
        var scheduleRow = Kit.Row("Schedule", "Switch at fixed times each day.", schedule);
        scheduleRow.Visibility = t.Mode == ThemeMode.Scheduled ? Visibility.Visible : Visibility.Collapsed;
        Children.Add(Kit.Open(Kit.Fold(Glyph.Moon, "Mode", "Dark, light or by the clock.", null, Kit.FoldState.None,
            Kit.Row("Colour mode", "Auto follows Windows' app mode and updates the moment you change it.",
                Kit.Segmented(new[] { "Auto", "Dark", "Light", "Scheduled" }, Math.Max(0, Array.IndexOf(modes, t.Mode)), i =>
                {
                    ThemeSpread.Change(() => Hub.Theme.Edit(x => x.Mode = modes[i]));
                    scheduleRow.Visibility = modes[i] == ThemeMode.Scheduled ? Visibility.Visible : Visibility.Collapsed;
                }, "Colour mode"), false),
            scheduleRow)));

        var darkAccent = new ColorField(ColorMath.Parse(t.AccentDark), Lang.T("Dark mode accent"));
        darkAccent.Changed += c => Hub.Theme.Edit(x => { x.AccentDark = ColorMath.Hex(c); x.AccentFromWallpaper = false; });
        var lightAccent = new ColorField(ColorMath.Parse(t.AccentLight), Lang.T("Light mode accent"));
        lightAccent.Changed += c => Hub.Theme.Edit(x => { x.AccentLight = ColorMath.Hex(c); x.AccentFromWallpaper = false; });
        var custom = new StackPanel { Visibility = t.AccentFromWallpaper ? Visibility.Collapsed : Visibility.Visible };
        custom.Children.Add(Kit.Row("Dark mode accent", null, darkAccent));
        custom.Children.Add(Kit.Row("Light mode accent", null, lightAccent));
        var match = Kit.ToggleRow("Match my wallpaper", "Pick the accent from the wallpaper automatically and update it when the wallpaper changes.", t.AccentFromWallpaper, v =>
        {
            if (Hub.Theme.Current.AccentFromWallpaper != v) Hub.Theme.Edit(x => x.AccentFromWallpaper = v);   // a colour picked below has already changed it
            custom.Visibility = v ? Visibility.Collapsed : Visibility.Visible;
        }, false);
        var presets = new WrapPanel();
        foreach (var preset in AccentPresets.All)
        {
            var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1), Background = new SolidColorBrush(ColorMath.Parse(Hub.Theme.IsDark ? preset.Dark : preset.Light)) };
            dot.SetResourceReference(Border.BorderBrushProperty, "T.StrokeStrong");
            var pick = new Button { Content = dot, ToolTip = Lang.T(preset.Name), Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(3) };
            pick.SetResourceReference(StyleProperty, "Button.Icon");
            System.Windows.Automation.AutomationProperties.SetName(pick, Lang.F($"{Lang.T(preset.Name)} accent"));
            var chosen = preset;
            pick.Click += (_, _) =>
            {
                ThemeSpread.Change(() => Hub.Theme.Edit(x =>
                {
                    x.AccentFromWallpaper = false; x.AccentDark = chosen.Dark; x.AccentLight = chosen.Light;
                    darkAccent.Color = ColorMath.Parse(chosen.Dark); lightAccent.Color = ColorMath.Parse(chosen.Light); custom.Visibility = Visibility.Visible;
                }));
                Kit.SwitchOf(match).IsChecked = false;
            };
            presets.Children.Add(pick);
        }
        Children.Add(Kit.Open(Kit.Fold(Glyph.Personalize, "Accent colour", "Controls, progress and the glow in glass.", null, Kit.FoldState.None,
            Kit.Row("Colour", "White gives a clean white island and Control Centre, like a phone's liquid glass; this window then keeps its green switches.", presets),
            Kit.ToggleRow("Things in their own colour", "Sound is green, a timer orange, a download blue, and Control Centre switches light up like a phone's. Off uses your accent. Master mode changes each colour.", Hub.Settings.Island.ColourfulControls, v =>
            {
                Hub.Settings.Island.ColourfulControls = v; Hub.Store.Save(); Hub.Theme.Apply();
            }, false),
            Kit.ToggleRow("White Control Centre switches", "A switch that is on turns white, with its icon in colour, and the sliders fill white (blue on light glass). Off fills them with your accent or their own colours.", Hub.Settings.Island.WhiteControls, v =>
            {
                Hub.Settings.Island.WhiteControls = v; Hub.Store.Save(); Hub.Theme.Apply();
            }, false),
            Kit.ToggleRow("Text in the Control Centre", "Show the names and states of switches and sliders. Off leaves only the icons, like a phone, and a more compact Control Centre; hover one to see its name.", Hub.Settings.Island.ControlLabels, v =>
            {
                Hub.Settings.Island.ControlLabels = v; Hub.Store.Save(); Hub.Island.Apply();
            }, false),
            match,
            custom,
            Kit.Row("Use a wallpaper colour", "Click a swatch to make it your accent.", HomePage.PaletteStrip(24, c =>
            {
                ThemeSpread.Change(() => Hub.Theme.Edit(x =>
                {
                    x.AccentFromWallpaper = false; x.AccentDark = ColorMath.Hex(ColorMath.ForMode(c, true)); x.AccentLight = ColorMath.Hex(ColorMath.ForMode(c, false));
                    darkAccent.Color = ColorMath.Parse(x.AccentDark); lightAccent.Color = ColorMath.Parse(x.AccentLight); custom.Visibility = Visibility.Visible;
                }));
                Kit.SwitchOf(match).IsChecked = false;
            })))));

        var installed = new HashSet<string>(System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source), StringComparer.OrdinalIgnoreCase);
        var available = Fonts.Where(f => installed.Contains(f) || f.StartsWith("Segoe UI")).ToList();
        Children.Add(Kit.Adv(Kit.Fold(Glyph.Edit, "Typography & shape", "Font, text size and roundness.", null, Kit.FoldState.None,
            Kit.Row("Typeface", "Fonts installed on this PC.", Kit.Combo(available, Math.Max(0, available.IndexOf(t.FontFamily)), i => Hub.Theme.Edit(x => x.FontFamily = available[i])), false),
            Kit.SliderRow("Text size", null, 0.85, 1.3, t.FontScale, v => Hub.Theme.Edit(x => x.FontScale = v), v => $"{v * 100:0}%"),
            Kit.SliderRow("Corner radius", "Roundness of cards, widgets and panels.", 0, 36, t.CornerRadius, v => Hub.Theme.Edit(x => x.CornerRadius = Math.Round(v)), v => $"{v:0} px"))));

        Children.Add(Kit.Fold(Glyph.Play, "Motion", "Less movement, or none.", null, Kit.FoldState.None,
            Kit.ToggleRow("Reduce motion", "Removes movement everywhere in WinOrbit (the island, widgets and this window) without changing the look.", Hub.Settings.General.ReducedMotion, v =>
            {
                Hub.Settings.General.ReducedMotion = v; Hub.Store.Save(); Hub.Theme.Apply();
            }, false),
            Kit.Adv(Kit.SliderRow("Animation intensity", "How lively transitions feel: higher is quicker with a bit more bounce, lower is slower and softer. 0 turns animations off.", 0, 1.5, t.Animation, v => Hub.Theme.Edit(x => x.Animation = v), v => v < 0.05 ? Lang.T("Off") : $"{v * 100:0}%"))));

        var materials = new[] { "acrylic", "mica", "glass" };
        var lens = Hub.Theme.HasLens;
        var liquid = LiquidRow();
        Grid LiquidRow() => Kit.ToggleRow("Liquid glass", !Hub.Settings.General.CurvedGlass
                ? "Off because Curved glass edges is off. Turning liquid glass on turns curved edges back on."
                : lens ? "A thick, rounded rim that bends your wallpaper round the edges of the island, widgets and launcher, and moves when the glass does. Off keeps a thin, calm frosted edge."
                : ThemeEngine.HasLiquid(Hub.Theme.Current) ? "Off because Glass strength is at 0%. Turning liquid glass on puts it back to 100%."
                : Lang.F($"This look has a thin, calm edge. Turning liquid glass on switches to {Hub.Theme.Find(ThemeEngine.LiquidFallback)?.Name ?? Lang.T("a liquid look")}, with a thick rim that bends your wallpaper."),
            Hub.Theme.LiquidShowing, v => { Hub.Theme.SetLiquidGlass(v); Rebuild(); }, false, Glyph.Drop);
        void Strength(double v)
        {
            Hub.Settings.General.GlassStrength = v;
            Hub.Store.Save();
            Hub.Theme.Apply();
            if (Hub.Theme.HasLens == lens || liquid.Parent is not Panel rows) return;
            // Up or down past where the look has a lens: the switch above says so. The slider stays under the pointer.
            lens = Hub.Theme.HasLens;
            var at = rows.Children.IndexOf(liquid);
            rows.Children.RemoveAt(at);
            rows.Children.Insert(at, liquid = LiquidRow());
        }
        var solid = Hub.Theme.Glass.TintOpacity >= 1;
        Children.Add(Kit.Fold(Glyph.Drop, "Glass", "How clear, how curved, and what shows through.", null, Kit.FoldState.None,
            liquid,
            Kit.SliderRow("Glass strength", solid
                    ? "This look is solid, so there is no glass to change. Pick a glass look first."
                    : "How clear the glass is and how much its edge bends what is behind it, on every look. 100% is the look as it was made. Changes the island and widgets while you drag.",
                0, 2, Hub.Settings.General.GlassStrength, Strength, v => $"{v * 100:0}%", true, 0.05)
                .With(r => r.IsEnabled = !solid),
            Kit.Adv(Kit.ToggleRow("Curved glass edges", "The wallpaper bends round the rim of the island, widgets and launcher like thick glass, and the edge catches the light under the pointer. Uses the graphics card; turns itself off if WinOrbit falls back to software rendering.",
                Hub.Settings.General.CurvedGlass, v => { Hub.Settings.General.CurvedGlass = v; Hub.Store.Save(); Hub.Theme.Apply(); Rebuild(); })),
            Kit.Row("Surface", "What the island and widgets are made of. Gradient fades your accent into the wallpaper's colours; Smoked, Solid and Black are calmer. Set them apart under Dynamic Island and Widgets.",
                SurfacePicker(), true, Glyph.Color),
            LiveGlassRow()));
        Children.Add(Kit.Adv(Kit.Fold(Glyph.Tiles, "Window material", "What is behind this settings window.", null, Kit.FoldState.None,
            Kit.Row("Backdrop", "Acrylic blurs what is behind the window, Mica tints from the wallpaper, Glass uses WinOrbit's own frosted wallpaper.",
                Kit.Segmented(new[] { "Acrylic", "Mica", "Glass" }, Math.Max(0, Array.IndexOf(materials, Hub.Settings.General.WindowMaterial)), i =>
                {
                    Hub.Settings.General.WindowMaterial = materials[i]; Hub.Store.Save(); Owner?.ApplyBackdrop();
                }), false))));
    }

    /// <summary>One surface for the island and the widgets together (each can still be set on its own page).</summary>
    internal static FrameworkElement SurfacePicker()
    {
        var m = GlassSurface.Materials;
        return Kit.Segmented(m, Math.Max(0, Array.IndexOf(m, GlassSurface.Material(Hub.Settings.Island.Material))), i => SetSurface(m[i]), "Surface");
    }

    internal static void SetSurface(string material)
    {
        Hub.Settings.Island.Material = material;
        Hub.Settings.Layout.WidgetMaterial = material;
        Hub.Store.Save();
        Hub.Island.Apply();
        Hub.Widgets.Apply();
    }

    /// <summary>The Live glass switch, here and on the first start.</summary>
    internal static FrameworkElement LiveGlassRow() =>
        Kit.ToggleRow("Live glass", LiveGlass.Supported
                ? Lang.F($"Glass shows the windows behind it, not just your wallpaper. Uses Windows' screen capture only while glass is showing and something changes; the small blurred picture stays in memory, never saved or sent. The Screen glow's ripple uses it too, with one sharp picture each time. Screenshots include WinOrbit: the glass holds still for a moment while you take one. Screen recordings and screen sharing leave WinOrbit out, or the glass would capture itself. Glass surface only. Off by default.{(Hub.LiveGlass?.Problem is { } problem ? Lang.F($" Currently off: {problem}") : "")}")
                : "Needs Windows 11: earlier versions mark a captured screen with a yellow frame.",
            Hub.Settings.General.LiveGlass, v => { Hub.Settings.General.LiveGlass = v; Hub.Store.Save(); Hub.LiveGlass?.Apply(); }, true, Glyph.View)
            .With(r => r.IsEnabled = LiveGlass.Supported);

    private static TextBox TimeBox(string name, string value, Action<string> changed)
    {
        var tb = new TextBox { Text = value, Width = 70, TextAlignment = TextAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(tb, Lang.T(name));
        tb.LostFocus += (_, _) =>
        {
            if (ProfileService.TryTime(tb.Text, out var ts)) { tb.Text = value = $"{ts.Hours:00}:{ts.Minutes:00}"; changed(value); }
            else tb.Text = value;
        };
        return tb;
    }

    private WrapPanel ThemeGallery(bool palettes)
    {
        var wrap = Kit.Gallery();
        foreach (var theme in Hub.Theme.Offered.Where(t => (t.BuiltIn && Presets.Palettes.Contains(t.Id)) == palettes))
        {
            var active = theme.Id == Hub.Theme.Current.Id;
            var card = new Border { Width = 214, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(active ? 2 : 1), Cursor = Cursors.Hand, Padding = new Thickness(0) };
            card.SetResourceReference(Border.BorderBrushProperty, active ? "T.Accent" : "T.Rim");
            card.SetResourceReference(Border.BackgroundProperty, "T.CardGlass");
            var sp = new StackPanel();
            sp.Children.Add(Swatch(theme));
            var text = new StackPanel { Margin = new Thickness(14, 10, 14, 12) };
            var title = Ui.Grid("*,auto");
            title.Children.Add(Ui.Text(theme.Shown, "Text.Body", 13.5, FontWeights.SemiBold).With(x => x.TextTrimming = TextTrimming.CharacterEllipsis));
            if (active) title.Children.Add(Ui.Icon(Glyph.Check, 12, "T.Accent").At(0, 1));
            text.Children.Add(title);
            text.Children.Add(Ui.Text(theme.BuiltIn ? Lang.T(theme.Description) : (theme.BasedOn.Length > 0 ? Lang.F($"Your theme · based on {(Presets.All.FirstOrDefault(p => p.Id == theme.BasedOn)?.Name ?? Lang.T("a preset"))}") : Lang.T("Your theme")), "Text.Caption", 11.5)
                .With(x => { x.MaxHeight = 34; x.TextTrimming = TextTrimming.CharacterEllipsis; x.Margin = new Thickness(0, 3, 0, 0); }));
            sp.Children.Add(text);
            card.Child = sp;
            var pick = new Button { Content = card, Margin = new Thickness(6), Tag = theme.Id };
            pick.SetResourceReference(StyleProperty, "Button.Preview");
            pick.Click += (_, _) =>
            {
                var keyboard = pick.IsKeyboardFocusWithin;
                ThemeSpread.Change(() => { Hub.Theme.Use(theme.Id); Rebuild(); });
                if (keyboard)
                    SettingsSearch.Walk(this).OfType<Button>().FirstOrDefault(b => Equals(b.Tag, theme.Id))?.Focus();
            };
            card.MouseEnter += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "T.CardHover");
            card.MouseLeave += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "T.CardGlass");
            System.Windows.Automation.AutomationProperties.SetName(pick, (active ? Lang.F($"Theme {theme.Name}, selected") : Lang.F($"Theme {theme.Name}")));
            wrap.Children.Add(pick);
        }
        return wrap;
    }

    /// <summary>
    /// How a theme's glass is drawn on its small card: the frost scaled to the card (a full-screen blur of 44 is about
    /// 5 px on a 214 px card), the tint as strong as the theme's (with a floor so the lines stay readable), and a thick
    /// rim for liquid looks.
    /// </summary>
    internal static (double Blur, double Tint, double Rim) SwatchLook(GlassParams p) =>
        (Math.Clamp(p.Blur * 0.12, 0, 8), Math.Clamp(p.TintOpacity, 0.14, 1), p.Liquid > 0 ? 2.5 : 1);

    /// <summary>A small rendering of a theme: its gradient over the wallpaper, and a chip of its glass.</summary>
    private static Grid Swatch(Theme t)
    {
        var g = new Grid { Height = 96 };
        var clip = new RectangleGeometry(new Rect(0, 0, 214, 96), 15, 15);
        g.Clip = new CombinedGeometry(GeometryCombineMode.Intersect, clip, new RectangleGeometry(new Rect(0, 0, 214, 200)));
        var wall = Hub.Wallpaper.Backdrop(Monitors.Primary.Device);
        if (wall is not null) g.Children.Add(new Image { Source = wall, Stretch = Stretch.UniformToFill });
        var stops = Hub.Theme.StopsOf(t.Gradient);
        g.Children.Add(new Border { Background = ThemeEngine.BuildGradient(t.Gradient, stops, Math.Min(1, t.Gradient.Opacity + 0.25)) });
        var dark = t.Mode != ThemeMode.Light;
        var p = dark ? t.Dark : t.Light;
        var look = SwatchLook(p);
        var radius = Math.Min(16, t.CornerRadius * 0.6);
        var chip = new Border { Width = 110, Height = 46, CornerRadius = new CornerRadius(radius), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 0, 0, 14), BorderThickness = new Thickness(look.Rim) };
        chip.BorderBrush = look.Rim > 1
            ? new LinearGradientBrush(Colors.White.Alpha(0.85), Colors.White.Alpha(0.12), 70)   // the liquid looks' thick, lit rim
            : new SolidColorBrush(Colors.White.Alpha(0.25 + p.BorderIntensity * 0.35));
        // The glass itself: the wallpaper behind the chip, frosted as much as the theme frosts it, under its real tint.
        var body = new Grid { ClipToBounds = true };
        body.Clip = new RectangleGeometry(new Rect(0, 0, 110 - 2 * look.Rim, 46 - 2 * look.Rim), Math.Max(0, radius - look.Rim), Math.Max(0, radius - look.Rim));
        if (wall is not null)
        {
            var behind = new Image { Source = wall, Stretch = Stretch.UniformToFill, Width = 214, Height = 96, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-14 - look.Rim, -36 - look.Rim, 0, 0) };
            if (look.Blur > 0.5) behind.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = look.Blur, KernelType = System.Windows.Media.Effects.KernelType.Gaussian };
            body.Children.Add(new Canvas { ClipToBounds = false, Children = { behind } });
        }
        body.Children.Add(new Border { Background = new SolidColorBrush(ColorMath.Parse(p.Tint).Alpha(look.Tint)) });
        var accent = t.AccentFromWallpaper && Hub.Settings.WallpaperAutoExtract ? ColorMath.ForMode(Hub.Wallpaper.Palette.Accent, dark) : ColorMath.Parse(dark ? t.AccentDark : t.AccentLight);
        var inner = new StackPanel { Margin = new Thickness(10, 9, 10, 0) };
        var line = ThemeEngine.TextColour(dark ? t.TextDark : t.TextLight, dark, ColorMath.Parse(p.Tint), out var own);
        inner.Children.Add(new Border { Height = 5, Width = 54, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(own ? line : (dark ? Colors.White : Colors.Black).Alpha(0.7)), HorizontalAlignment = HorizontalAlignment.Left });
        inner.Children.Add(new Border { Height = 5, Width = 76, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(accent), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) });
        body.Children.Add(inner);
        chip.Child = body;
        g.Children.Add(chip);
        g.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(accent), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 14, 14) });
        return g;
    }
}
