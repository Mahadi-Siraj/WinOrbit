using System.IO;
using System.IO.Compression;
using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Everything about how the island looks and moves, in one piece: what undo goes back to, what holding Compare shows,
/// what "Save my look" keeps and what a look code carries. Not where the island is or what it reports.
/// </summary>
public sealed class IslandLook
{
    public string Name { get; set; } = "";
    public string Shape { get; set; } = "Capsule";
    public string Thickness { get; set; } = "Regular";
    public string Material { get; set; } = "Glass";
    public string Feel { get; set; } = "Calm";
    public string Rim { get; set; } = "Glass";
    public bool RimGlow { get; set; }
    public double Scale { get; set; } = 1;
    public double Opacity { get; set; } = 1;
    public Dictionary<string, double> Tune { get; set; } = new();
    public Dictionary<string, string> Colours { get; set; } = new();

    internal const int MostSaved = 24;
    private const string Mark = "WINORBIT-";
    private const int LongestCode = 4000, LongestText = 20_000;

    internal static readonly IslandLook[] Ready =
    [
        new() { Name = "Quiet" },
        new() { Name = "Pebble", Material = "Black", Thickness = "Slim", Tune = { ["wobble"] = 90, ["openBounce"] = 14, ["panel"] = 38 } },
        new() { Name = "Neon", Material = "Smoked", Feel = "Lively", Rim = "Prism", RimGlow = true, Tune = { ["halo"] = 24, ["rim"] = 2 } },
        new() { Name = "Blueprint", Shape = "Square", Material = "Solid", Rim = "Ocean", Tune = { ["panel"] = 12, ["openTime"] = 0.28, ["blur"] = 0, ["delay"] = 0 } },
        new() { Name = "Jelly", Shape = "Drop", Feel = "Lively", Thickness = "Tall", Tune = { ["openBounce"] = 38, ["closeBounce"] = 34, ["wobble"] = 180, ["lift"] = 8 } },
        new() { Name = "Embers", Shape = "Rounded", Material = "Gradient", Rim = "Sunset", RimGlow = true, Tune = { ["halo"] = 18, ["height"] = 42 } },
    ];

    internal static IslandLook Of(IslandSettings s, GeneralSettings g) => new()
    {
        Shape = s.Shape, Thickness = s.Thickness, Material = s.Material, Feel = s.Feel, Rim = s.Rim, RimGlow = s.RimGlow,
        Scale = s.Scale, Opacity = s.Opacity, Tune = new(s.Tune), Colours = new(g.SubjectColours),
    };

    internal void ApplyTo(IslandSettings s, GeneralSettings g)
    {
        s.Shape = Shape; s.Thickness = Thickness; s.Material = Material; s.Feel = Feel; s.Rim = Rim; s.RimGlow = RimGlow;
        s.Scale = Scale; s.Opacity = Opacity; s.Tune = new(Tune); g.SubjectColours = new(Colours);
    }

    internal bool Same(IslandLook o) =>
        (Shape, Thickness, Material, Feel, Rim, RimGlow, Scale, Opacity) == (o.Shape, o.Thickness, o.Material, o.Feel, o.Rim, o.RimGlow, o.Scale, o.Opacity)
        && Tune.Count == o.Tune.Count && Tune.All(t => o.Tune.TryGetValue(t.Key, out var v) && v == t.Value)
        && Colours.Count == o.Colours.Count && Colours.All(c => o.Colours.GetValueOrDefault(c.Key) == c.Value);

