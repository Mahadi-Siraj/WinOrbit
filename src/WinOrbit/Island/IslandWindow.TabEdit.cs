using System.Windows;
using System.Windows.Controls;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Choosing tabs right on the island: right-click the tab bar (or the island's menu › Choose tabs…) and the tab's
/// content makes way for every tab as a chip. Click one to show or hide it, drag it to move it; the tab bar above
/// changes as you go, so it is its own preview. Done, Esc, clicking a tab or collapsing the island ends it.
/// </summary>
public partial class IslandWindow
{
    private bool _editingTabs;

    private void HookTabEdit()
    {
        TabBar.MouseRightButtonUp += (_, e) => { e.Handled = true; EditTabs(); };
    }

    internal void EditTabs()
    {
        if (!_expanded) Expand(false);
        if (_editingTabs) return;
        _editingTabs = true;

        var room = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0), FontSize = 11 };
        var picker = new TabPicker(true, _ => null);
        picker.Changed += () => { Hub.Store.Save(); Hub.Island.Apply(); Note(); };
        picker.NeedsSetup += _ =>
        {
            Say(Glyph.Info, Lang.T("AI chat has its own setup in Settings"), 3);   // Peek says nothing while the island is open
            App.Current.ShowMain("island");
        };

        var hint = new TextBlock { Text = Lang.T("Click to show or hide · drag to move"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        hint.SetResourceReference(StyleProperty, "Text.Caption");
        room.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        void Note()
        {
            var count = TabChoice.Order().Count(TabChoice.IsOn);
            var r = TabChoice.RoomFor(TabChoice.BarWidth(), count);
            room.Text = $"{count} · {r.ToString().ToLowerInvariant()}";
            room.ToolTip = TabChoice.RoomText(count, r);
        }
        Note();
        var done = new Button { Content = Lang.T("Done"), Padding = new Thickness(14, 3, 14, 3), FontSize = 12, MinHeight = 26 };
        done.SetResourceReference(StyleProperty, "Button.Accent");
        done.Click += (_, _) => ShowTab(_tab);
        System.Windows.Automation.AutomationProperties.SetName(done, Lang.T("Done choosing tabs"));

        var header = new DockPanel { Margin = new Thickness(2, -2, 0, 4) };
        DockPanel.SetDock(done, Dock.Right);
        DockPanel.SetDock(room, Dock.Right);
        header.Children.Add(done);
        header.Children.Add(room);
        header.Children.Add(hint);

        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(header);
        var scroll = new ScrollViewer { Content = picker, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(-3, 0, -3, 0) };
        Grid.SetRow(scroll, 1);
        body.Children.Add(scroll);

        TabEditHost.Child = body;
        TabContent.Visibility = Visibility.Collapsed;
        TabEditHost.Visibility = Visibility.Visible;
        FitControls();   // it needs more room than a Control Centre of a row or two
        Motion.Enter(body, 8, 220);
        picker.Children.OfType<TabChip>().FirstOrDefault()?.Focus();
    }

    /// <summary>Leaves the tab chooser (if open) and brings the tab content back. ShowTab calls this.</summary>
    private void CloseTabEdit()
    {
        if (!_editingTabs) return;
        _editingTabs = false;
        TabEditHost.Visibility = Visibility.Collapsed;
        TabEditHost.Child = null;
        TabContent.Visibility = Visibility.Visible;
        FitControls();
    }
}
