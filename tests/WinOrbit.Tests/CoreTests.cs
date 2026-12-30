using System.IO;
using System.Text.Json;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Rainmeter;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

public class PaletteTests
{
    internal static byte[] Fill(int w, int h, Func<int, int, Color> f)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var c = f(x, y); var i = (y * w + x) * 4;
            px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; px[i + 3] = 255;
        }
        return px;
    }

    [Fact]
    public void Monochrome_wallpaper_with_small_colourful_icons_is_neutral()
    {
        // Black/white/grey scene plus a column of small saturated "icons" (~3% of the area), like a real desktop.
        var icons = new[] { Colors.Red, Colors.LimeGreen, Colors.DodgerBlue, Colors.Orange, Colors.Magenta, Color.FromRgb(0x10, 0x7C, 0x41) };
        var px = Fill(480, 270, (x, y) =>
        {
            if (x < 24 && y % 30 < 18) return icons[(y / 30) % icons.Length];
            return y > 180 ? Color.FromRgb(240, 240, 240) : Color.FromRgb((byte)(10 + x / 40), (byte)(10 + x / 40), (byte)(12 + x / 40));
        });
        var p = Palette.FromPixels(px, 480, 270);
        Assert.True(p.IsNeutral);
        Assert.True(ColorMath.ToHsl(p.Accent).S < 0.45, "accent should stay muted on a monochrome wallpaper");
        Assert.All(p.ToGradientStops(), s => Assert.True(ColorMath.ToHsl(ColorMath.Parse(s.Color)).S < 0.2));
    }

    [Fact]
    public void Blue_wallpaper_gives_blue_accent()
    {
        var px = Fill(320, 180, (x, y) => ColorMath.FromHsl(215, 0.7, 0.25 + 0.4 * y / 180.0));
        var p = Palette.FromPixels(px, 320, 180);
        Assert.False(p.IsNeutral);
        var (h, s, _) = ColorMath.ToHsl(p.Accent);
        Assert.InRange(h, 195, 235);
        Assert.True(s > 0.45);
    }

    [Fact]
    public void Two_colour_wallpaper_gives_distinct_secondary()
    {
        var px = Fill(320, 180, (x, _) => x < 160 ? ColorMath.FromHsl(340, 0.75, 0.5) : ColorMath.FromHsl(40, 0.8, 0.55));
        var p = Palette.FromPixels(px, 320, 180);
        Assert.True(ColorMath.HueDistance(ColorMath.ToHsl(p.Accent).H, ColorMath.ToHsl(p.Secondary).H) > 25);
    }

    [Fact]
    public void Colour_spread_over_many_hues_on_dark_background_is_not_neutral()
    {
        // Like Windows' "flow" wallpapers: a near-black indigo background (~80 %) with a ribbon whose colour
        // sweeps from magenta through red and orange to yellow. No single swatch covers 1 %, but the image is
        // clearly colourful, and the accent should come from the ribbon, not the dark background.
        var px = Fill(480, 270, (x, y) =>
        {
            if (x is >= 120 and < 360 && y is >= 60 and < 150)
                return ColorMath.FromHsl(300 + (x - 120) * 0.5, 0.9, 0.45 + 0.25 * (y - 60) / 90.0);
            return Color.FromRgb(0x13, 0x08, 0x26);
        });
        var p = Palette.FromPixels(px, 480, 270);
        Assert.False(p.IsNeutral);
        Assert.True(ColorMath.HueDistance(ColorMath.ToHsl(p.Accent).H, 0) <= 65, $"accent {ColorMath.Hex(p.Accent)} should come from the ribbon");
    }

    [Fact]
    public void Empty_input_falls_back_to_default() => Assert.Same(Palette.Default, Palette.FromPixels(Array.Empty<byte>(), 0, 0));
}

public class ColorMathTests
{
    [Theory]
    [InlineData("#FF8800", 255, 136, 0)]
    [InlineData("0af", 0, 170, 255)]
    [InlineData("#80102030", 16, 32, 48)]
    public void Parses_hex(string hex, byte r, byte g, byte b)
    {
        var c = ColorMath.Parse(hex);
        Assert.Equal((r, g, b), (c.R, c.G, c.B));
    }

    [Fact]
    public void Invalid_hex_returns_fallback() => Assert.Equal(Colors.Teal, ColorMath.Parse("not a colour", Colors.Teal));

    [Fact]
    public void Hsl_round_trips()
    {
        foreach (var c in new[] { Colors.Coral, Colors.SteelBlue, Colors.Gold, Color.FromRgb(12, 200, 99) })
        {
            var (h, s, l) = ColorMath.ToHsl(c);
            var back = ColorMath.FromHsl(h, s, l);
            Assert.InRange(Math.Abs(back.R - c.R) + Math.Abs(back.G - c.G) + Math.Abs(back.B - c.B), 0, 3);
        }
    }

    [Fact]
    public void Contrast_black_white_is_21() => Assert.InRange(ColorMath.Contrast(Colors.Black, Colors.White), 20.9, 21.1);

    [Fact]
    public void ForMode_keeps_white_white_and_graphite_in_light_mode()
    {
        var dark = ColorMath.ForMode(ColorMath.Parse("#EEF1F5"), true);
        var light = ColorMath.ForMode(ColorMath.Parse("#EEF1F5"), false);
        Assert.True(ColorMath.ToHsl(dark).L > 0.9 && ColorMath.ToHsl(dark).S < 0.1, "white stays white on dark glass");
        Assert.True(ColorMath.Contrast(light, Colors.White) > 4.5, "white becomes readable graphite on light glass");
        Assert.True(ColorMath.ToHsl(ColorMath.ForMode(Colors.White, true)).S < 0.1);
    }

    [Fact]
    public void Accent_presets_read_on_glass_in_both_modes()
    {
        foreach (var p in WinOrbit.Design.AccentPresets.All)
        {
            Assert.True(ColorMath.Contrast(ColorMath.ForMode(ColorMath.Parse(p.Dark), true), Color.FromRgb(0x12, 0x15, 0x1C)) >= 4.5, p.Name + " dark");
            Assert.True(ColorMath.Contrast(ColorMath.ForMode(ColorMath.Parse(p.Light), false), Colors.White) >= 3.0, p.Name + " light");
        }
    }

    [Fact]
    public void Monochrome_wallpaper_gives_a_white_accent()
    {
        var p = Palette.FromPixels(PaletteTests.Fill(320, 180, (x, y) => Color.FromRgb((byte)(x * 255 / 320), (byte)(x * 255 / 320), (byte)(x * 255 / 320))), 320, 180);
        Assert.True(p.IsNeutral);
        Assert.True(ColorMath.ToHsl(ColorMath.ForMode(p.Accent, true)).L > 0.9);
    }

    [Fact]
    public void ForMode_keeps_text_legible()
    {
        var accent = ColorMath.Parse("#202860");
        Assert.True(ColorMath.Contrast(ColorMath.ForMode(accent, true), Color.FromRgb(0x12, 0x15, 0x1C)) > 4.5);
        Assert.True(ColorMath.Contrast(ColorMath.ForMode(Colors.Yellow, false), Colors.White) > 2.5);
    }
}

public class WallpaperComposeTests
{
    [Fact]
    public void Box_blur_preserves_flat_colour()
    {
        var px = new byte[64 * 64 * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 50; px[i + 1] = 100; px[i + 2] = 150; px[i + 3] = 255; }
        WallpaperEngine.BoxBlur(px, 64, 64, 6);
        Assert.Equal(50, px[2000]); Assert.Equal(100, px[2001]); Assert.Equal(150, px[2002]);
    }

