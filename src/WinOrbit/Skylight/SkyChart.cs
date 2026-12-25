using WinOrbit.Services;

namespace WinOrbit.Skylight;

/// <summary>What the pointer is at in the sky: its name, a line about it, and the figure it belongs to.</summary>
internal sealed record SkyThing(string Name, string About, double X, double Y, double Reach, string[]? Lines = null);

/// <summary>Names for the sky: everything that can be pointed at, where it lands on the picture.</summary>
internal static class SkyChart
{
    internal static List<SkyThing> Things(SkyMath sky, SkyView view, DateTime utc)
    {
        var all = new List<SkyThing>();
        void Add(string name, string about, Aim at, double reach, string[]? lines = null)
        {
            if (at.Z > 0.01 && view.Place(at) is { } p && p.X > 0 && p.X < view.Width && p.Y > 0) all.Add(new(name, about, p.X, p.Y, reach, lines));
        }
        var close = Math.Max(16, view.Height * 0.018);
        Add(Lang.T("The sun"), Where(sky.Sun), sky.Sun, Math.Max(close, view.Degree * 2.4));
        Add(Lang.T("The moon"), Lang.F($"{MoonMath.Name(MoonMath.Phase(sky.Ahead))}, {MoonMath.Lit(sky.Ahead) * 100:0} % lit"), sky.Moon, Math.Max(close, view.Degree * 3.2));
        var dark = SkyPaint.Dark(sky.Sun.Height);
        if (dark < 0.15) return all;
        foreach (var p in Enum.GetValues<Wanderer>()) Add(Planet(p), Lang.F($"Planet, {Where(sky.Over(SkyMath.Planet(p, utc)))}"), sky.Over(SkyMath.Planet(p, utc)), close);
        if (dark < 0.6) return all;
        foreach (var s in Stars.Bright)
        {
            var home = Stars.Figures.FirstOrDefault(f => f.Lines.Contains(s.Name));
            Add(s.Name, home.Name is null ? Lang.T("Star") : Lang.F($"Part of {Lang.T(home.Name)}"), sky.Over(s.At), close, home.Lines);
        }
        return all;
    }

    /// <summary>The thing nearest to a point, if one is near enough. Sun, moon and planets win over the stars behind them.</summary>
    internal static SkyThing? At(IEnumerable<SkyThing> things, double x, double y)
    {
        SkyThing? best = null;
        var least = 1.0;
        foreach (var t in things)
        {
            var far = Math.Sqrt((t.X - x) * (t.X - x) + (t.Y - y) * (t.Y - y)) / t.Reach;
            if (far < least) (best, least) = (t, far);
        }
        return best;
    }

    private static string Planet(Wanderer p) => p switch
    {
        Wanderer.Venus => Lang.T("Venus"), Wanderer.Mars => Lang.T("Mars"), Wanderer.Jupiter => Lang.T("Jupiter"), _ => Lang.T("Saturn")
    };

    private static readonly string[] Winds = [Lang.Key("north"), Lang.Key("north-east"), Lang.Key("east"), Lang.Key("south-east"), Lang.Key("south"), Lang.Key("south-west"), Lang.Key("west"), Lang.Key("north-west")];
    internal static string Where(Aim a) => Lang.F($"{a.Height:0}° up in the {Lang.T(Winds[(int)Math.Round(a.Bearing / 45) % 8])}");

    /// <summary>The lines of a figure on the picture, each from star to star; those that reach behind you are left out.</summary>
    internal static IEnumerable<((double X, double Y) A, (double X, double Y) B)> Lines(string[] figure, SkyMath sky, SkyView view)
    {
        for (var i = 1; i < figure.Length; i++)
        {
            if (figure[i] == "|" || figure[i - 1] == "|") continue;
            if (view.Place(sky.Over(Stars.ByName[figure[i - 1]].At)) is { } a && view.Place(sky.Over(Stars.ByName[figure[i]].At)) is { } b) yield return (a, b);
        }
    }
}
