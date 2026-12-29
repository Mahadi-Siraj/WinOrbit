namespace WinOrbit.Core;

/// <summary>
/// The one time WinOrbit asks for a star on GitHub: a card on Home once it has been here a few days. It counts as asked
/// once it has been on screen for a moment, whatever is pressed. Nothing here goes online; the button opens the page in the browser.
/// </summary>
internal static class StarAsk
{
    /// <summary>Long enough to know whether you like it.</summary>
    internal const int Days = 4;
    /// <summary>Seconds on screen that count as seen.</summary>
    internal const double SeenAfter = 2.5;

    /// <summary>Starts counting. True when there is something to save.</summary>
    internal static bool Begin(GeneralSettings g, DateTime now)
    {
        if (g.StarAsked || g.StarSince is { } since && since <= now) return false;
        g.StarSince = now.Date;   // the first start, or the clock was ahead back then
        return true;
    }

    internal static bool Due(GeneralSettings g, DateTime now) =>
        !g.StarAsked && g.WelcomeDone && g.StarSince is { } since && now.Date >= since.Date.AddDays(Days);

    /// <summary>Settings that replace these (a reset, a restored backup) don't ask again.</summary>
    internal static void Keep(GeneralSettings from, GeneralSettings to)
    {
        to.StarAsked |= from.StarAsked;
        to.StarSince = from.StarSince ?? to.StarSince;
    }
}
