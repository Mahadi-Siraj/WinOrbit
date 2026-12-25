using System.Windows;
using System.Windows.Automation;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Launcher;

namespace WinOrbit.Shell.Pages;

public sealed partial class SettingsPage
{
    /// <summary>Ready-made words to start from; a site only opens when the word is used.</summary>
    private static readonly (string Name, string Step)[] StarterWords =
    [
        ("yt", "https://www.youtube.com/results?search_query={}"), ("wiki", "https://en.wikipedia.org/w/index.php?search={}"),
        ("maps", "https://www.google.com/maps/search/{}")
    ];

    /// <summary>Settings › Words of your own: what the launcher opens for them.</summary>
    private UIElement OwnWordsFold()
    {
        var words = Hub.Settings.General.LauncherWords;
        void Keep() { Hub.Store.Save(); Rebuild(); }

        var rows = words.OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase).Select(w =>
        {
            var change = Kit.Btn("Change", () => { if (OwnWordEditor.Open(w)) Rebuild(); });
            var remove = Ui.IconButton(Glyph.Delete, Lang.F($"Remove {w.Name}"), () =>
            {
                if (!Dialogs.Confirm(Lang.F($"Remove “{w.Name}”?"), "Only the word goes. What it opens stays where it is.", "Remove")) return;
                words.Remove(w);
                Keep();
            });
            AutomationProperties.SetName(change, Lang.F($"Change {w.Name}"));
            return (UIElement)Kit.Row(w.Name, OwnWords.Says(w), Kit.Buttons(change, remove));
        }).ToList();
        var starters = StarterWords.Where(s => words.All(w => !w.Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase)))
            .Select(s => (UIElement)Kit.Btn(s.Name, () => { words.Add(new LauncherWord { Name = s.Name, Steps = [s.Step] }); Keep(); }, Glyph.Add, tooltip: s.Step)).ToArray();
        if (starters.Length > 0) rows.Add(Kit.Row("Start with one of these", "“yt lofi beats” searches YouTube, “wiki moon” Wikipedia, “maps coffee” Google Maps, in your own browser.", Kit.Buttons(starters)));
        rows.Add(Kit.Row("New word", "Pick apps, files, folders and actions, or write web addresses.", Kit.Btn("Make a word", () => { if (OwnWordEditor.Open()) Rebuild(); }, Glyph.Add), false));

        return Kit.Fold(Glyph.Launch, "Words of your own", words.Count == 0 ? "One word in the launcher that opens several things." : string.Join(" · ", words.Take(6).Select(w => w.Name)),
            "“study” can open a folder, start your music app, set the volume and begin a 50-minute timer. Nothing runs until you choose the word in the launcher.", Kit.FoldState.None, [.. rows]);
    }
}
