using WinOrbit.Core;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class DesktopConsentTests
{
    private static IslandSettings Choices(bool value) => new()
    {
        ClipboardHistory = value, AppActivities = value, AppCards = value, CodingAgents = value,
        AiUsage = value, Notifications = value, NotificationText = value,
        WatchDownloads = value, ScreenshotCards = value, ShelfSendTo = value
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Profiles_change_appearance_without_changing_access(bool enabled)
    {
        var saved = Choices(!enabled);
        saved.Edge = "Right";
        var current = Choices(enabled);
        var result = ProfileService.ForDesktop(saved, current);
        Assert.Equal("Right", result.Edge);
        Assert.All(new[] { result.ClipboardHistory, result.AppActivities, result.AppCards, result.CodingAgents,
            result.AiUsage, result.Notifications, result.NotificationText, result.WatchDownloads,
            result.ScreenshotCards, result.ShelfSendTo }, actual => Assert.Equal(enabled, actual));
        Assert.Equal(!enabled, saved.ClipboardHistory);
        Assert.Equal("Top", current.Edge);
    }

    [Fact]
    public void A_profile_never_makes_copies_stay_longer()
    {
        Assert.False(ProfileService.ForDesktop(new IslandSettings(), new IslandSettings { KeepReminders = false }).KeepReminders);   // a rule never clears or starts what waits
        var result = ProfileService.ForDesktop(new IslandSettings(), new IslandSettings { ClipboardHours = 1, ClipboardForgetOnLock = true });
        Assert.Equal((1, true), (result.ClipboardHours, result.ClipboardForgetOnLock));
    }

    [Fact]
    public void Old_copies_are_forgotten_and_pinned_text_is_not()
    {
        var now = new DateTime(2026, 5, 4, 12, 0, 0);
        ClipItem Copy(double hoursAgo, bool pinned = false) => new() { Kind = ClipKind.Text, Text = $"{hoursAgo}", At = now.AddHours(-hoursAgo), Pinned = pinned };
        ClipItem[] items = [Copy(-3), Copy(0), Copy(0.99), Copy(1), Copy(30), Copy(400, pinned: true)];
        Assert.Equal(["1", "30"], ClipboardHistory.TooOld(items, 1, now).Select(i => i.Text));
        Assert.Equal(["30"], ClipboardHistory.TooOld(items, 24, now).Select(i => i.Text));
        Assert.Empty(ClipboardHistory.TooOld(items, 0, now));
        Assert.Empty(ClipboardHistory.TooOld(items, -1, now));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Locking_the_pc_forgets_copies_only_when_asked(bool forget)
    {
        var store = new Store();
        store.Settings.Island.ClipboardHistory = true;
        store.Settings.Island.ClipboardForgetOnLock = forget;
        store.Data.ClipPins.Add("kept");
        var history = new ClipboardHistory(store, () => store.Settings.Island);
        history.Add(new ClipItem { Kind = ClipKind.Text, Text = "secret" });
        history.Locked(false);
        Assert.Equal(2, history.Items.Count);
        history.Locked(true);
        Assert.Equal(forget ? ["kept"] : ["secret", "kept"], history.Items.Select(i => i.Text));
    }

    [Fact]
    public void Coming_back_forgets_what_grew_too_old_meanwhile()
    {
        var store = new Store();
        store.Settings.Island.ClipboardHistory = true;
        store.Settings.Island.ClipboardHours = 8;
        var history = new ClipboardHistory(store, () => store.Settings.Island);
        history.Add(new ClipItem { Kind = ClipKind.Text, Text = "new" });
        var old = new ClipItem { Kind = ClipKind.Text, Text = "old" };
        history.Add(old);
        old.At = DateTime.Now.AddHours(-9);
        history.Locked(false);
        Assert.Equal("new", Assert.Single(history.Items).Text);
    }

    [Fact]
    public void Stale_pin_actions_cannot_modify_the_current_history()
    {
        var store = new Store();
        store.Data.ClipPins.Add("old");
        var history = new ClipboardHistory(store, () => store.Settings.Island);
        Assert.Empty(history.Items);
        store.Settings.Island.ClipboardHistory = true;
        var stale = Assert.Single(history.Items);
        store.Settings.Island.ClipboardHistory = false;
        store.Data.ClipPins = ["new"];
        history.Reload();
        Assert.Empty(history.Items);
        store.Settings.Island.ClipboardHistory = true;
        Assert.False(history.Copy(stale));
        history.TogglePin(stale);
        history.Remove(stale);
        Assert.Equal("new", Assert.Single(history.Items).Text);
        Assert.Equal("new", Assert.Single(store.Data.ClipPins));
    }

    [Fact]
    public void An_unpinned_copy_is_new_again_from_that_moment()
    {
        var store = new Store();
        store.Data.ClipPins.Add("kept");
        store.Settings.Island.ClipboardHistory = true;
        store.Settings.Island.ClipboardHours = 1;
        var history = new ClipboardHistory(store, () => store.Settings.Island);
        var item = Assert.Single(history.Items);
        history.Add(new ClipItem { Kind = ClipKind.Text, Text = "old" });
        foreach (var i in history.Items) i.At = DateTime.Now.AddHours(-5);
        history.TogglePin(item);   // also looks again at what is too old, which starts the wait for this one
        Assert.Same(item, Assert.Single(history.Items));
        Assert.True(DateTime.Now - item.At < TimeSpan.FromMinutes(1));
    }
}
