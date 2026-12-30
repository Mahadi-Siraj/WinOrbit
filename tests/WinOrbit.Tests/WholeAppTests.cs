using System.IO;
using System.Text;
using WinOrbit.Core;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>What only shows when parts of WinOrbit meet: found by reading the code across its files (December 2026).</summary>
[Collection(DataFolderTests.Name)]
public sealed class WholeAppTests
{
    private static Profile Of(string id) => ProfileService.BuiltIn.Single(p => p.Id == id);

    private static void Desk(Action<ProfileService, AppSettings> check) => SettingsDesk.Run(() =>
    {
        var profiles = Hub.Profiles;
        profiles.Show = () => { };
        profiles.Dim = _ => { };
        check(profiles, Hub.Settings);
    });

    [Fact]
    public void A_copy_of_a_built_in_profile_is_laid_out_on_the_desktop() => Desk((profiles, s) =>
    {
        profiles.Apply(profiles.Duplicate(Of("productivity"), "Mine"));
        Assert.True(s.Widgets.Count > 1);
        Assert.Equal(s.Widgets.Count, s.Widgets.Select(w => (w.X, w.Y)).Distinct().Count());
        Assert.All(s.Widgets, w => Assert.NotEqual("", w.Monitor));
    });

    [Fact]
    public void A_profile_with_places_of_its_own_keeps_them() => Desk((profiles, s) =>
    {
        var own = new Profile { Id = "own", Name = "Own", Widgets = [new() { Id = "a", Kind = "clock", X = 5, Y = 6, Monitor = @"\\.\DISPLAY9" }, new() { Id = "b", Kind = "text", X = 7, Y = 8 }] };
        profiles.Apply(own);
        Assert.Equal([(5d, 6d), (7d, 8d)], s.Widgets.Select(w => (w.X, w.Y)));
    });

    [Fact]
    public void Trying_profiles_in_a_row_keeps_your_own_desktop() => Desk((profiles, s) =>
    {
        s.Widgets = [new() { Id = "mine", Kind = "note" }];
        profiles.Apply(Of("minimal"));
        profiles.Apply(Of("night"));
        profiles.RestorePrevious();
        Assert.Equal("mine", Assert.Single(s.Widgets).Id);
    });

    [Fact]
    public void A_profile_you_changed_is_the_one_to_go_back_to() => Desk((profiles, s) =>
    {
        s.Widgets = [new() { Id = "mine", Kind = "note" }];
        profiles.Apply(Of("minimal"));
        s.Layout.Margin = 77;
        profiles.Apply(Of("night"));
        profiles.RestorePrevious();
        Assert.Equal(("minimal", 77d), (s.ActiveProfileId, s.Layout.Margin));
    });

    [Fact]
    public void A_time_rule_after_an_untouched_profile_keeps_your_own_desktop() => Desk((profiles, s) =>
    {
        s.Widgets = [new() { Id = "mine", Kind = "note" }];
        profiles.Apply(Of("minimal"));
        s.Automation.Enabled = true;
        s.Automation.TimeRules = [new() { Enabled = true, Time = "22:00", ProfileId = "night" }];
        profiles.EvaluateTimeRules(new DateTime(2026, 12, 30, 22, 0, 1));
        Assert.Equal("night", s.ActiveProfileId);
        Assert.Equal("mine", Assert.Single(s.Previous!.Widgets).Id);
    });

    [Fact]
    public void Go_back_after_a_time_rule_is_the_desktop_of_a_moment_ago() => Desk((profiles, s) =>
    {
        s.Widgets = [new() { Id = "mine", Kind = "note" }];
        DesktopSets.Apply(new DesktopSet { Id = "set", Name = "Set", LiquidGlass = false, Widgets = [new() { Kind = "clock", Width = 200, Height = 100 }] });
        var ofSet = Assert.Single(s.Widgets).Id;
        s.Automation.Enabled = true;
        s.Automation.TimeRules = [new() { Enabled = true, Time = "22:00", ProfileId = "night" }];
        profiles.EvaluateTimeRules(new DateTime(2026, 12, 30, 22, 0, 1));
        Assert.Equal("night", s.ActiveProfileId);
        profiles.GoBack();
        Assert.Equal((ofSet, "set", ""), (Assert.Single(s.Widgets).Id, s.ActiveSetId, s.ActiveProfileId));
        profiles.RestorePrevious();
        Assert.Equal("mine", Assert.Single(s.Widgets).Id);
    });

    [Fact]
    public void A_desktop_set_gives_the_brightness_back() => Desk((profiles, s) =>
    {
        var asked = new List<int?>();
        profiles.Dim = asked.Add;
        profiles.Apply(Of("night"));
        DesktopSets.Apply(new DesktopSet { Id = "set", Name = "Set", Widgets = [new() { Kind = "clock", Width = 200, Height = 100 }] });
        Assert.Equal([35, null], asked);
    });

