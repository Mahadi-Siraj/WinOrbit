using WinOrbit.Core;

namespace WinOrbit.Shell.Pages;

// Pure layout and navigation decisions, independent of the WPF window.
internal static class WelcomeLayout
{
    internal const int Steps = 4;
    internal static int Move(int step, bool forward) => Math.Clamp(step + (forward ? 1 : -1), 0, Steps - 1);
    internal static bool Stacked(double width) => width < 640;

    // Preserve the exact settings changed by DesktopSets.Apply when returning to the original look.
    internal sealed class Original(AppSettings s)
    {
        private readonly List<WidgetInstance> _widgets = s.Widgets.Select(w => w.Clone()).ToList();
        private readonly string _theme = s.ActiveThemeId, _glance = s.Island.Glance;
        private readonly string _profile = s.ActiveProfileId, _set = s.ActiveSetId;
        private readonly bool _liquid = s.General.LiquidGlass, _visible = s.Layout.WidgetsVisible,
            _lettering = s.Layout.MatchClockLettering;

        internal void Restore(AppSettings settings)
        {
            settings.Widgets = _widgets.Select(w => w.Clone()).ToList();
            settings.ActiveThemeId = _theme;
            settings.Island.Glance = _glance;
            settings.ActiveSetId = _set;
            settings.ActiveProfileId = _profile;
            settings.General.LiquidGlass = _liquid;
            settings.Layout.WidgetsVisible = _visible;
            settings.Layout.MatchClockLettering = _lettering;
        }
    }
}
