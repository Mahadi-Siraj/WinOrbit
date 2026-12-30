using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Island;

public partial class IslandWindow
{
    // ------------------------------------------------------------------ tabs
    /// <summary>
    /// Tabs with a fixed centrepiece grow it with the open size: the Media artwork (and title) and the Focus ring.
    /// The rest are grids that stretch on their own.
    /// </summary>
    private void FitTabsToSize()
    {
        var (art, title) = MediaArt(ExpandedHeight);
        MArt.Width = MArt.Height = art;
        MArt.CornerRadius = new CornerRadius(Math.Round(art * 0.17));
        MArtRow.Height = new GridLength(art + 4);
        MArtColumn.Width = new GridLength(art + 4);
        MArtGlyph.FontSize = Math.Round(art * 0.31);
        MTitle.FontSize = title;
        MTitle.MaxHeight = Math.Ceiling(title * 1.35 * 2);
        var ring = FocusRing(ExpandedHeight, ExpandedWidth);
        FRingBox.Width = FRingBox.Height = ring;
        FRingColumn.Width = new GridLength(ring + 10);
        FTime.FontSize = Math.Round(ring * 0.21);
        FMode.MaxWidth = Math.Round(ring * 0.74);   // a long timer name ends inside the ring
    }

    /// <summary>Media artwork side and title size for an open height: 96 at the standard size, up to 180 when there's room.</summary>
    internal static (double Art, double Title) MediaArt(double panelHeight)
    {
        var content = panelHeight - 24 - 38 - 10;            // the panel's padding, the tab bar, a little air
        var art = Math.Clamp(Math.Round(content - 128), 96, 180);   // 128: the seek row and the transport row below it
        return (art, art >= 140 ? 20 : art >= 116 ? 18.5 : 17);
    }

    /// <summary>The focus ring's size: 140 at the standard size, growing with the panel (never wider than a third of it). On a narrow one it makes room for the buttons beside it.</summary>
    internal static double FocusRing(double panelHeight, double panelWidth) =>
        Math.Min(Math.Clamp(Math.Round(panelHeight - 24 - 38 - 88), 140, Math.Max(140, Math.Round(panelWidth / 3))), Math.Max(90, panelWidth - 296));   // 296: the sounds and the space around them

    /// <summary>Every tab there is, in its usual order (Settings › Island layout lists them).</summary>
    internal static IReadOnlyList<(string Id, string Glyph, string Name)> TabList => AllTabs;

    /// <summary>Settings › Island layout: open (or keep open) so a size change shows right away.</summary>
    public void PreviewSize()
    {
        if (!_expanded) Expand(false);
        else ArmCollapse();
    }

    private static readonly (string Id, string Glyph, string Name)[] AllTabs =
    {
        ("media", Glyph.Music, Lang.T("Media")), ("system", Glyph.Chip, Lang.T("System")), ("controls", Glyph.Settings, Lang.T("Control Centre")),
        ("focus", Glyph.Stopwatch, Lang.T("Focus timer")), ("calendar", Glyph.Calendar, Lang.T("Calendar")), ("day", GlyphDay, Lang.T("Day")), ("weather", Glyph.Cloud, Lang.T("Weather")), ("notes", Glyph.Note, Lang.T("Notes")),
        ("clipboard", Glyph.Copy, Lang.T("Clipboard")), ("shelf", GlyphShelf, Lang.T("File shelf")), ("agents", GlyphAgents, Lang.T("Coding agents")), ("usage", GlyphUsage, Lang.T("AI usage")), ("notifications", GlyphBell, Lang.T("Notifications")), ("ai", GlyphAi, Lang.T("AI chat")), ("wallpaper", GlyphWallpaper, Lang.T("Wallpaper"))
    };

