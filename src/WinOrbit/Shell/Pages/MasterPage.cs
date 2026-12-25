using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Wallpaper;

namespace WinOrbit.Shell.Pages;

/// <summary>
/// Master mode: every number the island normally picks itself, on one desk with a live preview. Anything untouched stays
/// automatic, and undo, compare and reset make it safe to try things.
/// </summary>
public sealed class MasterPage : PageBase
{
    public override string Title => Lang.T("Master mode");
    public override string Subtitle => Lang.T("Every detail of your island, by hand. The preview shows each change as you make it.");

    private static IslandSettings S => Hub.Settings.Island;
    private static GeneralSettings G => Hub.Settings.General;

    /// <summary>What to bring up to date when the look changes: undo, compare or a ready look moves every control at once.</summary>
    private readonly List<Action> _follow = [];
    private IslandStage? _stage;
    private bool _following;

    protected override void OnEnter() => Live(() => { LookDesk.Changed += Follow; Follow(); }, () => LookDesk.Changed -= Follow);

    private void Follow()
    {
        _following = true;
        try { foreach (var f in _follow) f(); }
        finally { _following = false; }
    }

    protected override void Build()
    {
        _follow.Clear();
        Pinned.Content = LookDesk.Stage(out _stage);
        Children.Add(Looks());
        Children.Add(Kit.Heading("Controls"));
        Children.Add(Colours());
        Children.Add(Group("Shape", Glyph.Drop, "Height, corners, size and see-through.",
            Direct("Size", "The whole island, larger or smaller.", 0.8, 1.4, 0.01, v => $"{v * 100:0}%", 1, () => S.Scale, v => S.Scale = v),
            Direct("Opacity", "Lower lets more of the desktop through.", 0.3, 1, 0.01, v => $"{v * 100:0}%", 1, () => S.Opacity, v => S.Opacity = v)));
        Children.Add(Group("Motion", Glyph.Play, "Springs, blur and bounce.",
            Kit.WideRow("Preview", "Opening shows above. The others show on the real island.", Kit.WrapButtons(
                Kit.Btn("Open and close", () => _stage?.Play(), Glyph.Play), Kit.Btn("Something arrives", () => Hub.Island.Demo("wifi"))))));
        Children.Add(Group("Timing", Glyph.Stopwatch, "How long things stay.",
            Kit.WideRow("Preview", null, Kit.WrapButtons(Kit.Btn("Sound bar", () => Hub.Island.Demo("volume")), Kit.Btn("Card", () => Hub.Island.Demo("download"))))));
        Children.Add(Group("Light", Glyph.Brightness, "The light around the glass, and its shadow.", RimRow(), GlowRow()));
    }

    // ----- looks -----

