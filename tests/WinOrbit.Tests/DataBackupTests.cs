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
    public void Malformed_later_file_cannot_replace_earlier_file()
    {
        var data = Path.Combine(_root, "data.json");
        File.WriteAllText(data, "original");
        var zip = Path.Combine(_root, "bad.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(z.CreateEntry("data.json").Open())) writer.Write("{}");
            using var bad = new StreamWriter(z.CreateEntry("profiles/Study.json").Open());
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
}
