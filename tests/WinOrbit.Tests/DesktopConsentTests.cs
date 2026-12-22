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
}