    [Fact]
    public void Live_capture_maps_one_to_one_onto_its_monitor()
    {
        // A 200x100 capture whose left half is red and right half blue, covering a 200x100 monitor at the origin.
        var src = new byte[200 * 100 * 4];
        for (var y = 0; y < 100; y++) for (var x = 0; x < 200; x++) { var i = (y * 200 + x) * 4; if (x < 100) src[i + 2] = 255; else src[i] = 255; src[i + 3] = 255; }
        var frame = new WallpaperFrame { Path = "live:", Pixels = src, Width = 200, Height = 100, SourceWidth = 200, SourceHeight = 100 };
        var mon = new MonitorInfo(IntPtr.Zero, "D1", new Interop.Native.RECT { Right = 200, Bottom = 100 }, new Interop.Native.RECT { Right = 200, Bottom = 100 }, true, 1);
        var outPx = WallpaperEngine.Compose(frame, mon, mon.Bounds, WallpaperFit.Fill, Colors.Black, 50, 25);
        Assert.Equal(255, outPx[(10 * 50 + 5) * 4 + 2]);    // left side is red
        Assert.Equal(255, outPx[(10 * 50 + 45) * 4]);       // right side is blue
    }

    [Fact]
    public void Blank_capture_is_detected()
    {
        Assert.True(LiveWallpaper.IsBlank(new byte[4000]));
        var noisy = new byte[4000];
        for (var i = 0; i < noisy.Length; i++) noisy[i] = (byte)(i * 37 % 251);
        Assert.False(LiveWallpaper.IsBlank(noisy));
    }
}

public class RainmeterTests
{
    [Fact]
    public void Ini_parser_tolerates_comments_bom_and_duplicates()
    {
        var ini = Ini.Parse("\uFEFF; comment\n[Rainmeter]\nSkinPath=C:\\Skins\\\n[illustro\\Clock]\nActive=1\nActive=2\nWindowX=100\n");
        Assert.Equal("C:\\Skins\\", ini.Get("Rainmeter", "SkinPath"));
        Assert.Equal(1, ini.GetInt("illustro\\Clock", "Active", 0));       // first value wins, like Rainmeter
        Assert.Equal(100, ini.TryInt("illustro\\Clock", "WindowX"));
        Assert.Null(ini.TryInt("illustro\\Clock", "WindowY"));
    }

    [Fact]
    public void Scans_skins_and_reads_metadata_without_writing()
    {
        var root = Path.Combine(Path.GetTempPath(), "gw-test-" + Guid.NewGuid().ToString("N"));
        var skins = Path.Combine(root, "Skins");
        Directory.CreateDirectory(Path.Combine(skins, "Suite", "Clock"));
        Directory.CreateDirectory(Path.Combine(skins, "Suite", "@Resources"));
        File.WriteAllText(Path.Combine(skins, "Suite", "Clock", "Clock.ini"), "[Metadata]\nName=Big Clock\nAuthor=Ann\nInformation=Line one|Line two\n[MeasureX]\nMeasure=Plugin\nPlugin=Foo\n");
        File.WriteAllText(Path.Combine(skins, "Suite", "Clock", "Clock2.ini"), "[Metadata]\nName=Alt\n");
        var settings = Path.Combine(root, "Rainmeter.ini");
        File.WriteAllText(settings, $"[Rainmeter]\nSkinPath={skins}\n[Suite\\Clock]\nActive=2\nWindowX=40\nAlphaValue=200\n");
        var before = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllText);

        var svc = new RainmeterService(() => new RainmeterPrefs());
        typeof(RainmeterService).GetProperty(nameof(RainmeterService.SkinsPath))!.SetValue(svc, skins);
        typeof(RainmeterService).GetProperty(nameof(RainmeterService.SettingsPath))!.SetValue(svc, settings);
        svc.Scan();

        var s = Assert.Single(svc.Skins);
        Assert.Equal("Suite\\Clock", s.Config);
        Assert.True(s.Active);
        Assert.Equal("Clock2.ini", s.ActiveVariant);
        Assert.Equal(40, s.X);
        Assert.Equal(200, s.Alpha);
        Assert.Equal("Alt", s.Name);                       // metadata comes from the active variant
        var after = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllText);
        Assert.Equal(before, after);                       // nothing was modified or created
        Directory.Delete(root, true);
    }

    [Fact]
    public void Plugin_usage_is_flagged()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw-p-" + Guid.NewGuid().ToString("N"));
        var skins = Path.Combine(dir, "Skins", "S");
        Directory.CreateDirectory(skins);
        File.WriteAllText(Path.Combine(skins, "S.ini"),
            "[A]\nMeasure=Plugin\nPlugin=WebParser\n" +                       // bundled with Rainmeter
            "[B]\nMeasure=Plugin\nPlugin=Plugins\\InputText.dll\n" +          // bundled, legacy path syntax
            "[C]\nMeasure=Plugin\nPlugin=SpotifyPlugin\n" +                   // third-party
            "[D]\nMeasure=Plugin\nPlugin=RunCommand\nProgram=powershell\n" +  // runs a command
            "[E]\nMeter=String\nLeftMouseUpAction=[\"https://example.com\"][\"C:\\\"]\n" +   // link + folder: harmless
            "[F]\nMeter=String\nLeftMouseUpAction=[!Execute [\"#@#tool.bat\"]]\n");
        var svc = new RainmeterService(() => new RainmeterPrefs());
        typeof(RainmeterService).GetProperty(nameof(RainmeterService.SkinsPath))!.SetValue(svc, Path.Combine(dir, "Skins"));
        typeof(RainmeterService).GetProperty(nameof(RainmeterService.SettingsPath))!.SetValue(svc, Path.Combine(dir, "none.ini"));
        svc.Scan();
        var s = svc.Skins[0];
        Assert.Equal(new[] { "SpotifyPlugin" }, s.ThirdPartyPlugins);
        Assert.True(s.UsesPlugins);
        Assert.Equal(new[] { "powershell", "#@#tool.bat" }, s.Launches);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void A_variant_that_brings_its_own_code_asks_first_like_the_skin_itself()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw-v-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "A.ini"), "[Metadata]\nName=Plain\n");
        File.WriteAllText(Path.Combine(dir, "B.ini"), "[M]\nMeasure=Plugin\nPlugin=SpotifyPlugin\n");
        var skin = new RmSkin { Config = "S", Folder = dir, Variants = ["A.ini", "B.ini"], Name = "Plain" };
        var (a, b) = (RainmeterService.ReadVariant(skin, "A.ini"), RainmeterService.ReadVariant(skin, "B.ini"));
        Directory.Delete(dir, true);
        Assert.Equal(new[] { "SpotifyPlugin" }, b.ThirdPartyPlugins);
        Assert.False(skin.UsesPlugins);   // what is known about the skin itself stays

        var prefs = new RainmeterPrefs();
        Assert.False(Asks(a));
        Assert.True(Asks(b));
        skin.Active = true;               // it runs already: only another look of it
        Assert.False(Asks(b));
        skin.Active = false;
        prefs.Recent.Add("S");
        Assert.False(Asks(b));

        bool Asks(RmSkin file) => WinOrbit.Shell.Pages.RainmeterPage.AsksFirst(skin, file, prefs);
    }

    [Fact]
    public void Links_and_folders_are_not_reported_as_programs()
    {
        Assert.Empty(RainmeterService.LaunchTargets("[\"http://rainmeter.net/discover\"]"));
        Assert.Empty(RainmeterService.LaunchTargets("[\"#disk1#\\\"]"));
        Assert.Empty(RainmeterService.LaunchTargets("[!Refresh][!ToggleConfig \"illustro\\Clock\" \"Clock.ini\"]"));
        Assert.Equal(new[] { "taskmgr.exe" }, RainmeterService.LaunchTargets("[\"taskmgr.exe\"]"));
    }

    [Fact]
    public void Rainmeter_page_appears_only_when_useful()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw-rmexe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var fakeExe = Path.Combine(dir, "Rainmeter.exe");
        try
        {
            var prefs = new RainmeterPrefs { CustomExePath = Path.Combine(dir, "missing", "Rainmeter.exe") };
            var svc = new RainmeterService(() => prefs);
            if (!RainmeterService.IsRunning && !File.Exists(@"C:\Program Files\Rainmeter\Rainmeter.exe"))
                Assert.False(svc.PageWanted());                               // auto + not installed → hidden

            File.WriteAllText(fakeExe, "");
            prefs.CustomExePath = fakeExe;
            Assert.True(new RainmeterService(() => prefs).PageWanted());       // auto + installed → shown

            prefs.PageVisibility = "never";
            Assert.False(new RainmeterService(() => prefs).PageWanted());
            prefs.PageVisibility = "always";
            prefs.CustomExePath = "";
            Assert.True(new RainmeterService(() => prefs).PageWanted());
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Rejects_non_rainmeter_zip()
    {
        var path = Path.Combine(Path.GetTempPath(), "gw-" + Guid.NewGuid().ToString("N") + ".rmskin");
        using (var z = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
            using (var w = new StreamWriter(z.CreateEntry("readme.txt").Open())) w.Write("hi");
        var info = RainmeterService.Inspect(path);
        Assert.False(info.Valid);
        Assert.NotNull(info.Error);
        File.Delete(path);
    }

    [Fact]
    public void Inspects_package_contents()
    {
        var path = Path.Combine(Path.GetTempPath(), "gw-" + Guid.NewGuid().ToString("N") + ".rmskin");
        using (var z = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("RMSKIN.ini").Open())) w.Write("[rmskin]\nName=Pack\nAuthor=Bo\nVersion=2.0\n");
            using (var w = new StreamWriter(z.CreateEntry("Skins/Pack/Main/Main.ini").Open())) w.Write("[Rainmeter]\n");
            using (var w = new StreamWriter(z.CreateEntry("Plugins/64bit/Thing.dll").Open())) w.Write("x");
        }
        var info = RainmeterService.Inspect(path);
        Assert.True(info.Valid);
        Assert.Equal("Pack", info.Name);
        Assert.Contains("Pack", info.Skins);
        Assert.Contains("Thing.dll", info.Plugins);
        File.Delete(path);
    }
}

