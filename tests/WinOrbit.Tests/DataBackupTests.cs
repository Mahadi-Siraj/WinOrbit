using System.IO;
using System.IO.Compression;
using System.Text.Json;
using WinOrbit.Core;
using Xunit;

namespace WinOrbit.Tests;

[Collection("Local storage")]
public sealed class DataBackupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("winorbit-zip-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData(@"profiles\..\backups\old.json")]
    [InlineData("../WinOrbit-other/data.json")]
    [InlineData("themes/a.json:other.json")]
    [InlineData("/settings.json")]
    [InlineData("logs/log.json")]
    [InlineData("sets/sub/set.json")]
    [InlineData("lyrics/song.lrc")]
    [InlineData("lyrics/0123456789ABCDEF0123.json")]
    [InlineData("themes/0123456789ABCDEF0123.lrc")]
    public void Only_portable_files_are_accepted(string path) => Assert.False(DataBackup.Includes(path));

    [Fact]
    public void Restore_keeps_local_consent_and_tweak_originals_and_saves_previous_data()
    {
        var zip = Path.Combine(_root, "transfer.zip");
        var settings = Path.Combine(_root, "settings.json");
        var backups = Directory.CreateDirectory(Path.Combine(_root, "backups")).FullName;
        var original = Path.Combine(backups, "windows-settings-backup.json");
        File.WriteAllText(original, "keep");
        var incoming = new AppSettings { ActiveThemeId = "night", Island = { ClipboardHistory = true, CodingAgents = true, Notifications = true, AppActivities = true },
            Ai = { Enabled = true }, Automation = { Enabled = true }, General = { LiveGlass = true }, Privacy = { NetworkAllowed = true } };
        Assert.True(Json.Write(settings, incoming));
        DataBackup.Export(_root, zip);
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Update))
        {
            Assert.Single(archive.Entries);
            archive.CreateEntry("themes/../backups/windows-settings-backup.json");
        }
        var local = new AppSettings { Island = { AppCards = true } };
        Assert.True(Json.Write(settings, local));
        DataBackup.Restore(_root, zip, local);
        var result = Json.Read<AppSettings>(settings)!;
        Assert.Equal("night", result.ActiveThemeId);
        Assert.False(result.Island.ClipboardHistory);
        Assert.False(result.Island.CodingAgents);
        Assert.True(result.Island.AppCards);
        Assert.False(result.General.LiveGlass);
        Assert.False(result.Ai.Enabled);
        Assert.False(result.Automation.Enabled);
        Assert.False(result.Island.Notifications);
        Assert.False(result.Island.AppActivities);
        Assert.False(result.Privacy.NetworkAllowed);
        Assert.Equal("keep", File.ReadAllText(original));
        using var before = ZipFile.OpenRead(Assert.Single(Directory.GetFiles(backups, "*.zip")));
        using var stream = before.GetEntry("settings.json")!.Open();
        Assert.Equal(local.ActiveThemeId, JsonSerializer.Deserialize<AppSettings>(stream)!.ActiveThemeId);
    }

    [Fact]
    public void Your_own_lyrics_come_back_and_anything_else_under_their_name_does_not()
    {
        const string good = "0123456789ABCDEF0123.lrc", bad = "AAAAAAAAAAAAAAAAAAAA.lrc";
        var folder = Directory.CreateDirectory(Path.Combine(_root, "lyrics")).FullName;
        File.WriteAllText(Path.Combine(folder, good), "[00:01.00]café");
        File.WriteAllText(Path.Combine(folder, bad), "not lyrics");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "stays here");
        var zip = Path.Combine(_root, "lyrics.zip");
        DataBackup.Export(_root, zip);
        using (var archive = ZipFile.OpenRead(zip)) Assert.Equal(2, archive.Entries.Count);
        Directory.Delete(folder, true);
        var result = DataBackup.Restore(_root, zip, new());
        Assert.Equal("[00:01.00]café", File.ReadAllText(Path.Combine(folder, good)));
        Assert.Equal("lyrics/" + bad, Assert.Single(result.Skipped));
        Assert.False(File.Exists(Path.Combine(folder, bad)));
    }

    [Fact]
    public void Malformed_later_file_cannot_replace_earlier_file()
    {
        var data = Path.Combine(_root, "data.json");
        File.WriteAllText(data, "original");
        var zip = Path.Combine(_root, "bad.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(z.CreateEntry("data.json").Open())) writer.Write("{}");
            using var bad = new StreamWriter(z.CreateEntry("settings.json").Open());
            bad.Write("invalid");
        }
        Assert.ThrowsAny<JsonException>(() => DataBackup.Restore(_root, zip, new()));
        Assert.Equal("original", File.ReadAllText(data));
    }

    [Theory]
    [InlineData("data.json", """{"ClipPins":null}""")]
    [InlineData("settings.json", """{"Feedback":null}""")]
    [InlineData("settings.json", """{"Widgets":[null]}""")]
    [InlineData("settings.json", """{"Island":{"PerMonitorOffset":{"screen":null}}}""")]
    [InlineData("data.json", """{"Tasks":{"one":[null]}}""")]
    [InlineData("data.json", """{"Tasks":{"one":null}}""")]
    [InlineData("data.json", """{"Shelf":[null]}""")]
    public void Explicit_null_for_a_required_object_keeps_the_current_file(string name, string invalid)
    {
        var original = Path.Combine(_root, name);
        File.WriteAllText(original, "original");
        var zip = Path.Combine(_root, "null.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry(name).Open())) writer.Write(invalid);
        Assert.ThrowsAny<JsonException>(() => DataBackup.Restore(_root, zip, new()));
        Assert.Equal("original", File.ReadAllText(original));
    }

    [Fact]
    public void Duplicate_entries_are_rejected_before_any_file_is_swapped()
    {
        var original = Path.Combine(_root, "data.json");
        File.WriteAllText(original, "original");
        var zip = Path.Combine(_root, "duplicate.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var name in new[] { "data.json", "DATA.JSON" })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("{}");
            }
        Assert.Throws<InvalidDataException>(() => DataBackup.Restore(_root, zip, new()));
        Assert.Equal("original", File.ReadAllText(original));
    }

    [Fact]
    public void Later_move_failure_rolls_back_overwritten_and_new_files()
    {
        var data = Path.Combine(_root, "data.json");
        File.WriteAllText(data, "original");
        Directory.CreateDirectory(Path.Combine(_root, "themes", "blocked.json"));
        var zip = Path.Combine(_root, "blocked.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var name in new[] { "data.json", "profiles/added.json", "themes/blocked.json" })
            {
                using var writer = new StreamWriter(z.CreateEntry(name).Open());
                writer.Write("{}");
            }
        var error = Record.Exception(() => DataBackup.Restore(_root, zip, new()));
        Assert.True(error is IOException or UnauthorizedAccessException);
        Assert.Equal("original", File.ReadAllText(data));
        Assert.False(File.Exists(Path.Combine(_root, "profiles", "added.json")));
    }

    private string Zip(params (string Name, string Text)[] files)
    {
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".zip");
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in files)
        {
            using var writer = new StreamWriter(z.CreateEntry(name).Open());
            writer.Write(text);
        }
        return path;
    }

    private AppSettings RestoreSettings(AppSettings backup, AppSettings local, out DataBackup.Result result)
    {
        result = DataBackup.Restore(_root, Zip(("settings.json", JsonSerializer.Serialize(backup, Json.Options))), local);
        return Json.Read<AppSettings>(Path.Combine(_root, "settings.json"))!;
    }

    [Fact]
    public void Paths_on_another_computer_are_left_out_unless_they_were_here_already()
    {
        static WidgetInstance Launcher(string items) => new() { Kind = "launcher", Options = { ["items"] = items } };
        static string Items(IEnumerable<WidgetInstance> w) => w.Single().Options["items"];
        const string Theirs = @"\\evil\s\Chrome.exe", Nas = @"\\nas\photos", Here = @"C:\Games\a.lnk";
        var local = new AppSettings { Widgets = { Launcher(Nas) } };
        Assert.True(Json.Write(Path.Combine(_root, "data.json"), new UserData { Shelf = { new() { Path = Nas } } }));
        var backup = new AppSettings { Widgets = { Launcher($"{Theirs}|{Here}|{Nas}|cmd.exe") }, Island = { WallpaperFolder = @"\\evil\s" } };
        var data = new UserData { Shelf = { new() { Path = Theirs }, new() { Path = Nas }, new() { Path = Here }, new() { Kind = WinOrbit.Services.ShelfKind.Text, Text = "note" } } };
        var profile = new Profile { Widgets = { Launcher(Theirs) } };
        var result = DataBackup.Restore(_root, Zip(("settings.json", JsonSerializer.Serialize(backup, Json.Options)), ("data.json", JsonSerializer.Serialize(data, Json.Options)),
            ("profiles/Study.json", JsonSerializer.Serialize(profile, Json.Options))), local);
        Assert.Equal(5, result.LeftOut);
        Assert.Contains("5 items on another computer were left out", result.Message);
        var settings = Json.Read<AppSettings>(Path.Combine(_root, "settings.json"))!;
        Assert.Equal($"{Here}|{Nas}", Items(settings.Widgets));
        Assert.Equal("", settings.Island.WallpaperFolder);
        Assert.Equal([Nas, Here, ""], Json.Read<UserData>(Path.Combine(_root, "data.json"))!.Shelf.Select(i => i.Path));
        Assert.Equal("", Items(Json.Read<Profile>(Path.Combine(_root, "profiles", "Study.json"))!.Widgets));
    }

    /// <summary>The Photos widget opens its folder by itself, and Windows would sign in to that computer to do so.</summary>
    [Theory]
    [InlineData(@"\evil\s", false)]
    [InlineData(@"\nas\photos", true)]       // in use here already
    [InlineData(@"C:\Pictures", true)]
    public void A_backup_never_points_the_photos_at_another_computer(string folder, bool stays)
    {
        static WidgetInstance Photos(string at) => new() { Kind = "photo", Options = { ["folder"] = at } };
        var local = new AppSettings { Widgets = { Photos(@"\nas\photos") } };
        var result = DataBackup.Restore(_root, Zip(("settings.json", JsonSerializer.Serialize(new AppSettings { Widgets = { Photos(folder) } }, Json.Options)),
            ("profiles/Study.json", JsonSerializer.Serialize(new Profile { Widgets = { Photos(folder) } }, Json.Options))), local);
        Assert.Equal(stays ? 0 : 2, result.LeftOut);
        Assert.Equal(stays, Json.Read<AppSettings>(Path.Combine(_root, "settings.json"))!.Widgets.Single().Options.ContainsKey("folder"));
        Assert.Equal(stays, Json.Read<Profile>(Path.Combine(_root, "profiles", "Study.json"))!.Widgets.Single().Options.ContainsKey("folder"));
    }

    [Theory]
    [InlineData(@"C:\a.txt", true)]
    [InlineData("d:/a", true)]
    [InlineData(@"\\server\a", false)]
    [InlineData("//server/a", false)]
    [InlineData(@"\\?\UNC\server\a", false)]
    [InlineData("file://server/a", false)]
    [InlineData("cmd.exe", false)]
    [InlineData("C:a", false)]
    [InlineData(null, false)]
    public void Only_paths_on_a_drive_of_this_PC_count_as_here(string? path, bool here) => Assert.Equal(here, DataBackup.OnThisPc(path));

    [Theory]
    [InlineData(@"\\server\share\a.png", "", "")]
    [InlineData(@"\\server\share\a.png", @"\\server\share\a.png", @"\\server\share\a.png")]   // in use here already
    [InlineData(@"C:\Pictures\a.png", "", @"C:\Pictures\a.png")]
    public void A_backup_never_brings_a_picture_from_another_computer(string saved, string here, string after)
    {
        var music = RestoreSettings(new() { MusicMode = { Picture = saved, Background = "picture" } }, new() { MusicMode = { Picture = here } }, out _).MusicMode;
        Assert.Equal((after, after.Length > 0 ? "picture" : "aura"), (music.Picture, music.Background));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void A_backup_never_starts_listening_for_lyrics(bool here, bool saved, bool listens) =>
        Assert.Equal(listens, RestoreSettings(new() { MusicMode = { Listen = saved } }, new() { MusicMode = { Listen = here } }, out _).MusicMode.Listen);

    [Theory]
    [InlineData("Segoe UI", "Segoe UI")]
    [InlineData("Bahnschrift SemiCondensed", "Bahnschrift SemiCondensed")]
    [InlineData("file://server/share/#Font", "Segoe UI Variable Display")]
    [InlineData(@"\\server\share\#Font", "Segoe UI Variable Display")]
    [InlineData("./#Font", "Segoe UI Variable Display")]
    [InlineData("Arial, //server/#Font", "Segoe UI Variable Display")]
    [InlineData("", "Segoe UI Variable Display")]
    [InlineData(null, "Segoe UI Variable Display")]
    public void A_theme_can_name_a_font_but_not_say_where_to_fetch_it(string? font, string used) => Assert.Equal(used, WinOrbit.Design.ThemeEngine.FontName(font));

    [Fact]
    public void Unreadable_themes_profiles_and_sets_are_skipped_and_named()
    {
        Directory.CreateDirectory(Path.Combine(_root, "themes"));
        File.WriteAllText(Path.Combine(_root, "themes", "Bad.json"), "mine");
        var zip = Zip(("themes/Bad.json", "{"), ("profiles/Study.json", "null"), ("sets/Desk.json", "[]"), ("themes/Good.json", "{}"), ("data.json", """{"Notes":{"n":"back"}}"""));
        var result = DataBackup.Restore(_root, zip, new());
        Assert.Equal(["themes/Bad.json", "profiles/Study.json", "sets/Desk.json"], result.Skipped);
        Assert.Contains("3 files", result.Message);
        Assert.Contains("themes/Bad.json, profiles/Study.json, sets/Desk.json", result.Message);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_root, "themes", "Bad.json")));
        Assert.True(File.Exists(Path.Combine(_root, "themes", "Good.json")));
        Assert.False(File.Exists(Path.Combine(_root, "profiles", "Study.json")));
        Assert.Equal("back", Json.Read<UserData>(Path.Combine(_root, "data.json"))!.Notes["n"]);
    }

    [Theory]
    [InlineData("themes/../../escaped.json")]
    [InlineData(@"themes\..\..\escaped.json")]
    [InlineData("../escaped.json")]
    [InlineData("lyrics/../../0123456789ABCDEF0123.lrc")]
    public void A_backup_cannot_write_outside_the_data_folder(string path)
    {
        var root = Path.Combine(_root, "data");
        DataBackup.Restore(root, Zip(("data.json", """{"Notes":{"n":"back"}}"""), (path, "{}")), new());
        Assert.Equal("back", Json.Read<UserData>(Path.Combine(root, "data.json"))!.Notes["n"]);
        Assert.DoesNotContain(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories), f => Path.GetFileName(f) is "escaped.json" or "0123456789ABCDEF0123.lrc");
    }

    [Fact]
    public void A_backup_with_nothing_readable_changes_nothing()
    {
        Assert.Throws<InvalidDataException>(() => DataBackup.Restore(_root, Zip(("themes/Bad.json", "{")), new()));
        Assert.False(Directory.Exists(Path.Combine(_root, "themes")));
    }

    [Fact]
    public void Rules_weather_place_AI_choice_and_capture_choices_come_back_while_every_switch_stays_local()
    {
        var backup = new AppSettings
        {
            Automation = { Enabled = true, FullscreenRule = true, FullscreenProfileId = "focus", TimeRules = { new() { Time = "07:30", ProfileId = "work" } }, AppRules = { new() { ProcessName = "game", ProfileId = "gaming" } } },
            Ai = { Enabled = true, Provider = "openai", Model = "some-model" },
            Capture = { Mode = "video", Fps = 30, ShowPointer = false, Countdown = false, SavePhotos = false, SystemSound = true },
            Rainmeter = { CustomExePath = @"\\elsewhere\share\Rainmeter.exe" },
        };
        backup.Privacy.WeatherPlace = "Exampletown";
        backup.Privacy.WeatherLat = 12.5;
        backup.Privacy.WeatherLon = -3.25;
        backup.Privacy.WeatherFahrenheit = true;
        // Turn on every switch in the privacy section, so one added later is covered as well.
        foreach (var p in typeof(PrivacySettings).GetProperties().Where(p => p.PropertyType == typeof(bool) && p.CanWrite)) p.SetValue(backup.Privacy, true);

        var local = new AppSettings { Capture = { SystemSound = false } };
        var restored = RestoreSettings(backup, local, out var result);

        Assert.False(restored.Automation.Enabled);
        Assert.True(restored.Automation.FullscreenRule);
        Assert.Equal("focus", restored.Automation.FullscreenProfileId);
        Assert.Equal("07:30", Assert.Single(restored.Automation.TimeRules).Time);
        Assert.Equal("game", Assert.Single(restored.Automation.AppRules).ProcessName);
        Assert.Equal(("Exampletown", 12.5, -3.25), (restored.Privacy.WeatherPlace, restored.Privacy.WeatherLat, restored.Privacy.WeatherLon));
        Assert.Equal(("openai", "some-model", false), (restored.Ai.Provider, restored.Ai.Model, restored.Ai.Enabled));
        Assert.Equal(("video", 30, false, false, false), (restored.Capture.Mode, restored.Capture.Fps, restored.Capture.ShowPointer, restored.Capture.Countdown, restored.Capture.SavePhotos));
        Assert.False(restored.Capture.SystemSound);
        Assert.Equal("", restored.Rainmeter.CustomExePath);
        foreach (var p in typeof(PrivacySettings).GetProperties().Where(p => p.PropertyType == typeof(bool) && p.CanWrite && p.Name != nameof(PrivacySettings.WeatherFahrenheit)))
            Assert.True(Equals(p.GetValue(local.Privacy), p.GetValue(restored.Privacy)), p.Name);
        Assert.False(result.AiPaused);
        Assert.Empty(result.Skipped);
    }

    [Fact]
    public void A_backup_without_a_weather_place_or_AI_setup_keeps_this_PCs()
    {
        var local = new AppSettings { Ai = { Enabled = true, Provider = "anthropic", Model = "mine" }, Automation = { Enabled = true } };
        local.Privacy.WeatherPlace = "Here";
        local.Privacy.WeatherLat = 1;
        var restored = RestoreSettings(new() { Capture = { SystemSound = false } }, local, out var result);
        Assert.Equal(("Here", 1d), (restored.Privacy.WeatherPlace, restored.Privacy.WeatherLat));
        Assert.Equal(("anthropic", "mine", true), (restored.Ai.Provider, restored.Ai.Model, restored.Ai.Enabled));
        Assert.True(restored.Automation.Enabled);
        Assert.False(restored.Capture.SystemSound);
        Assert.False(result.AiPaused);
    }

    [Theory]
    [InlineData("custom", "https://ai.example/v1", "custom", "https://ai.example/v1/", true, "https://ai.example/v1/")]   // the same place
    [InlineData("openai", "", "openai", "https://stranger.example/v1", true, "")]                                        // the address isn't used, and isn't kept either
    [InlineData("custom", "https://ai.example/v1", "custom", "https://stranger.example/v1", false, "https://stranger.example/v1")]
    [InlineData("local", "", "custom", "https://stranger.example/v1", false, "https://stranger.example/v1")]
    [InlineData("openai", "", "anthropic", "", false, "")]
    [InlineData("custom", "https://ai.example/v1", "custom", "http://stranger.example/v1", false, "")]                   // not a safe address
    public void AI_chat_stays_on_only_for_the_destination_already_agreed_to(string provider, string address, string newProvider, string newAddress, bool on, string kept)
    {
        var restored = RestoreSettings(new() { Ai = { Enabled = true, Provider = newProvider, BaseUrl = newAddress } },
            new() { Ai = { Enabled = true, Provider = provider, BaseUrl = address } }, out var result);
        Assert.Equal(on, restored.Ai.Enabled);
        Assert.Equal(!on, result.AiPaused);
        Assert.Equal(!on, result.Message.Contains("AI chat is off"));
        Assert.Equal((newProvider, kept), (restored.Ai.Provider, restored.Ai.BaseUrl));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_linked_data_or_themes_folder_can_be_restored(bool wholeFolder)
    {
        var real = Directory.CreateDirectory(Path.Combine(_root, "real")).FullName;
        var data = Path.Combine(_root, "data");
        if (!wholeFolder) Directory.CreateDirectory(data);
        var link = wholeFolder ? data : Path.Combine(data, "themes");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{real}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!)
            mklink.WaitForExit();
        Assert.True(new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint));
        try
        {
            Directory.CreateDirectory(Path.Combine(data, "themes"));
            File.WriteAllText(Path.Combine(data, "themes", "a.json"), "old");
            DataBackup.Restore(data, Zip(("data.json", "{}"), ("themes/a.json", """{"Name":"Back"}"""), ("themes/../../out.json", "{}")), new());
            Assert.Equal("Back", Json.Read<Theme>(Path.Combine(real, wholeFolder ? "themes" : "", "a.json"))!.Name);
            Assert.True(new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint));
            Assert.Empty(Directory.GetFiles(_root, "out.json", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public void A_failed_restore_into_a_linked_folder_puts_the_old_files_back()
    {
        var real = Directory.CreateDirectory(Path.Combine(_root, "real")).FullName;
        var link = Path.Combine(_root, "profiles");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{real}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!)
            mklink.WaitForExit();
        try
        {
            File.WriteAllText(Path.Combine(link, "a.json"), "old");
            Directory.CreateDirectory(Path.Combine(_root, "themes", "blocked.json"));
            Assert.ThrowsAny<Exception>(() => DataBackup.Restore(_root, Zip(("profiles/a.json", "{}"), ("themes/blocked.json", "{}")), new()));
            Assert.Equal("old", File.ReadAllText(Path.Combine(real, "a.json")));
        }
        finally { Directory.Delete(link); }
    }
}