    private List<string> ActiveTabs()
    {
        // Tabs added in later versions appear once for existing users; after that their choice is respected.
        if (S.ModulesVersion < 1)
        {
            foreach (var id in new[] { "clipboard", "shelf" }) if (!S.Modules.Contains(id)) S.Modules.Add(id);
            S.ModulesVersion = 1;
            Hub.Store.Save();
        }
        if (S.ModulesVersion < 2)
        {
            if (S.AutoCollapseSeconds == 8) S.AutoCollapseSeconds = 6;   // the old default felt long
            S.ModulesVersion = 2;
            Hub.Store.Save();
        }
        if (S.ModulesVersion < 3)
        {
            if (!S.Modules.Contains("weather")) S.Modules.Add("weather");
            S.ModulesVersion = 3;
            Hub.Store.Save();
        }
        // The Agents tab exists only while coding agents are on (its own switch, off by default).
        var list = AllTabs.Select(t => t.Id).Where(id => id switch { "agents" => S.CodingAgents, "usage" => S.AiUsage, "notifications" => S.Notifications, "ai" => Hub.Settings.Ai.Enabled, _ => S.Modules.Contains(id) }).ToList();
        if (list.Count == 0) list.Add("media");
        return Ordered(list, S.TabOrder);
    }

    /// <summary>Tabs in the order you set (Settings › Dynamic Island › Tabs); any not in that list keep their usual place after.</summary>
    internal static List<string> Ordered(List<string> tabs, IReadOnlyList<string> order)
    {
        int Rank(string id) { var i = -1; for (var k = 0; k < order.Count; k++) if (order[k] == id) { i = k; break; } return i < 0 ? int.MaxValue : i; }
        return tabs.Select((id, i) => (id, i)).OrderBy(t => Rank(t.id)).ThenBy(t => t.i).Select(t => t.id).ToList();
    }

    private void BuildTabs()
    {
        Tabs.Children.Clear();
        var active = ActiveTabs();
        if (!active.Contains(_tab)) _tab = active[0];
        // Each button narrows as modules are added so the bar always clears the buttons on its right.
        CentreButton.Visibility = OffCentre ? Visibility.Visible : Visibility.Collapsed;
        var (pad, iconSize) = TabFit(ExpandedWidth - (OffCentre ? 164 : 134), active.Count);
        foreach (var t in active.Select(id => AllTabs.First(a => a.Id == id)))
        {
            var rb = new RadioButton { GroupName = "IslandTabs" + GetHashCode(), Tag = t.Id, Padding = new Thickness(pad, 6, pad, 6), IsChecked = t.Id == _tab };
            rb.SetResourceReference(StyleProperty, "Segment");
            System.Windows.Automation.AutomationProperties.SetName(rb, t.Name);
            var icon = new TextBlock { Text = t.Glyph, FontSize = iconSize, FontFamily = (FontFamily)FindResource("F.Icons") };
            rb.Content = icon;
            rb.Checked += (_, _) => { if (!_loadingUi) ShowTab((string)rb.Tag); };
            rb.Click += (_, _) => { if (_editingTabs) ShowTab((string)rb.Tag); };   // clicking a tab while choosing tabs ends it
            rb.ToolTip = Lang.F($"{t.Name} · right-click to choose tabs");
            Tabs.Children.Add(rb);
        }
    }

    /// <summary>
    /// Side padding and icon size for <paramref name="count"/> tab buttons in <paramref name="available"/> px, so the
    /// row never runs under the pin, settings and collapse buttons. A button is its icon (about as wide as its font
    /// size), its padding on both sides and the style's 2 px margin on both sides. Roomy first; then tighter padding;
    /// then smaller icons (never below 11 px).
    /// </summary>
    internal static (double Pad, double IconSize) TabFit(double available, int count)
    {
        if (count <= 0) return (11, 14);
        var each = available / count;
        foreach (var size in new[] { 14.0, 13, 12, 11 })
        {
            var pad = Math.Floor((each - size - 4) / 2);
            if (pad >= 3 || size == 11) return (Math.Clamp(pad, 1, 11), size);
        }
        return (1, 11);
    }

    private void Frost() => Motion.To(PillFrost, OpacityProperty, _expanded && _tab == "controls" ? 1 : 0, 240);