/// <summary>
/// Tests that point the app's data folder (<c>Paths.OverrideRoot</c>, one static setting) at a temp folder. xUnit runs
/// test classes in parallel, so these share one collection and take turns; otherwise one test could load or save the
/// other's temp folder.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DataFolderTests { public const string Name = "Data folder"; }

[Collection(DataFolderTests.Name)]
public class SettingsTests
{
    [Fact]
    public void Settings_round_trip_through_json()
    {
        var s = new AppSettings();
        s.Widgets.Add(new WidgetInstance { Kind = "notes", X = 12, Y = 34, Options = { ["title"] = "IDEAS" } });
        s.Island.Modules.Remove("notes");
        s.Automation.TimeRules.Add(new TimeRule { Time = "21:30", ProfileId = "night" });
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s, Json.Options), Json.Options)!;
        Assert.Equal("IDEAS", back.Widgets[0].Opt("title"));
        Assert.DoesNotContain("notes", back.Island.Modules);
        Assert.Equal("21:30", back.Automation.TimeRules[0].Time);
        Assert.False(back.Privacy.NetworkAllowed);           // private by default
        Assert.False(back.Automation.Enabled);               // automation opt-in
    }

    [Fact]
    public void Atomic_write_and_corrupt_file_recovery()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw-s-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Paths.OverrideRoot(dir);
        var file = Path.Combine(dir, "x.json");
        Json.Write(file, new AppSettings { ActiveThemeId = "midnight" });
        Assert.Equal("midnight", Json.Read<AppSettings>(file)!.ActiveThemeId);
        File.WriteAllText(file, "{ not json");
        Assert.Null(Json.Read<AppSettings>(file));
        Assert.True(File.Exists(file + ".corrupt"));           // bad file preserved, not silently lost
        Directory.Delete(dir, true);
    }

    [Fact]
    public void Files_written_by_1_3_2_still_load()
    {
        // Fixtures written by the real 1.3.2 code on .NET 8, with values changed in every section.
        // A rename or a type change that would reset someone's setup after an update fails here first.
        var dir = Path.Combine(Path.GetTempPath(), "gw-f-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Paths.OverrideRoot(dir);
        string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        try
        {
            File.Copy(Fixture("settings-1.3.2.json"), Paths.Settings);
            File.Copy(Fixture("data-1.3.2.json"), Paths.Data);
            var store = new Store();
            store.Load();
            Assert.False(store.IsFirstRun);

            var s = store.Settings;
            Assert.Equal("midnight", s.ActiveThemeId);
            Assert.Equal("work", s.ActiveProfileId);
            Assert.False(s.WallpaperAutoExtract);
            Assert.Equal("Left", s.Island.Edge);
            Assert.Equal("Square", s.Island.Shape);
            Assert.Equal("Album", s.Island.Rim);
            Assert.Equal(24, s.Island.OffsetY);
            Assert.False(s.Island.SnapToCentre);
            Assert.DoesNotContain("notes", s.Island.Modules);
            Assert.Equal(2, s.Widgets.Count);
            Assert.Equal(@"\\.\DISPLAY1", s.Widgets[0].Monitor);
            Assert.Equal("stacked", s.Widgets[0].Variant);
            Assert.Equal(1500, s.Widgets[0].X);
            Assert.Equal("IDEAS", s.Widgets[1].Opt("title"));
            Assert.True(s.Widgets[1].Pinned);
            Assert.Equal(0.8, s.Widgets[1].Opacity);
            Assert.True(s.General.ReducedMotion);
            Assert.False(s.General.LowMemoryMode);   // new setting: an old file keeps drawing on the graphics card
            Assert.Equal("Calm", s.Island.Feel);     // new setting: an old file gets the calm motion
            Assert.False(s.General.Use24Hour);
            Assert.Equal("Ctrl+Alt+I", s.General.HotkeyIsland);
            Assert.True(s.Privacy.NetworkAllowed);
            Assert.True(s.Privacy.LyricsEnabled);
            Assert.True(s.Automation.Enabled);
            Assert.Equal("21:30", s.Automation.TimeRules.Single().Time);
            Assert.Equal("night", s.Automation.TimeRules[0].ProfileId);

            var d = store.Data;
            Assert.Equal("Remember the release notes", d.Notes[UserData.IslandNoteKey]);
            Assert.Equal(2, d.Tasks["today"].Count);
            Assert.True(d.Tasks["today"][0].Done);
            Assert.Equal(new DateTime(2026, 11, 20, 9, 30, 0), d.Sessions.Single().Start);
            Assert.Equal(25, d.Sessions[0].Minutes);
            Assert.Equal("pinned text", d.ClipPins.Single());
            Assert.Equal(3, d.LaunchCounts["notepad"]);
            Assert.Equal(3, d.Events.Count);
            Assert.Equal(new TimeSpan(14, 0, 0), d.Events[0].Time);
            Assert.Null(d.Events[1].Time);                        // all-day event
            Assert.Equal("holidays.ics", d.Events[1].Source);
            Assert.True(d.Events[2].AtTimeOnly);

            var t = Json.Read<Theme>(Fixture("theme-1.3.2.json"))!;
            Assert.Equal(ThemeMode.Scheduled, t.Mode);
            Assert.Equal("20:15", t.DarkAt);
            Assert.Equal("#FF8A65", t.AccentDark);
            Assert.Equal(GradientKind.Radial, t.Gradient.Kind);
            Assert.Equal(2, t.Gradient.Stops.Count);

            Assert.Empty(Directory.GetFiles(dir, "*.corrupt", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Built_in_presets_are_complete_and_unique()
    {
        Assert.Equal(Presets.All.Count, Presets.All.Select(t => t.Id).Distinct().Count());
        Assert.True(Presets.All.Count >= 10);
        Assert.All(Presets.All, t => { Assert.True(t.BuiltIn); Assert.NotNull(t.Dark); Assert.NotNull(t.Light); });
        Assert.All(ProfileService.BuiltIn, p => Assert.Contains(Presets.All, t => t.Id == p.ThemeId));
    }

    [Fact]
    public void Scheduled_mode_switches_at_the_right_times()
    {
        var t = new Theme { Mode = ThemeMode.Scheduled, LightAt = "07:00", DarkAt = "19:00" };
        Assert.True(ThemeEngine.ScheduledDark(t, new DateTime(2026, 1, 1, 6, 59, 0), out var n1));
        Assert.Equal(new DateTime(2026, 1, 1, 7, 0, 0), n1);
        Assert.False(ThemeEngine.ScheduledDark(t, new DateTime(2026, 1, 1, 12, 0, 0), out var n2));
        Assert.Equal(new DateTime(2026, 1, 1, 19, 0, 0), n2);
        Assert.True(ThemeEngine.ScheduledDark(t, new DateTime(2026, 1, 1, 23, 0, 0), out _));
        // Times saved outside the day fall back to the usual ones instead of leaving no next switch.
        t.LightAt = "-01:00"; t.DarkAt = "-02:00";
        Assert.True(ThemeEngine.ScheduledDark(t, new DateTime(2026, 1, 1, 23, 0, 0), out var next));
        Assert.Equal(new DateTime(2026, 1, 2, 7, 0, 0), next);
    }

    [Fact]
    public void Time_rules_pick_the_most_recent_rule()
    {
        var rules = new[] { new TimeRule { Time = "08:00", ProfileId = "productivity" }, new TimeRule { Time = "22:00", ProfileId = "night" } };
        Assert.Equal("night", ProfileService.CurrentTimeRule(rules, new DateTime(2026, 1, 2, 1, 0, 0))!.ProfileId);
        Assert.Equal("productivity", ProfileService.CurrentTimeRule(rules, new DateTime(2026, 1, 2, 9, 0, 0))!.ProfileId);
        Assert.Equal(new DateTime(2026, 1, 2, 22, 0, 0), ProfileService.NextOccurrence("22:00", new DateTime(2026, 1, 2, 9, 0, 0)));
    }

    [Theory]
    [InlineData("-05:00")]
    [InlineData("2.05:00")]
    [InlineData("24:00:00")]
    [InlineData("soon")]
    [InlineData("")]
    public void A_time_no_clock_shows_never_puts_a_rule_in_the_past(string saved)
    {
        Assert.False(ProfileService.TryTime(saved, out _));
        foreach (var hour in new[] { 0, 12, 20, 23 })
        {
            var now = new DateTime(2026, 1, 2, hour, 30, 0);
            var next = ProfileService.NextOccurrence(saved, now);
            Assert.True(next > now && next <= now.AddDays(1), $"{next} at {now}");
            Assert.Null(ProfileService.CurrentTimeRule([new TimeRule { Time = saved, ProfileId = "night" }], now));
        }
        Assert.True(ProfileService.TryTime("00:00", out _));
        Assert.True(ProfileService.TryTime("23:59", out _));
    }

    [Theory]
    [InlineData("Ctrl+Alt+I", true)]
    [InlineData("Win+Shift+9", true)]
    [InlineData("Space", false)]          // a modifier is required for a global hotkey
    [InlineData("Ctrl+Nope", false)]
    public void Hotkey_parsing(string gesture, bool ok) => Assert.Equal(ok, ShellHost.TryParse(gesture, out _, out _));
}

public class QuickControlTests
{
    // Night-light state blob as Windows 11 (build 26300) stores it with night light off.
    private static readonly byte[] Off = Convert.FromHexString("434201000A0201002A06D4D5ABCD062A2B0E1343420100D00A02C61482B0F69CCDCAF8ED0100000000");

    [Fact]
    public void Night_light_blob_toggles_on_and_back_off()
    {
        Assert.False(WinOrbit.WindowsIntegration.QuickControls.NightLightState(Off));
        var on = WinOrbit.WindowsIntegration.QuickControls.NightLightToggled(Off, true)!;
        Assert.True(WinOrbit.WindowsIntegration.QuickControls.NightLightState(on));
        Assert.Equal(Off.Length + 2, on.Length);
        Assert.Equal(0x15, on[18]);
        Assert.Equal(new byte[] { 0x10, 0x00 }, on[23..25]);
        Assert.NotEqual(Off[10..15], on[10..15]);                       // change counter bumped

        var off = WinOrbit.WindowsIntegration.QuickControls.NightLightToggled(on, false)!;
        Assert.False(WinOrbit.WindowsIntegration.QuickControls.NightLightState(off));
        Assert.Equal(Off.Length, off.Length);
        Assert.Equal(Off[15..], off[15..]);                              // everything after the counter is back as it was
    }

    [Fact]
    public void Night_light_refuses_unknown_format()
    {
        var bad = (byte[])Off.Clone();
        bad[18] = 0x99;
        Assert.Null(WinOrbit.WindowsIntegration.QuickControls.NightLightState(bad));
        Assert.Null(WinOrbit.WindowsIntegration.QuickControls.NightLightToggled(bad, true));
        Assert.Null(WinOrbit.WindowsIntegration.QuickControls.NightLightToggled(new byte[] { 1, 2, 3 }, true));
    }
}

public class LiveActivityTests
{
    [Fact]
    public void Lrc_parses_multi_stamps_and_skips_metadata()
    {
        var lines = LyricFile.Parse("[ar:Someone]\n[00:12.50]First line\n[00:05.00][01:00.25]Chorus\n[00:20.00]\n")!;
        Assert.Equal(new[] { "Chorus", "First line", "", "Chorus" }, lines.Select(l => l.Text));
        Assert.Equal(TimeSpan.FromSeconds(5), lines[0].At);
        Assert.Equal(TimeSpan.FromMilliseconds(60250), lines[3].At);
        Assert.Null(LyricFile.Parse("plain text, no timestamps"));
    }

    [Fact]
    public void Enhanced_lrc_word_stamps_are_removed()
    {
        var lines = LyricFile.Parse("[00:18.89] <00:18.89>We're <00:19.25>no <00:19.53>strangers <00:20.07>to <00:20.33>love")!;
        Assert.Equal("We're no strangers to love", lines.Single().Text);
    }

    [Fact]
    public void Lyric_index_follows_position()
    {
        var lines = LyricFile.Parse("[00:01.00]a\n[00:03.00]b\n[00:05.00]c")!;
        Assert.Equal(-1, LyricFile.IndexAt(lines, TimeSpan.FromSeconds(0.5)));
        Assert.Equal(0, LyricFile.IndexAt(lines, TimeSpan.FromSeconds(1)));
        Assert.Equal(1, LyricFile.IndexAt(lines, TimeSpan.FromSeconds(4.9)));
        Assert.Equal(2, LyricFile.IndexAt(lines, TimeSpan.FromMinutes(9)));
    }

    [Theory]
    [InlineData("Blinding Lights (Official Video)", "Blinding Lights")]
    [InlineData("Blinding Lights [Official Music Video] (4K)", "Blinding Lights")]
    [InlineData("Shape of You (Lyrics)", "Shape of You")]
    [InlineData("Bohemian Rhapsody - Remastered 2011", "Bohemian Rhapsody")]
    [InlineData("Heroes - 2017 Remaster", "Heroes")]
    [InlineData("Stay (feat. Justin Bieber)", "Stay")]
    [InlineData("Stay ft. Justin Bieber", "Stay")]
    [InlineData("Song Name | Official Lyric Video", "Song Name")]
    [InlineData("Hurt (Live)", "Hurt (Live)")]
    [InlineData("Titanium (David Guetta Remix)", "Titanium (David Guetta Remix)")]
    [InlineData("Left Behind", "Left Behind")]
    [InlineData("(Official Video)", "(Official Video)")]
    public void Lyrics_titles_lose_video_page_noise(string raw, string clean) =>
        Assert.Equal(clean, LyricMatch.CleanTitle(raw));

    [Fact]
    public void A_hostile_title_or_lyrics_text_costs_no_time_or_memory()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        LyricMatch.Queries(new string('(', 2000) + string.Concat(Enumerable.Repeat("hd ", 690)), "someone");
        var times = string.Concat(Enumerable.Range(0, 7000).Select(i => $"[{i / 60}:{i % 60}]"));
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Null(LyricFile.Parse(times + "<0:01>" + string.Concat(Enumerable.Repeat("a ", 25_000)) + "<0:09>"));
        Assert.Null(LyricFile.Parse(string.Concat(Enumerable.Repeat("[0:1]a\n", 6000))));
        Assert.Null(LyricFile.Parse("[0:1]" + new string('a', 1 << 20)));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100_000_000);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 5);
        // A chorus that comes back is no attack.
        Assert.Equal(12, LyricFile.Parse(string.Concat(Enumerable.Range(1, 12).Select(i => $"[{i}:00.00]")) + "la la la")!.Count);
    }

    [Fact]
    public void Lyrics_queries_split_artist_and_song_from_video_titles()
    {
        // A VEVO / Topic channel: the artist comes from the channel, the song from the title.
        Assert.Equal(("Blinding Lights", "TheWeeknd"), LyricMatch.Queries("Blinding Lights (Official Video)", "TheWeekndVEVO")[0]);
        Assert.Equal(("Shape of You", "Ed Sheeran"), LyricMatch.Queries("Shape of You", "Ed Sheeran - Topic")[0]);

        // "Artist - Song" on a channel that isn't the artist: the split goes first.
        var q2 = LyricMatch.Queries("Daft Punk - Get Lucky (Official Audio) ft. Pharrell Williams", "Some Music Channel");
        Assert.Equal(("Get Lucky", "Daft Punk"), q2[0]);

        // A music app with a dash inside the real title: the name as given goes first.
        var q3 = LyricMatch.Queries("Lose Yourself - From 8 Mile", "Eminem");
        Assert.Equal(("Lose Yourself - From 8 Mile", "Eminem"), q3[0]);
        Assert.True(q3.Count <= 2);
        // The name as the page published it is never asked for: docs/PRIVACY.md promises that.
        Assert.DoesNotContain(q2, q => q.Title.Contains("Official"));

        // No artist at all, but the title carries one.
        Assert.Equal(("Halo", "Beyoncé"), LyricMatch.Queries("Beyoncé - Halo", "")[0]);
        Assert.Empty(LyricMatch.Queries("Just a title", ""));
    }

    [Fact]
    public void Lyrics_search_picks_the_closest_length()
    {
        Assert.Equal(1, LyricMatch.Pick(new[] { 250.0, 201.0, 199.5 }, 200.8));
        Assert.Equal(-1, LyricMatch.Pick(new[] { 250.0, 230.0 }, 200));       // nothing within 4 s
        Assert.Equal(1, LyricMatch.Pick(new[] { 250.0, 0 }, 200));            // unknown length as a last resort
        Assert.Equal(0, LyricMatch.Pick(new[] { 250.0, 200.0 }, 0));          // track length unknown: server order
        Assert.Equal(-1, LyricMatch.Pick(Array.Empty<double>(), 200));
    }

    [Fact]
    public async Task Lyrics_need_both_switches_and_never_touch_the_network_when_off()
    {
        var privacy = new PrivacySettings { NetworkAllowed = true, LyricsEnabled = false };
        var net = new NetworkGate(() => privacy);
        var lyrics = new LyricsService(net, () => privacy);
        Assert.False(lyrics.Enabled);
        Assert.Null(await lyrics.GetAsync("Song", "Artist", "", TimeSpan.FromMinutes(3)));
        Assert.Equal(0, net.RequestCount);
        privacy.LyricsEnabled = true; privacy.NetworkAllowed = false;
        Assert.False(lyrics.Enabled);
    }

    [Fact]
    public void Links_are_detected_conservatively()
    {
        Assert.True(ClipboardHistory.IsLink("https://example.com/a?b=c"));
        Assert.False(ClipboardHistory.IsLink("see https://example.com"));
        Assert.False(ClipboardHistory.IsLink("file:///C:/x.txt"));
    }

    [Fact]
    public void Privacy_indicator_reads_without_throwing()
    {
        Assert.NotNull(PrivacyIndicator.InUse("microphone"));
        Assert.NotNull(PrivacyIndicator.InUse("webcam"));
        Assert.Empty(PrivacyIndicator.InUse("no-such-capability"));
    }

    [Fact]
    public void Recording_apps_are_active_capture_sessions_of_other_apps()
    {
        const uint self = 500;
        var sessions = new[]
        {
            new PrivacyIndicator.CaptureSession(100, PrivacyIndicator.SessionActive, false),   // a browser in a call
            new PrivacyIndicator.CaptureSession(100, PrivacyIndicator.SessionActive, false),   // a second tab of the same browser
            new PrivacyIndicator.CaptureSession(200, 0, false),                                // opened the mic but not recording
            new PrivacyIndicator.CaptureSession(300, 2, false),                                // finished
            new PrivacyIndicator.CaptureSession(0, PrivacyIndicator.SessionActive, true),      // system sounds
            new PrivacyIndicator.CaptureSession(self, PrivacyIndicator.SessionActive, false),  // WinOrbit itself
        };
        Assert.Equal(new uint[] { 100 }, PrivacyIndicator.Recording(sessions, self));
        Assert.Empty(PrivacyIndicator.Recording(Array.Empty<PrivacyIndicator.CaptureSession>(), self));
    }

    [Fact]
    public void Native_structs_keep_the_sizes_Windows_expects()
    {
        // Text fields are fixed UTF-16 buffers now; a wrong length would shift every field after it.
        Assert.Equal(104, System.Runtime.InteropServices.Marshal.SizeOf<WinOrbit.Interop.Native.MONITORINFOEX>());
        Assert.Equal(840, System.Runtime.InteropServices.Marshal.SizeOf<WinOrbit.Interop.Native.DISPLAY_DEVICE>());
        Assert.Equal(264, System.Runtime.InteropServices.Marshal.SizeOf<WinOrbit.Interop.Native.PHYSICAL_MONITOR>());
        Assert.Equal(696, System.Runtime.InteropServices.Marshal.SizeOf<WinOrbit.Interop.Native.SHFILEINFO>());
        Assert.Equal(976, System.Runtime.InteropServices.Marshal.SizeOf<WinOrbit.Interop.Native.NOTIFYICONDATA>());

        // The string properties round-trip and cut text that doesn't fit, always leaving the closing zero.
        var tray = new WinOrbit.Interop.Native.NOTIFYICONDATA { szTip = "WinOrbit", szInfoTitle = new string('x', 200) };
        Assert.Equal("WinOrbit", tray.szTip);
        Assert.Equal(63, tray.szInfoTitle.Length);
        Assert.Equal("", tray.szInfo);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [Fact]
    public void Native_reads_real_window_and_process_text()
    {
        var shell = GetShellWindow();
        if (shell == IntPtr.Zero) return;   // no desktop (a service session)
        Assert.Equal("Progman", WinOrbit.Interop.Native.ClassNameOf(shell));
        Assert.NotNull(WinOrbit.Interop.Native.WindowText(shell));
        Assert.Equal(Environment.ProcessPath, WinOrbit.Interop.Native.ProcessImagePath((uint)Environment.ProcessId), ignoreCase: true);
        Assert.False(string.IsNullOrEmpty(WinOrbit.Interop.Native.KnownFolder(new Guid("FDD39AD0-238F-46AF-ADB4-6C85480369C7"))));   // Documents
        var monitors = 0;
        WinOrbit.Interop.Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var info = new WinOrbit.Interop.Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<WinOrbit.Interop.Native.MONITORINFOEX>() };
            Assert.True(WinOrbit.Interop.Native.GetMonitorInfo(h, ref info));
            Assert.StartsWith(@"\\.\DISPLAY", info.szDevice);
            monitors++;
            return true;
        }, IntPtr.Zero);
        Assert.True(monitors > 0);
    }

    [Fact]
    public void Microphone_sources_merge_into_one_name_per_app()
    {
        var merged = PrivacyIndicator.Merge(new[] { "Brave Browser", "Zoom" }, new[] { "brave browser", "Discord", " " });
        Assert.Equal(new[] { "Brave Browser", "Discord", "Zoom" }, merged);
    }
}

