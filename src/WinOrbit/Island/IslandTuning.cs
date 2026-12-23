using WinOrbit.Core;

namespace WinOrbit.Island;

/// <summary>
/// The deep controls of Master mode. Each one replaces a number the island otherwise picks itself, and only the ones someone
/// moved are kept (<see cref="IslandSettings.Tune"/>), so "automatic" keeps following the shape, thickness and motion choices.
/// </summary>
internal static class IslandTuning
{
    /// <param name="Automatic">The value without a choice; it may follow another setting.</param>
    internal sealed record Knob(string Id, string Group, string Name, string About, double Min, double Max, double Step, Func<double, string> Say, Func<IslandSettings, double> Automatic);

    private static string Px(double v) => $"{v:0} px";
    private static string Percent(double v) => $"{v:0}%";
    private static string Sec(double v) => $"{v:0.0#} s";
    private static string Ms(double v) => $"{v:0} ms";

    internal static readonly Knob[] All =
    [
        new("height", "Shape", "Height", "How tall the closed island is.", 28, 60, 1, Px, s => s.Thickness switch { "Slim" => 32, "Tall" => 46, _ => 38 }),
        new("round", "Shape", "Corner roundness", "From nearly square to fully round.", 10, 100, 1, Percent, s => s.Shape switch { "Rounded" => 50, "Square" => 26, _ => 100 }),
        new("panel", "Shape", "Open panel corners", "The corners once the island is open.", 6, 44, 1, Px, s => Math.Round(30 * Share(s))),
        new("width", "Shape", "Shortest width", "The closed island never gets narrower than this.", 96, 420, 2, Px, _ => 96),
        new("openTime", "Motion", "Opening time", "How long the glass takes to grow.", 0.2, 0.9, 0.01, Sec, s => IslandFeel.For(s.Feel).MorphResponse),
        new("openBounce", "Motion", "Opening bounce", "0 stops dead. Higher swings past and settles.", 0, 50, 1, Percent, s => Bounce(IslandFeel.For(s.Feel).MorphDamping)),
        new("closeTime", "Motion", "Closing time", "How long the glass takes to draw back in.", 0.2, 0.9, 0.01, Sec, s => IslandFeel.For(s.Feel).CloseResponse),
        new("closeBounce", "Motion", "Closing bounce", "The same, on the way back.", 0, 50, 1, Percent, s => Bounce(IslandFeel.For(s.Feel).CloseDamping)),
        new("blur", "Motion", "Focus blur", "How blurred new content is before it comes into focus.", 0, 16, 1, Px, s => IslandFeel.For(s.Feel).FocusBlur),
        new("delay", "Motion", "Content delay", "How long the content waits for the glass.", 0, 220, 10, Ms, s => IslandFeel.For(s.Feel).ContentDelayMs),
        new("wobble", "Motion", "Liquid wobble", "How much the glass swells when something new arrives.", 0, 200, 5, Percent, s => IslandFeel.For(s.Feel).Droplet * 100),
        new("tap", "Motion", "Tap bounce", "How a tile springs back when you let go.", 0, 70, 1, Percent, s => Bounce(IslandFeel.For(s.Feel).TapDamping)),
        new("lift", "Motion", "Lift under the pointer", "How much the closed island grows when you point at it.", 0, 12, 0.5, v => $"{v:0.#}%", _ => 3.5),
        new("soundTime", "Timing", "Sound and brightness bar", "How long it stays after the last change.", 0.6, 5, 0.1, Sec, _ => 1.6),
        new("cardTime", "Timing", "Cards", "How long a card stays, compared with normal.", 50, 300, 10, Percent, _ => 100),
        new("noteTime", "Timing", "Short notes", "How long a one-line note stays, compared with normal.", 50, 300, 10, Percent, _ => 100),
        new("rim", "Light", "Rim width", "The coloured edge. Needs a rim other than Glass.", 0.5, 4, 0.1, v => $"{v:0.0} px", _ => 1.6),
        new("halo", "Light", "Halo size", "How far the rim's glow reaches.", 4, 40, 1, Px, _ => 16),
        new("haloLight", "Light", "Halo brightness", "How strong that glow is.", 10, 100, 1, Percent, _ => 85),
        new("shadow", "Light", "Shadow", "How far the shadow under the glass reaches.", 0, 40, 1, Px, _ => 24),
    ];

