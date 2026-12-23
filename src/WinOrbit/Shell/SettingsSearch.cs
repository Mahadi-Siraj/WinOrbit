using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using WinOrbit.Design;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinOrbit.Core;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Shell;

public sealed record SettingHit(string PageId, string PageName, string Label, string Description, double Score);

/// <summary>
/// Settings search: builds each page once, off screen, and collects every titled section and row (they carry a
/// <see cref="Kit.SearchTag"/>), so the index always matches what the pages really contain. Selecting a hit
/// opens the page, scrolls to the row and briefly highlights it.
/// </summary>
public static class SettingsSearch
{
    private sealed record Entry(string PageId, string PageName, string Label, string Description)
    {
        // Index once. The scorer no longer joins these strings for every row on every keystroke.
        internal string Keywords { get; } = Description + " " + PageName;
    }

    private static List<Entry>? _index;

    private static List<Entry> Index(IEnumerable<(string Id, string Name, Func<PageBase> Create)> pages)
    {
        if (_index is not null) return _index;
        var list = new List<Entry>();
        foreach (var (id, name, create) in pages)
        {
            if (id == "home") continue;
            try
            {
                var page = create();
                page.EnsureBuilt();
                foreach (var tag in Walk(page).Select(e => e.Tag).OfType<Kit.SearchTag>())
                    if (!string.IsNullOrWhiteSpace(tag.Label)) list.Add(new(id, name, tag.Label, tag.Description));
            }
            catch (Exception ex) { Log.Warn($"Settings index: page {id}: {ex.Message}"); }
        }
        return _index = list.Distinct().ToList();
    }

    internal static IEnumerable<FrameworkElement> Walk(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is FrameworkElement fe) yield return fe;
            foreach (var d in Walk(child)) yield return d;
        }
    }

    public static List<SettingHit> Find(string query, IEnumerable<(string Id, string Name, Func<PageBase> Create)> pages, int max = 8)
    {
        var q = query.Trim();
        if (q.Length < 2) return new();
        var hits = new List<SettingHit>();
        foreach (var entry in Index(pages))
        {
            double score = Launcher.LauncherIndex.Match(q, entry.Label, entry.Keywords);
            if (score <= 0 && entry.Description.Contains(q, StringComparison.OrdinalIgnoreCase)) score = 150;
            if (score > 0) hits.Add(new(entry.PageId, entry.PageName, entry.Label, entry.Description, score));
        }
        return hits.OrderByDescending(h => h.Score).ThenBy(h => h.Label.Length).Take(max).ToList();
    }

    /// <summary>Stay within this row and skip hidden sections, disabled actions and decorative elements.</summary>
    internal static Control? FocusTarget(FrameworkElement root)
    {
        if (root.Visibility != Visibility.Visible || !root.IsEnabled) return null;
        if (root is Control { Focusable: true, IsTabStop: true } control) return control;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<FrameworkElement>())
            if (FocusTarget(child) is { } found) return found;
        return null;
    }

    /// <summary>Scroll the row with this label into view and flash it.</summary>
    public static void Reveal(FrameworkElement page, string label, bool focus = false)
    {
        var target = Walk(page).FirstOrDefault(e => e.Tag is Kit.SearchTag t && t.Label == label);
        if (target is null) return;
        // With simple settings, an advanced row is hidden: show that one (and the section it sits in) on its own.
        // A row inside a closed group can't be focused or scrolled to until every group around it is open.
        for (DependencyObject? d = target; d is not null && d != page; d = LogicalTreeHelper.GetParent(d))
        {
            if (d is UIElement u && Kit.GetAdvanced(u) && u.Visibility != Visibility.Visible) u.Visibility = Visibility.Visible;
            if (d is Expander { IsExpanded: false } group) group.IsExpanded = true;
        }
        if (target is Border { Child: Expander own }) own.IsExpanded = true;
        target.UpdateLayout();
        if (focus) FocusTarget(target)?.Focus();
        target.BringIntoView(new Rect(0, -40, target.ActualWidth, target.ActualHeight + 80));
        if (AdornerLayer.GetAdornerLayer(target) is not { } layer) return;
        // Never overwrite a section's theme bindings or alter its measured size.
        foreach (var previous in (layer.GetAdorners(target) ?? []).OfType<SearchHighlight>())
            layer.Remove(previous);
        var highlight = new SearchHighlight(target);
        layer.Add(highlight);
        var duration = Motion.Intensity > 0.01 ? 1.2 : 0;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(duration))
        {
            BeginTime = TimeSpan.FromSeconds(duration > 0 ? 0.7 : 1.9)
        };
        fade.Completed += (_, _) => layer.Remove(highlight);
        highlight.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private sealed class SearchHighlight : Adorner
    {
        internal SearchHighlight(UIElement target) : base(target) => IsHitTestVisible = false;
        protected override void OnRender(DrawingContext dc)
        {
            var bounds = new Rect(AdornedElement.RenderSize);
            if (bounds.Width < 4 || bounds.Height < 4) return;
            bounds.Inflate(-1, -1);
            var accent = ((FrameworkElement)AdornedElement).TryFindResource("T.Accent") as Brush ?? SystemColors.HighlightBrush;
            dc.DrawRoundedRectangle(null, new Pen(accent, 2), bounds, 12, 12);
        }
    }
}