public class WindowPlayerTests
{
    [Theory]
    [InlineData("Joznez, 2WEI & Kataem - Ready for War - VLC media player", " - VLC media player", "VLC", "Ready for War", "Joznez, 2WEI & Kataem")]
    [InlineData("holiday video.mp4 - VLC media player", " - VLC media player", "VLC", "holiday video", "")]
    [InlineData("Daft Punk - One More Time [foobar2000]", " [foobar2000]", "foobar2000", "One More Time", "Daft Punk")]
    [InlineData("12. Queen - Bohemian Rhapsody - Winamp", " - Winamp", "Winamp", "Bohemian Rhapsody", "Queen")]
    [InlineData("Interstellar.2014.1080p.mkv", null, "MPC-HC", "Interstellar.2014.1080p", "")]
    public void Player_titles_parse(string window, string? suffix, string app, string title, string artist)
    {
        var r = WinOrbit.Services.WindowPlayers.ParseTitle(window, suffix, app);
        Assert.NotNull(r);
        Assert.Equal(title, r!.Value.Title);
        Assert.Equal(artist, r.Value.Artist);
    }

    [Theory]
    [InlineData("VLC media player", " - VLC media player", "VLC")]
    [InlineData("foobar2000", " [foobar2000]", "foobar2000")]
    [InlineData("", null, "MPC-HC")]
    public void Idle_player_windows_are_not_tracks(string window, string? suffix, string app)
        => Assert.Null(WinOrbit.Services.WindowPlayers.ParseTitle(window, suffix, app));

