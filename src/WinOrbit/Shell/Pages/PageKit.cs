using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WinOrbit.Design;
using WinOrbit.Wallpaper;

namespace WinOrbit.Shell.Pages;

/// <summary>Base for every page in the main window. Enter/Leave bracket any live work so hidden pages cost nothing.</summary>
public abstract class PageBase : StackPanel
{
    public abstract string Title { get; }
    public virtual string Subtitle => "";
    public MainWindow? Owner { get; set; }
    /// <summary>Stays in view above the page while it scrolls (a live preview). Empty on most pages.</summary>
    internal ContentControl Pinned { get; } = new() { Focusable = false };
    private readonly List<Action> _unsubscribe = new();
    private bool _built, _entered;

    protected PageBase() { }

    // The search index needs labels, never timers, preview subscriptions or filesystem watchers.
    internal void EnsureBuilt()
    {
        if (_built) return;
        BuildAll();
        _built = true;
    }

    public void Enter()
    {
        if (_entered) return;
        EnsureBuilt();
        _entered = true;
        try { OnEnter(); }
        catch { Leave(); throw; }
    }

    private void BuildAll()
    {
        Build();
        // Simple settings: say what's hidden on this page and offer to show it, instead of leaving people to wonder.
        var hidden = Kit.HiddenAdvanced(this);
        if (hidden > 0 && Hub.Ready && !Hub.Settings.General.Advanced)
            Children.Add(Kit.Notice(Glyph.Settings, "Simple settings", (hidden == 1 ? Lang.F($"{hidden} more advanced setting is hidden on this page. Search still finds every setting.") : Lang.F($"{hidden} more advanced settings are hidden on this page. Search still finds every setting.")), "T.Accent",
                Kit.Btn("Show advanced settings", () => Kit.SetAdvanced(true, Owner))));
    }

    public void Leave()
    {
        if (!_entered) return;
        _entered = false;
        // One failed subscription must not leave the rest of the page running in the background.
        foreach (var release in _unsubscribe)
            try { release(); }
            catch (Exception ex) { Core.Log.WarnOnce($"Releasing {GetType().Name} subscription", ex); }
        _unsubscribe.Clear();
        try { OnLeave(); }
        catch (Exception ex) { Core.Log.WarnOnce($"Leaving {GetType().Name}", ex); }
    }

    protected abstract void Build();
    protected virtual void OnEnter() { }
    protected virtual void OnLeave() { }
    public virtual void OnKey(KeyEventArgs e) { }

    /// <summary>Keep a subscription only while the page is visible.</summary>
    protected void Live(IDisposable d) => _unsubscribe.Add(d.Dispose);
    protected void Live(Action subscribe, Action unsubscribe) { subscribe(); _unsubscribe.Add(unsubscribe); }

    protected void Rebuild() => Kit.KeepFocus(this, () => { Children.Clear(); BuildAll(); });
}

/// <summary>Composable building blocks for settings pages.</summary>
public static class Kit
{
    /// <summary>Marks a setting row or section so Settings search can find it and jump to it.</summary>
    public sealed record SearchTag(string Label, string Description);

    /// <summary>
    /// Draws something again and puts the keyboard back where it was: on the control with the same name, and the same place
    /// among those that share it.
    /// </summary>
    internal static void KeepFocus(Panel panel, Action redraw)
    {
        static string Name(DependencyObject d) => System.Windows.Automation.AutomationProperties.GetName(d) is { Length: > 0 } n ? n : (d as ContentControl)?.Content as string ?? "";
        var was = panel.IsKeyboardFocusWithin ? Keyboard.FocusedElement as Control : null;
        var name = was is null ? "" : Name(was);
        List<Control> Alike() => [.. SettingsSearch.Walk(panel).OfType<Control>().Where(c => c.Focusable && Name(c) == name)];
        var at = name.Length > 0 ? Alike().IndexOf(was!) : -1;
        redraw();
        if (at >= 0 && Alike() is { Count: > 0 } now) now[Math.Min(at, now.Count - 1)].Focus();
    }

    // ---- simple and advanced settings ----
    public static readonly DependencyProperty AdvancedProperty = DependencyProperty.RegisterAttached("Advanced", typeof(bool), typeof(Kit), new PropertyMetadata(false));
    public static bool GetAdvanced(DependencyObject d) => (bool)d.GetValue(AdvancedProperty);

