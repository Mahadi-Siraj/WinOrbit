using System.IO;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Wallpaper;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public sealed class SaveReliabilityTests : IDisposable
{
    private readonly string _original = Paths.Root;
    private readonly string _root = Directory.CreateTempSubdirectory("winorbit-save-").FullName;
    private readonly Store _store = new();

    public SaveReliabilityTests()
    {
        Paths.OverrideRoot(_root);
        _store.Load();
    }

    public void Dispose()
    {
        Paths.OverrideRoot(_original);
        Directory.Delete(_root, true);
    }

    [Fact]
    public void Rapid_edit_switch_undo_and_flush_preserve_both_themes() => WpfTest.Run(() =>
    {
        var intensity = Motion.Intensity;
        try
        {
            var engine = new ThemeEngine(_store, new WallpaperEngine(Dispatcher.CurrentDispatcher), new());
            engine.Load();
            var second = engine.SaveAsNew(engine.Current, "Second");
            engine.Edit(t => t.CornerRadius = 11);
            var first = engine.Current.Id;
            engine.Edit(t => t.CornerRadius = 12);
            Assert.Equal(12, engine.Find(first)!.CornerRadius);
            engine.Use(second.Id);
            engine.Edit(t => t.CornerRadius = 20);
            engine.Undo();
            Assert.Equal(second.Id, engine.Current.Id);
            engine.Redo();
            engine.Use(first);
            Assert.Equal(12, engine.Current.CornerRadius);
            Assert.True(_store.TryFlush());
            engine.Load();
            Assert.Equal(12, engine.Current.CornerRadius);
            Assert.Equal(20, engine.Find(second.Id)!.CornerRadius);
            Assert.False(engine.CanUndo);
        }
        finally { Motion.Intensity = intensity; }
    });

    [Fact]
    public void A_copy_of_a_built_in_look_resets_to_that_look() => WpfTest.Run(() =>
    {
        var intensity = Motion.Intensity;
        try
        {
            var engine = new ThemeEngine(_store, new WallpaperEngine(Dispatcher.CurrentDispatcher), new());
            engine.Load();
            var look = Presets.All.Last(p => p.AccentDark != Presets.All[0].AccentDark);
            var copy = engine.SaveAsNew(look, "Copy");
            Assert.Equal(look.Id, copy.BasedOn);
            engine.Use(copy.Id);
            engine.Edit(t => t.AccentDark = "#FF123456");
            engine.ResetToBase();
            Assert.Equal((copy.Id, "Copy", look.Id, look.AccentDark), (engine.Current.Id, engine.Current.Name, engine.Current.BasedOn, engine.Current.AccentDark));

            Assert.Equal(look.Id, engine.SaveAsNew(engine.Current, "Copy of the copy").BasedOn);
            var file = look.Clone();
            file.BuiltIn = false;   // as an exported one says
            Assert.Equal(look.Id, engine.SaveAsNew(file, "Imported").BasedOn);
            Assert.Equal("", engine.SaveAsNew(new Theme { Id = "from-scratch" }, "Own").BasedOn);
        }
        finally { Motion.Intensity = intensity; }
    });

    [Fact]
    public void Pending_snapshots_coalesce_and_deleting_one_cancels_its_write() => WpfTest.Run(() =>
    {
        _ = Dispatcher.CurrentDispatcher;
        var theme = new Theme { Id = "one", Name = "A" };
        _store.QueueTheme(theme);
        theme.Name = "B";
        _store.QueueTheme(theme);
        theme.Name = "C";
        var other = new Theme { Id = "two" };
        _store.QueueTheme(other);
        Assert.Empty(_store.LoadUserThemes());
        _store.DeleteTheme(other);
        Assert.True(_store.TryFlush());
        Assert.Equal("B", Assert.Single(_store.LoadUserThemes()).Name);
    });

    [Fact]
    public void A_blocked_theme_keeps_its_pointer_pending_while_notes_save_and_retry_works() => WpfTest.Run(() =>
    {
        _ = Dispatcher.CurrentDispatcher;
        var blocked = Directory.CreateDirectory(Path.Combine(Paths.Themes, "locked.json"));
        _store.Settings.ActiveThemeId = "locked";
        _store.QueueTheme(new Theme { Id = "locked" });
        _store.Save();
        _store.Data.Notes["note"] = "keep";
        _store.SaveData();
        Assert.False(_store.TryFlush());
        Assert.False(File.Exists(Paths.Settings));
        Assert.Equal("keep", Json.Read<UserData>(Paths.Data)!.Notes["note"]);
        blocked.Delete();
        Assert.True(_store.TryFlush());
        Assert.Equal("locked", Assert.Single(_store.LoadUserThemes()).Id);
        Assert.Equal("locked", Json.Read<AppSettings>(Paths.Settings)!.ActiveThemeId);
    });

    [Fact]
    public void Failed_explicit_profile_changes_leave_the_collection_intact() => WpfTest.Run(() =>
    {
        var old = Hub.Store;
        Hub.Store = _store;
        try
        {
            var profiles = new ProfileService();
            var p = new Profile { Id = "profile", Name = "Original" };
            profiles.UserProfiles.Add(p);
            Directory.CreateDirectory(Path.Combine(Paths.Profiles, "profile.json"));
            Assert.Throws<StorageException>(() => profiles.Rename(p, "New name"));
            Assert.Equal("Original", p.Name);
            Assert.Throws<StorageException>(() => profiles.Delete(p));
            Assert.Same(p, Assert.Single(profiles.UserProfiles));
        }
        finally { Hub.Store = old; }
    });

    [Fact]
    public void Failed_serialisation_leaves_the_last_save_and_unrelated_temp_files_alone()
    {
        File.WriteAllText(Paths.Data, "original");
        File.WriteAllText(Paths.Data + ".tmp", "unrelated");
        Assert.False(Json.Write(Paths.Data, new { Number = double.NaN }));
        Assert.Equal("original", File.ReadAllText(Paths.Data));
        Assert.Equal("unrelated", File.ReadAllText(Paths.Data + ".tmp"));
        Assert.Single(Directory.GetFiles(_root, "*.tmp"));
    }

    [Fact]
    public void Selecting_a_broken_import_cannot_silently_load_a_neighbour_or_create_files()
    {
        var path = Path.Combine(_root, "choice.glasstheme");
        File.WriteAllText(path, "{");
        Assert.True(Json.Write(path + Json.BackupSuffix, new Theme()));
        Assert.Null(Json.Import<Theme>(path));
        Assert.False(File.Exists(path + ".corrupt"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"Widgets":[null]}""")]
    [InlineData("{")]
    [InlineData("""{"General":null}""")]
    public void Recovery_repairs_the_primary_and_keeps_the_valid_previous_copy(string damaged)
    {
        Assert.True(Json.Write(Paths.Settings + Json.BackupSuffix, new AppSettings { ActiveThemeId = "previous" }));
        File.WriteAllText(Paths.Settings, damaged);
        _store.Load();
        Assert.Equal("previous", _store.Settings.ActiveThemeId);
        Assert.False(_store.IsFirstRun);
        Assert.True(_store.TryFlush());
        Assert.Equal(damaged, File.ReadAllText(Paths.Settings + ".corrupt"));
        Assert.Equal("previous", Json.Read<AppSettings>(Paths.Settings)!.ActiveThemeId);
        Assert.Equal("previous", Json.Read<AppSettings>(Paths.Settings + Json.BackupSuffix)!.ActiveThemeId);
    }

    [Fact]
    public void A_missing_file_is_read_from_its_previous_save_not_taken_for_a_new_install()
    {
        Assert.True(Json.Write(Paths.Settings + Json.BackupSuffix, new AppSettings { ActiveThemeId = "previous" }));
        _store.Load();
        Assert.Equal("previous", _store.Settings.ActiveThemeId);
        Assert.False(_store.IsFirstRun);
        Assert.True(_store.TryFlush());
        Assert.True(File.Exists(Paths.Settings));
    }

    [Fact]
    public void A_save_that_failed_is_tried_again_by_itself() => WpfTest.Run(() =>
    {
        _ = Dispatcher.CurrentDispatcher;
        var blocked = Directory.CreateDirectory(Paths.Data);   // a folder in its place: every write fails
        _store.Data.Notes["a"] = "keep me";
        _store.SaveData();
        Wait(1000);
        Directory.Delete(blocked.FullName);
        Wait(5600);
        Assert.Equal("keep me", Json.Read<UserData>(Paths.Data)?.Notes["a"]);

        var (wait, waits) = (TimeSpan.FromMilliseconds(600), new List<double>());
        for (var i = 0; i < 7; i++) waits.Add((wait = Store.Later(wait)).TotalSeconds);
        Assert.Equal([5, 10, 20, 40, 80, 120, 120], waits);

        static void Wait(int ms) => App.WaitOnScreen(new TaskCompletionSource().Task, TimeSpan.FromMilliseconds(ms));
    });

    [Fact]
    public void A_file_held_for_a_moment_is_read_again_instead_of_replaced_by_its_older_copy()
    {
        Assert.True(Json.Write(Paths.Settings + Json.BackupSuffix, new AppSettings { ActiveThemeId = "older" }));
        Assert.True(Json.Write(Paths.Settings, new AppSettings { ActiveThemeId = "newest" }));
        var held = new FileStream(Paths.Settings, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = new Thread(() => { Thread.Sleep(400); held.Dispose(); });
        release.Start();
        _store.Load();
        release.Join();
        Assert.False(_store.OpenedOlderCopy);
        Assert.Equal("newest", _store.Settings.ActiveThemeId);
        Assert.False(File.Exists(Paths.Settings + ".corrupt"));
    }

    [Fact]
    public void A_file_that_stays_locked_is_never_replaced_without_keeping_it() => WpfTest.Run(() =>
    {
        _ = Dispatcher.CurrentDispatcher;
        foreach (var (path, older, newer) in new (string, object, object)[]
        {
            (Paths.Settings, new AppSettings { ActiveThemeId = "older" }, new AppSettings { ActiveThemeId = "newest" }),
            (Paths.Data, new UserData { Notes = { ["n"] = "older" } }, new UserData { Notes = { ["n"] = "newest" } }),
        })
        {
            Assert.True(Json.Write(path + Json.BackupSuffix, older));
            Assert.True(Json.Write(path, newer));
        }
        using (new FileStream(Paths.Settings, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(Paths.Data, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _store.Load();
            Assert.False(_store.IsFirstRun);
            Assert.Equal("older", _store.Settings.ActiveThemeId);
            Assert.Equal("older", _store.Data.Notes["n"]);
            Assert.True(_store.OpenedOlderCopy);                  // so the island can say so
            Assert.True(_store.TryFlush());                       // nothing to repair, so nothing is written
            _store.Save();
            _store.SaveData();
            Assert.False(_store.TryFlush());                      // can't be kept yet, so it isn't replaced
        }
        Assert.Equal("newest", Json.Read<AppSettings>(Paths.Settings)!.ActiveThemeId);
        Assert.Equal("newest", Json.Read<UserData>(Paths.Data)!.Notes["n"]);
        Assert.Empty(Directory.GetFiles(_root, "*.corrupt"));

        Assert.True(_store.TryFlush());
        Assert.Equal("newest", Json.Read<AppSettings>(Assert.Single(Directory.GetFiles(_root, "settings.json.newer-*")))!.ActiveThemeId);
        Assert.Equal("newest", Json.Read<UserData>(Assert.Single(Directory.GetFiles(_root, "data.json.newer-*")))!.Notes["n"]);
        Assert.Equal("older", Json.Read<AppSettings>(Paths.Settings)!.ActiveThemeId);
    });

    [Fact]
    public void Locked_themes_do_not_hold_up_the_start_for_a_second_each()
    {
        var held = Enumerable.Range(0, 4).Select(i =>
        {
            var path = Path.Combine(Directory.CreateDirectory(Paths.Themes).FullName, $"t{i}.json");
            Assert.True(Json.Write(path, new Theme { Id = "t" + i }));
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        }).ToList();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Empty(_store.LoadUserThemes());
        Assert.InRange(clock.ElapsedMilliseconds, 0, 2500);
        held.ForEach(h => h.Dispose());
    }

    [Fact]
    public void A_locked_file_without_an_older_copy_is_not_a_first_run()
    {
        Assert.True(Json.Write(Paths.Settings, new AppSettings()));
        using var held = new FileStream(Paths.Settings, FileMode.Open, FileAccess.Read, FileShare.None);
        _store.Load();
        Assert.False(_store.IsFirstRun);
    }
}