    [Theory]
    [InlineData("y2mate.com - VØJ Narvent  Memory Reboot", "Memory Reboot", true)]
    [InlineData("Memory Reboot", "Memory Reboot", true)]
    [InlineData("y2mate.com - Wuys  GOAT Ultra slowed  Reverb", "Memory Reboot", false)]
    [InlineData("ab", "ab", false)]
    public void Vlc_recent_file_matches_the_shown_title(string file, string title, bool expected)
        => Assert.Equal(expected, WinOrbit.Services.WindowPlayers.NameMatches(file, title));

    [Fact]
    public void Classic_player_link_messages_round_trip()
    {
        var t = new WinOrbit.Services.ClassicTrack("Wedding Nasheed", "Artist, feat. X", "Album", @"C:\Music\a b.mp3", true, TimeSpan.FromSeconds(12.5), TimeSpan.FromSeconds(201));
        Assert.Equal(t, WinOrbit.Services.ClassicMediaPlayer.Decode(WinOrbit.Services.ClassicMediaPlayer.Encode(t)));
        var noFile = t with { File = null, Title = "Line\nbreak" };
        var back = WinOrbit.Services.ClassicMediaPlayer.Decode(WinOrbit.Services.ClassicMediaPlayer.Encode(noFile));
        Assert.Null(back!.File);
        Assert.Equal("Line break", back.Title);
        Assert.Null(WinOrbit.Services.ClassicMediaPlayer.Decode(WinOrbit.Services.ClassicMediaPlayer.Encode(null)));
        Assert.Null(WinOrbit.Services.ClassicMediaPlayer.Decode("garbage"));
    }

