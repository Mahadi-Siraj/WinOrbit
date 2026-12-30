using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Wallpaper;
using Microsoft.Win32;

namespace WinOrbit.Design;

/// <summary>
/// Turns a <see cref="Theme"/> plus the wallpaper palette into the live resource set every surface binds to.
/// All visuals reference these keys through DynamicResource, so a change repaints the whole product instantly.
/// </summary>
public sealed class ThemeEngine
{
    /// <summary>
    /// A theme's font by name only. WPF also takes a place to fetch a font from, even on another computer, and a theme can
    /// come from anyone.
    /// </summary>
    internal static string FontName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Any(char.IsLetter) && name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '&' or '\'')
            ? name.Trim() : "Segoe UI Variable Display";

    public Theme Current { get; private set; } = Presets.All[0].Clone();
    public bool IsDark { get; private set; } = true;
    public Color Accent { get; private set; }
    /// <summary>The look's glass as it is drawn: at the strength chosen for all looks.</summary>
    public GlassParams Glass => Strengthen(IsDark ? Current.Dark : Current.Light, _store.Settings.General.GlassStrength);
    public List<Theme> UserThemes { get; } = new();
    public IEnumerable<Theme> All => Presets.All.Concat(UserThemes);
    /// <summary>The themes the gallery and tray offer (retired look-alikes only while in use).</summary>
    public IEnumerable<Theme> Offered => Presets.Offered(All, Current.Id);

    /// <summary>Resources were rebuilt.</summary>
    public event Action? Applied;

    /// <summary>
    /// The settings window's accent, merged into its resources: only filled while the chosen accent has no colour
    /// (see <see cref="SettingsColours"/>). Previews of widgets and the island in there merge <see cref="ChosenAccent"/>
    /// instead, so they show the colours the real ones have.
    /// </summary>
    internal ResourceDictionary SettingsAccent { get; } = new();
    internal ResourceDictionary ChosenAccent { get; } = new();

    private readonly ResourceDictionary _resources;
    private readonly Store _store;
    private readonly WallpaperEngine _wallpaper;
    private readonly DispatcherTimer _scheduleTimer;

    public ThemeEngine(Store store, WallpaperEngine wallpaper, ResourceDictionary resources)
    {
        _resources = resources;
        _store = store;
        _wallpaper = wallpaper;
        _scheduleTimer = new DispatcherTimer();
        _scheduleTimer.Tick += (_, _) => Apply();
    }

    public void Load()
    {
        _undo.Clear();
        _redo.Clear();
        _lastSnapshot = DateTime.MinValue;
        UserThemes.Clear();
        UserThemes.AddRange(_store.LoadUserThemes().Where(t => !t.BuiltIn));
        var id = _store.Settings.ActiveThemeId;
        Current = (All.FirstOrDefault(t => t.Id == id) ?? Presets.All[0]).Clone();
    }

    public Theme? Find(string id) => All.FirstOrDefault(t => t.Id == id);

    /// <summary>The look liquid glass switches to when it's turned on with a look that has no liquid lens.</summary>
    public const string LiquidFallback = "liquid-frosted";
    /// <summary>What a new install wears: solid black, which suits any wallpaper and costs the least to draw.</summary>
    public const string FirstLook = "amoled-black";

    /// <summary>Liquid glass is on and this look has a lens to show (what the on/off switches display).</summary>
    public bool LiquidShowing => _store.Settings.General.LiquidGlass && _store.Settings.General.CurvedGlass && HasLens;
    internal bool HasLens => HasLiquid(Current, _store.Settings.General.GlassStrength);

    /// <summary>
    /// Liquid glass on or off, for every look. Turning it on with a look that has no lens of its own switches to
    /// Liquid Frosted, so the switch always shows; turning it off keeps the look and drops the lens.
    /// </summary>
    public void SetLiquidGlass(bool on)
    {
        _store.Settings.General.LiquidGlass = on;
        if (on)
        {
            _store.Settings.General.CurvedGlass = true;   // the lens is drawn by the curved-glass shader
            if (HasLiquid(Current) && !HasLens) _store.Settings.General.GlassStrength = 1;   // turned down to nothing
        }
        _store.Save();
        if (on && !HasLens && Find(LiquidFallback) is not null) Use(LiquidFallback);
        else Apply();
    }

    public void Use(string id)
    {
        var t = Find(id);
        if (t is null) return;
        if (Current.Id != id) { Remember(); HistoryChanged?.Invoke(); }
        Current = t.Clone();
        _store.Settings.ActiveThemeId = id;
        _store.Save();
        Apply();
    }

    public static bool WindowsPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v ? v == 0 : true;
        }
        catch { return true; }
    }

    /// <summary>The smallest contrast a look's own text colour needs on its tint before WinOrbit uses it.</summary>
    internal const double PaletteTextContrast = 6;

    /// <summary>How much white a card lays over the window tint.</summary>
    internal static double CardOpacity(bool dark) => dark ? 0.055 : 0.62;

    /// <summary>The solid backgrounds text sits on: the window tint and a card on it.</summary>
    internal static Color[] TextBackgrounds(Color tint, bool dark) => [tint, ColorMath.Lerp(tint, Colors.White, CardOpacity(dark))];

    /// <summary>Contrast every text colour keeps on <see cref="TextBackgrounds"/>: WCAG AA (4.5:1) plus a little margin for rounding.</summary>
    internal const double TextContrastTarget = 4.6;

    /// <summary>The lowest opacity at or above <paramref name="preferred"/> at which <paramref name="text"/> reaches the target on every background.</summary>
    internal static double ReadableAlpha(Color text, double preferred, Color[] backgrounds)
    {
        for (var a = preferred; a < 1; a += 0.01)
            if (backgrounds.All(bg => ColorMath.Contrast(ColorMath.Lerp(bg, text, a), bg) >= TextContrastTarget)) return a;
        return 1;
    }

    /// <summary>
    /// Opacity of secondary text (descriptions) and faint text (hints, captions, empty-state lines). Each starts at its
    /// designed level and is raised only as far as 4.5:1 needs, so colour-scheme looks with softer text stay readable.
    /// The faint level was a fixed 0.46/0.48, which read at about 4.3:1 (dark) and 3.2:1 (light).
    /// </summary>
    /// <param name="through">The glass as it looks with the wallpaper behind it. Clear glass over a wallpaper of the opposite
    /// brightness can leave too little for any text; there the smaller text stops just short of the main one.</param>
    internal static (double Secondary, double Faint) TextAlphas(Color text, Color tint, bool dark, Color? through = null)
    {
        var backgrounds = TextBackgrounds(tint, dark);
        var secondary = ReadableAlpha(text, dark ? 0.70 : 0.68, backgrounds);
        var faint = Math.Min(ReadableAlpha(text, dark ? 0.50 : 0.60, backgrounds), secondary);
        if (through is not { } glass) return (secondary, faint);
        secondary = Math.Max(secondary, Math.Min(ReadableAlpha(text, secondary, [glass]), 0.94));
        faint = Math.Max(faint, Math.Min(ReadableAlpha(text, faint, [glass]), 0.86));
        return (secondary, faint);
    }

    /// <summary>Danger, good and warning colours, nudged towards white (dark) or black (light) until they reach the target on the look's backgrounds.</summary>
    internal static (Color Danger, Color Good, Color Warn) StatusColours(bool dark, Color tint)
    {
        Color R(byte r, byte g, byte b) => Readable(Color.FromRgb(r, g, b), dark, tint);
        return dark
            ? (R(0xFF, 0x7B, 0x72), R(0x6F, 0xDB, 0x9A), R(0xFF, 0xC8, 0x6B))
            : (R(0xC4, 0x2B, 0x1C), R(0x10, 0x7C, 0x41), R(0x9A, 0x5B, 0x00));
    }

    /// <summary>The colour itself, or nudged towards white (dark) or black (light) until it reads on the look's backgrounds.</summary>
    internal static Color Readable(Color c, bool dark, Color tint)
    {
        var backgrounds = TextBackgrounds(tint, dark);
        var ink = dark ? Colors.White : Colors.Black;
        for (var t = 0.0; t < 1; t += 0.05)
        {
            var candidate = ColorMath.Lerp(c, ink, t);
            if (backgrounds.All(bg => ColorMath.Contrast(candidate, bg) >= TextContrastTarget)) return candidate;
        }
        return ink;
    }

    private static void SetAccent(ResourceDictionary r, Color accent, bool dark, Color tint)
    {
        void B(string key, Color c) => r[key] = c.Solid();
        var on = SurfaceTokens.OnAccent(accent);
        B("T.Accent", accent);
        B("T.AccentText", Readable(accent, dark, tint));   // small words: on light looks the accent itself only has 3:1
        B("T.AccentSoft", accent.Alpha(dark ? 0.20 : 0.16));
        B("T.AccentHover", ColorMath.Lerp(accent, on == Colors.White ? Colors.Black : Colors.White, 0.09));
        B("T.OnAccent", on);
    }

    /// <summary>
    /// The text colour for a look: its palette's own colour when it has one that reads well on its tint, otherwise
    /// WinOrbit's near-white or near-black.
    /// </summary>
    internal static Color TextColour(string hex, bool dark, Color tint, out bool own)
    {
        var standard = dark ? Color.FromRgb(0xF5, 0xF7, 0xFB) : Color.FromRgb(0x10, 0x16, 0x22);
        own = false;
        if (string.IsNullOrWhiteSpace(hex)) return standard;
        var c = ColorMath.Parse(hex, Colors.Transparent);
        if (c.A != 255 || ColorMath.Contrast(c, tint) < PaletteTextContrast) return standard;
        // Light text in dark mode and dark text in light mode only: anything else would fight the rest of the look.
        if (dark != (ColorMath.Luminance(c) > ColorMath.Luminance(tint))) return standard;
        own = true;
        return c;
    }

    public static bool ScheduledDark(Theme t, DateTime now, out DateTime nextSwitch)
    {
        // A time saved outside the day ("-1:00") would leave no next switch to aim at.
        static TimeSpan P(string s, TimeSpan fb) => Services.ProfileService.TryTime(s, out var r) ? r : fb;
        var light = P(t.LightAt, TimeSpan.FromHours(7));
        var dark = P(t.DarkAt, TimeSpan.FromHours(19));
        var tod = now.TimeOfDay;
        bool isDark;
        if (light < dark) isDark = tod < light || tod >= dark;
        else isDark = tod >= dark && tod < light;
        var candidates = new[] { now.Date + light, now.Date + dark, now.Date.AddDays(1) + light, now.Date.AddDays(1) + dark };
        nextSwitch = candidates.Where(c => c > now).Min();
        return isDark;
    }

    /// <summary>The colours looks are made from: the wallpaper's, or neutral ones while extracting them is off.</summary>
    internal Palette PaletteInUse => _store.Settings.WallpaperAutoExtract ? _wallpaper.Palette : Palette.Default;

    /// <summary>The stops a gradient is drawn with: its own, or the palette's.</summary>
    internal List<GradientStopDef> StopsOf(GradientDef g) => g.FromWallpaper || g.Stops.Count < 2 ? PaletteInUse.ToGradientStops() : g.Stops;

    public void Apply()
    {
        var t = Current;
        _scheduleTimer.Stop();
        IsDark = t.Mode switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            ThemeMode.Scheduled => ScheduledDark(t, DateTime.Now, out _),
            _ => WindowsPrefersDark()
        };
        if (t.Mode == ThemeMode.Scheduled)
        {
            // One timer aimed at the next boundary; no periodic polling.
            ScheduledDark(t, DateTime.Now, out var next);
            _scheduleTimer.Interval = next - DateTime.Now + TimeSpan.FromSeconds(1);
            _scheduleTimer.Start();
        }

        var palette = PaletteInUse;
        var g = Glass;
        var dark = IsDark;

        var accentBase = t.AccentFromWallpaper && _store.Settings.WallpaperAutoExtract
            ? palette.Accent
            : ColorMath.Parse(dark ? t.AccentDark : t.AccentLight, palette.Accent);
        Accent = ColorMath.ForMode(accentBase, dark);

        // All at once: told about a hundred resources one by one, every open window looks each of them up again.
        _resources.BeginInit();
        try { Fill(_resources, t, g, palette, dark); }
        finally { _resources.EndInit(); }

        Motion.Intensity = SurfaceTokens.MotionLevel(t.Animation, _store.Settings.General.ReducedMotion,
            SystemParameters.ClientAreaAnimation, SystemParameters.HighContrast);
        _resources["M.Popup"] = Motion.Still ? System.Windows.Controls.Primitives.PopupAnimation.None : System.Windows.Controls.Primitives.PopupAnimation.Fade;

        _wallpaper.SetGlass(g.Blur, g.BackdropSaturation);
        Applied?.Invoke();
    }

    /// <summary>Refills a small set of colours with one notice, or empties it. Emptying is never part of the one notice:
    /// that only names what the set holds afterwards, so what went would stay on the screen.</summary>
    internal static void Swap(ResourceDictionary set, Action<ResourceDictionary>? fill)
    {
        if (fill is null) { set.Clear(); return; }
        set.BeginInit();
        try { fill(set); }
        finally { set.EndInit(); }
    }

    private static Color Grey(double level) { var v = (byte)Math.Round(Math.Clamp(level, 0, 1) * 255); return Color.FromRgb(v, v, v); }

    private void Fill(ResourceDictionary r, Theme t, GlassParams g, Palette palette, bool dark)
    {
        var ink = dark ? Colors.White : Colors.Black;

        // Readability guard: if the wallpaper is too bright (dark mode) or too dark (light mode) for the
        // chosen translucency, quietly thicken the tint until text contrast is safe.
        var tint = ColorMath.Parse(g.Tint, dark ? Color.FromRgb(0x12, 0x15, 0x1C) : Color.FromRgb(0xF6, 0xF8, 0xFC));
        var text = TextColour(dark ? t.TextDark : t.TextLight, dark, tint, out var paletteText);
        var liquid = EffectiveLiquid(g.Liquid, _store.Settings.General.LiquidGlass);
        var tintOpacity = ReadableTintOpacity(_wallpaper.Palette.AverageLuminance, ColorMath.Luminance(tint), g.TintOpacity, dark, liquid);

        void B(string key, Color c) => r[key] = c.Solid();

        B("T.Text", text);
        var (secondaryAlpha, faintAlpha) = TextAlphas(text, tint, dark, ColorMath.Lerp(Grey(_wallpaper.Palette.AverageLuminance), tint, tintOpacity));
        B("T.Text2", text.Alpha(secondaryAlpha));
        B("T.Text3", text.Alpha(faintAlpha));
        SetAccent(r, Accent, dark, tint);
        var own = SettingsColours.Accent(Accent, dark, tint);
        foreach (var (set, colour) in new[] { (SettingsAccent, own), (ChosenAccent, own is null ? null : Accent) })
            Swap(set, colour is { } c ? d => { SetAccent(d, c, dark, tint); SurfaceTokens.ApplySelection(d, dark, c); } : null);
        foreach (var (key, colour) in SettingsColours.Icons) B(key, Readable(colour, dark, tint));
        var chosen = _store.Settings.General.SubjectColours;
        foreach (var s in SubjectColours.All)
            B(s.Key, Readable(SubjectColours.Pick(chosen.GetValueOrDefault(s.Id), s.Colour, Accent, _store.Settings.Island.ColourfulControls), dark, tint));
        B("T.Card", Colors.White.Alpha(CardOpacity(dark)));
        B("T.CardHover", dark ? Colors.White.Alpha(0.095) : Colors.White.Alpha(0.82));
        B("T.CardPressed", dark ? Colors.White.Alpha(0.04) : Colors.White.Alpha(0.5));
        B("T.Input", dark ? Colors.Black.Alpha(0.24) : Colors.White.Alpha(0.72));
        B("T.Stroke", dark ? Colors.White.Alpha(0.09) : Colors.Black.Alpha(0.08));
        B("T.StrokeStrong", dark ? Colors.White.Alpha(0.18) : Colors.Black.Alpha(0.16));
        B("T.Divider", dark ? Colors.White.Alpha(0.07) : Colors.Black.Alpha(0.07));
        B("T.Track", dark ? Colors.White.Alpha(0.14) : Colors.Black.Alpha(0.12));
        // A palette look's window shows its own background, not mostly the wallpaper.
        B("T.WindowTint", tint.Alpha(paletteText ? 0.88 : dark ? 0.50 : 0.56));
        // Menus and pop-ups are solid; a palette look keeps its own background there too.
        B("T.Popup", paletteText ? ColorMath.Lerp(tint, ink, dark ? 0.06 : 0.03).Alpha(dark ? 0.96 : 0.97)
            : dark ? Color.FromArgb(0xF4, 0x1D, 0x21, 0x2B) : Color.FromArgb(0xF7, 0xFA, 0xFB, 0xFE));
        var (danger, good, warn) = StatusColours(dark, tint);
        B("T.Danger", danger);
        B("T.Good", good);
        B("T.Warn", warn);
        B("G.Tint", tint.Alpha(tintOpacity));
        B("G.TintSmoked", tint.Alpha(Math.Max(tintOpacity, 0.86)));
        B("G.TintSolid", tint);
        B("G.Stroke", dark ? Colors.Black.Alpha(0.35) : Colors.Black.Alpha(0.10));

        // Specular highlight: light entering from the top-left and dying out across the surface.
        var hi = g.HighlightIntensity;
        var highlight = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.7, 1) };
        highlight.GradientStops.Add(new GradientStop(Colors.White.Alpha((dark ? 0.16 : 0.5) * hi), 0));
        highlight.GradientStops.Add(new GradientStop(Colors.White.Alpha((dark ? 0.045 : 0.16) * hi), 0.32));
        highlight.GradientStops.Add(new GradientStop(Colors.White.Alpha(0), 0.62));
        highlight.GradientStops.Add(new GradientStop(Colors.White.Alpha((dark ? 0.03 : 0.08) * hi), 1));
        highlight.Freeze();
        r["G.Highlight"] = highlight;

        SurfaceTokens.Apply(r, dark, tint, Accent, g.BorderIntensity, hi, _store.Settings.General.GlassStrength);

        // Glow: a breath of accent light pooled at the bottom of the glass.
        var glow = new RadialGradientBrush { Center = new Point(0.5, 1.25), GradientOrigin = new Point(0.5, 1.25), RadiusX = 0.85, RadiusY = 0.95 };
        glow.GradientStops.Add(new GradientStop(Accent.Alpha(0.5 * g.Glow), 0));
        glow.GradientStops.Add(new GradientStop(Accent.Alpha(0), 1));
        glow.Freeze();
        r["G.Glow"] = glow;

        // Glass for the controls themselves (cards, buttons, switches, check boxes, menus), so they read as pieces of
        // the same material instead of flat fills. They follow the look's highlight and border strength, but never fade
        // out completely: a control still needs its edge.
        var sheenK = Math.Clamp(hi, 0.4, 1.4);
        r["T.Sheen"] = Vertical(
            (Colors.White.Alpha((dark ? 0.1 : 0.55) * sheenK), 0),
            (Colors.White.Alpha((dark ? 0.025 : 0.14) * sheenK), 0.45),
            (Colors.White.Alpha(0), 0.62));
        r["T.Inset"] = Vertical(
            (Colors.Black.Alpha(dark ? 0.32 : 0.13), 0),
            (Colors.Black.Alpha(0), 0.42),
            (Colors.White.Alpha(dark ? 0.06 : 0.45), 1));
        r["T.CardGlass"] = Vertical(
            (dark ? Colors.White.Alpha(0.078) : Colors.White.Alpha(0.74), 0),
            (dark ? Colors.White.Alpha(0.05) : Colors.White.Alpha(0.6), 0.55),
            (dark ? Colors.White.Alpha(0.042) : Colors.White.Alpha(0.55), 1));
        // The frosted layer of menus, tooltips and dialogs: over the blurred backdrop it keeps text easy to read, yet
        // the colours behind still show through.
        B("T.PopupFrost", dark ? Color.FromArgb(0xC4, 0x1A, 0x1E, 0x27) : Color.FromArgb(0xC8, 0xF8, 0xF9, 0xFC));
        r["T.Gloss"] = Vertical((Colors.White.Alpha(0.32), 0), (Colors.White.Alpha(0.08), 0.48), (Colors.White.Alpha(0), 0.56), (Colors.Black.Alpha(0.08), 1));

        r["G.ShadowOpacity"] = Math.Clamp(g.ShadowIntensity, 0, 1) * (dark ? 0.75 : 0.42);
        r["G.Refraction"] = Math.Clamp(g.Refraction, 0, 0.25);
        r["G.Liquid"] = liquid;
        r["W.BareShadow"] = BareShadow(dark);

        // Wallpaper wash
        var stops = StopsOf(t.Gradient);
        r["T.Wash"] = BuildGradient(t.Gradient, stops, t.Gradient.Opacity * (dark ? 0.55 : 0.42));
        r["T.WashStrong"] = BuildGradient(t.Gradient, stops, 1);
        r["G.TintGradient"] = GradientTint(t.Gradient, stops, tint, Accent, dark, text.Alpha(faintAlpha));

        var radius = Math.Clamp(t.CornerRadius, 0, 40);
        r["R.Card"] = new CornerRadius(radius);
        r["R.Control"] = new CornerRadius(Math.Clamp(radius * 0.48, 2, 14));
        r["R.Small"] = new CornerRadius(Math.Clamp(radius * 0.3, 2, 8));

        r["F.Family"] = new FontFamily(FontName(t.FontFamily) + ", Segoe UI Variable Display, Segoe UI");
        var fs = Math.Clamp(t.FontScale, 0.85, 1.3);
        r["F.Label"] = 11.0 * fs;
        r["F.Caption"] = 12.0 * fs;
        r["F.Control"] = 13.0 * fs;
        r["F.Line"] = 20.0 * fs;
        r["F.Body"] = 14.0 * fs;
        r["F.Sub"] = 16.0 * fs;
        r["F.Title"] = 22.0 * fs;
        r["F.Display"] = 34.0 * fs;
    }

    /// <summary>
    /// The soft shadow under widgets drawn straight on the wallpaper (the Bare style): a dark shadow under the light
    /// text of dark looks, a pale glow under the dark text of light looks, so the letters read on any picture.
    /// </summary>
    internal static System.Windows.Media.Effects.DropShadowEffect BareShadow(bool dark)
    {
        var fx = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 14, ShadowDepth = 1.5, Direction = 270, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
            Color = dark ? Colors.Black : Colors.White, Opacity = dark ? 0.6 : 0.75
        };
        fx.Freeze();
        return fx;
    }

    /// <summary>The liquid lens strength actually used: the look's own, or none when liquid glass is switched off.</summary>
    internal static double EffectiveLiquid(double themeLiquid, bool liquidGlassOn) => liquidGlassOn ? Math.Clamp(themeLiquid, 0, LiquidLensEffect.Strongest) : 0;

    /// <summary>
    /// A look's glass at another strength. Above 1 it is clearer and the rim bends more (a look without a lens gets one);
    /// below 1 it is calmer: more tint, more frost, less lens. 1 is the look as it was made, and a solid look stays solid.
    /// </summary>
    internal static GlassParams Strengthen(GlassParams look, double strength)
    {
        strength = double.IsFinite(strength) ? Math.Clamp(strength, 0, 2) : 1;
        if (strength == 1 && look.Liquid <= 1 || look.TintOpacity >= 1) return look;   // a theme file may ask for more than there is
        var g = look.Clone();
        double more = Math.Max(0, strength - 1), less = Math.Max(0, 1 - strength);
        double Towards(double from, double to) => from + (to - from) * less;
        g.TintOpacity = Towards(look.TintOpacity * (1 - 0.6 * more), Math.Max(look.TintOpacity, 0.82));
        g.Blur = Towards(look.Blur * (1 - 0.6 * more), Math.Max(look.Blur, 50));
        g.BackdropSaturation = look.BackdropSaturation + Math.Max(0, 1.8 - look.BackdropSaturation) * more;
        g.Refraction = look.Refraction * strength;
        g.Liquid = Math.Clamp(look.Liquid, 0, 1) * (1 - less) + more;
        return g;
    }

    /// <summary>Whether a look has a liquid lens at this strength, in dark or light (switching liquid glass on only shows on those).</summary>
    internal static bool HasLiquid(Theme t, double strength = 1) => Strengthen(t.Dark, strength).Liquid > 0.01 || Strengthen(t.Light, strength).Liquid > 0.01;

    /// <summary>
    /// Readability guard: if the wallpaper is too bright (dark looks) or too dark (light looks) for the chosen
    /// translucency, thicken the tint in steps until text on it stays readable. The liquid lens (<paramref name="liquid"/>
    /// above 0) calms bright patches (or lifts dark ones) itself, right where the text sits, so it needs less help and
    /// the glass can stay clear.
    /// </summary>
    internal static double ReadableTintOpacity(double wallLum, double tintLum, double opacity, bool dark, double liquid)
    {
        liquid = Math.Clamp(liquid, 0, 1);
        var limit = dark ? 0.16 + 0.12 * liquid : 0.55 - 0.12 * liquid;
        opacity = Math.Clamp(opacity, 0.05, 1);
        for (var i = 0; i < 12; i++)
        {
            var effective = wallLum * (1 - opacity) + tintLum * opacity;
            if (dark ? effective <= limit : effective >= limit) break;
            opacity = Math.Min(1, opacity + 0.05);
        }
        return opacity;
    }

    /// <summary>
    /// The Gradient surface: from the accent into the look's gradient (wallpaper colours by default), mixed into the
    /// tint so it stays opaque and text on it stays readable: about a third of the colour on dark looks, a quarter on
    /// light ones. Starting from the accent keeps it a visible gradient on a grey or black wallpaper too.
    /// </summary>
    internal static Brush GradientTint(GradientDef def, IList<GradientStopDef> stops, Color tint, Color accent, bool dark, Color? faintest = null)
    {
        var baseColor = Color.FromRgb(tint.R, tint.G, tint.B);
        string Mixed(Color c) => ColorMath.Hex(GradientShade(baseColor, c, dark, faintest));
        var blended = new List<GradientStopDef> { new(Mixed(accent), 0) };
        var ordered = stops.OrderBy(s => s.Offset).ToList();
        // The wallpaper's colours fill the far half; with none, the gradient fades from the accent into the plain tint.
        if (ordered.Count == 0) blended.Add(new(ColorMath.Hex(baseColor), 1));
        else for (var i = 0; i < ordered.Count; i++)
            blended.Add(new(Mixed(ColorMath.Parse(ordered[i].Color, Colors.Gray)), ordered.Count == 1 ? 1 : 0.5 + 0.5 * i / (ordered.Count - 1)));
        var linear = def.Clone();
        linear.Kind = GradientKind.Linear;
        linear.Saturation = 1;
        return BuildGradient(linear, blended, 1);
    }

    /// <summary>How much of a grey wallpaper colour the Gradient surface takes.</summary>
    internal static double GradientMix(bool dark) => dark ? 0.34 : 0.26;

    /// <summary>
    /// One colour of the Gradient surface. A coloured stop keeps its hue and much of its saturation at a fixed deep
    /// (dark looks) or pale (light looks) lightness, so a sunset wallpaper gives deep purple and magenta, not the brown
    /// that mixing bright colours into a dark tint gives. Greys (and near-greys) are mixed into the tint instead.
    /// </summary>
    /// <param name="faintest">The faintest text that lies on it: the colour goes deeper (or paler) until that text reads.</param>
    internal static Color GradientShade(Color tint, Color c, bool dark, Color? faintest = null)
    {
        c = Color.FromRgb(c.R, c.G, c.B);
        var (h, s, _) = ColorMath.ToHsl(c);
        var shade = s < 0.12 ? ColorMath.Lerp(Color.FromRgb(tint.R, tint.G, tint.B), c, GradientMix(dark))
            : dark ? ColorMath.FromHsl(h, Math.Clamp(s * 0.8, 0.35, 0.68), 0.2)
            : ColorMath.FromHsl(h, Math.Clamp(s * 0.7, 0.3, 0.6), 0.87);
        if (faintest is not { } text) return shade;
        var (hue, sat, light) = ColorMath.ToHsl(shade);
        var ink = Color.FromRgb(text.R, text.G, text.B);
        while (light is > 0.02 and < 0.98 && ColorMath.Contrast(ColorMath.Lerp(shade, ink, text.A / 255.0), shade) < TextContrastTarget)
            shade = ColorMath.FromHsl(hue, sat, light += dark ? -0.01 : 0.01);
        return shade;
    }

    /// <summary>A frozen top-to-bottom gradient.</summary>
    private static LinearGradientBrush Vertical(params (Color Color, double Offset)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (c, o) in stops) b.GradientStops.Add(new GradientStop(c, o));
        b.Freeze();
        return b;
    }

    public static Brush BuildGradient(GradientDef def, IList<GradientStopDef> stops, double opacity)
    {
        var collection = new GradientStopCollection();
        foreach (var s in stops.OrderBy(s => s.Offset))
        {
            var c = ColorMath.Parse(s.Color, Colors.Gray);
            if (Math.Abs(def.Saturation - 1) > 0.01) c = ColorMath.Saturate(c, def.Saturation);
            collection.Add(new GradientStop(c, Math.Clamp(s.Offset, 0, 1)));
        }
        GradientBrush brush;
        if (def.Kind == GradientKind.Radial)
            brush = new RadialGradientBrush(collection) { Center = new Point(0.28, 0.22), GradientOrigin = new Point(0.28, 0.22), RadiusX = 1.0, RadiusY = 1.0 };
        else
        {
            var rad = def.Angle * Math.PI / 180;
            double dx = Math.Cos(rad) / 2, dy = Math.Sin(rad) / 2;
            brush = new LinearGradientBrush(collection, new Point(0.5 - dx, 0.5 - dy), new Point(0.5 + dx, 0.5 + dy));
        }
        brush.Opacity = Math.Clamp(opacity, 0, 1);
        brush.Freeze();
        return brush;
    }

    // ----- editing with undo/redo -----
    private readonly Stack<Theme> _undo = new(), _redo = new();
    private DateTime _lastSnapshot = DateTime.MinValue;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public event Action? HistoryChanged;

    /// <summary>
    /// Change the active theme live. Built-in themes are never modified: the first edit copies the theme into
    /// "Name (custom)", which becomes active. Rapid edits (a slider drag) collapse into one undo step.
    /// </summary>
    public void Edit(Action<Theme> change)
    {
        if ((DateTime.UtcNow - _lastSnapshot).TotalMilliseconds > 700) Remember();
        _lastSnapshot = DateTime.UtcNow;
        bool forked = Current.BuiltIn;
        if (forked) Fork();
        change(Current);
        ScheduleSave();
        if (forked) _store.Save();
        Apply();
        HistoryChanged?.Invoke();
    }

    private void Remember()
    {
        _undo.Push(Current.Clone());
        if (_undo.Count > 80)
        {
            var keep = _undo.Take(60).Reverse().ToArray();
            _undo.Clear();
            foreach (var item in keep) _undo.Push(item);
        }
        _redo.Clear();
        _lastSnapshot = DateTime.MinValue;
    }

    private void Fork()
    {
        var fork = Current.Clone();
        fork.BasedOn = Current.Id;
        fork.Id = Guid.NewGuid().ToString("N")[..12];
        fork.Name = Current.Name + " (custom)";
        fork.BuiltIn = false;
        Current = fork;
        _store.Settings.ActiveThemeId = fork.Id;
    }

    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);

    private void Step(Stack<Theme> from, Stack<Theme> to)
    {
        if (from.Count == 0) return;
        to.Push(Current.Clone());
        var t = from.Pop();
        Current = t.Clone();
        _store.Settings.ActiveThemeId = t.Id;
        ScheduleSave();
        _store.Save();
        _lastSnapshot = DateTime.MinValue;
        Apply();
        HistoryChanged?.Invoke();
    }

    /// <summary>Return a customised theme to the built-in it was based on (keeps the custom copy until deleted).</summary>
    public void ResetToBase()
    {
        if (Current.BuiltIn) return;
        var b = Presets.All.FirstOrDefault(p => p.Id == Current.BasedOn) ?? Presets.All[0];
        Remember();
        var previous = Current;
        Current = b.Clone();
        Current.Id = previous.Id;
        Current.Name = previous.Name;
        Current.BuiltIn = false;
        Current.BasedOn = b.Id;
        ScheduleSave();
        Apply();
        HistoryChanged?.Invoke();
    }

    private void ScheduleSave()
    {
        if (Current.BuiltIn) return;
        var copy = Current.Clone();
        var idx = UserThemes.FindIndex(t => t.Id == copy.Id);
        if (idx >= 0) UserThemes[idx] = copy; else UserThemes.Add(copy);
        _store.QueueTheme(copy);
    }

    // ----- user themes -----
    public Theme SaveAsNew(Theme source, string name)
    {
        var copy = source.Clone();
        // Reset and Delete go back to the look it came from. An exported built-in no longer says it is one, but keeps its id.
        if (Presets.All.Any(p => p.Id == source.Id)) copy.BasedOn = source.Id;
        copy.Id = Guid.NewGuid().ToString("N")[..12];
        copy.Name = name;
        copy.BuiltIn = false;
        _store.SaveTheme(copy);
        UserThemes.Add(copy);
        return copy;
    }

    public void Delete(Theme theme)
    {
        if (theme.BuiltIn) return;
        _store.DeleteTheme(theme);
        UserThemes.RemoveAll(t => t.Id == theme.Id);
    }
}
