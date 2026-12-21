using WinOrbit.Core;
using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

[Collection("Local storage")]
public class ClipboardConsentTests
{
    private sealed class FakeListener : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Switching_and_restoring_desktops_cannot_grant_or_revoke_access(bool enabled)
    {
        var current = new IslandSettings { ClipboardHistory = enabled, AppCards = enabled, CodingAgents = enabled };
        var saved = new IslandSettings { ClipboardHistory = !enabled, AppCards = !enabled, CodingAgents = !enabled, Shape = "Drop" };
        var starts = 0;
        var history = new ClipboardHistory(new Store(), () => current,
            _ => { starts++; return new FakeListener(); }, () => null);
        history.Apply();
        current = ProfileService.ForDesktop(saved, current);
        history.Apply();
        Assert.Equal(enabled, current.ClipboardHistory);
        Assert.Equal(enabled, current.AppCards);
        Assert.Equal(enabled, current.CodingAgents);
        Assert.Equal("Drop", current.Shape);
        Assert.Equal(!enabled, saved.ClipboardHistory);
        Assert.Equal(enabled ? 1 : 0, starts);
        Assert.Equal(enabled, history.Listening);
        Assert.Equal(enabled, Json.Clone(current).ClipboardHistory);
    }

    [Fact]
    public void Old_delivery_after_reenable_never_reads_or_reaches_launcher()
    {
        var settings = new IslandSettings { ClipboardHistory = true };
        var store = new Store();
        store.Data.ClipPins.Add("saved pin");
        var pending = new List<Action>();
        var listeners = new List<FakeListener>();
        var reads = 0;
        var history = new ClipboardHistory(store, () => settings, capture =>
        {
            pending.Add(capture);
            var listener = new FakeListener();
            listeners.Add(listener);
            return listener;
        }, () => new ClipItem { Text = $"marker {++reads}" });

        history.Apply();
        pending[0]();
        Assert.Single(ClipSearch.Find(history.Items, "marker"));
        settings.ClipboardHistory = false;
        history.Apply();
        Assert.True(listeners[0].Disposed);
        settings.ClipboardHistory = true;
        history.Apply();
        pending[0]();
        Assert.Empty(ClipSearch.Find(history.Items, "marker"));
        Assert.Equal(1, reads);
        Assert.True(Assert.Single(history.Items).Pinned);
        pending[1]();
        Assert.Equal("marker 2", Assert.Single(ClipSearch.Find(history.Items, "marker")).Text);
    }

    [Fact]
    public void Consent_changed_during_read_discards_the_result()
    {
        var settings = new IslandSettings { ClipboardHistory = true };
        Action? deliver = null;
        ClipboardHistory? history = null;
        history = new ClipboardHistory(new Store(), () => settings,
            action => { deliver = action; return new FakeListener(); }, () =>
            {
                settings.ClipboardHistory = false;
                history!.Apply();
                settings.ClipboardHistory = true;
                history.Apply();
                return new ClipItem { Text = "late" };
            });
        history.Apply();
        deliver!();
        Assert.Empty(history.Items);
    }

    [Fact]
    public void Reset_invalidates_old_reads_and_reloads_only_current_pins()
    {
        var store = new Store();
        store.Data.ClipPins.Add("old pin");
        var settings = new IslandSettings { ClipboardHistory = true };
        Action? deliver = null;
        var history = new ClipboardHistory(store, () => settings,
            action => { deliver = action; return new FakeListener(); }, () => new ClipItem { Text = "late" });
        history.Apply();
        var old = deliver!;
        store.Data.ClipPins = ["new pin"];
        settings = new IslandSettings();
        history.Reload();
        Assert.False(history.Listening);
        Assert.Empty(history.Items);
        settings.ClipboardHistory = true;
        history.Apply();
        old();
        Assert.Equal("new pin", Assert.Single(history.Items).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Restart_preserves_explicit_consent_and_only_pinned_text(bool enabled)
    {
        using var scratch = new LocalStorage();
        var current = new IslandSettings { ClipboardHistory = enabled };
        var legacy = new IslandSettings { ClipboardHistory = !enabled, Shape = "Square" };
        var settings = new AppSettings { Island = ProfileService.ForDesktop(legacy, current) };
        Assert.True(Json.Write(Paths.Settings, settings));
        Assert.True(Json.Write(Paths.Data, new UserData { ClipPins = ["saved"] }));
        var store = new Store();
        store.Load();
        int starts = 0;
        var history = new ClipboardHistory(store, () => store.Settings.Island,
            _ => { starts++; return new FakeListener(); }, () => null);
        history.Apply();
        Assert.Equal("Square", store.Settings.Island.Shape);
        Assert.Equal(enabled ? 1 : 0, starts);
        Assert.Equal(enabled, history.Listening);
        if (enabled) Assert.Equal("saved", Assert.Single(history.Items).Text);
        else Assert.Empty(ClipSearch.Find(history.Items, "saved"));
    }
}