    [Fact]
    public void Classic_player_ticking_on_is_not_a_change_but_a_seek_or_pause_is()
    {
        var a = new WinOrbit.Services.WindowPlayer(IntPtr.Zero, 1, "Windows Media Player", "Song", "Artist", true)
        { Position = TimeSpan.FromSeconds(10), At = DateTimeOffset.UnixEpoch, Duration = TimeSpan.FromSeconds(200), CanSeek = true };
        var later = DateTimeOffset.UnixEpoch.AddSeconds(1);
        Assert.True(WinOrbit.Services.WindowPlayers.Same(a, a with { Position = TimeSpan.FromSeconds(11.05), At = later }));
        Assert.False(WinOrbit.Services.WindowPlayers.Same(a, a with { Position = TimeSpan.FromSeconds(11.3), At = later }));   // lyrics would be off
        Assert.False(WinOrbit.Services.WindowPlayers.Same(a, a with { Rate = 1.5 }));
        Assert.True(WinOrbit.Services.WindowPlayers.Same(a with { Rate = 2 }, a with { Rate = 2, Position = a.Position + (later - a.At) * 2, At = later }));
        Assert.False(WinOrbit.Services.WindowPlayers.Same(a, a with { Duration = TimeSpan.FromSeconds(202) }));
        Assert.False(WinOrbit.Services.WindowPlayers.Same(a, a with { Position = TimeSpan.FromSeconds(60) }));
        Assert.False(WinOrbit.Services.WindowPlayers.Same(a, a with { Playing = false }));
        Assert.False(WinOrbit.Services.WindowPlayers.Same(a, a with { Title = "Next song" }));
        Assert.False(WinOrbit.Services.WindowPlayers.Same(a, null));
        Assert.True(WinOrbit.Services.WindowPlayers.Same(null, null));
    }

    [Fact]
    public void Low_battery_warnings_fire_once_per_threshold()
    {
        Assert.Equal(20, WinOrbit.Services.PowerEvents.LowBatteryWarning(21, 20));
        Assert.Null(WinOrbit.Services.PowerEvents.LowBatteryWarning(20, 19));
        Assert.Equal(10, WinOrbit.Services.PowerEvents.LowBatteryWarning(11, 10));
        Assert.Equal(5, WinOrbit.Services.PowerEvents.LowBatteryWarning(6, 5));
        Assert.Equal(5, WinOrbit.Services.PowerEvents.LowBatteryWarning(22, 4));   // it slept: only the one that matters now
        Assert.Null(WinOrbit.Services.PowerEvents.LowBatteryWarning(5, 4));
        Assert.Null(WinOrbit.Services.PowerEvents.LowBatteryWarning(40, 39));
    }

