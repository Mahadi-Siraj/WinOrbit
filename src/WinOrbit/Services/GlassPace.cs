using WinOrbit.Wallpaper;

namespace WinOrbit.Services;

/// <summary>How often live glass looks at the screen again: quick while something moves behind it, slow while nothing does.</summary>
internal static class GlassPace
{
    /// <summary>Shortest time between two updates of one screen's picture (20 a second; 10 on battery).</summary>
    internal const int MinGapMs = 50, BatteryGapMs = 100;
    /// <summary>The same for nearly clear looks (30 a second; 20 on battery), where movement behind the glass is plain to see.</summary>
    internal const int SharpGapMs = 33, SharpBatteryGapMs = 50;

    /// <summary>Shortest time between two updates for the theme's blur.</summary>
    internal static int GapFor(double themeBlur, bool battery = false) => themeBlur < WallpaperEngine.SharpBelowBlur
        ? battery ? SharpBatteryGapMs : SharpGapMs
        : battery ? BatteryGapMs : MinGapMs;
    /// <summary>
    /// On a strong PC that isn't saving power: a little under a sixtieth of a second, so that no picture of a 60 Hz screen
    /// is let go for having come a moment early.
    /// </summary>
    internal const int SmoothGapMs = 14;
    internal static int Gap => PcFit.Saving ? GapFor(Hub.Wallpaper.Blur, true) : PcFit.Level == Effort.Full ? SmoothGapMs : GapFor(Hub.Wallpaper.Blur);

    /// <summary>Shortest time between looks while the screen behind only changes a little (about 3 a second).</summary>
    internal const int CalmGapMs = 300;
    /// <summary>How long the screen has to stay as good as still before the looks come further apart.</summary>
    internal const int StillAfterMs = 1500;

    /// <summary>
    /// Whether to look less often: only once nothing worth showing has come for a while. One look that differs little says
    /// nothing, since a wallpaper that drifts slowly gives many of those in a row, and the glass would follow it in steps.
    /// </summary>
    internal static bool IsCalm(long lastShown, long now) => now - lastShown >= StillAfterMs;

    /// <summary>
    /// Shortest time between looks while the screen changes, but nowhere near glass that can be seen: a video in a window,
    /// a blinking cursor. Short enough that a window dragged behind the glass is followed as soon as it gets there.
    /// </summary>
    internal const int ElsewhereGapMs = 100;

    /// <summary>How long until the next frame may be taken. A calm screen has a longer wait of its own (0: not calm).</summary>
    internal static long Due(long lastTaken, long now, int calm, int gap = MinGapMs) => Math.Max(0, Math.Max(calm, gap) - (now - lastTaken));

    /// <summary>How long the looks rest: not at all while glass has something to show, or had a moment ago.</summary>
    internal static int Rest(bool changed, long lastShown, long now) => !IsCalm(lastShown, now) ? 0 : changed ? ElsewhereGapMs : CalmGapMs;
}
