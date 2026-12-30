using System.IO;
using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Interop;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

public class WallpaperPickerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "winorbit-wp-" + Guid.NewGuid());
    public WallpaperPickerTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Wallpaper_interface_keeps_the_Windows_vtable_order()
    {
        var names = typeof(IDesktopWallpaper).GetMethods().Select(m => m.Name).ToArray();
        Assert.Equal(new[] { "SetWallpaper", "GetWallpaper", "GetMonitorDevicePathAt", "GetMonitorDevicePathCount",
            "GetMonitorRECT", "SetBackgroundColor", "GetBackgroundColor", "SetPosition", "GetPosition", "SetSlideshow",
            "GetSlideshow", "SetSlideshowOptions", "GetSlideshowOptions", "AdvanceSlideshow", "GetStatus", "Enable" }, names);
    }

    [Theory]
    [InlineData(@"C:\a.jpg", true, null, @"C:\a.jpg")]
    [InlineData(@"C:\a.jpg", false, @"c:\A.jpg", @"C:\a.jpg")]   // deleted, but still the one shown
    [InlineData(@"C:\a.jpg", false, @"C:\b.jpg", null)]
    [InlineData(@"C:\a.jpg", false, null, null)]
    [InlineData("", false, @"C:\a.jpg", null)]                  // a plain colour
    public void A_screen_keeps_its_picture_when_only_the_file_has_gone(string reported, bool exists, string? shown, string? expected) =>
        Assert.Equal(expected, WallpaperEngine.ScreenPath(reported, exists, shown));

    [Fact]
    public async Task Set_reports_a_missing_file()
    {
        Assert.False(await WallpaperControl.SetAsync(Path.Combine(Path.GetTempPath(), "winorbit-no-such-file.jpg"), null));
    }

    [Theory]
    [InlineData("a.JPG", true)] [InlineData("b.png", true)] [InlineData("c.jfif", true)]
    [InlineData("d.txt", false)] [InlineData("e.mp4", false)] [InlineData("noext", false)]
    public void IsImage_knows_the_formats_Windows_uses(string name, bool expected) =>
        Assert.Equal(expected, WallpaperPicker.IsImage(name));

    [Fact]
    public void List_caps_and_skips_subfolders()
    {
        for (var i = 0; i < 70; i++) File.WriteAllText(Path.Combine(_dir, $"p{i:000}.jpg"), "x");
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        File.WriteAllText(Path.Combine(_dir, "sub", "x.jpg"), "x");
        File.WriteAllText(Path.Combine(_dir, "notes.txt"), "x");
        var hidden = Path.Combine(_dir, "a-hidden.jpg");
        File.WriteAllText(hidden, "x");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        var list = WallpaperPicker.List(_dir);
        Assert.Equal(60, list.Count);
        Assert.DoesNotContain(list, p => p.Contains("sub") || p.EndsWith("notes.txt") || p.EndsWith("a-hidden.jpg"));
        Assert.Equal(list.OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToList(), list);
    }

    [Fact] public void List_of_a_missing_folder_is_empty() => Assert.Empty(WallpaperPicker.List(@"Z:\no\such\folder"));

    [Fact]
    public void Step_wraps_and_starts_sensibly()
    {
        var l = new[] { "a", "b", "c" };
        Assert.Equal("b", WallpaperPicker.Step(l, "a", true));
        Assert.Equal("a", WallpaperPicker.Step(l, "c", true));
        Assert.Equal("c", WallpaperPicker.Step(l, "a", false));
        Assert.Equal("a", WallpaperPicker.Step(l, "zzz", true));
        Assert.Equal("c", WallpaperPicker.Step(l, null, false));
        Assert.Null(WallpaperPicker.Step(Array.Empty<string>(), "a", true));
    }

    [Fact]
    public void Shuffle_never_repeats_the_current_picture()
    {
        var l = new[] { "a", "b" };
        for (var i = 0; i < 50; i++) Assert.Equal("b", WallpaperPicker.Shuffle(l, "a", new Random(i)));
        Assert.Equal("a", WallpaperPicker.Shuffle(new[] { "a" }, "a", new Random(1)));
        Assert.Null(WallpaperPicker.Shuffle(Array.Empty<string>(), null, new Random(1)));
    }

    [Fact]
    public void StartFolder_prefers_the_choice_then_the_current_wallpaper()
    {
        var pictures = Path.Combine(_dir, "Pictures");
        var configured = Path.Combine(_dir, "mine");
        var current = Path.Combine(_dir, "cur");
        Directory.CreateDirectory(pictures); Directory.CreateDirectory(configured); Directory.CreateDirectory(current);
        var currentFile = Path.Combine(current, "now.jpg");
        Assert.Equal(configured, WallpaperPicker.StartFolder(configured, currentFile, pictures));
        Assert.Equal(current, WallpaperPicker.StartFolder(Path.Combine(_dir, "gone"), currentFile, pictures));
        Assert.Equal(pictures, WallpaperPicker.StartFolder("", null, pictures));
        var wallpapers = Path.Combine(pictures, "Wallpapers");
        Directory.CreateDirectory(wallpapers);
        Assert.Equal(wallpapers, WallpaperPicker.StartFolder(null, null, pictures));
    }

    [Fact]
    public void Step_mode_follows_the_slideshow()
    {
        Assert.Equal(WallpaperPicker.StepMode.Slideshow, WallpaperPicker.ModeFor(true));
        Assert.Equal(WallpaperPicker.StepMode.Folder, WallpaperPicker.ModeFor(false));
    }

    [Fact]
    public void Undo_target_is_the_wallpaper_before_a_burst()
    {
        var u = new WallpaperPicker.UndoMemory();
        u.Changing("orig"); u.Changing("one"); u.Changing("two");
        Assert.Equal("orig", u.Take());
        Assert.Null(u.Take());
        u.Changing("x"); u.Clear();
        Assert.Null(u.Take());
    }

    [Fact]
    public void Old_settings_without_wallpaper_fields_load_with_defaults()
    {
        var s = JsonSerializer.Deserialize<AppSettings>("{\"Island\":{\"Edge\":\"Top\"}}", Json.Options)!;
        Assert.Equal("", s.Island.WallpaperFolder);
        Assert.Equal("all", s.Island.WallpaperScreen);
    }

    [Fact]
    public void Wallpaper_tab_is_listed_but_off_by_default()
    {
        Assert.Contains(WinOrbit.Island.IslandWindow.TabList, t => t.Id == "wallpaper");
        Assert.DoesNotContain("wallpaper", new IslandSettings().Modules);
    }

    [Fact]
    public void Wallpaper_tiles_are_16_by_9_three_across()
    {
        var h = WinOrbit.Island.IslandWindow.WallpaperTileHeight(414);
        Assert.Equal((414 + 6) / 3.0 - 6, h * 16 / 9, 3);
        Assert.True(WinOrbit.Island.IslandWindow.WallpaperTileHeight(0) >= 36 * 9 / 16.0);
    }

    [Fact]
    public void A_desktop_without_a_picture_is_not_called_different_pictures()
    {
        static string Name(string? current, int screens, params string[] pictures) => WinOrbit.Island.IslandWindow.WallpaperName(current, screens, pictures);
        Assert.Equal("a.jpg", Name("C:/p/a.jpg", 2));
        Assert.Equal("Solid colour", Name(null, 1));
        Assert.Equal("Solid colour", Name(null, 2));
        Assert.Equal("a.jpg", Name(null, 1, "C:/p/a.jpg"));   // an unplugged screen has another one
        Assert.Equal("Different pictures on each screen", Name(null, 2, "C:/p/a.jpg", "C:/p/b.jpg"));
        Assert.Equal("Different pictures on each screen", Name(null, 2, "C:/p/a.jpg"));   // the other has none
    }
}
