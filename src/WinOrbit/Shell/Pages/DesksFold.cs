using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Launcher;
using WinOrbit.Services;

namespace WinOrbit.Shell.Pages;

public sealed partial class SettingsPage
{
    /// <summary>Settings › Desks: a picture of each one. Pressing the picture puts its windows back.</summary>
    private UIElement DesksFold()
    {
        var desks = Hub.Settings.General.Desks;
        void Keep() { Hub.Store.Save(); Rebuild(); }

        var rows = new List<UIElement>();
        if (desks.Count > 0)
        {
            var wall = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            foreach (var desk in desks) wall.Children.Add(DeskCard(desk, desks, Keep));
            rows.Add(wall);
        }
        rows.Add(Kit.Row("Save where your windows are", "Every window you can see now, with its app, place and size. Minimised windows are left out.", Kit.Btn("Save this desk", () =>
        {
            if (Dialogs.Prompt("Save this desk", "Its name, for “desk study” in the launcher", DeskCommand.FreeName(desks), "Save")?.Trim() is not { } name) return;
            if (WindowPlaces.Wrong(name) is { } wrong) { Dialogs.Message("That name won't do", wrong); return; }
            if (desks.Any(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) && !Dialogs.Confirm(Lang.F($"Save over “{name}”?"), "The places it holds now are replaced.", "Save over it")) return;
            if (DeskCommand.Save(name)) Rebuild();
        }, Glyph.Add), false));

        return Kit.Fold(Glyph.Tiles, "Desks", desks.Count == 0 ? "Put a whole set of windows back where they were." : string.Join(" · ", desks.Take(6).Select(d => d.Name)),
            "Type “save desk study” in the launcher once. Later “desk study” opens the apps that are missing and puts every window back. Only apps and places are kept, never what was open in them.", Kit.FoldState.None, [.. rows]);
    }

    private static FrameworkElement DeskCard(SavedDesk desk, List<SavedDesk> desks, Action keep)
    {
        var run = new WindowPlaces.Run(desk) { Over = true };
        Array.Fill(run.Landed, true);
        var open = new Button { Content = new DeskMap(run, 184, 104), Padding = new Thickness(6), Height = double.NaN, ToolTip = Lang.T("Put these windows back"), HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(open, Lang.F($"Open desk {desk.Name}: {DeskCommand.Says(desk)}"));
        open.Click += (_, _) => DeskCommand.Open(desk);

        var name = Ui.Text(desk.Name, "Text.Body", 14, FontWeights.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextWrapping = TextWrapping.NoWrap;
        name.VerticalAlignment = VerticalAlignment.Center;
        var line = new Grid { Margin = new Thickness(6, 4, 0, 0) };
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(name);
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        tools.Children.Add(Ui.IconButton(Glyph.Edit, Lang.F($"Rename {desk.Name}"), () =>
        {
            if (Dialogs.Prompt("Rename this desk", "Its name in the launcher", desk.Name, "Rename")?.Trim() is not { } to || to == desk.Name) return;
            var wrong = WindowPlaces.Wrong(to) ?? (desks.Any(d => d != desk && d.Name.Equals(to, StringComparison.OrdinalIgnoreCase)) ? Lang.T("Another desk has that name.") : null);
            if (wrong is not null) { Dialogs.Message("That name won't do", wrong); return; }
            desk.Name = to;
            keep();
        }));
        tools.Children.Add(Ui.IconButton(Glyph.Delete, Lang.F($"Remove {desk.Name}"), () =>
        {
            if (!Dialogs.Confirm(Lang.F($"Remove “{desk.Name}”?"), "Only the saved places go. Your apps and windows stay as they are.", "Remove")) return;
            desks.Remove(desk);
            keep();
        }));
        line.Children.Add(tools.At(0, 1));

        var says = Ui.Text(DeskCommand.Says(desk), "Text.Caption", 11.5);
        says.TextTrimming = TextTrimming.CharacterEllipsis;
        says.TextWrapping = TextWrapping.NoWrap;
        says.Margin = new Thickness(6, 0, 0, 0);
        var card = new StackPanel { Width = 198, Margin = new Thickness(0, 0, 14, 12) };
        card.Children.Add(open);
        card.Children.Add(line);
        card.Children.Add(says);
        return card;
    }
}
