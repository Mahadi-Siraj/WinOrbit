using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Launcher;

/// <summary>Where a word of your own is made: its name, what it does (a line for each thing), and how each line was understood.</summary>
internal static class OwnWordEditor
{
    /// <summary>Asks for a new word, or changes <paramref name="word"/>. True when something was kept.</summary>
    internal static bool Open(LauncherWord? word = null)
    {
        var words = Hub.Settings.General.LauncherWords;
        if (word is null && words.Count >= OwnWords.MostWords) { Dialogs.Message("That's a lot of words", Lang.F($"The launcher keeps {OwnWords.MostWords}. Remove one first.")); return false; }
        var d = new Dialogs.DialogWindow(word is null ? Lang.T("A word of your own") : Lang.T("Change this word"), 500);
        TextBox name = new() { Text = word?.Name ?? "", MaxLength = OwnWords.LongestName },
            steps = new() { Text = string.Join(Environment.NewLine, word?.Steps ?? []), AcceptsReturn = true, MinHeight = 96, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap, VerticalContentAlignment = VerticalAlignment.Top };
        AutomationProperties.SetName(name, Lang.T("The word to type"));
        AutomationProperties.SetName(steps, Lang.T("What it does, one thing on each line"));
        var read = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        AutomationProperties.SetLiveSetting(read, AutomationLiveSetting.Polite);

        TextBlock Label(string text, double top) => Ui.Text(text, "Text.Muted").With(t => t.Margin = new Thickness(0, top, 0, 6));
        d.Body.Children.Add(Label(Lang.T("The word to type in the launcher"), 0));
        d.Body.Children.Add(name);
        d.Body.Children.Add(Label(Lang.T("What it does, one thing on each line"), 14));
        d.Body.Children.Add(steps);
        d.Body.Children.Add(Ui.Text(Lang.T("A web address with {} takes what you type after the word: https://www.youtube.com/results?search_query={}. WinOrbit's own phrases work too: “timer 50 min”, “volume 20”."), "Text.Caption").With(t => t.Margin = new Thickness(0, 8, 0, 0)));
        var pick = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        void Pick(string text, string glyph, Func<IEnumerable<string>> ask) => pick.Children.Add(Shell.Pages.Kit.Btn(text, () =>
        {
            var lines = Lines().Concat(ask()).ToList();
            steps.Text = string.Join(Environment.NewLine, lines);
            steps.CaretIndex = steps.Text.Length;
        }, glyph).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
        Pick("App", Glyph.Tiles, () => From(Lang.T("Which app?"), LauncherIndex.AppNames()));
        Pick("File", Glyph.Page, () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = Lang.T("Choose a file or program"), Multiselect = true };
            return dialog.ShowDialog(d) == true ? dialog.FileNames : [];
        });
        Pick("Folder", Glyph.Folder, () =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Lang.T("Choose a folder") };
            return dialog.ShowDialog(d) == true ? [dialog.FolderName] : [];
        });
        Pick("Action", Glyph.Settings, () => From(Lang.T("Which action?"), OwnWords.Offered()));
        d.Body.Children.Add(pick);
        d.Body.Children.Add(read);
        d.AddButton(Lang.T("Cancel"), false);
        var save = d.AddButton(Lang.T("Save"), true, "Button.Accent", true);

        static IEnumerable<string> From(string title, IReadOnlyList<string> list) => Dialogs.Choose(title, "", [.. list]) is var i and >= 0 && i < list.Count ? [list[i]] : [];
        IEnumerable<string> Lines() => steps.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);

        var snapshot = LauncherIndex.Snapshot();
        // Asked in the background and once for each path: a share that is switched off can take many seconds to say so.
        var there = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        FileKind Kind(string path)
        {
            if (there.TryGetValue(path, out var known)) return known;
            there[path] = FileKind.Asking;
            _ = Ask();
            return FileKind.Asking;
            async Task Ask()
            {
                there[path] = await Task.Run(() => System.IO.Directory.Exists(path) ? FileKind.Folder : System.IO.File.Exists(path) ? FileKind.File : FileKind.Missing);
                if (d.IsVisible) Check();
            }
        }
        void Check()
        {
            read.Children.Clear();
            var lines = Lines().ToList();
            var understood = lines.Select(l => OwnWords.Read(l, snapshot)).ToList();
            foreach (var (kind, value) in understood.Take(OwnWords.MostSteps)) read.Children.Add(Line(kind, value, kind == StepKind.File ? Kind(value) : null));
            var wrong = OwnWords.Wrong(name.Text.Trim(), words.Where(w => w != word)) ?? (lines.Count > OwnWords.MostSteps ? Lang.F($"At most {OwnWords.MostSteps} things for one word.") : null);
            if (wrong is not null && name.Text.Length + lines.Count > 0) read.Children.Add(Ui.Text(wrong, "Text.Caption").With(t => t.Margin = new Thickness(0, 4, 0, 0)));
            save.IsEnabled = wrong is null && lines.Count > 0 && understood.All(u => u.Kind != StepKind.Unknown);
        }
        name.TextChanged += (_, _) => Check();
        steps.TextChanged += (_, _) => Check();
        d.Loaded += async (_, _) =>
        {
            name.Focus();
            await LauncherIndex.RefreshApps();        // an app is only known by name once Windows has listed them
            if (d.IsVisible) Check();
        };
        Check();
        if (d.ShowDialog() != true) return false;

        var kept = word ?? new LauncherWord();
        kept.Name = name.Text.Trim();
        kept.Steps = [.. Lines().Select(l => OwnWords.Read(l, snapshot).Value)];
        if (word is null) words.Add(kept);
        Hub.Store.Save();
        return true;
    }

    private enum FileKind { Asking, File, Folder, Missing }

    /// <summary>How one line was understood: a mark, and words that say the same without it.</summary>
    private static UIElement Line(StepKind kind, string value, FileKind? file)
    {
        var (glyph, says) = kind switch
        {
            StepKind.Link => (Glyph.Globe, value.Contains(OwnWords.Slot) ? Lang.T("Opens a site with what you type") : Lang.T("Opens a site")),
            StepKind.File when file is FileKind.Folder => (Glyph.Folder, Lang.T("Opens a folder")),
            StepKind.File => (Glyph.Page, file switch { FileKind.File => Lang.T("Opens a file"), FileKind.Missing => Lang.T("Not there right now"), _ => Lang.T("Looking…") }),
            StepKind.App => (Glyph.Tiles, Lang.T("Starts an app")),
            StepKind.Action => (Glyph.Settings, Lang.T("WinOrbit does it")),
            _ => (Glyph.Warning, Lang.T("Not understood"))
        };
        var row = new Grid { Margin = new Thickness(0, 3, 0, 0), ColumnDefinitions = { new() { Width = new GridLength(24) }, new() { Width = new GridLength(178) }, new() } };
        row.Children.Add(Ui.Icon(glyph, 13).At(0, 0));
        row.Children.Add(Ui.Text(says, "Text.Caption").At(0, 1));
        row.Children.Add(Ui.Text(value, "Text.Caption").With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }).At(0, 2));
        return row;
    }
}
