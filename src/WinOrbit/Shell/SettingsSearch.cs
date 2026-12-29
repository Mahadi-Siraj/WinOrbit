using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using WinOrbit.Design;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinOrbit.Core;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Shell;

public sealed record SettingHit(string PageId, string PageName, string Label, string Description, double Score)
{
    /// <summary>The launcher may flip it in its list.</summary>
    internal PlainSwitch? Switch => PlainSwitches.Find(PageId, Label);
}

/// <summary>
/// Settings search, for the box in Settings and for sentences in the launcher: builds each page once, off screen, and
/// collects every titled section and row (they carry a <see cref="Kit.SearchTag"/>), so the index always matches what the
/// pages really contain. Only the words are kept, never the page. Selecting a hit opens the page, scrolls to the row and
/// briefly highlights it.
/// </summary>
public static class SettingsSearch
{
    private sealed record Entry(string PageId, string PageName, string Label, string Description, bool HasSwitch, bool Section)
    {
        // Index once. The scorer no longer joins these strings for every row on every keystroke.
        internal string Keywords { get; } = Description + " " + PageName + (Lang.IsEnglish ? "" : " " + Label);
        /// <summary>What the row says on screen; <see cref="Label"/> stays English, because the row is found by it.</summary>
        internal string Shown { get; } = Lang.T(Label);
        internal string Extra { get; } = PlainWords.ExtraFor(PageId, Label);
    }

    private static readonly List<Entry> _index = [];
    private static readonly HashSet<string> _learned = [];
    internal static bool Learned { get; private set; }

    /// <summary>
    /// Reads one more page, and says whether that was the last. Building every page at once would hold up typing, so the
    /// launcher does one at a time, in a pause. The page itself is not kept.
    /// </summary>
    internal static bool LearnPage()
    {
        if (Learned) return true;
        var next = MainWindow.SearchablePages().FirstOrDefault(p => p.Id != "home" && !_learned.Contains(p.Id));
        if (next.Create is null) return Learned = true;
        _learned.Add(next.Id);   // also when it fails, or it would be tried for ever
        try
        {
            var page = next.Create();
            page.EnsureBuilt();
            var rows = Walk(page).Where(e => e.Tag is Kit.SearchTag t && !string.IsNullOrWhiteSpace(t.Label)).Select(e =>
            {
                var tag = (Kit.SearchTag)e.Tag;
                return new Entry(next.Id, Lang.T(next.Name), tag.Label, tag.Description, e is Grid g && g.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().Any(), e is not Grid);
            }).Distinct().ToList();
            _index.AddRange(rows);
        }
        catch (Exception ex) { Log.Warn($"Settings index: page {next.Id}: {ex.Message}"); }
        return false;
    }

    /// <summary>What there is to find has changed: the pages are read again, one at a time, when somebody types.</summary>
    internal static void Forget()
    {
        _index.Clear();
        _learned.Clear();
        Learned = false;
    }

    internal static bool Has(string pageId, string label) => _index.Any(e => e.PageId == pageId && e.Label == label);

    internal static IEnumerable<FrameworkElement> Walk(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is FrameworkElement fe) yield return fe;
            foreach (var d in Walk(child)) yield return d;
        }
    }

    public static List<SettingHit> Find(string query, int max = 8)
    {
        var q = query.Trim();
        if (q.Length < 2) return new();
        while (!LearnPage()) { }
        var hits = new List<SettingHit>();
        foreach (var entry in _index)
        {
            double score = Launcher.LauncherIndex.Match(q, entry.Shown, entry.Keywords);
            if (score <= 0 && entry.Description.Contains(q, StringComparison.OrdinalIgnoreCase)) score = 150;
            if (score > 0) hits.Add(new(entry.PageId, entry.PageName, entry.Label, entry.Description, score));
        }
        var found = hits.OrderByDescending(h => h.Score).ThenBy(h => h.Label.Length).Take(max).ToList();
        if (found.Count < max)
            found.AddRange(Phrase(q, max).Where(p => !found.Any(f => f.PageId == p.PageId && f.Label == p.Label)).Take(max - found.Count).ToList());
        return found;
    }

    /// <summary>The settings a sentence of two or more plain words is about. Nothing until the pages have been read (<see cref="LearnPage"/>).</summary>
    internal static List<SettingHit> Phrase(string text, int max)
    {
        if (!Learned || PlainWords.Read(text) is not { } sentence) return [];
        var hits = _index
            .Select(e => new SettingHit(e.PageId, e.PageName, e.Label, e.Description, PlainWords.Score(sentence, e.Label, e.Extra, e.PageName, e.Description, e.HasSwitch, e.Section)))
            .Where(h => h.Score > 0).OrderByDescending(h => h.Score).ThenBy(h => h.Label.Length).DistinctBy(h => (h.PageId, h.Label)).ToList();
        // Master mode repeats some of the island's own settings: one row for each is enough.
        return hits.Where(h => h.PageId != "master" || !hits.Any(o => o.PageId == "island" && o.Label == h.Label)).Take(max).ToList();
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
        var duration = !Motion.Still ? 1.2 * Motion.TimeScale : 0;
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
