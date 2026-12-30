using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Island;
using WinOrbit.Design;
using WinOrbit.Shell.Pages;
using Xunit;

namespace WinOrbit.Tests;

public class IslandLookTests
{
    private static string Code(string json)
    {
        using var packed = new MemoryStream();
        using (var z = new DeflateStream(packed, CompressionLevel.SmallestSize)) z.Write(Encoding.UTF8.GetBytes(json));
        return "WINORBIT-" + Convert.ToBase64String(packed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    [Fact]
    public void Without_a_choice_every_number_is_the_one_it_always_was()
    {
        foreach (var feel in IslandFeel.Names)
        {
            var s = new IslandSettings { Feel = feel };
            Assert.Same(IslandFeel.For(feel), IslandTuning.Feel(s));
            foreach (var (thickness, height) in new[] { ("Slim", 32), ("Regular", 38), ("Tall", 46) })
            {
                s.Thickness = thickness;
                Assert.Equal(height, IslandTuning.Get(s, "height"));
            }
            Assert.Equal(1.6, IslandTuning.Get(s, "soundTime"));
            Assert.Equal(4, IslandTuning.Time(s, "cardTime", 4));
        }
        foreach (var shape in IslandWindow.Shapes)
            foreach (var edge in IslandWindow.Edges)
                Assert.Equal(IslandWindow.ShapeCorners(shape, 19, edge), IslandWindow.CornersFor(new IslandSettings { Shape = shape }, 19, edge));
    }

    [Fact]
    public void Every_automatic_value_is_inside_its_own_slider()
    {
        foreach (var k in IslandTuning.All)
            foreach (var feel in IslandFeel.Names)
                foreach (var shape in IslandWindow.Shapes)
                    foreach (var t in IslandWindow.Thicknesses)
                        Assert.InRange(k.Automatic(new IslandSettings { Feel = feel, Shape = shape, Thickness = t }), k.Min, k.Max);
        Assert.Equal(IslandTuning.All.Length, IslandTuning.All.Select(k => k.Id).Distinct().Count());
        Assert.All(IslandTuning.All, k => Assert.Contains(k.Group, new[] { "Shape", "Motion", "Timing", "Light" }));
    }

    [Fact]
    public void A_moved_control_wins_stays_in_range_and_can_go_back()
    {
        var s = new IslandSettings();
        IslandTuning.Set(s, "height", 500);
        Assert.Equal(60, IslandTuning.Get(s, "height"));
        IslandTuning.Set(s, "height", 38);   // the automatic value: nothing to keep
        Assert.False(IslandTuning.Changed(s, "height"));
        IslandTuning.Set(s, "openBounce", 40);
        var feel = IslandTuning.Feel(s);
        Assert.Equal(0.6, feel.MorphDamping, 3);
        Assert.True(feel.IsCalm);
        Assert.Equal(IslandFeel.Calm.CloseDamping, feel.CloseDamping);
        IslandTuning.Set(s, "openBounce", null);
        Assert.Empty(s.Tune);
        s.Tune["height"] = double.NaN;   // a settings file edited by hand
        Assert.Equal(38, IslandTuning.Get(s, "height"));
    }

    [Fact]
    public void Open_corners_end_at_the_pixels_the_slider_says()
    {
        foreach (var shape in new[] { "Capsule", "Rounded", "Square" })
        {
            var s = new IslandSettings { Shape = shape, Tune = { ["panel"] = 22 } };
            Assert.Equal(22, IslandWindow.CornersFor(s, IslandTuning.PanelRadius(s), "Top").TopLeft, 3);
            s.Tune["round"] = 40;
            Assert.Equal(22, IslandWindow.CornersFor(s, IslandTuning.PanelRadius(s), "Top").TopLeft, 3);
        }
    }

    [Fact]
    public void A_look_survives_its_code()
    {
        foreach (var look in IslandLook.Ready)
        {
            var back = IslandLook.FromCode(" " + look.ToCode() + "\n");
            Assert.NotNull(back);
            Assert.True(look.Same(back));
            Assert.Equal(look.Name, back.Name);
        }
    }

    [Fact]
    public void The_ready_looks_are_different_and_already_clean()
    {
        foreach (var look in IslandLook.Ready) Assert.True(look.Same(look.Clean()));
        for (var i = 0; i < IslandLook.Ready.Length; i++)
            for (var j = i + 1; j < IslandLook.Ready.Length; j++)
                Assert.False(IslandLook.Ready[i].Same(IslandLook.Ready[j]));
        Assert.True(IslandLook.Ready[0].Same(IslandLook.Of(new IslandSettings(), new GeneralSettings())));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("WINORBIT-")]
    [InlineData("WINORBIT-!!!!")]
    [InlineData("WINORBIT-AAAA")]
    public void Text_that_is_not_a_look_is_refused(string? text) => Assert.Null(IslandLook.FromCode(text));

    [Fact]
    public void A_code_cannot_bring_anything_unknown_or_out_of_range()
    {
        var look = IslandLook.FromCode(Code("""
            {"Name":"a\u0007very long name that goes on and on and on for ever","Shape":"../../x","Material":"Lava","Rim":null,"Scale":900,"Opacity":-4,
             "Tune":{"height":99999,"evil":1},"Colours":{"sound":"#12345G","timer":"#112233","music":"accent","nope":"#112233"}}
            """));
        Assert.NotNull(look);
        Assert.Equal(("Capsule", "Glass", "Glass", 1.4, 0.3), (look.Shape, look.Material, look.Rim, look.Scale, look.Opacity));
        Assert.Equal(60, Assert.Single(look.Tune).Value);
        Assert.Equal(["music", "timer"], look.Colours.Keys.Order());
        Assert.True(look.Name.Length <= 30 && !look.Name.Any(char.IsControl));
        Assert.NotNull(IslandLook.FromCode(Code("""{"Tune":null,"Colours":null}""")));
    }

    [Fact]
    public void A_code_that_unpacks_to_something_huge_is_refused() =>
        Assert.Null(IslandLook.FromCode(Code("{\"Name\":\"" + new string('a', 2_000_000) + "\"}")));

    [Fact]
    public void A_code_wrapped_by_a_chat_still_works()
    {
        var code = new IslandLook { Name = "Wrapped", Shape = "Drop", Scale = 1.2 }.ToCode();
        var look = IslandLook.FromCode(code.Insert(code.Length / 2, "\r\n  ").Insert(3, "\n"));
        Assert.Equal(("Wrapped", "Drop", 1.2), (look!.Name, look.Shape, look.Scale));
    }

    [Fact]
    public void Choosing_a_motion_shape_or_thickness_gives_back_only_its_own_controls()
    {
        foreach (var id in IslandTuning.OfMotion.Concat(IslandTuning.OfShape).Concat(IslandTuning.OfThickness)) Assert.NotNull(IslandTuning.Find(id));
        var s = new IslandSettings();
        foreach (var k in IslandTuning.All) s.Tune[k.Id] = k.Max;
        var g = new GeneralSettings();
        LookPictures.With(IslandLook.Of(s, g), "Shape", s.Shape).ApplyTo(s, g);
        Assert.False(IslandTuning.Changed(s, "round") || IslandTuning.Changed(s, "panel"));
        Assert.True(IslandTuning.Changed(s, "height") && IslandTuning.Changed(s, "openTime") && IslandTuning.Changed(s, "lift"));
        LookPictures.With(IslandLook.Of(s, g), "Motion", "Lively").ApplyTo(s, g);
        Assert.True(IslandTuning.Changed(s, "height") && IslandTuning.Changed(s, "lift"));
        Assert.Equal(IslandFeel.Lively.CloseDamping, IslandTuning.Feel(s).CloseDamping);
    }

    [Fact]
    public void Every_built_in_desktop_knows_todays_tabs()
    {
        foreach (var p in Services.ProfileService.BuiltIn)
        {
            Assert.Equal(IslandSettings.LatestTabs, p.Island.ModulesVersion);
            Assert.NotEmpty(p.Island.Modules);
        }
        var mine = new IslandSettings { UsbAlerts = false, LanguageAlerts = false };
        var next = Services.ProfileService.ForDesktop(new IslandSettings { UsbAlerts = true, LanguageAlerts = true }, mine);
        Assert.False(next.UsbAlerts || next.LanguageAlerts);
    }

    [Fact]
    public void Dragging_a_slider_is_one_step_back()
    {
        var h = new LookHistory();
        var t = new DateTime(2026, 1, 1);
        IslandLook At(double scale) => new() { Scale = scale };
        h.Before(At(1), "size", t);
        h.Before(At(1.1), "size", t.AddMilliseconds(100));
        h.Before(At(1.2), "size", t.AddMilliseconds(200));
        h.Before(At(1.3), "rim", t.AddMilliseconds(300));
        Assert.Equal(1.3, h.Undo(At(9))!.Scale);
        Assert.Equal(1, h.Undo(At(1.3))!.Scale);
        Assert.False(h.CanUndo);
        Assert.Null(h.Undo(At(1)));
        Assert.Equal(1.3, h.Redo(At(1))!.Scale);
        h.Before(At(1.3), "size", t.AddSeconds(5));
        Assert.False(h.CanRedo);
        for (var i = 0; i < 200; i++) h.Before(At(i), "step" + i, t);
        var n = 0;
        while (h.Undo(At(0)) is not null) n++;
        Assert.Equal(LookHistory.Longest, n);
        h.Before(At(1), "size", t);
        h.Clear();
        Assert.False(h.CanUndo || h.CanRedo);
    }

    [Fact]
    public void Old_settings_have_no_choices_and_new_ones_come_back()
    {
        var old = JsonSerializer.Deserialize<IslandSettings>("{\"Shape\":\"Drop\"}")!;
        Assert.Empty(old.Tune);
        Assert.Empty(old.Looks);
        old.Looks.Add(IslandLook.Ready[2]);
        IslandTuning.Set(old, "panel", 12);
        var again = JsonSerializer.Deserialize<IslandSettings>(JsonSerializer.Serialize(old))!;
        Assert.Equal(12, IslandTuning.Get(again, "panel"));
        Assert.True(again.Looks[0].Same(IslandLook.Ready[2]));
    }
}

public class FreshStartTests
{
    [Fact]
    public void A_new_install_starts_with_a_few_tabs_and_nothing_is_added_later()
    {
        var s = new IslandSettings();
        App.FreshIsland(s);
        Assert.InRange(s.Modules.Count, 3, 5);
        Assert.Equal(IslandSettings.LatestTabs, s.ModulesVersion);
        Assert.Equal(0, new IslandSettings().ModulesVersion);   // an older settings file still gets the tabs added since
        Assert.True(new IslandSettings().UsbAlerts);
    }

    [Fact]
    public void A_copy_of_the_island_is_its_own_and_a_profile_never_takes_saved_looks()
    {
        var a = new IslandSettings { Tune = { ["height"] = 50 }, Looks = { new IslandLook { Name = "Mine" } } };
        var b = a.Clone();
        b.Tune.Clear();
        b.Looks.Clear();
        Assert.Single(a.Tune);
        Assert.Single(a.Looks);
        // A copy shares no list with the original: a saved profile must not change with the desktop.
        foreach (var p in typeof(IslandSettings).GetProperties().Where(p => p.CanWrite && p.PropertyType != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(p.PropertyType)))
            Assert.NotSame(p.GetValue(a), p.GetValue(a.Clone()));
        Assert.Equal("Mine", Assert.Single(Services.ProfileService.ForDesktop(new IslandSettings(), a).Looks).Name);
    }

    [Fact]
    public void Every_shape_material_motion_thickness_and_edge_has_a_picture()
    {
        static string[] Ids(LookPictures.Choice[] c) => [.. c.Select(x => x.Id)];
        Assert.Equal(IslandWindow.Shapes, Ids(LookPictures.Shapes));
        Assert.Equal(GlassSurface.Materials, Ids(LookPictures.Materials));
        Assert.Equal(IslandFeel.Names, Ids(LookPictures.Motions));
        Assert.Equal(IslandWindow.Thicknesses, Ids(LookPictures.Thicknesses));
        Assert.Equal(IslandWindow.Edges, Ids(LookPictures.Edges));
    }

    [Fact]
    public void A_picture_changes_one_thing_and_drops_only_the_fine_tuning_it_replaces()
    {
        var look = LookPictures.With(new IslandLook { Material = "Black", Tune = { ["round"] = 40, ["height"] = 50, ["openBounce"] = 20 } }, "Shape", "Notch");
        Assert.Equal(("Notch", "Black"), (look.Shape, look.Material));
        Assert.Equal(["height", "openBounce"], look.Tune.Keys.Order());
        Assert.Equal("Lively", LookPictures.With(look, "Motion", "Lively").Feel);
        Assert.Equal(["height"], look.Tune.Keys);
    }
}
