namespace WinOrbit.Island;

/// <summary>
/// How the island moves (Settings › Dynamic Island › Motion). Every change of size and every content change reads
/// its numbers from here, so one setting changes the whole island's character.
/// <para>
/// <b>Calm</b> (the default) follows what Apple's own island does, studied frame by frame from footage of the 2026
/// MacBook Pro: the glass grows and shrinks without a visible bounce, the old content blurs away in place first,
/// and the new content comes into focus a moment later instead of sliding or popping. Nothing jumps, so it is
/// restful to watch all day. <b>Lively</b> is the springier 2.0 feel: a little overshoot, content that pops in,
/// a bigger liquid wobble when something arrives.
/// </para>
/// </summary>
internal sealed record IslandFeel(
    string Name,
    // Glass: opening the panel, growing into a card, fitting the capsule to its content, drawing back in.
    double MorphResponse, double MorphDamping,
    double OpenResponse, double OpenDamping,
    double FitResponse, double FitDamping,
    double CloseResponse, double CloseDamping,
    // Content: how far it starts scaled down (0 = not at all), blur it comes into focus from (0 = none), and when.
    double PopShrink, double FocusBlur, int ContentDelayMs, int ContentFadeMs, int CompactDelayMs,
    // The liquid swell when something new arrives, as a share of the full one.
    double Droplet)
{
    public static readonly IslandFeel Lively = new("Lively",
        0.46, 0.82,
        IslandWindow.Shape.Response, IslandWindow.Shape.Open,
        IslandWindow.Shape.Response, IslandWindow.Shape.Fit,
        IslandWindow.Shape.CloseResponse, IslandWindow.Shape.Close,
        PopShrink: 1, FocusBlur: 0, ContentDelayMs: 0, ContentFadeMs: 170, CompactDelayMs: 0,
        Droplet: 1);

    // Damping 0.9 / 0.92: the overshoot is a fraction of a pixel, so the eye sees no bounce, yet the shape lands
    // without the long crawl of a fully damped spring. Slightly longer responses than Lively: unhurried, not slow.
    public static readonly IslandFeel Calm = new("Calm",
        0.5, 0.9,
        0.44, 0.9,
        0.42, 0.95,
        0.42, 0.92,
        PopShrink: 0.25, FocusBlur: 8, ContentDelayMs: 60, ContentFadeMs: 230, CompactDelayMs: 120,
        Droplet: 0.4);

    public static readonly string[] Names = ["Calm", "Lively"];

    /// <summary>The feel for a setting value; anything unknown (or an older settings file) is Calm.</summary>
    public static IslandFeel For(string? name) => string.Equals(name, "Lively", StringComparison.OrdinalIgnoreCase) ? Lively : Calm;

    public bool IsCalm => ReferenceEquals(this, Calm) || Name == "Calm";

    /// <summary>
    /// How a pressed tile or the capsule springs back when let go. Touch always answers with a small bounce, so a
    /// tap feels physical even in Calm, where nothing else bounces; Lively answers with a bigger one.
    /// </summary>
    public double TapDamping => Tap ?? (IsCalm ? 0.66 : 0.46);
    /// <summary>A tap bounce chosen in Master mode.</summary>
    internal double? Tap { get; init; }

    /// <summary>The scale content starts at when it appears, from the scale a caller would use for a full pop.</summary>
    public double PopFrom(double full) => 1 - (1 - full) * PopShrink;
}