    private FrameworkElement Looks()
    {
        var tiles = ReadyLooks();
        void Fill()
        {
            tiles.Children.RemoveRange(IslandLook.Ready.Length, tiles.Children.Count - IslandLook.Ready.Length);
            foreach (var look in S.Looks.ToList()) tiles.Children.Add(Tile(look, () =>
            {
                if (!Dialogs.Confirm(Lang.F($"Delete “{look.Name}”?"), "The look goes for good. Your island stays as it is now.", "Delete")) return;
                S.Looks.Remove(look); Hub.Store.Save(); Fill();
            }));
        }
        Fill();

        var said = Ui.Text("", "Text.Caption", 12).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(4, 0, 0, 8); });
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        var save = Kit.Btn("Save my look", () =>
        {
            if (S.Looks.Count >= IslandLook.MostSaved) { said.Text = Lang.F($"That's {IslandLook.MostSaved} looks. Delete one first."); return; }
            var name = IslandLook.CleanName(Dialogs.Prompt("Save my look", "Name", Lang.F($"Look {S.Looks.Count + 1}")));
            if (name.Length == 0) return;
            var look = LookDesk.Now;
            look.Name = name;
            S.Looks.Add(look);
            Hub.Store.Save();
            Fill();
            said.Text = Lang.F($"Saved “{name}”.");
        }, Glyph.Save, true);
        var copy = Kit.Btn("Copy look code", () =>
        {
            try { Clipboard.SetText(LookDesk.Now.ToCode()); said.Text = Lang.T("Copied. Send it to a friend."); }
            catch (System.Runtime.InteropServices.ExternalException) { said.Text = Lang.T("Another app is using the clipboard. Try again."); }
        }, Glyph.Copy, tooltip: "A short text with only the look in it: no names, files or settings");
        var paste = Kit.Btn("Paste look code", () =>
        {
            string text;
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (System.Runtime.InteropServices.ExternalException) { said.Text = Lang.T("Another app is using the clipboard. Try again."); return; }
            if (IslandLook.FromCode(text) is not { } look) { said.Text = Lang.T("There's no look code on the clipboard."); return; }
            LookDesk.Use(look);
            said.Text = Lang.T("Done. Undo takes it back.");
        }, Glyph.Import);
        var reset = Kit.Btn("All automatic", () =>
        {
            LookDesk.Change("automatic", () => { S.Tune.Clear(); G.SubjectColours.Clear(); S.Scale = S.Opacity = 1; S.Rim = "Glass"; S.RimGlow = false; });
            said.Text = Lang.T("Every control is automatic again. Undo takes it back.");
        }, Glyph.Refresh, tooltip: "Clears what you moved below. Shape, material and motion stay.");
        _follow.Add(() => reset.IsEnabled = S.Tune.Count + G.SubjectColours.Count + Besides("Shape") + Besides("Light") > 0);

        var all = new StackPanel();
        all.Children.Add(tiles);
        all.Children.Add(Kit.WrapButtons(save, copy, paste, reset));
        all.Children.Add(said);
        return Kit.Section("Looks", "Start from one, then make it yours.", all);
    }

    /// <summary>The built-in looks as pictures; the first start shows them too.</summary>
    internal static WrapPanel ReadyLooks()
    {
        var tiles = new WrapPanel { Margin = new Thickness(-6, 4, 0, 4) };
        foreach (var look in IslandLook.Ready) tiles.Children.Add(Tile(look, null));
        return tiles;
    }

    private static FrameworkElement Tile(IslandLook look, Action? delete)
    {
        var stage = new IslandStage(() => look, () => "Top", 0.44) { Height = 66 };
        var tile = new PictureTile(stage, look.Name, "", "look", look.Same(LookDesk.Now), () => LookDesk.Use(look), () => { if (!look.Same(LookDesk.Now)) LookDesk.Use(look); }, width: 114);
        void Follow() => tile.Follow(look.Same(LookDesk.Now));
        tile.Loaded += (_, _) => { LookDesk.Changed += Follow; Follow(); };
        tile.Unloaded += (_, _) => LookDesk.Changed -= Follow;
        if (delete is null) return tile;
        var bin = Kit.Btn("", delete, Glyph.Delete, tooltip: Lang.F($"Delete “{look.Name}”"));
        AutomationProperties.SetName(bin, Lang.F($"Delete {look.Name}"));
        bin.HorizontalAlignment = HorizontalAlignment.Right;
        bin.VerticalAlignment = VerticalAlignment.Bottom;
        bin.Margin = new Thickness(0, 0, 8, 6);
        bin.Padding = new Thickness(6, 3, 0, 3);
        return new Grid { Children = { tile, bin } };
    }

    // ----- colours -----

    private FrameworkElement Colours()
    {
        var rows = SubjectColours.All.Select(ColourRow).Cast<UIElement>().ToList();
        rows.Insert(0, Kit.ToggleRow("Own colours", "Sound is green, a timer orange, a download blue. Off: they follow your accent, unless it's white or grey.", S.ColourfulControls, v =>
        {
            if (_following) return;
            S.ColourfulControls = v; Hub.Store.Save(); Hub.Theme.Apply(); Follow(); _stage?.Refresh();
        }, false));
        return Counted(Kit.Fold(Glyph.Color, "Colours", "What each thing on the island is drawn in.", null, Kit.FoldState.None, [.. rows]), "Colours", () => G.SubjectColours.Count);
    }

    private Grid ColourRow(SubjectColours.Subject subject)
    {
        Color Shown() => SubjectColours.Pick(G.SubjectColours.GetValueOrDefault(subject.Id), subject.Colour, Hub.Theme.Accent, S.ColourfulControls);
        void Choose(string? value) => LookDesk.Change("colour:" + subject.Id, () => SubjectColours.Choose(G, subject.Id, value));

        var field = new ColorField(Shown(), Lang.F($"{Lang.T(subject.Name)} colour"));
        field.Changed += c => Choose(ColorMath.Hex(c));
        var accent = Kit.Btn("Accent", () => Choose(SubjectColours.FollowAccent), tooltip: "Use your accent colour");
        AutomationProperties.SetName(accent, Lang.F($"{Lang.T(subject.Name)}: use the accent colour"));
        var (dot, reset) = Marks(subject.Name, () => Choose(null));
        _follow.Add(() => { Mark(dot, reset, G.SubjectColours.ContainsKey(subject.Id)); field.Color = Shown(); });
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, field, accent.With(b => b.Margin = new Thickness(8, 0, 0, 0)), reset } };
        return Kit.Row(subject.Name, subject.Where, controls, true, subject.Glyph);
    }

    // ----- sliders -----

    private FrameworkElement Group(string name, string glyph, string about, params UIElement[] more)
    {
        var knobs = IslandTuning.All.Where(k => k.Group == name).ToList();
        return Counted(Kit.Fold(glyph, name == "Light" ? "Rim and halo" : name, about, null, Kit.FoldState.None, [.. knobs.Select((k, i) => KnobRow(k, i > 0)), .. more]), name, () => knobs.Count(k => IslandTuning.Changed(S, k.Id)) + Besides(name));
    }

    /// <summary>What was moved in a group beside its sliders in <see cref="IslandTuning"/>.</summary>
    private static int Besides(string group) => group switch
    {
        "Shape" => (Math.Abs(S.Scale - 1) > 0.005 ? 1 : 0) + (Math.Abs(S.Opacity - 1) > 0.005 ? 1 : 0),
        "Light" => (S.Rim != "Glass" ? 1 : 0) + (S.RimGlow ? 1 : 0),
        _ => 0
    };

    private Grid KnobRow(IslandTuning.Knob k, bool divider) => Dial(k.Name, k.About, k.Min, k.Max, k.Step, k.Say, divider,
        () => IslandTuning.Get(S, k.Id), () => IslandTuning.Changed(S, k.Id), v => LookDesk.Change("knob:" + k.Id, () => IslandTuning.Set(S, k.Id, v)), k.Id switch
        {
            "panel" => IslandStage.Pose.Open,
            "openTime" or "openBounce" or "closeTime" or "closeBounce" => null,
            "soundTime" => IslandStage.Pose.Sound,
            "cardTime" => IslandStage.Pose.Card,
            _ => IslandStage.Pose.Closed
        });

    private Grid Direct(string name, string about, double min, double max, double step, Func<double, string> say, double normal, Func<double> get, Action<double> set) =>
        Dial(name, about, min, max, step, say, true, get, () => Math.Abs(get() - normal) > step / 2, v => LookDesk.Change("direct:" + name, () => set(Math.Round(v ?? normal, 2))), IslandStage.Pose.Closed);

    /// <param name="pose">What shows the change best; null plays opening and closing once the slider rests.</param>
    private Grid Dial(string name, string about, double min, double max, double step, Func<double, string> say, bool divider, Func<double> get, Func<bool> changed, Action<double?> set, IslandStage.Pose? pose)
    {
        void Moved()
        {
            if (pose is { } p) { if (_stage is { } s && s.Now != p) s.Show(p); }
            else _stage?.PlaySoon();
        }
        var slider = Kit.Slider(min, max, get(), v => { if (_following) return; set(v); Moved(); }, say, 200, step);
        var (dot, reset) = Marks(name, () => { set(null); Moved(); });
        _follow.Add(() =>
        {
            Mark(dot, reset, changed());
            if (slider.Tag is Slider s && !s.IsMouseCaptureWithin && Math.Abs(s.Value - get()) > step / 2) s.Value = get();
        });
        return Kit.Row(name, about, new StackPanel { Orientation = Orientation.Horizontal, Tag = slider.Tag, Children = { dot, slider, reset } }, divider);
    }

    /// <summary>A dot in front of what was changed, and its way back to automatic. Both keep their place when hidden.</summary>
    private static (Ellipse Dot, Button Reset) Marks(string name, Action back)
    {
        var dot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Shape.FillProperty, "T.Accent");
        var reset = new Button { Content = Ui.Icon(Glyph.Undo, 13, "T.Text2"), ToolTip = Lang.T("Back to automatic"), Margin = new Thickness(6, 0, 0, 0) };
        reset.SetResourceReference(StyleProperty, "Button.Icon");
        AutomationProperties.SetName(reset, Lang.F($"{Lang.T(name)}: back to automatic"));
        reset.Click += (_, _) => back();
        return (dot, reset);
    }

    private static void Mark(Ellipse dot, Button reset, bool changed) => dot.Visibility = reset.Visibility = changed ? Visibility.Visible : Visibility.Hidden;

    /// <summary>The fold's name says how many of its controls were moved, so a change can be found again.</summary>
    private Border Counted(Border fold, string title, Func<int> count)
    {
        if (fold.Child is Expander { Header: Grid head } expander)
        {
            var now = Ui.Text("", "Text.Caption", 12).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(14, 0, 2, 0); });
            head.Children.Add(now.At(0, 2));
            _follow.Add(() =>
            {
                now.Text = count() switch { 0 => Lang.T("Automatic"), var n => Lang.F($"{n} changed") };
                AutomationProperties.SetName(expander, Lang.T(title) + ", " + now.Text);
            });
        }
        return fold;
    }

    // ----- light -----

    private Grid RimRow()
    {
        var names = IslandWindow.Rims.Select(r => r.Name).ToArray();
        int At() => Math.Max(0, Array.FindIndex(IslandWindow.Rims, r => r.Id == S.Rim));
        var pick = Kit.Combo(names, At(), i => { if (!_following) LookDesk.Change("rim", () => S.Rim = IslandWindow.Rims[i].Id); });
        _follow.Add(() => pick.SelectedIndex = At());
        return Kit.Row("Rim", "The colour of the edge. Glass keeps the material's own light; Day fills as your day passes.", pick);
    }

    private Grid GlowRow()
    {
        var row = Kit.ToggleRow("Halo", "A soft glow around the rim.", S.RimGlow, v => { if (!_following) LookDesk.Change("halo", () => S.RimGlow = v); });
        if (row.Children.OfType<ToggleButton>().FirstOrDefault() is { } t) _follow.Add(() => t.IsChecked = S.RimGlow);
        return row;
    }
}