    internal static readonly string[] Groups = ["Shape", "Motion", "Timing", "Light"];

    /// <summary>Damping as people think of it: 0 has no bounce, 100 never stops.</summary>
    internal static double Bounce(double damping) => Math.Round((1 - Math.Clamp(damping, 0, 1)) * 100);

    internal static Knob Find(string id) => All.First(k => k.Id == id);

    internal static bool Changed(IslandSettings s, string id) => s.Tune.TryGetValue(id, out var v) && double.IsFinite(v);

    /// <summary>The number to use: the one chosen, kept in range, else the automatic one.</summary>
    internal static double Get(IslandSettings s, string id)
    {
        var knob = Find(id);
        return Changed(s, id) ? Math.Clamp(s.Tune[id], knob.Min, knob.Max) : knob.Automatic(s);
    }

    /// <summary>How much of the full rounding a shape shows (IslandWindow.ShapeCorners).</summary>
    private static double Share(IslandSettings s) => s.Shape switch { "Rounded" => 0.5, "Square" => 0.26, _ => 1 };

    /// <summary>The number the open island's corners spring to, so that they end at the pixels the control says whatever the shape and roundness are.</summary>
    internal static double PanelRadius(IslandSettings s) => Get(s, "panel") / (Changed(s, "round") ? Get(s, "round") / 100 : Share(s));

    /// <summary>Keeps a value; null, or landing on the automatic one, goes back to automatic.</summary>
    internal static void Set(IslandSettings s, string id, double? value)
    {
        var knob = Find(id);
        if (value is not { } v || !double.IsFinite(v)) { s.Tune.Remove(id); return; }
        v = Math.Round(Math.Clamp(v, knob.Min, knob.Max), 3);
        if (Math.Abs(v - knob.Automatic(s)) < knob.Step / 2) s.Tune.Remove(id); else s.Tune[id] = v;
    }

    /// <summary>The controls that would hide a new choice of motion, shape or thickness: choosing one gives them back to it.</summary>
    internal static readonly string[] OfMotion = ["openTime", "openBounce", "closeTime", "closeBounce", "blur", "delay", "wobble", "tap"], OfShape = ["round", "panel"], OfThickness = ["height"];

    internal static void Free(IslandSettings s, string[] ids) { foreach (var id in ids) s.Tune.Remove(id); }

    /// <summary>The motion choice with the moved controls laid over it.</summary>
    internal static IslandFeel Feel(IslandSettings s)
    {
        var f = IslandFeel.For(s.Feel);
        if (s.Tune.Count == 0) return f;
        double Pick(string id, double own) => Changed(s, id) ? Get(s, id) : own;
        double Damp(string id, double own) => Changed(s, id) ? 1 - Get(s, id) / 100 : own;
        double open = Pick("openTime", f.MorphResponse) / f.MorphResponse, close = Pick("closeTime", f.CloseResponse) / f.CloseResponse;
        return f with
        {
            MorphResponse = f.MorphResponse * open, OpenResponse = f.OpenResponse * open, FitResponse = f.FitResponse * open,
            MorphDamping = Damp("openBounce", f.MorphDamping), OpenDamping = Damp("openBounce", f.OpenDamping), FitDamping = Damp("openBounce", f.FitDamping),
            CloseResponse = f.CloseResponse * close, CloseDamping = Damp("closeBounce", f.CloseDamping),
            FocusBlur = Pick("blur", f.FocusBlur), ContentDelayMs = (int)Pick("delay", f.ContentDelayMs),
            Droplet = Changed(s, "wobble") ? Get(s, "wobble") / 100 : f.Droplet,
            Tap = Changed(s, "tap") ? 1 - Get(s, "tap") / 100 : null,
        };
    }

    /// <summary>A card's or a note's time with its Master mode share.</summary>
    internal static double Time(IslandSettings s, string id, double seconds) => seconds * Get(s, id) / 100;
}