    [Fact]
    public void The_next_song_in_the_same_window_keeps_what_was_heard()
    {
        var song = new WinOrbit.Services.WindowPlayer(1, 2, "foobar2000", "One", "", true);
        Assert.False(WinOrbit.Services.WindowPlayers.NewWindow(song, song with { Title = "Two" }));
        Assert.True(WinOrbit.Services.WindowPlayers.NewWindow(song, song with { Hwnd = 3 }));
        Assert.True(WinOrbit.Services.WindowPlayers.NewWindow(null, song));
    }
}

public class LauncherTests
{
    [Theory]
    [InlineData("2+2", 4)]
    [InlineData("2 + 3 * 4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("2^10", 1024)]
    [InlineData("2^3^2", 512)]
    [InlineData("-5+2", -3)]
    [InlineData("50%", 0.5)]
    [InlineData("200*15%", 30)]
    [InlineData("10%3", 1)]
    [InlineData("sqrt(16)+1", 5)]
    [InlineData("1,5*2", 3)]
    [InlineData("12×3÷4", 9)]
    public void Calculator_evaluates(string input, double expected)
    {
        Assert.True(WinOrbit.Launcher.Calculator.TryEvaluate(input, out var v));
        Assert.Equal(expected, v, 9);
    }

    [Theory]
    [InlineData("notepad")]
    [InlineData("spotify")]
    [InlineData("42")]
    [InlineData("2+")]
    [InlineData("1/0")]
    [InlineData("e-mail")]
    public void Calculator_ignores_non_sums(string input) => Assert.False(WinOrbit.Launcher.Calculator.TryEvaluate(input, out _));

    [Fact]
    public void Calculator_survives_a_page_of_brackets() => Calculator_ignores_non_sums(new string('(', 500_000) + "1");

    [Theory]
    [InlineData("10 km to mi", "6.213712 mi")]
    [InlineData("10km to mi", "6.213712 mi")]
    [InlineData("212 f to c", "100 °C")]
    [InlineData("0 c in f", "32 °F")]
    [InlineData("1 gb to mb", "1,024 mb")]
    [InlineData("2 hours to min", "120 min")]
    [InlineData("1 mg to lb", "0.0000022046 lb")]
    [InlineData("500 b to gb", "4.656613E-7 gb")]
    public void Units_convert(string input, string expected)
    {
        Assert.True(WinOrbit.Launcher.Units.TryConvert(input, out var r));
        Assert.Equal(expected, r.Replace(' ', ' ').Replace(" ", " "), ignoreCase: true);
    }

    [Fact]
    public void Units_refuse_mismatched_groups() => Assert.False(WinOrbit.Launcher.Units.TryConvert("10 kg to km", out _));

    [Fact]
    public void Ranking_prefers_exact_then_prefix_then_words_then_initials()
    {
        double M(string q, string t, string k = "") => WinOrbit.Launcher.LauncherIndex.Match(q, t, k);
        Assert.True(M("chrome", "Chrome") > M("chrome", "Chrome Remote Desktop"));
        Assert.True(M("chr", "Chrome") > M("chr", "Google Chrome"));
        Assert.True(M("code", "Visual Studio Code") > 0);
        Assert.True(M("vsc", "Visual Studio Code") >= 560);
        Assert.True(M("bluetooth", "Bluetooth & devices") > M("blue", "Night light", "blue light warm"));
        Assert.True(M("dnd", "Focus", "do not disturb dnd") > 0);
        Assert.Equal(0, M("zzz", "Calculator"));
        Assert.True(M("vscode", "Visual Studio Code") > 0);
        Assert.Equal(0, M("spot", "Need For Speed Most Wanted Black Edition"));
        Assert.Equal(0, M("blue", "Where You Are 1 HOUR VERSION Nasheed Background Vocals"));
    }
}

public class PrivacyTests
{
    [Fact]
    public async Task Network_gate_refuses_when_switched_off()
    {
        var privacy = new PrivacySettings { NetworkAllowed = false };
        var gate = new NetworkGate(() => privacy);
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.GetStringAsync("https://example.org/", "test"));
        Assert.Contains(gate.Ledger, e => e.Result.StartsWith("BLOCKED"));
    }

    [Fact]
    public async Task Network_gate_refuses_plain_http()
    {
        var gate = new NetworkGate(() => new PrivacySettings { NetworkAllowed = true });
        await Assert.ThrowsAsync<InvalidOperationException>(() => gate.GetStringAsync("http://example.org/", "test"));
    }

    [Fact]
    public void Only_the_network_gate_creates_http_clients()
    {
        // Static audit: no other source file may name anything that can open a connection, whichever way it is written.
        var ways = new System.Text.RegularExpressions.Regex(@"\b(Http(Client|MessageInvoker|WebRequest|ClientHandler|Listener)|SocketsHttpHandler|WebClient|WebRequest|FtpWebRequest|SmtpClient|TcpClient|TcpListener|UdpClient|ClientWebSocket|QuicConnection|Dns|Ping)\b|\bnew Socket\(|\bWindows\.Web\b|\bWindows\.Networking\.(Sockets|BackgroundTransfer)\b");
        var src = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "WinOrbit"));
        Assert.True(Directory.Exists(src), src);
        var offenders = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.EndsWith("Network.cs"))
            .SelectMany(f => File.ReadLines(f).Where(l => !l.TrimStart().StartsWith("//") && ways.IsMatch(l)).Select(l => Path.GetFileName(f) + ": " + l.Trim()))
            .ToList();
        Assert.Empty(offenders);
        Assert.Contains(File.ReadLines(Path.Combine(src, "Services", "Network.cs")), l => ways.IsMatch(l));   // the search finds the one place that may
    }

    [Fact]
    public void Weather_parser_reads_open_meteo_shape()
    {
        var json = """{"current":{"temperature_2m":11.4,"apparent_temperature":9.8,"weather_code":3,"wind_speed_10m":12.0},"daily":{"time":["2026-11-17","2026-11-18"],"weather_code":[3,61],"temperature_2m_max":[12,10],"temperature_2m_min":[5,4]}}""";
        using var doc = JsonDocument.Parse(json);
        var r = WeatherService.Parse(doc.RootElement);
        Assert.Equal(11.4, r.Temperature);
        Assert.Equal(2, r.Days.Count);
        Assert.Equal("Rain", WeatherService.Describe(r.Days[1].Code).Text);
        Assert.True(r.IsDay);          // fields the old shape lacks fall back quietly
        Assert.Empty(r.Hours);
    }

    [Fact]
    public void Weather_parser_reads_hours_sun_times_and_night()
    {
        var json = """
        {"current":{"temperature_2m":28.1,"apparent_temperature":33,"weather_code":0,"wind_speed_10m":4,"is_day":0,"relative_humidity_2m":79},
         "hourly":{"time":["2026-11-18T18:00","2026-11-18T19:00"],"temperature_2m":[28.4,null],"weather_code":[0,1],"is_day":[0,0],"precipitation_probability":[0,45]},
         "daily":{"time":["2026-11-18"],"weather_code":[1],"temperature_2m_max":[34],"temperature_2m_min":[27],"sunrise":["2026-11-18T06:36"],"sunset":["2026-11-18T17:38"],"precipitation_probability_max":[5]}}
        """;
        using var doc = JsonDocument.Parse(json);
        var r = WeatherService.Parse(doc.RootElement);
        Assert.False(r.IsDay);
        Assert.Equal(79, r.Humidity);
        Assert.Equal(2, r.Hours.Count);
        Assert.True(double.IsNaN(r.Hours[1].Temperature));   // a null hour is a gap instead of failing the whole report
        Assert.Equal(45, r.Hours[1].RainChance);
        Assert.Equal(new DateTime(2026, 11, 18, 17, 38, 0), r.Days[0].Sunset);
        Assert.Equal(5, r.Days[0].RainChance);
    }
}

