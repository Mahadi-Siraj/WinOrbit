using System.Runtime.InteropServices;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>How much WinOrbit may ask of a PC.</summary>
internal enum Effort { Light, Balanced, Full }

/// <summary>What decides it. <paramref name="Graphics"/> is WPF's own measure: 2 when the graphics card draws everything.</summary>
internal sealed record PcFacts(double MemoryGb, int Threads, int Graphics, bool Battery)
{
    /// <summary>In plain words, for the setup and Settings: "16 GB of memory, 12 threads, no battery".</summary>
    internal string Words => (Battery ? Lang.F($"{Math.Round(MemoryGb):0} GB of memory, {Threads} threads, a battery{(Graphics < 2 ? Lang.T(", little help from a graphics card") : "")}") : Lang.F($"{Math.Round(MemoryGb):0} GB of memory, {Threads} threads, no battery{(Graphics < 2 ? Lang.T(", little help from a graphics card") : "")}"));
}

/// <summary>
/// Fits WinOrbit to the PC it runs on, so that a small laptop isn't asked for what a gaming PC does without noticing.
/// Light draws small things at half the rate and leaves out the blur passes, Balanced is smooth when plugged in, and Full
/// also lets live glass follow the screen at up to 60 pictures a second. On battery or with Energy saver every level saves.
/// </summary>
internal static class PcFit
{
    internal static readonly string[] Names = ["Auto", "Light", "Balanced", "Full"];
    /// <summary>The same as they are shown.</summary>
    internal static readonly string[] Labels = [Lang.Key("Auto"), Lang.Key("Light|easy on the PC"), Lang.Key("Balanced"), Lang.Key("Full|the most effects")];
    private static PcFacts? _facts;

    internal static PcFacts Facts => _facts ??= new PcFacts(MemoryGb(), Environment.ProcessorCount, RenderCapability.Tier >> 16, DesktopSets.HasBattery());

    internal static Effort Detect(PcFacts pc) =>
        pc.Graphics < 2 || ShortOfMemory(pc.MemoryGb) || pc.Threads <= 2 || pc.MemoryGb < 9 && pc.Threads <= 4 ? Effort.Light
        : pc.Battery || pc.MemoryGb < 12 || pc.Threads < 8 ? Effort.Balanced
        : Effort.Full;

    /// <summary>The level in use: the one chosen in Settings, or what suits this PC.</summary>
    internal static Effort Level => Hub.Ready ? Pick(Hub.Settings.General.Effort, Facts) : Effort.Balanced;
    internal static Effort Pick(string chosen, PcFacts pc) => chosen != "Auto" && Names.Contains(chosen) && Enum.TryParse<Effort>(chosen, out var e) ? e : Detect(pc);

    /// <summary>Whether small moving things are drawn at half the rate now.</summary>
    internal static bool Saving => Hub.Ready && Saves(Level, Hub.Power.OnAc, Hub.Power.EnergySaver);
    internal static bool Saves(Effort level, bool? onAc, int? energySaver) => level == Effort.Light || onAc == false || energySaver > 0;

    /// <summary>
    /// So little memory that the 80 MB the graphics card's side of WPF takes is worth more than the lens in the glass.
    /// Windows reports a little less than what is fitted, so 6 GB reads as about 5.8.
    /// </summary>
    internal static bool ShortOfMemory(double gb) => gb is > 0 and < 6.5;

    internal static double MemoryGb()
    {
        var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        return Native.GlobalMemoryStatusEx(ref mem) ? mem.ullTotalPhys / 1073741824.0 : 0;
    }

    /// <summary>What a new install starts with on this PC. Never applied to settings somebody already has.</summary>
    internal static void Fresh(AppSettings s, PcFacts pc)
    {
        var light = Detect(pc) == Effort.Light;
        s.General.Effort = "Auto";
        s.General.LowMemoryMode = ShortOfMemory(pc.MemoryGb);
        s.General.CurvedGlass = !light;
        s.General.LiveGlass = false;
        if (light) s.Widgets.RemoveAll(w => w.Kind == "system");   // the only starter widget that measures something every second
    }

    /// <summary>What the level now in use means here, in a sentence.</summary>
    internal static string Explain(Effort level) => level switch
    {
        Effort.Light => Lang.T("Light keeps memory and processor use lowest: fewer frames for small moving things and no blur passes."),
        Effort.Balanced => Lang.T("Balanced is smooth when plugged in and saves the battery when not."),
        _ => Lang.T("Full is the smoothest: Live glass follows the screen at up to 60 pictures a second. On battery it still saves power."),
    };
}
