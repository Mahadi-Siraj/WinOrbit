using System.Windows;
using System.Windows.Controls;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using Microsoft.Win32;

namespace WinOrbit.Shell.Pages;

public sealed class ProfilesPage : PageBase
{
    public override string Title => "Profiles";
    public override string Subtitle => Lang.T("A profile is a complete desktop: theme, Dynamic Island, widget layout and motion. Switch manually, or let simple rules switch for you.");

    protected override void Build()
    {
        var gallery = Kit.Gallery();
        foreach (var p in Hub.Profiles.All) gallery.Children.Add(Card(p));
        Children.Add(Kit.Section("Your profiles", null, gallery,
            Kit.Buttons(
                Kit.Btn("Save current desktop as profile…", () =>
                {
                    if (Dialogs.Prompt("New profile", "Name for a profile that captures your current theme, island and widgets.", "My desktop") is { Length: > 0 } n) { Hub.Profiles.SaveCurrentAs(n); Rebuild(); }
                }, Glyph.Add, true),
                Kit.Btn("Restore previous desktop", () => { Hub.Profiles.RestorePrevious(); Rebuild(); }, Glyph.Undo).With(b => b.IsEnabled = Hub.Profiles.CanRestorePrevious),
                Kit.Btn("Export…", ExportProfile, Glyph.Export),
                Kit.Btn("Import…", ImportProfile, Glyph.Import)).With(b => b.Margin = new Thickness(0, 4, 0, 10))));

        // ---- automation ----
        var a = Hub.Settings.Automation;
        var names = Hub.Profiles.All.Select(p => p.Name).ToList();
        var ids = Hub.Profiles.All.Select(p => p.Id).ToList();
        var body = new StackPanel { IsEnabled = a.Enabled };

        body.Children.Add(Kit.ToggleRow("When a fullscreen app or game is running", "Switch to the chosen profile, and back again when it closes.", a.FullscreenRule, v => { a.FullscreenRule = v; Hub.Store.Save(); }, false, Glyph.Game));
        // A rule whose profile was deleted shows an empty box: it does nothing until another one is picked.
        body.Children.Add(Kit.Row("Fullscreen profile", null, Kit.Combo(names, ids.IndexOf(a.FullscreenProfileId), i => { a.FullscreenProfileId = ids[i]; Hub.Store.Save(); })));

        body.Children.Add(Ui.Text(Lang.T("BY TIME OF DAY"), "Text.Label").With(t => t.Margin = new Thickness(0, 18, 0, 4)));
        // Both kinds of rule are one row: what it looks at, the profile it brings, and a way to remove it.
        void Rule(string label, TextBox box, string caption, string profile, Action<string> pick, Action remove) =>
            body.Children.Add(Kit.Row(label, null, Kit.Buttons(box,
                Ui.Text(caption, "Text.Caption").With(t => t.VerticalAlignment = VerticalAlignment.Center),
                Kit.Combo(names, ids.IndexOf(profile), i => { pick(ids[i]); Hub.Store.Save(); }, 170),
                Ui.IconButton(Glyph.Delete, "Remove rule", () => { remove(); Hub.Store.Save(); Rebuild(); }))));
        foreach (var rule in a.TimeRules.ToList())
        {
            var time = new TextBox { Text = rule.Time, Width = 70, TextAlignment = TextAlignment.Center };
            time.LostFocus += (_, _) => { if (ProfileService.TryTime(time.Text, out var ts)) { rule.Time = $"{ts.Hours:00}:{ts.Minutes:00}"; time.Text = rule.Time; Hub.Store.Save(); Hub.Profiles.ArmTimeRules(); } else time.Text = rule.Time; };
            Rule(Lang.Key("At"), time, Lang.T("switch to"), rule.ProfileId, id => rule.ProfileId = id, () => { a.TimeRules.Remove(rule); Hub.Profiles.ArmTimeRules(); });
        }
        body.Children.Add(Kit.Btn("Add time rule", () => { a.TimeRules.Add(new TimeRule { Time = "22:00", ProfileId = "night" }); Hub.Store.Save(); Hub.Profiles.ArmTimeRules(); Rebuild(); }, Glyph.Add).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 6, 0, 0); }));

        body.Children.Add(Ui.Text(Lang.T("WHEN AN APP IS IN FRONT"), "Text.Label").With(t => t.Margin = new Thickness(0, 18, 0, 4)));
        foreach (var rule in a.AppRules.ToList())
        {
            var proc = new TextBox { Text = rule.ProcessName, Width = 150, ToolTip = Lang.T("Process name, e.g. code or photoshop") };
            proc.LostFocus += (_, _) => { rule.ProcessName = proc.Text.Trim(); Hub.Store.Save(); };
            Rule(Lang.Key("App"), proc, Lang.T("uses"), rule.ProfileId, id => rule.ProfileId = id, () => a.AppRules.Remove(rule));
        }
        body.Children.Add(Kit.Btn("Add app rule", () =>
        {
            a.AppRules.Add(new AppRule { ProcessName = Hub.Foreground.ProcessName is { Length: > 0 } pn && pn != "WinOrbit" ? pn : "", ProfileId = "productivity" });
            Hub.Store.Save(); Rebuild();
        }, Glyph.Add).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 6, 0, 0); }));

        Children.Add(Kit.Adv(Kit.Fold(Glyph.Refresh, "Automation", "Switch profiles by app or time of day.", "Off by default. Rules only read which window is in front and the time; nothing is logged or sent anywhere.", Kit.FoldState.None,
            Kit.ToggleRow("Switch profiles automatically", null, a.Enabled, v =>
            {
                a.Enabled = v; Hub.Store.Save(); Hub.Profiles.ArmTimeRules();
                body.IsEnabled = v;
            }, false),
            body)));
    }

    private Border Card(Profile p)
    {
        var active = p.Id == Hub.Settings.ActiveProfileId;
        var card = new Border { Width = 252, Margin = new Thickness(6), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(active ? 1.5 : 1), Padding = new Thickness(18, 16, 18, 12) };
        card.SetResourceReference(Border.BackgroundProperty, "T.CardGlass");
        card.SetResourceReference(Border.BorderBrushProperty, active ? "T.Accent" : "T.Rim");
        var sp = new StackPanel();
        var head = Ui.Grid("auto,*,auto");
        var badge = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Child = Ui.Icon(p.Glyph, 17, "T.Accent") };
        badge.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft");
        head.Children.Add(badge);
        var titles = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(Ui.Text(p.Name, "Text.Body", 14.5, FontWeights.SemiBold));
        titles.Children.Add(Ui.Text(p.BuiltIn ? Lang.T("Built-in") : (p.Widgets.Count == 1 ? Lang.F($"{p.Widgets.Count} widget") : Lang.F($"{p.Widgets.Count} widgets")), "Text.Caption", 11.5));
        head.Children.Add(titles.At(0, 1));
        if (active) head.Children.Add(Kit.Chip("Active", "T.Good").At(0, 2));
        sp.Children.Add(head);
        var theme = Hub.Theme.Find(p.ThemeId)?.Name ?? Lang.T("Theme missing");
        sp.Children.Add(Ui.Text(p.Description.Length > 0 ? p.Description : $"{theme} · {(p.Island.Enabled ? Lang.T("island on") : Lang.T("island off"))}{(p.ReducedMotion ? Lang.T(" · reduced motion") : "")}", "Text.Caption", 12)
            .With(t => { t.Margin = new Thickness(0, 12, 0, 0); t.Height = 50; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
        sp.Children.Add(Ui.Text(Lang.F($"THEME · {theme.ToUpperInvariant()}"), "Text.Label", 9.5).With(t => t.Margin = new Thickness(0, 6, 0, 10)));
        var buttons = Ui.Grid("*,auto");
        buttons.Children.Add(Kit.Btn(active ? "Re-apply" : "Apply", () => { Hub.Profiles.Apply(p); Rebuild(); }, null, !active).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        var more = Ui.IconButton(Glyph.More, "More actions", () => { });
        more.Click += (_, _) =>
        {
            var m = new ContextMenu();
            MenuItem I(string h, Action a, bool en = true) { var i = new MenuItem { Header = h, IsEnabled = en }; i.Click += (_, _) => a(); return i; }
            m.Items.Add(I(Lang.T("Update with current desktop"), () => { if (Dialogs.Confirm("Update profile?", Lang.F($"“{p.Name}” will be replaced with your current theme, island and widget layout."), "Update")) { Hub.Profiles.UpdateFromCurrent(p); Rebuild(); } }, !p.BuiltIn));
            m.Items.Add(I(Lang.T("Duplicate"), () => { Hub.Profiles.Duplicate(p, Lang.F($"{p.Name} copy")); Rebuild(); }));
            m.Items.Add(I(Lang.T("Rename…"), () => { if (Dialogs.Prompt("Rename profile", "New name.", p.Name) is { Length: > 0 } n) { Hub.Profiles.Rename(p, n); Rebuild(); } }, !p.BuiltIn));
            m.Items.Add(new Separator());
            m.Items.Add(I(Lang.T("Delete"), () => { if (Dialogs.Confirm("Delete profile?", Lang.F($"“{p.Name}” will be removed. Your current desktop is not changed."), "Delete")) { Hub.Profiles.Delete(p); Rebuild(); } }, !p.BuiltIn));
            m.PlacementTarget = more; m.IsOpen = true;
        };
        buttons.Children.Add(more.At(0, 1));
        sp.Children.Add(buttons);
        card.Child = sp;
        return card;
    }

    private static void ExportProfile()
    {
        var all = Hub.Profiles.All.ToList();
        var i = Dialogs.Choose("Export profile", "Choose a profile to export. Notes and tasks are not included.", all.Select(p => p.Name).ToList());
        if (i < 0) return;
        var dlg = new SaveFileDialog { FileName = all[i].Name + ".glassprofile", Filter = Lang.T("WinOrbit profile") + "|*.glassprofile" };
        if (dlg.ShowDialog() != true) return;
        var p = Json.Clone(all[i]);
        p.BuiltIn = false;
        var theme = Hub.Theme.Find(p.ThemeId);
        Json.WriteRequired(dlg.FileName, new ProfileBundle { Profile = p, Theme = theme is { BuiltIn: false } ? theme : null });
    }

    private void ImportProfile()
    {
        var dlg = new OpenFileDialog { Filter = Lang.T("WinOrbit profile") + "|*.glassprofile;*.json" };
        if (dlg.ShowDialog() != true) return;
        var b = Json.Import<ProfileBundle>(dlg.FileName);
        if (b?.Profile is null) { Dialogs.Message("Not a profile", "That file is not a WinOrbit profile."); return; }
        DataBackup.DropRemote(b.Profile.Island, b.Profile.Widgets, Hub.Settings);
        if (b.Theme is not null) { var t = Hub.Theme.SaveAsNew(b.Theme, b.Theme.Name); b.Profile.ThemeId = t.Id; }
        else if (Hub.Theme.Find(b.Profile.ThemeId) is null) b.Profile.ThemeId = Presets.All[0].Id;
        var copy = Hub.Profiles.Duplicate(b.Profile, b.Profile.Name);
        Dialogs.Message("Profile imported", Lang.F($"“{copy.Name}” is ready. Apply it whenever you like."));
        Rebuild();
    }

    public sealed class ProfileBundle { public Profile? Profile { get; set; } public Theme? Theme { get; set; } }
}