    internal string ToCode()
    {
        using var packed = new MemoryStream();
        using (var z = new DeflateStream(packed, CompressionLevel.SmallestSize)) JsonSerializer.Serialize(z, this);
        return Mark + Convert.ToBase64String(packed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>
    /// A look from a code someone pasted, or null. The code comes from anywhere, so its size is limited before and after
    /// unpacking, and only known names, known controls and values in range get through.
    /// </summary>
    internal static IslandLook? FromCode(string? code)
    {
        if (code is null || code.Length > LongestCode * 2) return null;
        code = string.Concat(code.Where(c => !char.IsWhiteSpace(c)));   // a chat may have wrapped it over several lines
        if (code.Length > LongestCode || !code.StartsWith(Mark, StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            var body = code[Mark.Length..].Replace('-', '+').Replace('_', '/');
            using var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(body.PadRight((body.Length + 3) / 4 * 4, '='))), CompressionMode.Decompress);
            var text = new byte[LongestText + 1];
            var n = z.ReadAtLeast(text, text.Length, throwOnEndOfStream: false);
            return n > LongestText ? null : JsonSerializer.Deserialize<IslandLook>(text.AsSpan(0, n))?.Clean();
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or JsonException or IOException) { return null; }
    }

    /// <summary>The same look with anything unknown or out of range taken out.</summary>
    internal IslandLook Clean()
    {
        static string One(string? v, IEnumerable<string> of, string own) => of.FirstOrDefault(o => o == v) ?? own;
        static double In(double v, double min, double max) => double.IsFinite(v) ? Math.Clamp(v, min, max) : 1;
        var look = new IslandLook
        {
            Name = CleanName(Name),
            Shape = One(Shape, IslandWindow.Shapes, "Capsule"), Thickness = One(Thickness, IslandWindow.Thicknesses, "Regular"),
            Material = One(Material, GlassSurface.Materials, "Glass"), Feel = One(Feel, IslandFeel.Names, "Calm"),
            Rim = One(Rim, IslandWindow.Rims.Select(r => r.Id), "Glass"), RimGlow = RimGlow,
            Scale = In(Scale, 0.8, 1.4), Opacity = In(Opacity, 0.3, 1),
        };
        foreach (var k in IslandTuning.All)
            if (Tune?.TryGetValue(k.Id, out var v) == true && double.IsFinite(v)) look.Tune[k.Id] = Math.Clamp(v, k.Min, k.Max);
        foreach (var c in SubjectColours.All)
            if (Colours?.GetValueOrDefault(c.Id) is { } v && (v == SubjectColours.FollowAccent || IsHex(v))) look.Colours[c.Id] = v;
        return look;
    }

    private static bool IsHex(string v) => v.Length == 7 && v[0] == '#' && v.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;

    internal static string CleanName(string? name)
    {
        var one = string.Concat((name ?? "").Where(c => !char.IsControl(c))).Trim();
        return one.Length > 30 ? one[..30].TrimEnd() : one;
    }
}

/// <summary>Undo and redo for looks. Moving a slider is one step, however many values it passes.</summary>
internal sealed class LookHistory
{
    internal const int Longest = 60;
    private static readonly TimeSpan OneMove = TimeSpan.FromSeconds(0.9);
    private readonly List<IslandLook> _back = [], _forward = [];
    private string? _last;
    private DateTime _at;

    internal bool CanUndo => _back.Count > 0;
    internal bool CanRedo => _forward.Count > 0;

    /// <param name="what">What is about to change: the same thing again within a moment is the same step.</param>
    internal void Before(IslandLook now, string what, DateTime time)
    {
        var same = _last == what && time - _at < OneMove;
        _last = what; _at = time;
        _forward.Clear();
        if (same) return;
        _back.Add(now);
        if (_back.Count > Longest) _back.RemoveAt(0);
    }

    internal void Clear() { _back.Clear(); _forward.Clear(); _last = null; }

    internal IslandLook? Undo(IslandLook now) => Step(_back, _forward, now);
    internal IslandLook? Redo(IslandLook now) => Step(_forward, _back, now);

    private IslandLook? Step(List<IslandLook> from, List<IslandLook> to, IslandLook now)
    {
        _last = null;
        if (from.Count == 0) return null;
        var look = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(now);
        return look;
    }
}
