using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WinOrbit.Core;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Shell;

/// <param name="IsOn">What the settings say, so the launcher can show it without building the page.</param>
/// <param name="Careful">When switching it on would do more than it says. Then there is no switch at all, not even to turn it off: undo would turn it on.</param>
internal sealed record PlainSwitch(string PageId, string Label, Func<AppSettings, bool> IsOn, Func<AppSettings, bool>? Careful = null)
{
    internal bool Offered(AppSettings s) => Careful?.Invoke(s) != true;
}

/// <summary>
/// The settings the launcher may flip right in its list. A setting is only here if on and off change how WinOrbit looks
/// or behaves, nothing else, and switching back puts everything as it was. Never add one that goes online, changes Windows,
/// takes pictures of the screen, records, listens, reads files, asks something, or sets off other settings.
/// Whatever is not listed opens its page.
/// </summary>
internal static class PlainSwitches
{
    internal static readonly PlainSwitch[] All =
    [
        // Switching the glow on plays it, and while Live glass is on its ripple and its charging animation each begin with a picture of the screen.
        new("island", "Screen glow", s => s.Feedback.Glow, s => s.General.LiveGlass),
        new("island", "Charging and battery", s => s.Feedback.Power),
        new("island", "Wi-Fi and Bluetooth", s => s.Feedback.Connections),
        new("island", "Music", s => s.Feedback.Music),
        new("island", "Reminders and timers", s => s.Feedback.Reminders),
        new("island", "Daily checklist", s => s.Feedback.Checklist),
        new("island", "Charging on the island", s => s.Island.BatteryAlerts),
        new("island", "Snap to centre while dragging", s => s.Island.SnapToCentre),
        new("island", "Time", s => s.Island.ShowTime),
        new("island", "Date", s => s.Island.ShowDate),
        new("island", "Now playing", s => s.Island.ShowMedia),
        new("island", "Active timer", s => s.Island.ShowTimer),
        new("island", "CPU and memory", s => s.Island.ShowSystem),
        new("island", "Edge light", s => s.MusicMode.EdgeLight),
        new("island", "Lite mode", s => s.MusicMode.Lite),
        new("island", "Volume and brightness meter", s => s.Island.VolumeHud),
        new("island", "Caps Lock, Num Lock and Scroll Lock", s => s.Island.LockKeyAlerts),
        new("island", "Keyboard language", s => s.Island.LanguageAlerts),
        new("island", "Wi-Fi and Ethernet", s => s.Island.NetworkAlerts),
        new("island", "Full drive or restart due", s => s.Island.UpkeepAlerts),
        new("island", "Bluetooth devices", s => s.Island.BluetoothAlerts),
        new("island", "USB devices", s => s.Island.UsbAlerts),
        new("island", "Display and system modes", s => s.Island.SystemAlerts),
        new("island", "Event reminders", s => s.Island.EventReminders),
        new("island", "Quiet during calls", s => s.Island.QuietInCalls),
        new("island", "One Lap", s => s.Island.OneLap),
        new("island", "Announce track changes", s => s.Island.PeekOnMediaChange),
        new("island", "Album colours", s => s.Island.AlbumTint),
        new("island", "The line remembers the song", s => s.Island.SongRelief),
        new("island", "Bars follow the music", s => s.Island.AudioReactive),
        new("island", "Swipe to skip tracks", s => s.Island.SwipeToSkip),
        new("island", "Two live activities", s => s.Island.TwoActivities),
        new("island", "Side bubble for short alerts", s => s.Island.SplitAlerts),
        new("island", "Use once", s => s.Island.ShelfUseOnce),
        new("island", "Hide during fullscreen apps and games", s => s.Island.HideInFullscreen),
        new("island", "Auto-hide", s => s.Island.AutoHide),
        new("island", "Make way for windows", s => s.Island.MakeWay),
        new("island", "Expand on hover", s => s.Island.ExpandOnHover),
        new("appearance", "Things in their own colour", s => s.Island.ColourfulControls),
        new("appearance", "White Control Centre switches", s => s.Island.WhiteControls),
        new("appearance", "Names on Control Centre switches", s => s.Island.ControlLabels),
        new("appearance", "Reduce motion", s => s.General.ReducedMotion),
        new("master", "Own colours", s => s.Island.ColourfulControls),
        new("master", "Halo", s => s.Island.RimGlow),
        new("widgets", "Match the clock's lettering", s => s.Layout.MatchClockLettering),
        new("widgets", "Lock layout", s => s.Layout.Locked),
        new("widgets", "Snap to grid", s => s.Layout.SnapToGrid),
        new("settings", "Keep running when the window is closed", s => s.General.CloseToTray),
        new("settings", "24-hour clock", s => s.General.Use24Hour),
        new("settings", "Files in the launcher", s => s.General.LauncherFiles),
        new("settings", "Pause during fullscreen apps", s => s.General.PauseInFullscreen),
    ];

    internal static PlainSwitch? Find(string pageId, string label) => All.FirstOrDefault(p => p.PageId == pageId && p.Label == label);

    /// <summary>The row on this page that carries the switch itself, not the section of the same name around it.</summary>
    internal static ToggleButton? On(PageBase page, string label) =>
        SettingsSearch.Walk(page).OfType<Grid>().Where(g => g.Tag is Kit.SearchTag t && t.Label == label)
            .SelectMany(g => g.Children.OfType<ToggleButton>()).FirstOrDefault();

    /// <summary>
    /// Moves the page's own switch, so everything it sets off happens here too. With the page open, that is the one on
    /// screen; otherwise, or when that one missed a change made elsewhere, the page is built for a moment and thrown away.
    /// </summary>
    internal static bool Set(PlainSwitch plain, bool on, PageBase? open)
    {
        // Asked again here: the settings may have changed since the row was listed.
        if (!plain.Offered(Hub.Settings)) return false;
        var own = open is null ? null : On(open, plain.Label);
        if (own is null || own.IsChecked == on)
        {
            var (_, _, create) = MainWindow.SearchablePages().FirstOrDefault(p => p.Id == plain.PageId);
            if (create is null) return false;
            var page = create();
            page.EnsureBuilt();
            own = On(page, plain.Label);
        }
        if (own is not { IsEnabled: true }) return false;
        own.IsChecked = on;
        return plain.IsOn(Hub.Settings) == on;
    }
}