    /// <summary>Marks a section or row as advanced: hidden until Settings › Show advanced settings is on (search still finds it).</summary>
    public static T Adv<T>(T element) where T : UIElement
    {
        element.SetValue(AdvancedProperty, true);
        if (Hub.Ready && !Hub.Settings.General.Advanced) element.Visibility = Visibility.Collapsed;
        return element;
    }

    /// <summary>How many advanced sections and rows a page is hiding (one count for a hidden section, not for each row in it).</summary>
    internal static int HiddenAdvanced(DependencyObject root)
    {
        var n = 0;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is UIElement u && GetAdvanced(u) && u.Visibility != Visibility.Visible) { n++; continue; }
            n += HiddenAdvanced(child);
        }
        return n;
    }

    /// <summary>Switch between simple and advanced settings and redraw the window to match.</summary>
    public static void SetAdvanced(bool on, MainWindow? window)
    {
        Hub.Settings.General.ShowAdvanced = on;
        Hub.Store.Save();
        window?.UpdateOptionalPages();
        window?.Reload();
    }

    /// <summary>A titled card containing rows.</summary>
    public static Border Section(string title, string? description, params UIElement[] content)
    {
        var card = new Border { Margin = new Thickness(0, 0, 0, 16), Tag = string.IsNullOrEmpty(title) ? null : new SearchTag(title, description ?? "") };
        card.SetResourceReference(FrameworkElement.StyleProperty, "Card");
        card.Padding = new Thickness(22, 18, 22, 10);
        var stack = new StackPanel();
        if (!string.IsNullOrEmpty(title)) stack.Children.Add(Ui.Text(Lang.T(title), "Text.Sub"));
        if (!string.IsNullOrEmpty(description)) stack.Children.Add(Ui.Text(Lang.T(description), "Text.Caption", 12.5).With(t => t.Margin = new Thickness(0, 3, 0, 0)));
        if (!string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(description)) stack.Children.Add(new Border { Height = 8 });
        foreach (var c in content) stack.Children.Add(c);
        card.Child = stack;
        return card;
    }

    private static readonly Regex SentenceEnd = new(@"(?<!e\.g)(?<!i\.e)[.!?][""”)]* +(?=[A-Z“\\(""])", RegexOptions.Compiled);
    private static readonly Regex GoesOnline = new(@"\b(internet|online|network|sends?|sent|nothing leaves|effect)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    internal const int ShortEnough = 110;

    /// <summary>
    /// What a long explanation shows before "More": its first sentence, and every sentence about what goes online, which
    /// is never tucked away. Null when all of it should show.
    /// </summary>
    internal static string? Shortened(string text)
    {
        if (text.Length <= ShortEnough) return null;
        var parts = new List<string>();
        var from = 0;
        foreach (Match m in SentenceEnd.Matches(text))
        {
            parts.Add(text[from..(m.Index + m.Length)].TrimEnd());
            from = m.Index + m.Length;
        }
        parts.Add(text[from..]);
        var shown = string.Join(" ", parts.Where((p, i) => i == 0 || GoesOnline.IsMatch(p)));
        return text.Length - shown.Length < 25 ? null : shown;
    }

    /// <summary>
    /// The sentences about going online are found by English words, so in another language an explanation that has one
    /// (or that isn't a plain text from the language file) is always shown whole.
    /// </summary>
    private static bool MayShorten(string english, string brief) =>
        Lang.IsEnglish || (Lang.Knows(english) && !GoesOnline.IsMatch(english) && brief.Length > 0);

    /// <summary>An explanation in one line, with the rest a click away. <paramref name="what"/> names it for a screen reader.</summary>
    internal static TextBlock About(string what, string text)
    {
        var english = text;
        text = Lang.T(text);
        what = Lang.T(what);
        if (Shortened(text) is not { } brief || !MayShorten(english, brief)) return Ui.Text(text, "Text.Caption", 12);
        var block = Ui.Text("", "Text.Caption", 12);
        var words = new Run(brief + " ");
        var say = new Run(Lang.T("More"));
        var link = new Hyperlink(say) { Focusable = true };
        link.SetResourceReference(TextElement.ForegroundProperty, "T.Text");
        System.Windows.Automation.AutomationProperties.SetName(link, Lang.F($"More about {what}"));
        var open = false;
        link.Click += (_, _) =>
        {
            open = !open;
            words.Text = (open ? text : brief) + " ";
            say.Text = open ? Lang.T("Less") : Lang.T("More");
            System.Windows.Automation.AutomationProperties.SetName(link, Lang.F($"{say.Text} about {what}"));
        };
        block.Inlines.Clear();
        block.Inlines.Add(words);
        block.Inlines.Add(link);
        return block;
    }

    /// <summary>A fold that is open the first time its page is seen.</summary>
    internal static Border Open(Border fold)
    {
        if (fold.Child is Expander e && fold.Tag is SearchTag tag && !Opened.ContainsKey(tag.Label)) e.IsExpanded = true;
        return fold;
    }

    /// <summary>What the header of a <see cref="Fold"/> says about the switches inside: nothing, how many are on, or whether the first one is.</summary>
    internal enum FoldState { None, Count, First }

    /// <summary>The groups the user opened or closed, until WinOrbit closes: a page that is drawn again looks the same.</summary>
    internal static readonly Dictionary<string, bool> Opened = [];

    /// <summary>
    /// A section that is one line until it is opened, so a long page reads like a table of contents. Search opens it too.
    /// </summary>
    /// <param name="about">One short line, always visible.</param>
    /// <param name="details">Anything longer, inside.</param>
    internal static Border Fold(string glyph, string title, string about, string? details, FoldState state, params UIElement[] content)
    {
        var head = Ui.Grid("auto,*,auto");
        head.Margin = new Thickness(0, 9, 0, 9);
        head.Children.Add(Ui.Icon(glyph, 18, SettingsColours.Icon(glyph)).With(t => { t.Width = 22; t.Margin = new Thickness(2, 0, 14, 0); }));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Ui.Text(Lang.T(title), "Text.Body", 14.5, FontWeights.SemiBold));
        words.Children.Add(Ui.Text(Lang.T(about), "Text.Caption", 12).With(t => t.Margin = new Thickness(0, 1, 0, 0)));
        head.Children.Add(words.At(0, 1));

        var stack = new StackPanel();
        if (!string.IsNullOrEmpty(details)) stack.Children.Add(About(title, details).With(t => t.Margin = new Thickness(0, 2, 0, 10)));
        foreach (var c in content)
        {
            stack.Children.Add(c);
            // Most folds end with a row called Preview. Search has to tell them apart.
            if (c is FrameworkElement { Tag: SearchTag { Label: "Preview" } tag } row) row.Tag = tag with { Label = "Preview: " + title };
        }
        var fold = new Expander { Header = head, Content = stack };
        System.Windows.Automation.AutomationProperties.SetName(fold, Lang.T(title));
        System.Windows.Automation.AutomationProperties.SetHelpText(fold, Lang.T(about));
        Remember(fold, title);

        (Grid Row, ToggleButton Switch)[] switches = state == FoldState.None ? [] : [.. content.OfType<Grid>()
            .SelectMany(row => row.Children.OfType<ToggleButton>().Select(s => (row, s))).Take(state == FoldState.First ? 1 : int.MaxValue)];
        if (switches.Length > 0)
        {
            var now = Ui.Text("", "Text.Caption", 12).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(14, 0, 2, 0); });
            void Say()
            {
                // Simple settings hides some rows, and search can show one of them later.
                var shown = switches.Where(s => state == FoldState.First || s.Row.Visibility == Visibility.Visible).ToList();
                now.Text = FoldText(shown.Count(s => s.Switch.IsChecked == true), shown.Count);
            }
            Say();
            foreach (var (row, s) in switches)
            {
                s.Checked += (_, _) => Say();
                s.Unchecked += (_, _) => Say();
                row.IsVisibleChanged += (_, _) => Say();
            }
            head.Children.Add(now.At(0, 2));
        }

        var card = Card(fold, new Thickness(18, 2, 20, 2));
        card.Margin = new Thickness(0, 0, 0, 8);
        card.Tag = new SearchTag(title, about + " " + details);
        return card;
    }

    internal static string FoldText(int on, int all) => all == 0 ? "" : all == 1 ? on == 1 ? Lang.T("On") : Lang.T("Off") : on == 0 ? Lang.T("All off") : Lang.F($"{on} of {all} on");

    /// <summary>The name over several folds.</summary>
    internal static TextBlock Heading(string text)
    {
        var t = Ui.Text(Lang.T(text), "Text.Sub").With(t => t.Margin = new Thickness(4, 18, 0, 10));
        System.Windows.Automation.AutomationProperties.SetHeadingLevel(t, System.Windows.Automation.AutomationHeadingLevel.Level2);
        return t;
    }

    private static void Remember(Expander group, string key)
    {
        group.IsExpanded = Opened.GetValueOrDefault(key);
        // Both events also come up from groups inside this one.
        group.Expanded += (_, e) => { if (e.OriginalSource == group) Opened[key] = true; };
        group.Collapsed += (_, e) => { if (e.OriginalSource == group) Opened[key] = false; };
    }

    public static Border Card(UIElement content, Thickness? padding = null)
    {
        var card = new Border { Child = content };
        card.SetResourceReference(FrameworkElement.StyleProperty, "Card");
        if (padding is { } p) card.Padding = p;
        return card;
    }

    /// <summary>Label + optional description on the left, a control on the right.</summary>
    public static Grid Row(string label, string? description, UIElement control, bool divider = true, string? glyph = null)
    {
        var g = Ui.Grid(glyph is null ? "*,auto" : "auto,*,auto");
        g.MinHeight = 52;
        g.Tag = new SearchTag(label, description ?? "");
        var col = 0;
        if (glyph is not null) { g.Children.Add(Ui.Icon(glyph, 17, SettingsColours.Icon(glyph)).With(t => { t.Margin = new Thickness(0, 0, 14, 0); t.Width = 20; })); col = 1; }
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 18, 10) };
        left.Children.Add(Ui.Text(Lang.T(label), "Text.Body", 14));
        if (!string.IsNullOrEmpty(description)) left.Children.Add(About(label, description).With(t => t.Margin = new Thickness(0, 2, 0, 0)));
        g.Children.Add(left.At(0, col));
        if (control is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
        NameFromLabel(control, label, description);
        g.Children.Add(control.At(0, col + 1));
        // A wide control (a segmented picker) moves under its label in a narrow window, instead of squeezing the text.
        if (control is FrameworkElement wide)
        {
            while (g.RowDefinitions.Count < 2) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var align = wide.HorizontalAlignment; var margin = wide.Margin;
            var stacked = false;
            g.SizeChanged += (_, e) =>
            {
                var stack = StackControl(e.NewSize.Width, wide.DesiredSize.Width);
                if (stack == stacked) return;
                stacked = stack;
                Grid.SetRow(wide, stack ? 1 : 0);
                Grid.SetColumn(wide, stack ? col : col + 1);
                Grid.SetColumnSpan(wide, stack ? 2 : 1);
                wide.HorizontalAlignment = stack ? HorizontalAlignment.Left : align;
                wide.Margin = stack ? new Thickness(0, 0, 0, 12) : margin;
                left.Margin = stack ? new Thickness(0, 10, 0, 8) : new Thickness(0, 10, 18, 10);
            };
        }
        if (divider)
        {
            var line = new Border { Height = 1, Opacity = 0.48, Margin = new Thickness(glyph is null ? 0 : 34, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            line.SetResourceReference(Border.BackgroundProperty, "T.Divider");
            Grid.SetColumnSpan(line, 3);
            g.Children.Add(line);
        }
        return g;
    }

    /// <summary>
    /// Gives a row's control the row's label as its accessible name, and the description as help text, so a screen
    /// reader says "Island size, slider" instead of just "slider". Covers sliders (also inside <see cref="Slider"/>'s
    /// read-out panel), drop-downs, text boxes and switches. Buttons and check boxes that show their own words keep
    /// them, and a name set on purpose is kept.
    /// </summary>
    internal static void NameFromLabel(UIElement control, string label, string? description)
    {
        var target = control is FrameworkElement { Tag: System.Windows.Controls.Slider inner } ? inner : control;
        if (target is not (System.Windows.Controls.Slider or ComboBox or TextBox or PasswordBox or ToggleButton)) return;
        if (target is ContentControl { Content: string text } && !string.IsNullOrWhiteSpace(text) && text.Length > 1) return;
        if (!string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(target))) return;
        System.Windows.Automation.AutomationProperties.SetName(target, Lang.T(label));
        if (!string.IsNullOrEmpty(description) && string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetHelpText(target)))
            System.Windows.Automation.AutomationProperties.SetHelpText(target, Lang.T(description));
    }

    /// <summary>Whether a row's control goes under its label: when it would take more than 45 % of the row.</summary>
    internal static bool StackControl(double rowWidth, double controlWidth) => rowWidth > 0 && controlWidth > rowWidth * 0.45;

    public static ToggleButton Switch(bool value, Action<bool> changed, string? name = null)
    {
        var t = new ToggleButton { IsChecked = value };
        t.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
        if (name is not null) System.Windows.Automation.AutomationProperties.SetName(t, Lang.T(name));
        t.Checked += (_, _) => changed(true);
        t.Unchecked += (_, _) => changed(false);
        return t;
    }

    public static Grid ToggleRow(string label, string? description, bool value, Action<bool> changed, bool divider = true, string? glyph = null)
        => Row(label, description, Switch(value, changed, label), divider, glyph);

    internal static ToggleButton SwitchOf(Grid row) => row.Children.OfType<ToggleButton>().First();

    /// <summary>
    /// A compact card for one feature: its master switch, and everything else behind "Options", which opens when the
    /// switch is turned on. Search opens it too.
    /// </summary>
    internal static Border Group(Grid master, params UIElement[] details)
    {
        var toggle = SwitchOf(master);
        var stack = new StackPanel();
        foreach (var d in details) stack.Children.Add(d);
        var options = new Expander { Header = Lang.T("Options"), Content = stack };
        var name = Lang.F($"{Lang.T(((SearchTag)master.Tag).Label)} options");
        System.Windows.Automation.AutomationProperties.SetName(options, name);
        Remember(options, name);
        toggle.Checked += (_, _) => options.IsExpanded = true;
        toggle.Unchecked += (_, _) => options.IsExpanded = false;
        var card = Section("", null, master, options);
        card.Padding = new Thickness(18, 4, 20, 4);
        card.Margin = new Thickness(0, 0, 0, 8);
        return card;
    }

    /// <summary>Slider with a live value read-out.</summary>
    public static StackPanel Slider(double min, double max, double value, Action<double> changed, Func<double, string>? format = null, double width = 220, double step = 0)
    {
        format ??= v => v.ToString("0", CultureInfo.CurrentCulture);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var s = new Slider { Minimum = min, Maximum = max, Value = value, Width = width, SmallChange = step > 0 ? step : (max - min) / 100, LargeChange = (max - min) / 10 };
        if (step > 0) { s.TickFrequency = step; s.IsSnapToTickEnabled = true; }
        var label = Ui.Text(format(value), "Text.Caption", 12.5).With(t => { t.Width = 52; t.TextAlignment = TextAlignment.Right; t.VerticalAlignment = VerticalAlignment.Center; });
        s.ValueChanged += (_, e) => { label.Text = format(e.NewValue); changed(e.NewValue); };
        sp.Children.Add(s);
        sp.Children.Add(label);
        sp.Tag = s;
        return sp;
    }

    public static Grid SliderRow(string label, string? description, double min, double max, double value, Action<double> changed, Func<double, string>? format = null, bool divider = true, double step = 0)
        => Row(label, description, Slider(min, max, value, changed, format, 220, step), divider);

    /// <summary>Segmented control.</summary>
    public static Border Segmented(IList<string> options, int selected, Action<int> changed, string? name = null)
    {
        var host = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left };
        host.SetResourceReference(Border.BackgroundProperty, "T.Input");
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var group = "seg" + Guid.NewGuid().ToString("N");
        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            var rb = new RadioButton { Content = Lang.T(options[i]), GroupName = group, IsChecked = i == selected };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Segment");
            rb.Checked += (_, _) => changed(index);
            sp.Children.Add(rb);
        }
        var track = new SelectionTrack { Radius = 8, Children = { sp } };
        if (name is not null) System.Windows.Automation.AutomationProperties.SetName(track, Lang.T(name));
        host.Child = track;
        return host;
    }

    /// <summary>The five looks of the shape that moves with the music, each moving to the same made-up song.</summary>
    internal static Border MusicShapes(string chosen, Action<string> changed)
    {
        var box = Segmented(WinOrbit.Design.Equalizer.Looks, Math.Max(0, Array.IndexOf(WinOrbit.Design.Equalizer.Looks, chosen)), i => changed(WinOrbit.Design.Equalizer.Looks[i]), "Shape beside the song");
        var choices = ((SelectionTrack)box.Child).Children.OfType<StackPanel>().First();
        foreach (var choice in choices.Children.OfType<RadioButton>())
        {
            var look = WinOrbit.Design.Equalizer.Looks[choices.Children.IndexOf(choice)];
            var name = (string)choice.Content;
            var shape = new WinOrbit.Design.Equalizer { Look = look, Height = 26, Margin = new Thickness(0, 6, 0, 8), HorizontalAlignment = HorizontalAlignment.Center };
            shape.Set(true);
            choice.Content = new StackPanel { Width = 62, Children = { shape, new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center } } };
            System.Windows.Automation.AutomationProperties.SetName(choice, name);
        }
        return box;
    }

    public static ComboBox Combo(IEnumerable<string> items, int selected, Action<int> changed, double width = 220)
    {
        var c = new ComboBox { Width = width };
        foreach (var i in items) c.Items.Add(Lang.T(i));
        c.SelectedIndex = selected;
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) changed(c.SelectedIndex); };
        return c;
    }

    /// <summary>
    /// A row whose control sits under the label at full width — for groups (many buttons, wide pickers) that would
    /// not fit beside it. Beside the label they would squeeze the label's column to nothing.
    /// </summary>
    public static Grid WideRow(string label, string? description, UIElement content, bool divider = true)
    {
        var g = new Grid { MinHeight = 52, Tag = new SearchTag(label, description ?? "") };
        var sp = new StackPanel { Margin = new Thickness(0, 12, 0, 10) };
        sp.Children.Add(Ui.Text(Lang.T(label), "Text.Body", 14));
        if (!string.IsNullOrEmpty(description)) sp.Children.Add(About(label, description).With(t => t.Margin = new Thickness(0, 2, 0, 0)));
        if (content is FrameworkElement fe) fe.Margin = new Thickness(0, 10, 0, 0);
        NameFromLabel(content, label, description);
        sp.Children.Add(content);
        g.Children.Add(sp);
        if (divider)
        {
            var line = new Border { Height = 1, Opacity = 0.48, VerticalAlignment = VerticalAlignment.Top };
            line.SetResourceReference(Border.BackgroundProperty, "T.Divider");
            g.Children.Add(line);
        }
        return g;
    }

    /// <summary>Buttons that wrap onto further lines instead of running off the edge.</summary>
    public static WrapPanel WrapButtons(params UIElement[] buttons)
    {
        var wp = new WrapPanel();
        foreach (var b in buttons)
        {
            if (b is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 8, 8);
            wp.Children.Add(b);
        }
        return wp;
    }

    public static StackPanel Buttons(params UIElement[] buttons)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] is FrameworkElement fe && i > 0) fe.Margin = new Thickness(8, 0, 0, 0);
            sp.Children.Add(buttons[i]);
        }
        return sp;
    }

    /// <summary>A button that copies some text and says so for a moment.</summary>
    public static Button CopyButton(string label, Func<string> text, string? said = null)
    {
        var b = Btn(label, () => { }, Glyph.Copy);
        var before = b.Content;   // read once: a second click must not take the message for the label
        b.Click += (_, _) =>
        {
            var copied = true;
            try { Clipboard.SetText(text()); } catch (Exception ex) { copied = false; Core.Log.WarnOnce("Copying from Settings", ex); }
            b.Content = copied ? said ?? Lang.T("Copied") : Lang.T("Couldn't reach the clipboard");
            Ui.After(2500, () => b.Content = before);
        };
        return b;
    }

    public static Button Btn(string text, Action click, string? glyph = null, bool accent = false, string? tooltip = null)
    {
        text = Lang.T(text);
        var b = new Button { ToolTip = tooltip is null ? null : Lang.T(tooltip) };
        if (accent) b.SetResourceReference(FrameworkElement.StyleProperty, "Button.Accent");
        if (glyph is null) b.Content = text;
        else
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = new TextBlock { Text = glyph, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
            sp.Children.Add(icon);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            b.Content = sp;
        }
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Small rounded label (status, tier, warning).</summary>
    public static Border Chip(string text, string brush = "T.Accent", string? glyph = null)
    {
        var b = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 3, 9, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var bg = new SolidColorBrush();
        b.Background = bg;
        b.Loaded += (_, _) => { if (b.TryFindResource(brush) is SolidColorBrush s) b.Background = new SolidColorBrush(s.Color) { Opacity = 0.16 }; };
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph is not null) sp.Children.Add(Ui.Icon(glyph, 11, brush).With(t => t.Margin = new Thickness(0, 0, 5, 0)));
        sp.Children.Add(Ui.Text(Lang.T(text), "Text.Caption", 11.5, FontWeights.SemiBold, brush));
        b.Child = sp;
        return b;
    }

    /// <summary>A wrap grid of equally sized cards.</summary>
    public static WrapPanel Gallery() => new() { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 0, -6, 10) };

    /// <summary>Notice banner for warnings, errors and empty states.</summary>
    public static Border Notice(string glyph, string title, string text, string brush = "T.Accent", UIElement? action = null)
    {
        var g = Ui.Grid("auto,*,auto");
        g.Children.Add(Ui.Icon(glyph, 18, brush).With(t => { t.VerticalAlignment = VerticalAlignment.Top; t.Margin = new Thickness(0, 2, 14, 0); }));
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(Lang.T(title), "Text.Body", 14, FontWeights.SemiBold));
        sp.Children.Add(Ui.Text(Lang.T(text), "Text.Caption", 12.5).With(t => t.Margin = new Thickness(0, 3, 0, 0)));
        g.Children.Add(sp.At(0, 1));
        if (action is not null) g.Children.Add(action.At(0, 2).With(a => { if (a is FrameworkElement fe) { fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(16, 0, 0, 0); } }));
        var b = Card(g, new Thickness(18, 14, 18, 14));
        b.Margin = new Thickness(0, 0, 0, 16);
        return b;
    }
}