public class LogOnceTests
{
    [Fact]
    public void A_repeating_failure_is_logged_once_per_place()
    {
        var where = "test place " + Guid.NewGuid();
        Assert.True(Log.FirstTime(where));
        Assert.False(Log.FirstTime(where));
        Assert.True(Log.FirstTime(where + " elsewhere"));
    }
}

public class SettingsRowNamesTests
{
    private static string Name(System.Windows.UIElement e) => System.Windows.Automation.AutomationProperties.GetName(e);

    [Fact]
    public void Settings_controls_take_their_row_label_as_their_accessible_name()
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var slider = new System.Windows.Controls.Slider();
                var panel = new System.Windows.Controls.StackPanel { Tag = slider };   // what Kit.Slider returns
                WinOrbit.Shell.Pages.Kit.NameFromLabel(panel, "Island size", "How big the island is");
                Assert.Equal("Island size", Name(slider));
                Assert.Equal("How big the island is", System.Windows.Automation.AutomationProperties.GetHelpText(slider));

                var combo = new System.Windows.Controls.ComboBox();
                WinOrbit.Shell.Pages.Kit.NameFromLabel(combo, "Edge", null);
                Assert.Equal("Edge", Name(combo));

                var named = new System.Windows.Controls.TextBox();
                System.Windows.Automation.AutomationProperties.SetName(named, "Key");
                WinOrbit.Shell.Pages.Kit.NameFromLabel(named, "API key", null);
                Assert.Equal("Key", Name(named));                    // a name set on purpose is kept

                var button = new System.Windows.Controls.Button { Content = "Open folder" };
                WinOrbit.Shell.Pages.Kit.NameFromLabel(button, "Wallpaper folder", null);
                Assert.Equal("", Name(button));                      // buttons keep their own words
            }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start(); t.Join();
        if (error is not null) throw error;
    }
}

public class ControlCentreAccessibilityTests
{
    [Fact]
    public void A_control_centre_switch_is_a_named_toggle_for_screen_readers()
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var tile = new WinOrbit.Island.QuickSwitch("", "Wi-Fi", WinOrbit.Island.ControlSize.Medium) { Status = "Home network" };
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(tile);
                Assert.Equal(System.Windows.Automation.Peers.AutomationControlType.Button, peer.GetAutomationControlType());
                Assert.Equal("Wi-Fi", peer.GetName());
                Assert.Equal("Home network", peer.GetHelpText());
                var toggle = Assert.IsAssignableFrom<System.Windows.Automation.Provider.IToggleProvider>(peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle));
                Assert.Equal(System.Windows.Automation.ToggleState.Off, toggle.ToggleState);
                tile.IsOn = true;
                Assert.Equal(System.Windows.Automation.ToggleState.On, toggle.ToggleState);

                var disc = new WinOrbit.Island.QuickSwitch("", "Bluetooth", named: true) { Status = "Off" };
                var discPeer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(disc);
                Assert.Equal("Bluetooth", discPeer.GetName());
                var bare = new WinOrbit.Island.QuickSwitch("", "Bluetooth", WinOrbit.Island.ControlSize.Large) { Status = "Off" };
                Assert.Equal("Bluetooth", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(bare).GetName());   // no text to be seen, but still said
                Assert.NotNull(discPeer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle));

                foreach (var (upright, named) in new[] { (false, true), (false, false), (true, true), (true, false) })
                {
                    var pill = new WinOrbit.Island.PillSlider("", "Volume", upright, named, new System.Windows.Controls.Border()) { Value = 40 };
                    double? setTo = null;
                    pill.ValueChanged += v => setTo = v;
                    var sliderPeer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(pill);
                    Assert.Equal("Volume", sliderPeer.GetName());
                    Assert.Equal(upright ? System.Windows.Automation.Peers.AutomationOrientation.Vertical : System.Windows.Automation.Peers.AutomationOrientation.Horizontal, sliderPeer.GetOrientation());
                    var range = Assert.IsAssignableFrom<System.Windows.Automation.Provider.IRangeValueProvider>(sliderPeer.GetPattern(System.Windows.Automation.Peers.PatternInterface.RangeValue));
                    Assert.Equal(40, range.Value);
                    range.SetValue(55);
                    Assert.Equal(55, setTo);   // a screen reader's change goes through like a drag
                }
            }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start(); t.Join();
        if (error is not null) throw error;
    }
}

public class SafeSaveTests
{
    public sealed class Note { public string Text { get; set; } = ""; }

    private static string TempFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "winorbit-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "unit-test-save.json");   // not "settings.json": these tests log warnings to the real log
    }

    [Fact]
    public void Saving_keeps_the_previous_version_and_leaves_no_temp_file()
    {
        var path = TempFile();
        Json.Write(path, new Note { Text = "first" }, keepPrevious: true);
        Assert.False(File.Exists(path + Json.BackupSuffix));   // nothing to keep on the first save
        Json.Write(path, new Note { Text = "second" }, keepPrevious: true);
        Assert.Equal("second", Json.Read<Note>(path)!.Text);
        Assert.Equal("first", Json.Read<Note>(path + Json.BackupSuffix)!.Text);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void A_damaged_file_falls_back_to_the_previous_save()
    {
        var path = TempFile();
        Json.Write(path, new Note { Text = "first" }, keepPrevious: true);
        Json.Write(path, new Note { Text = "second" }, keepPrevious: true);
        File.WriteAllText(path, "");   // what a power cut mid-save can leave behind
        Assert.Equal("first", Json.Read<Note>(path)!.Text);
        Assert.True(File.Exists(path + ".corrupt"));   // the damaged file is still kept for inspection
    }

    [Fact]
    public void Without_keep_previous_no_backup_is_made_and_a_damaged_file_reads_as_missing()
    {
        var path = TempFile();
        Json.Write(path, new Note { Text = "a" });
        Json.Write(path, new Note { Text = "b" });
        Assert.False(File.Exists(path + Json.BackupSuffix));
        File.WriteAllText(path, "{ broken");
        Assert.Null(Json.Read<Note>(path));
    }
}

public class LauncherRecencyTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Something_used_this_week_beats_an_old_favourite()
    {
        var recent = WinOrbit.Launcher.LauncherIndex.UsageBonus(5, Now.AddDays(-1), Now);     // 5 times, yesterday
        var old = WinOrbit.Launcher.LauncherIndex.UsageBonus(10, Now.AddDays(-200), Now);     // 10 times, months ago
        Assert.True(recent > old);
    }

    [Theory]
    [InlineData(2, 1.0)]
    [InlineData(10, 0.8)]
    [InlineData(40, 0.5)]
    [InlineData(400, 0.25)]
    public void The_bonus_fades_with_time(int daysAgo, double share) =>
        Assert.Equal(250 * share, WinOrbit.Launcher.LauncherIndex.UsageBonus(20, Now.AddDays(-daysAgo), Now), 3);

    [Fact]
    public void Old_counts_without_a_date_still_count_at_half_and_bad_counts_give_nothing()
    {
        Assert.Equal(50, WinOrbit.Launcher.LauncherIndex.UsageBonus(4, null, Now), 3);
        Assert.Equal(0, WinOrbit.Launcher.LauncherIndex.UsageBonus(-3, Now, Now), 3);
    }
}