    [Fact]
    public void The_same_error_again_is_counted_and_not_written()
    {
        var root = Paths.Root;
        var temp = Directory.CreateTempSubdirectory("winorbit-test-").FullName;   // tests elsewhere write to the usual log
        try
        {
            Paths.OverrideRoot(temp);
            for (var i = 0; i < 50; i++) Log.Error("Counted");
            Log.Info("Then something else");
            var lines = File.ReadAllLines(Path.Combine(Paths.Logs, "winorbit.log"));
            Assert.Single(lines, l => l.EndsWith("Counted"));
            Assert.Single(lines, l => l.Contains("came 49 more times"));
        }
        finally { Paths.OverrideRoot(root); Directory.Delete(temp, true); }
    }

    [Fact]
    public async Task Leaving_a_dimmed_profile_waits_until_the_level_to_go_back_to_is_known()
    {
        var store = Hub.Store;
        var root = Paths.Root;
        var temp = Directory.CreateTempSubdirectory("winorbit-test-").FullName;
        try
        {
            Paths.OverrideRoot(temp);
            Hub.Store = new Store();
            var level = 80;
            using var answers = new ManualResetEventSlim();
            int? Slow() { answers.Wait(TimeSpan.FromSeconds(10)); return Volatile.Read(ref level); }
            var night = ProfileService.DimAfter(Task.CompletedTask, 35, Slow, l => Volatile.Write(ref level, l));
            var day = ProfileService.DimAfter(night, null, Slow, l => Volatile.Write(ref level, l));   // back before the monitor answered
            answers.Set();
            await day;
            Assert.Equal(80, level);
            Assert.Null(Hub.Settings.BrightnessBeforeProfile);
        }
        finally { Hub.Store = store; Paths.OverrideRoot(root); Directory.Delete(temp, true); }
    }

    [Fact]
    public void A_reset_keeps_what_is_written_on_the_desktop_you_can_go_back_to()
    {
        static WidgetInstance Note(string id, double x = 0) => new() { Id = id, Kind = "note", X = x };
        var data = new UserData();
        foreach (var id in new[] { "now", "kept", "rule" }) data.Notes[id] = "words";
        var s = new AppSettings
        {
            Widgets = [Note("now", 1), Note("empty")],
            Previous = new Profile { Widgets = [Note("now", 2), Note("kept")] },
            BeforeRule = new Profile { Widgets = [Note("rule")] }
        };
        Assert.Equal([("now", 1d), ("rule", 0d), ("kept", 0d)], SettingsPage.Written(s, data).Select(w => (w.Id, w.X)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_profile_does_not_decide_whether_WinOrbit_listens_to_the_speakers(bool on) =>
        Assert.Equal(on, ProfileService.ForDesktop(new IslandSettings { AudioReactive = !on }, new IslandSettings { AudioReactive = on }).AudioReactive);

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]   // a backup may stop it, never start it
    public void A_backup_can_stop_the_listening_but_not_start_it(bool saved, bool here, bool after)
    {
        var restored = new AppSettings { Island = { AudioReactive = saved } };
        DataBackup.KeepAccess(restored, new AppSettings { Island = { AudioReactive = here } });
        Assert.Equal(after, restored.Island.AudioReactive);
    }

    [Fact]
    public void A_backup_made_in_safe_mode_brings_back_what_there_was_before()
    {
        var backup = new AppSettings();
        backup.Layout.WidgetsVisible = true;
        backup.Feedback.Glow = true;
        SafeStart.Enter(backup);
        Assert.False(backup.Layout.WidgetsVisible);
        DataBackup.KeepAccess(backup, new AppSettings());
        Assert.True(backup.Layout.WidgetsVisible);
        Assert.True(backup.Feedback.Glow);
        Assert.Empty(backup.General.SafeModeOff);
    }

    [Fact]
    public void A_PC_in_safe_mode_stays_there_and_knows_what_to_turn_back_on()
    {
        var here = new AppSettings();
        here.Island.Notifications = true;
        here.Feedback.Glow = false;
        SafeStart.Enter(here);
        var restored = new AppSettings();
        restored.Feedback.Glow = true;
        restored.Layout.WidgetsVisible = true;
        DataBackup.KeepAccess(restored, here);
        Assert.False(restored.Island.Notifications);
        Assert.False(restored.Feedback.Glow);
        Assert.False(restored.Layout.WidgetsVisible);
        SafeStart.Leave(restored);
        Assert.True(restored.Island.Notifications);
        Assert.True(restored.Feedback.Glow);
        Assert.True(restored.Layout.WidgetsVisible);
    }

    [Fact]
    public void What_the_backup_had_off_stays_off_after_safe_mode()
    {
        var here = new AppSettings();
        here.Feedback.Glow = here.Island.AudioReactive = true;
        SafeStart.Enter(here);
        var restored = new AppSettings();
        restored.Feedback.Glow = restored.Island.AudioReactive = false;
        DataBackup.KeepAccess(restored, here);
        SafeStart.Leave(restored);
        Assert.False(restored.Feedback.Glow);
        Assert.False(restored.Island.AudioReactive);
        Assert.NotEmpty(here.General.SafeModeOff);   // the one in use is not touched
    }

    [Fact]
    public void A_line_of_lyrics_no_song_has_is_refused_at_once()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(LyricFile.Parse("[00:01]" + new StringBuilder().Insert(0, "a<0:1>", 170_000)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), clock.Elapsed.ToString());
        Assert.NotNull(LyricFile.Parse("[00:01]" + new string('a', 200)));
    }
}