    private void ShowTab(string id)
    {
        CloseTabEdit();
        CloseControlEdit();
        if (_expanded && HeightFor(id) != HeightFor(_tab))
        {
            Expanded.Height = HeightFor(id) - 24;
            Springs.To(Pill, HeightProperty, HeightFor(id), Feel.FitResponse, Feel.FitDamping);
        }
        _tab = id;
        if (id != "media") LandCover();   // the cover only flies to the player: on any other page it would hang over the buttons
        UpdateArtWash();
        Frost();
        GearButton.Content = id == "controls" ? Glyph.Edit : Glyph.Settings;
        GearButton.ToolTip = id == "controls" ? Lang.T("Edit the Control Centre") : Lang.T("Island settings");
        System.Windows.Automation.AutomationProperties.SetName(GearButton, (string)GearButton.ToolTip);
        _loadingUi = true;
        foreach (var rb in Tabs.Children.OfType<RadioButton>()) rb.IsChecked = (string)rb.Tag == id;
        _loadingUi = false;
        TabMedia.Visibility = id == "media" ? Visibility.Visible : Visibility.Collapsed;
        TabSystem.Visibility = id == "system" ? Visibility.Visible : Visibility.Collapsed;
        TabControls.Visibility = id == "controls" ? Visibility.Visible : Visibility.Collapsed;
        TabFocus.Visibility = id == "focus" ? Visibility.Visible : Visibility.Collapsed;
        TabCalendar.Visibility = id == "calendar" ? Visibility.Visible : Visibility.Collapsed;
        TabWeather.Visibility = id == "weather" ? Visibility.Visible : Visibility.Collapsed;
        TabNotes.Visibility = id == "notes" ? Visibility.Visible : Visibility.Collapsed;
        TabClipboard.Visibility = id == "clipboard" ? Visibility.Visible : Visibility.Collapsed;
        TabShelf.Visibility = id == "shelf" ? Visibility.Visible : Visibility.Collapsed;
        TabAgents.Visibility = id == "agents" ? Visibility.Visible : Visibility.Collapsed;
        TabDay.Visibility = id == "day" ? Visibility.Visible : Visibility.Collapsed;
        TabUsage.Visibility = id == "usage" ? Visibility.Visible : Visibility.Collapsed;
        TabWallpaper.Visibility = id == "wallpaper" ? Visibility.Visible : Visibility.Collapsed;
        TabNotifications.Visibility = id == "notifications" ? Visibility.Visible : Visibility.Collapsed;
        TabAi.Visibility = id == "ai" ? Visibility.Visible : Visibility.Collapsed;
        var view = id switch { "media" => (FrameworkElement)TabMedia, "system" => TabSystem, "controls" => TabControls, "focus" => TabFocus, "calendar" => TabCalendar, "weather" => TabWeather, "clipboard" => TabClipboard, "shelf" => TabShelf, "agents" => TabAgents, "usage" => TabUsage, "day" => TabDay, "notifications" => TabNotifications, "ai" => TabAi, "wallpaper" => TabWallpaper, _ => TabNotes };
        Motion.Enter(view, 8, 220);
        _mediaTick.Stop();
        UpdateMonitorSubscription();
        switch (id)
        {
            case "media": UpdateMedia(); LoadVolume(); break;
            case "controls": RefreshControls(); IntroQuick(); break;
            case "focus": UpdateFocus(); FWeek.Rise(); break;
            case "calendar": _calDay = DateTime.Today; CalAddHint.Text = AddHint; CalView.Select(_calDay); UpdateCalendar(); break;
            case "weather": ShowWeather(); break;
            case "clipboard": RenderClipboard(); break;
            case "shelf": RenderShelf(); break;
            case "agents": RenderAgents(); break;
            case "usage": (_usageRing, _usageGrown) = (null, null); RenderUsage(); break;
            case "notifications": Hub.Island.Notes.Refresh(); RenderNotifications(); break;
            case "ai": RenderChat(); break;
            case "wallpaper": RenderWallpaper(); break;
            case "notes":
                _loadingUi = true;
                NotesBox.Text = Hub.Store.Data.Notes.TryGetValue(UserData.IslandNoteKey, out var n) ? n : "";
                NotesHint.Visibility = NotesBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                _loadingUi = false;
                break;
        }
    }

    /// <summary>The system sampler runs only while something on the island actually displays it.</summary>
    private void UpdateMonitorSubscription()
    {
        var need = (_expanded && _tab == "system") || (CSys.Visibility == Visibility.Visible && !_expanded && !_autoHidden && IsVisible);
        if (need && _monitorSub is null) _monitorSub = Hub.Monitor.Subscribe(OnSample);
        else if (!need && _monitorSub is not null) { _monitorSub.Dispose(); _monitorSub = null; }
        UpdateUsageLife();
        UpdateDayLife();
        if (!WallpaperTabLive) ReleaseWallpaperThumbs();   // thumbnails live only while the tab shows
    }
}
