using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WinOrbit.Design;
using WinOrbit.Island;

namespace WinOrbit.Shell.Pages;

/// <summary>
/// The island's big choices as pictures of the island itself: each tile is the look you have now with only that one thing
/// changed, so what you click is what you get.
/// </summary>
internal static class LookPictures
{
    /// <param name="Name">What it is called, where the id alone could mean two things.</param>
    internal sealed record Choice(string Id, string About, string? Name = null);

    internal static readonly Choice[] Shapes =
    [
        new("Capsule", Lang.T("Fully round")), new("Rounded", Lang.T("Soft corners")), new("Square", Lang.T("Crisp corners")),
        new("Notch", Lang.T("Flush with the edge")), new("Drop", Lang.T("Tight at the edge"), Lang.Key("Drop|of water"))
    ];
    internal static readonly Choice[] Materials =
    [
        new("Glass", Lang.T("Frosts your wallpaper")), new("Gradient", Lang.T("Accent into wallpaper")), new("Smoked", Lang.T("Deep tint")),
        new("Solid", Lang.T("Your theme's colour")), new("Black", Lang.T("True black, lightest to run"))
    ];
    internal static readonly Choice[] Motions = [new("Calm", Lang.T("Soft, no bounce")), new("Lively", Lang.T("Springy, pops in"))];
    internal static readonly Choice[] Thicknesses = [new("Slim", ""), new("Regular", ""), new("Tall", "")];
    internal static readonly Choice[] Edges = [new("Top", ""), new("Bottom", Lang.T("Above the taskbar")), new("Left", ""), new("Right", "")];

    /// <summary>The look with one choice made in it. Fine-tuning that the choice replaces goes with it.</summary>
    internal static IslandLook With(IslandLook look, string what, string id)
    {
        string[] freed = [];
        switch (what)
        {
            case "Shape": look.Shape = id; freed = IslandTuning.OfShape; break;
            case "Material": look.Material = id; break;
            case "Motion": look.Feel = id; freed = IslandTuning.OfMotion; break;
            case "Thickness": look.Thickness = id; freed = IslandTuning.OfThickness; break;
        }
        foreach (var knob in freed) look.Tune.Remove(knob);
        return look;
    }

    private static string Of(IslandLook look, string what) => what switch
    {
        "Shape" => look.Shape,
        "Material" => GlassSurface.Material(look.Material),
        "Motion" => IslandFeel.For(look.Feel).IsCalm ? "Calm" : "Lively",
        _ => look.Thickness
    };

    /// <param name="chosen">After a click, to let the big preview show it.</param>
    internal static Grid Row(string what, string? about, Choice[] choices, bool divider = true, Action? chosen = null) =>
        Tiles(what, about, choices, divider, c => () => With(LookDesk.Now, what, c.Id), _ => Hub.Settings.Island.Edge, () => Of(LookDesk.Now, what), c =>
        {
            LookDesk.Change(what, () => With(LookDesk.Now, what, c.Id).ApplyTo(Hub.Settings.Island, Hub.Settings.General));
            chosen?.Invoke();
        }, moves: what == "Motion");

    internal static Grid EdgeRow(Action moved) =>
        Tiles("Screen edge", "It opens away from the edge. You can also drag the island to another one.", Edges, true,
            _ => () => LookDesk.Now, c => c.Id, () => Hub.Settings.Island.Edge, c =>
            {
                var s = Hub.Settings.Island;
                s.Edge = c.Id; s.OffsetX = 0; s.PerMonitorOffset.Clear();
                LookDesk.Moved();
                moved();
            }, moves: false, size: 0.55);

    private static Grid Tiles(string what, string? about, Choice[] choices, bool divider, Func<Choice, Func<IslandLook>> look, Func<Choice, string> edge,
        Func<string> now, Action<Choice> choose, bool moves, double size = 1)
    {
        var panel = new WrapPanel();
        AutomationProperties.SetName(panel, Lang.T(what));
        foreach (var c in choices)
        {
            // Size is not what these compare, and a large island would not fit.
            IslandLook Drawn() { var l = look(c)(); l.Scale = 1; return l; }
            var stage = new IslandStage(Drawn, () => edge(c), size, brief: true) { Height = 64 };
            Action? play = moves ? stage.Play : null;
            var tile = new PictureTile(stage, c.Name ?? c.Id, c.About, what, now() == c.Id, () => choose(c), play, play);
            var drawn = Drawn();
            var at = edge(c);
            void Follow()
            {
                tile.Follow(now() == c.Id);
                var next = Drawn();
                if (next.Same(drawn) && at == edge(c)) return;
                drawn = next; at = edge(c);
                stage.Refresh();
            }
            tile.Loaded += (_, _) => { LookDesk.Changed += Follow; Follow(); };
            tile.Unloaded += (_, _) => LookDesk.Changed -= Follow;
            panel.Children.Add(tile);
        }
        var row = Kit.WideRow(what, about, panel, divider);
        panel.Margin = new Thickness(-6, 6, 0, 0);
        return row;
    }
}
