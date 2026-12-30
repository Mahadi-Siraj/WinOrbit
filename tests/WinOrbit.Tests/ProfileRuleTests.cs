using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>What the app, fullscreen and time rules do to a desktop, and that it always comes back as it was.</summary>
[Collection(DataFolderTests.Name)]
public sealed class ProfileRuleTests
{
    private static Profile Of(string id) => ProfileService.BuiltIn.Single(p => p.Id == id);

    private static void Desk(Action<ProfileService, AppSettings> check) => SettingsDesk.Run(() =>
    {
        var profiles = Hub.Profiles;
        profiles.Show = () => { };
        profiles.Dim = _ => { };
        var s = Hub.Settings;
        s.Automation.Enabled = true;
        s.ActiveProfileId = "study";
        s.ActiveThemeId = "study";
        s.Layout.Margin = 77;   // an edit that no saved profile has
        check(profiles, s);
    });

    [Fact]
    public void The_edited_desktop_comes_back_when_a_rule_ends() => Desk((profiles, s) =>
    {
        profiles.Follow(Of("gaming"), false, "why");
        Assert.Equal("gaming", s.ActiveProfileId);
        Assert.NotEqual(77, s.Layout.Margin);
        profiles.Follow(null, true, null);   // the game lost the front, but still fills the screen
        Assert.Equal("gaming", s.ActiveProfileId);
        profiles.Follow(null, false, null);
        Assert.Equal(("study", 77d), (s.ActiveProfileId, s.Layout.Margin));
        Assert.Null(s.BeforeRule);
    });

    [Fact]
    public void One_rule_after_another_still_leads_back_to_your_own_desktop() => Desk((profiles, s) =>
    {
        profiles.Follow(Of("gaming"), false, "why");
        profiles.Follow(Of("lofi"), false, "why");
        Assert.Equal("lofi", s.ActiveProfileId);
        profiles.Follow(null, false, null);
        Assert.Equal(("study", 77d), (s.ActiveProfileId, s.Layout.Margin));
    });

    [Fact]
    public void A_rule_for_the_profile_you_have_keeps_your_edits() => Desk((profiles, s) =>
    {
        profiles.Follow(Of("gaming"), false, "why");
        profiles.Follow(Of("study"), false, "why");
        Assert.Equal(("study", 77d), (s.ActiveProfileId, s.Layout.Margin));
    });

    [Fact]
    public void Going_back_refuses_the_rule_and_every_refusal_counts() => Desk((profiles, s) =>
    {
        foreach (var id in new[] { "gaming", "lofi" })
        {
            profiles.Follow(Of(id), false, "why");
            Assert.Equal(id, s.ActiveProfileId);
            profiles.RestorePrevious();
            Assert.Equal(("study", 77d), (s.ActiveProfileId, s.Layout.Margin));
        }
        profiles.Follow(Of("gaming"), false, "why");
        profiles.Follow(Of("lofi"), false, "why");
        Assert.Equal("study", s.ActiveProfileId);
    });

    [Fact]
    public void A_profile_picked_by_hand_stays_when_the_rule_ends() => Desk((profiles, s) =>
    {
        profiles.Follow(Of("gaming"), false, "why");
        profiles.Apply(Of("minimal"));
        profiles.Follow(Of("gaming"), false, "why");
        profiles.Follow(null, false, null);
        Assert.Equal("minimal", s.ActiveProfileId);
        profiles.RestorePrevious();   // and the way back leads past the rule
        Assert.Equal(("study", 77d), (s.ActiveProfileId, s.Layout.Margin));
    });