/// <summary>
/// Colour field: a swatch that opens a picker with hue/saturation/lightness sliders, hex entry and
/// suggested swatches (the wallpaper palette first).
/// </summary>
public sealed class ColorField : Button
{
    private Color _color;
    private readonly Border _swatch = new() { Width = 22, Height = 22, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1) };
    private readonly TextBlock _hex = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 2, 0), FontSize = 12.5, Width = 62 };
    public event Action<Color>? Changed;

    public Color Color
    {
        get => _color;
        set { _color = value; _swatch.Background = new SolidColorBrush(value); _hex.Text = ColorMath.Hex(value); }
    }

    public ColorField(Color initial, string name = "Colour")
    {
        SetResourceReference(StyleProperty, typeof(Button));   // implicit styles don't reach subclasses
        Padding = new Thickness(7, 5, 10, 5);
        _swatch.SetResourceReference(Border.BorderBrushProperty, "T.StrokeStrong");
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(_swatch);
        sp.Children.Add(_hex);
        Content = sp;
        Color = initial;
        System.Windows.Automation.AutomationProperties.SetName(this, name);
        Click += (_, _) => Open();
    }

    private void Open()
    {
        var (h0, s0, l0) = ColorMath.ToHsl(_color);
        double h = h0, s = s0, l = l0;
        var popup = new Popup { PlacementTarget = this, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = Motion.Still ? PopupAnimation.None : PopupAnimation.Fade, VerticalOffset = 4 };
        // Frosted glass like the menus (see the ContextMenu style): blurred backdrop, theme lens, a frost layer for the text.
        var card = new GlassSurface { Width = 292, CornerRadius = new CornerRadius(14), Margin = new Thickness(12), SampleWallpaper = true, ShadowSize = 24 };
        var frost = new Border { CornerRadius = new CornerRadius(14), IsHitTestVisible = false };
        frost.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
        System.Windows.Documents.TextElement.SetForeground(card, (Brush)FindResource("T.Text"));
        var stack = new StackPanel();
        var preview = new Border { Height = 46, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 12) };
        stack.Children.Add(preview);

        Rectangle Track(Brush fill) => new() { Height = 8, RadiusX = 4, RadiusY = 4, Fill = fill, Margin = new Thickness(0, 0, 0, -15), IsHitTestVisible = false };
        var hueBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (var i = 0; i <= 6; i++) hueBrush.GradientStops.Add(new GradientStop(ColorMath.FromHsl(i * 60, 1, 0.5), i / 6.0));
        var satBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        var litBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        var hex = new TextBox { Margin = new Thickness(0, 12, 0, 0) };
        var updating = false;

        var opening = true;
        void Refresh(bool fromHex = false)
        {
            var c = ColorMath.FromHsl(h, s, l);
            preview.Background = new SolidColorBrush(c);
            satBrush.GradientStops.Clear();
            satBrush.GradientStops.Add(new GradientStop(ColorMath.FromHsl(h, 0, l), 0));
            satBrush.GradientStops.Add(new GradientStop(ColorMath.FromHsl(h, 1, l), 1));
            litBrush.GradientStops.Clear();
            litBrush.GradientStops.Add(new GradientStop(Colors.Black, 0));
            litBrush.GradientStops.Add(new GradientStop(ColorMath.FromHsl(h, s, 0.5), 0.5));
            litBrush.GradientStops.Add(new GradientStop(Colors.White, 1));
            if (!fromHex) { updating = true; hex.Text = ColorMath.Hex(c); updating = false; }
            Color = c;
            if (!opening) Changed?.Invoke(c);
        }

        Slider Make(double max, double value, Action<double> set)
        {
            var sl = new Slider { Minimum = 0, Maximum = max, Value = value, Margin = new Thickness(0, 0, 0, 8) };
            sl.Resources.Add("T.Accent", Brushes.Transparent);
            sl.Resources.Add("T.Track", Brushes.Transparent);
            sl.ValueChanged += (_, e) => { if (updating) return; set(e.NewValue); Refresh(); };
            return sl;
        }
        Slider hs = Make(360, h, v => h = v), ss = Make(1, s, v => s = v), ls = Make(1, l, v => l = v);
        foreach (var (label, track, slider) in new[] { ("Hue", Track(hueBrush), hs), ("Saturation", Track(satBrush), ss), ("Lightness", Track(litBrush), ls) })
        {
            System.Windows.Automation.AutomationProperties.SetName(slider, Lang.T(label));
            stack.Children.Add(Ui.Text(Lang.T(label), "Text.Label").With(t => t.Margin = new Thickness(0, 0, 0, 4)));
            stack.Children.Add(track);
            stack.Children.Add(slider);
        }
        hex.TextChanged += (_, _) =>
        {
            if (updating) return;
            var c = ColorMath.Parse(hex.Text, Colors.Transparent);
            if (c.A == 0 || hex.Text.Trim().TrimStart('#').Length is not (3 or 6)) return;
            (h, s, l) = ColorMath.ToHsl(c);
            updating = true; hs.Value = h; ss.Value = s; ls.Value = l; updating = false;
            Refresh(true);
        };
        stack.Children.Add(hex);

        stack.Children.Add(Ui.Text(Lang.T("FROM YOUR WALLPAPER"), "Text.Label").With(t => t.Margin = new Thickness(0, 14, 0, 6)));
        var swatches = new WrapPanel();
        var p = Hub.Wallpaper.Palette;
        var suggestions = new[] { p.Accent, p.Secondary, p.Complement }.Concat(p.Swatches.Take(5))
            .Concat(new[] { "#4C8DFF", "#8C7CFF", "#FF6B8B", "#FFB454", "#36C9A0", "#5BC0EB", "#E6E8EE", "#1C1F26" }.Select(x => ColorMath.Parse(x)));
        foreach (var c in suggestions.Distinct())
        {
            var b = new Press { Width = 26, Height = 26, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 6), Background = new SolidColorBrush(c), ToolTip = ColorMath.Hex(c), BorderThickness = new Thickness(1) };
            b.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
            System.Windows.Automation.AutomationProperties.SetName(b, ColorMath.Hex(c));
            b.Pressed += () => { (h, s, l) = ColorMath.ToHsl(c); updating = true; hs.Value = h; ss.Value = s; ls.Value = l; updating = false; Refresh(); };
            swatches.Children.Add(b);
        }
        stack.Children.Add(swatches);
        card.Content = new Grid { Children = { frost, new Border { Padding = new Thickness(16), Child = stack } } };
        popup.Child = card;
        Refresh();
        opening = false;
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        card.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; popup.IsOpen = false; Focus(); } };
        popup.IsOpen = true;
        if (IsKeyboardFocused) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => hs.Focus());
    }
}