    [Fact]
    public void A_clock_that_jumps_past_a_rule_runs_it_at_once() => Desk((profiles, s) =>
    {
        s.Automation.TimeRules = [new TimeRule { Enabled = true, Time = DateTime.Now.AddHours(1).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), ProfileId = "night" }];
        profiles.ArmTimeRules();
        profiles.ClockChanged(DateTime.Now);   // changed, but not as far as the rule
        Assert.Equal("study", s.ActiveProfileId);
        profiles.ClockChanged(DateTime.Now.AddHours(2));
        Assert.Equal("night", s.ActiveProfileId);
    });

    [Fact]
    public void A_time_that_comes_during_a_game_waits_for_its_end() => Desk((profiles, s) =>
    {
        s.Automation.TimeRules = [new TimeRule { Enabled = true, Time = "22:00", ProfileId = "night" }];
        profiles.Follow(Of("gaming"), false, "why");
        profiles.EvaluateTimeRules(new DateTime(2026, 3, 10, 22, 0, 1));
        Assert.Equal("gaming", s.ActiveProfileId);
        profiles.Follow(null, false, null);
        Assert.Equal("night", s.ActiveProfileId);
        profiles.RestorePrevious();
        Assert.Equal(("study", 77d), (s.ActiveProfileId, s.Layout.Margin));
    });

    [Fact]
    public void A_desktop_left_by_a_rule_comes_back_after_a_restart() => Desk((profiles, s) =>
    {
        profiles.Follow(Of("gaming"), false, "why");
        var again = new ProfileService { Show = () => { }, Dim = _ => { } };
        again.Load();
        again.Follow(null, false, null);
        Assert.Equal(("study", 77d), (s.ActiveProfileId, s.Layout.Margin));
    });

    [Fact]
    public void Apps_silenced_and_players_hidden_belong_to_you_not_to_a_profile() => Desk((profiles, s) =>
    {
        s.Island.NotificationMuted = ["Chat"];
        s.Island.HiddenPlayers = ["player"];
        profiles.Apply(Of("minimal"));
        Assert.Equal("Chat", Assert.Single(s.Island.NotificationMuted));
        Assert.Equal("player", Assert.Single(s.Island.HiddenPlayers));
    });

    [Fact]
    public void Tasks_written_in_a_built_in_profile_are_there_again_in_the_next_run() => Desk((profiles, s) =>
    {
        // The number must not come from this run's list of profiles: after a restart that list has others.
        Assert.All(ProfileService.BuiltIn, p => Assert.Equal(p.Widgets.Count, p.Widgets.Select(w => w.Kind).Distinct().Count()));
        profiles.Apply(Of("productivity"));
        Assert.Equal("productivity-tasks", s.Widgets.Single(w => w.Kind == "tasks").Id);
        Assert.Equal(s.Widgets.Count, s.Widgets.Select(w => w.Id).Distinct().Count());

        var copy = profiles.Duplicate(Of("productivity"), "Mine");
        Assert.DoesNotContain(copy.Widgets, w => w.Id == "productivity-tasks");
    });

    [Fact]
    public void Tasks_from_before_the_fixed_numbers_come_along_once() => Desk((profiles, s) =>
    {
        var tasks = Hub.Store.Data.Tasks;
        s.ActiveProfileId = "productivity";
        s.Widgets = [new WidgetInstance { Id = "random", Kind = "tasks" }];
        tasks["random"] = [new TaskItem { Text = "Read" }];
        profiles.Apply(Of("productivity"));
        Assert.Equal("Read", Assert.Single(tasks["productivity-tasks"]).Text);
        Assert.Single(tasks["random"]);   // "Restore previous desktop" still has the old widget

        tasks["productivity-tasks"].Clear();
        profiles.Apply(Of("productivity"));
        Assert.Empty(tasks["productivity-tasks"]);
    });

    [Fact]
    public void A_rule_whose_profile_is_gone_shows_no_profile() => Desk((_, s) =>
    {
        s.Automation.FullscreenProfileId = "gone";
        s.Automation.TimeRules = [new TimeRule { Time = "22:00", ProfileId = "gone" }];
        s.Automation.AppRules = [new AppRule { ProcessName = "code", ProfileId = "gone" }, new AppRule { ProcessName = "game", ProfileId = "gaming" }];
        var page = new WinOrbit.Shell.Pages.ProfilesPage();
        page.EnsureBuilt();
        var boxes = WinOrbit.Shell.SettingsSearch.Walk(page).OfType<System.Windows.Controls.ComboBox>().Select(b => b.SelectedIndex);
        Assert.Equal([-1, -1, -1, ProfileService.BuiltIn.FindIndex(p => p.Id == "gaming")], boxes);
    });
}

[Collection(DataFolderTests.Name)]
public sealed class ClipboardRepeatTests
{
    [Fact]
    public void The_same_files_or_picture_again_move_up_instead_of_doubling() => SettingsDesk.Run(() =>
    {
        Hub.Settings.Island.ClipboardHistory = true;
        var clips = Hub.Clipboard;
        clips.Add(new ClipItem { Kind = ClipKind.Files, Files = [@"C:\a.txt", @"C:\b.txt"] });
        clips.Add(new ClipItem { Kind = ClipKind.Image, Png = [1, 2, 3] });
        clips.Add(new ClipItem { Kind = ClipKind.Files, Files = [@"c:\a.txt", @"C:\b.txt"] });
        Assert.Equal([ClipKind.Files, ClipKind.Image], clips.Items.Select(i => i.Kind));
        clips.Add(new ClipItem { Kind = ClipKind.Image, Png = [1, 2, 3] });
        clips.Add(new ClipItem { Kind = ClipKind.Image, Png = [1, 2, 4] });
        Assert.Equal(3, clips.Items.Count);
    });
}
