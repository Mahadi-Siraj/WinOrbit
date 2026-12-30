using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Day;

/// <summary>A picture with a name that is on or off. A check mark says so as well as the colour.</summary>
internal sealed class PictureToggle : ToggleButton
{
    private static readonly ControlTemplate Look = Make();
    private readonly Border _check = new() { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Child = Ui.Icon(Glyph.Check, 10, "T.OnAccent").With(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; }) };

    /// <summary>It was turned on or off by a person: with the mouse, a key or a screen reader (which never clicks).</summary>
    internal event Action? Chosen;

    /// <summary>One of several: pressing the chosen one again changes nothing.</summary>
    internal bool OneOf { get; init; }

    internal PictureToggle(FrameworkElement picture, string name, double width = 126, double height = 104)
    {
        Template = Look;
        (Width, Height) = (width, height);
        Margin = new Thickness(0, 0, 8, 8);
        Padding = new Thickness(8, 10, 8, 8);
        Cursor = System.Windows.Input.Cursors.Hand;
        SetResourceReference(BackgroundProperty, "T.Input");
        SetResourceReference(FocusVisualStyleProperty, "Focus");
        AutomationProperties.SetName(this, name);
        var text = Ui.Text(name, "Text.Body", 12.5);
        text.TextAlignment = TextAlignment.Center;
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Margin = new Thickness(0, 7, 0, 0);
        DockPanel.SetDock(text, Dock.Bottom);
        _check.HorizontalAlignment = HorizontalAlignment.Right;
        _check.VerticalAlignment = VerticalAlignment.Top;
        _check.Margin = new Thickness(0, -5, -3, 0);
        _check.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        Content = new Grid { Children = { new DockPanel { Children = { text, picture } }, _check } };
        Checked += (_, _) => Show();
        Unchecked += (_, _) => Show();
        Show();
    }

    private void Show()
    {
        _check.Visibility = IsChecked == true ? Visibility.Visible : Visibility.Hidden;
        SetResourceReference(BorderBrushProperty, IsChecked == true ? "T.Accent" : "T.Stroke");
    }

    protected override void OnToggle()
    {
        if (OneOf && IsChecked == true) return;
        base.OnToggle();
        Chosen?.Invoke();
    }

    private static ControlTemplate Make()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
        foreach (var (to, from) in new[] { (Border.BackgroundProperty, BackgroundProperty), (Border.BorderBrushProperty, BorderBrushProperty), (Border.PaddingProperty, PaddingProperty) })
            border.SetBinding(to, new Binding(from.Name) { RelativeSource = RelativeSource.TemplatedParent });
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var t = new ControlTemplate(typeof(PictureToggle)) { VisualTree = border };
        t.Seal();
        return t;
    }
}

/// <summary>Where trackers are chosen, made and changed, and what can be done with one from its menu.</summary>
internal static class TrackerDesk
{
    /// <summary>What a kind of tracker is called, and a line about it.</summary>
    internal static (string Name, string About) Words(string measure) => measure switch
    {
        Trackers.Count => (Lang.T("How many"), Lang.T("Pages, cups, push-ups. One press adds one, or type how many.")),
        Trackers.Tick => (Lang.T("Done or not"), Lang.T("The gym, vitamins, early to bed. One press ticks it off for the day.")),
        Trackers.Steps => (Lang.T("Step by step"), Lang.T("The lessons of a course, the chapters of a book. It ends when the last one is done.")),
        Trackers.Number => (Lang.T("A value"), Lang.T("Your weight, a test score, a share price. Write it down now and then and see where it goes.")),
        Trackers.Money => (Lang.T("Money"), Lang.T("What comes in and what goes out, month by month.")),
        _ => (Lang.T("Time"), Lang.T("Press to start, press again to stop. It is drawn on the line of your day."))
    };

    // ----- pictures of trackers that are only to look at -----

    private static FrameworkElement Picture(DayKind kind)
    {
        if (kind.Id == Trackers.Water) return new GlassFace { Width = 32, Height = 42 }.With(g => g.Fill(0.6, false));
        var face = new TrackerFace("T.Own." + Trackers.ColourOf([kind], kind.Id));
        face.Show(Sample(kind), false);
        return face;
    }

    /// <summary>How a tracker looks when it is well under way.</summary>
    internal static TrackerState Sample(DayKind kind) => new(kind, kind.Name, "", "", kind.Measure == Trackers.Steps ? 0.6 : 0.7)
    {
        Week = kind.Measure == Trackers.Tick ? [true, true, false, true, true, false, false] : [],
        DayOfWeek = 4,
        Values = kind.Measure != Trackers.Number ? [] : kind.Goal != 0 ? [.. new[] { 0.80, 0.92, 0.85, 0.97, 1.05 }.Select(v => v * kind.Goal)] : [3, 4, 3.6, 5, 5.8],
        In = 5, Out = 3
    };

    // ----- the menu -----

    /// <summary>What a press on a tracker would do, for a menu.</summary>
    internal static string Act(DayKind kind)
    {
        var name = Hub.Day.Name(kind.Id);
        if (kind.Id == Trackers.Water) return Lang.T("Drink a glass of water");
        return kind.Measure switch
        {
            Trackers.Time => (Hub.Day.Run?.Kind == kind.Id ? Lang.T("Stop ") : Lang.T("Start ")) + name,
            Trackers.Tick => Hub.Day.State(kind, DateTime.Today) is { Week: { Length: 7 } week, DayOfWeek: var d } && week[d] ? Lang.F($"Take back {name}") : Lang.F($"Tick off {name}"),
            Trackers.Count or Trackers.Steps when Trackers.Single(kind) => Lang.F($"{name}: one more"),
            _ => Lang.F($"{name}: write down…")
        };
    }

    /// <summary>Does it, and asks for the number where one is needed.</summary>
    internal static void Press(DayKind kind) { if (!Hub.Day.Press(kind, DateTime.Today)) Ask(kind, DateTime.Today); }

    /// <param name="ask">Asks for an amount; it may be many or a value.</param>
    internal static void Menu(ContextMenu menu, DayKind kind, DateTime day, Action<DayKind> ask)
    {
        void Item(string text, Action act, bool on = true)
        {
            var i = new MenuItem { Header = text, IsEnabled = on };
            i.Click += (_, _) => act();
            menu.Items.Add(i);
        }
        var today = day.Date == DateTime.Today;
        var water = kind.Id == Trackers.Water;
        if (kind.Measure == Trackers.Time && today)
        {
            Item(Act(kind), () => Hub.Day.Toggle(kind.Id));
            // Beginning is the hard part, and ten minutes are easy to begin.
            Item(Lang.T("Just 10 minutes"), () => Hub.Day.StartFor(kind.Id, 10));
            foreach (var minutes in new[] { 25, 50 }) Item(Lang.F($"A focus block of {DayMath.Long(TimeSpan.FromMinutes(minutes))}"), () => Hub.Day.StartFor(kind.Id, minutes));
        }
        else if (kind.Measure is Trackers.Number or Trackers.Money)
        {
            Item(Lang.T("Write down…"), () => ask(kind));
            if (Hub.Day.LastNote(kind, day) is { } last)
                Item(Lang.F($"Take back {(kind.Measure == Trackers.Money ? Trackers.Cash(last.Amount, kind.Unit) : Trackers.With(last.Amount, kind.Unit))}{(last.Note is { } n ? $" ({n})" : "")}"), () => Hub.Day.Forget(kind, last));
        }
        else if (kind.Measure is Trackers.Count or Trackers.Steps && (today || !water))
        {
            Item(Lang.T("Add several…"), () => ask(kind));
            Item(Lang.T("Take one back"), () => Hub.Day.Note(kind, -1, day), Hub.Day.CanTake(kind, day));
        }
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        Item(Lang.T("Change…"), () => Edit(kind));
        if (!water)
        {
            var kinds = Hub.Settings.Day.Kinds.Where(k => k is { Away: false }).ToList();
            var at = kinds.FindIndex(k => k.Id == kind.Id);
            Item(Lang.T("Move left"), () => Hub.Day.Arrange(s => Trackers.Move(s, kind.Id, -1)), at > 0);
            Item(Lang.T("Move right"), () => Hub.Day.Arrange(s => Trackers.Move(s, kind.Id, 1)), at >= 0 && at < kinds.Count - 1);
        }
        Item(Lang.T("Put away"), () => Hub.Day.Arrange(s => Trackers.PutAway(s, kind.Id)));
        menu.Items.Add(new Separator());
        Item(Lang.T("Choose trackers…"), Choose);
    }

    // ----- asking for a number -----

    /// <summary>What to type for a tracker.</summary>
    internal static string Hint(DayKind kind) => kind.Measure switch
    {
        Trackers.Money => Lang.F($"{Hub.Day.Name(kind.Id)}: 8.50 lunch, or +1200 pay for what came in"),
        Trackers.Number => Lang.F($"{Hub.Day.Name(kind.Id)}: the new value{(kind.Unit.Trim() is { Length: > 0 } u ? Lang.F($" in {u}") : "")}"),
        _ => Lang.F($"{Hub.Day.Name(kind.Id)}: how many more?")
    };

    /// <summary>Writes down what was typed. Null: there is no number in it.</summary>
    internal static string? Take(DayKind kind, DateTime day, string text)
    {
        if (Trackers.Read(kind, text) is not { } read) return null;
        Hub.Day.Note(kind, read.Amount, day, read.Note);
        return Hub.Day.State(kind, day).Say;
    }

    /// <summary>In a small window of its own, for the island and the widgets.</summary>
    internal static void Ask(DayKind kind, DateTime day)
    {
        if (Dialogs.Prompt(Hub.Day.Name(kind.Id), Hint(kind)) is { Length: > 0 } text && Take(kind, day, text) is null)
            Dialogs.Message(Hub.Day.Name(kind.Id), Lang.T("There is no number in that. Begin with the number; words may follow it."));
    }

    /// <summary>A time goal when it turns from a day's into a week's or back: the nearest step of the slider, and a goal stays one.</summary>
    internal static int SwitchedGoal(int minutes, bool toWeek) => minutes == 0 ? 0 : toWeek
        ? Math.Clamp((int)Math.Round(minutes * 7 / 30.0) * 30, 30, 3600)
        : Math.Clamp((int)Math.Round(minutes / 7.0 / 15) * 15, 15, 720);

    // ----- choosing -----

    /// <summary>Everything there is to track, on or off at a press, and whole sets to begin with.</summary>
    internal static void Choose()
    {
        var d = new Dialogs.DialogWindow("What do you want to keep track of?", 738);
        d.Body.Children.Add(Ui.Text(Lang.T("Press what you want to see. What you turn off keeps all it has, for when you want it back."), "Text.Muted"));
        var sets = new WrapPanel { Margin = new Thickness(0, 14, 0, 12) };
        sets.Children.Add(Ui.Text(Lang.T("Begin with a set"), "Text.Caption").With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 12, 0); }));
        var tiles = new WrapPanel();
        var note = Ui.Text("", "Text.Caption").With(t => t.Margin = new Thickness(0, 10, 0, 0));
        foreach (var (name, ids) in Trackers.Sets)
            sets.Children.Add(Kit.Btn(name, () => { Hub.Day.Arrange(s => Trackers.Use(s, ids)); Fill(); }).With(b => b.Margin = new Thickness(0, 0, 6, 0)));
        d.Body.Children.Add(sets);
        d.Body.Children.Add(new ScrollViewer { Content = tiles, MaxHeight = Math.Min(460, SystemParameters.WorkArea.Height - 330), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        d.Body.Children.Add(note);

        void Fill(string? focus = null)
        {
            tiles.Children.Clear();
            var s = Hub.Settings.Day;
            var own = s.Kinds.Where(k => k is { Id.Length: > 0 }).DistinctBy(k => k.Id).ToList();
            var full = Trackers.Shown(s).Count >= Trackers.Most;
            foreach (var kind in own.Concat(Trackers.Ready.Where(r => own.All(k => k.Id != r.Id))).Append(Trackers.Glass(s)))
            {
                var on = kind.Id == Trackers.Water ? s.Water : !kind.Away && own.Contains(kind);
                var tile = new PictureToggle(Picture(kind), DaySettings.Shown(kind.Id, kind.Name)) { IsChecked = on, IsEnabled = on || !full, ToolTip = kind.Id == Trackers.Water ? null : $"{Words(kind.Measure).Name}. {Goal(kind)}".TrimEnd(' ', '.') };
                tile.Chosen += () =>
                {
                    Hub.Day.Arrange(x => { if (tile.IsChecked == true) Trackers.Show(x, kind.Id); else Trackers.PutAway(x, kind.Id); });
                    Fill(kind.Id);
                };
                if (own.Contains(kind))
                {
                    tile.ContextMenu = new ContextMenu();
                    void Item(string text, Action act) { var i = new MenuItem { Header = text }; i.Click += (_, _) => act(); tile.ContextMenu.Items.Add(i); }
                    Item(Lang.T("Change…"), () => { Edit(kind); Fill(kind.Id); });
                    if (kind.Away) Item(Lang.T("Delete for good…"), () => { if (Delete(kind)) Fill(); });
                }
                tiles.Children.Add(tile);
                if (kind.Id == focus) d.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => tile.Focus());
            }
            var plus = Ui.Icon(Glyph.Add, 22, "T.Text2").With(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; });
            var make = new PictureToggle(plus, Lang.T("Your own…")) { IsEnabled = !full };
            make.Chosen += () => { make.IsChecked = false; d.Dispatcher.BeginInvoke(() => { if (Edit(null)) Fill(); }); };   // later: a screen reader waits until this returns
            tiles.Children.Add(make);
            note.Text = full ? Lang.F($"{Trackers.Most} is the most that fits. Turn one off to add another.") : Lang.T("Right-click one of yours to change it.");
        }
        Fill();
        d.AddButton("Done", true, "Button.Accent", true);
        d.ShowDialog();
    }

    internal static bool Delete(DayKind kind)
    {
        if (Hub.Day.Used(kind.Id) && !Dialogs.Confirm(Lang.F($"Delete {Hub.Day.Name(kind.Id)}?"), Lang.T("Everything it kept goes with it, and cannot be brought back."), Lang.T("Delete"), defaultCancel: true)) return false;
        Hub.Day.Delete(kind.Id);
        return true;
    }

    /// <summary>"2 h a day", "3 times a week", "aim: 70 kg".</summary>
    internal static string Goal(DayKind k)
    {
        var goal = Trackers.Goal(k, false);
        var unit = Trackers.UnitOf(k);
        if (goal <= 0 && !(k.Measure == Trackers.Number && k.Goal < 0)) return k.Measure is Trackers.Number or Trackers.Money ? "" : k.Measure == Trackers.Tick ? Lang.T("every day") : Lang.T("no goal");
        var much = k.Measure == Trackers.Time ? DayMath.Long(TimeSpan.FromMinutes(goal)) : k.Measure == Trackers.Money ? Trackers.Cash(goal, unit) : Trackers.With(k.Goal, unit);
        return k.Measure switch
        {
            Trackers.Steps => much,
            Trackers.Number => Lang.F($"aim: {much}"),
            Trackers.Money => Lang.F($"{much} left a month"),
            Trackers.Tick => k.Weekly ? Lang.F($"{much} days a week") : Lang.T("every day"),
            _ => k.Weekly ? Lang.F($"{much} a week") : Lang.F($"{much} a day")
        };
    }

    // ----- making and changing -----

    /// <summary>Reads a goal as it is typed: an amount, nothing for none. "10 pages" is ten; "5k" and "1 200" may mean something else than they seem to, so they are not taken.</summary>
    internal static double? Amount(string text, string unit = "")
    {
        if (text.Trim().Length == 0) return 0;
        if (Trackers.Read(text) is not { Amount: >= 0 } r) return null;
        return r.Note.Length == 0 || r.Note.Equals(unit.Trim(), StringComparison.CurrentCultureIgnoreCase) || r.Note.Length > 1 && !r.Note.Any(char.IsDigit) ? r.Amount : null;
    }

    /// <summary>A form for one tracker; null makes a new one. False when it was left as it was.</summary>
    internal static bool Edit(DayKind? old)
    {
        // The list may have been made anew since the button was: only what is in it now can be changed.
        if (old is { Id: var id } && id != Trackers.Water && (old = Hub.Settings.Day.Kinds.FirstOrDefault(x => x?.Id == id)) is null) return false;
        var fresh = old is null;
        var k = old?.Copy() ?? new DayKind { Id = "my-" + Guid.NewGuid().ToString("N")[..8], Colour = Next(), GoalMinutes = 60 };
        k.Unit = Trackers.UnitOf(k);
        if (k.Id == Trackers.Water) return Water();
        var d = new Dialogs.DialogWindow(fresh ? Lang.T("A tracker of your own") : Lang.F($"Change {Hub.Day.Name(k.Id)}"), 560);
        Thickness gap = new(0, 14, 0, 0);
        UIElement Line(string label, FrameworkElement what)
        {
            var g = Ui.Grid("150,*");
            g.Margin = gap;
            g.Children.Add(Ui.Text(Lang.T(label), "Text.Body").With(t => t.VerticalAlignment = VerticalAlignment.Center));
            if (AutomationProperties.GetName(what).Length == 0) AutomationProperties.SetName(what, Lang.T(label));
            what.HorizontalAlignment = HorizontalAlignment.Left;
            g.Children.Add(what.At(0, 1));
            return g;
        }
        TextBox Box(string text, double width, int most, Action<string> set)
        {
            var b = new TextBox { Text = text, Width = width, MaxLength = most };
            b.TextChanged += (_, _) => { set(b.Text); Check(); };
            return b;
        }
        Button? save = null;
        var wrong = new HashSet<string>();
        TextBox name = null!;   // the line below reads it once there is something typed
        name = Box(fresh ? "" : Hub.Day.Name(k.Id), 220, 24, _ => { });
        var types = new WrapPanel { Margin = gap };
        var about = Ui.Text("", "Text.Caption");
        var more = new StackPanel();
        var colours = new WrapPanel();
        void Check() { if (save is not null) save.IsEnabled = name.Text.Trim().Length > 0 && wrong.Count == 0; }

        // What was pressed is made anew, so the keyboard would be left nowhere.
        void Back(Panel where, int at, int within = 0) => d.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (at < 0 || at >= where.Children.Count) return;
            var what = where.Children[at];
            if (what.Focusable) what.Focus(); else Buttons(what).ElementAtOrDefault(within)?.Focus();
        });
        static IEnumerable<RadioButton> Buttons(DependencyObject of) => LogicalTreeHelper.GetChildren(of).OfType<DependencyObject>().SelectMany(c => c is RadioButton b ? [b] : Buttons(c));

        void Fill()
        {
            types.Children.Clear();
            if (fresh || !Hub.Day.Used(k.Id))
                foreach (var m in Trackers.Measures)
                {
                    var tile = new PictureToggle(Picture(new DayKind { Id = "sample", Measure = m, Colour = Trackers.ColourOf([k], k.Id), Goal = m == Trackers.Count ? 6 : 0, GoalMinutes = 60 }), Words(m).Name, 160, 96) { OneOf = true, IsChecked = m == k.Measure };
                    tile.Chosen += () =>
                    {
                        if (k.Measure == m) return;
                        (k.Measure, k.Goal, k.Least, k.Unit) = (m, m switch { Trackers.Count => 10, Trackers.Steps => 20, _ => 0 }, 0, "");
                        if (k.Measure is not (Trackers.Time or Trackers.Count or Trackers.Tick)) k.Weekly = false;
                        if (m == Trackers.Tick && k.Weekly) k.Goal = 3;
                        Fill();
                        Back(types, Array.IndexOf(Trackers.Measures, m));
                    };
                    types.Children.Add(tile);
                }
            about.Text = Words(k.Measure).About;
            Rest();
        }

        void Rest()
        {
            more.Children.Clear();
            wrong.Clear();
            var time = k.Measure == Trackers.Time;
            FrameworkElement Number(string id, double value, Action<double> set)
            {
                var b = Box(value == 0 ? "" : value.ToString("0.##", CultureInfo.CurrentCulture), 110, 12, t => { if (Amount(t, k.Unit) is { } n) { set(n); wrong.Remove(id); } else wrong.Add(id); });
                return b;
            }
            FrameworkElement Minutes(double value, Action<double> set) => Kit.Slider(0, k.Weekly ? 3600 : 720, value, v => set(Math.Round(v)), v => v < 1 ? Lang.T("None") : DayMath.Long(TimeSpan.FromMinutes(Math.Round(v))), 230, k.Weekly ? 30 : 15);
            if (k.Measure is Trackers.Time or Trackers.Count or Trackers.Tick)
                more.Children.Add(Line(k.Measure == Trackers.Tick ? "How often" : "Goal for", Kit.Segmented([k.Measure == Trackers.Tick ? "Every day" : "A day", k.Measure == Trackers.Tick ? "Some days a week" : "A week"], k.Weekly ? 1 : 0, i =>
                {
                    k.Weekly = i == 1;
                    k.Least = 0;
                    if (k.Measure == Trackers.Tick) k.Goal = k.Weekly ? 3 : 0;
                    else if (time) k.GoalMinutes = SwitchedGoal(k.GoalMinutes, k.Weekly);
                    Rest();
                    Back(more, 0, i);
                }, k.Measure == Trackers.Tick ? "How often" : "Goal for")));
            if (time) more.Children.Add(Line("Goal", Minutes(k.GoalMinutes, v => k.GoalMinutes = (int)v)));
            else if (k.Measure == Trackers.Tick) { if (k.Weekly) more.Children.Add(Line("Days a week", Kit.Slider(1, 7, Math.Clamp(k.Goal, 1, 7), v => k.Goal = Math.Round(v), v => $"{v:0}", 230, 1))); }
            else more.Children.Add(Line(k.Measure switch { Trackers.Steps => "How many in all", Trackers.Number => "Aim (if you have one)", Trackers.Money => "Left at the end of a month", _ => "Goal" }, Number("goal", k.Goal, v => k.Goal = v)));
            if (k.Weekly && k.Measure is Trackers.Time or Trackers.Count)
                more.Children.Add(Line("At least", time ? Minutes(k.Least, v => k.Least = v) : Number("least", k.Least, v => k.Least = v)));
            if (k.Measure is not (Trackers.Time or Trackers.Tick))
            {
                var unit = Box(k.Unit, 110, 12, t => k.Unit = t.Trim());
                unit.ToolTip = k.Measure == Trackers.Money ? CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol : null;
                more.Children.Add(Line(k.Measure == Trackers.Money ? "Currency" : "Of what", unit));
            }
            Check();
        }

        void Colours()
        {
            colours.Children.Clear();
            var now = Trackers.ColourOf([k], k.Id);
            foreach (var id in Trackers.Colours)
            {
                var dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10) };
                dot.SetResourceReference(Border.BackgroundProperty, "T.Own." + id);
                var press = new Press { Padding = new Thickness(4), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 3, 0), Child = dot };
                if (id == now) press.SetResourceReference(Border.BorderBrushProperty, "T.Text");
                AutomationProperties.SetName(press, id == now ? Lang.F($"Colour {Said(id)}, chosen") : Lang.F($"Colour {Said(id)}"));
                press.Pressed += () => { k.Colour = id; Colours(); Fill(); Back(colours, Array.IndexOf(Trackers.Colours, id)); };
                colours.Children.Add(press);
            }
        }

        d.Body.Children.Add(Line("Name", name).With(l => ((Grid)l).Margin = new Thickness(0)));
        d.Body.Children.Add(types);
        d.Body.Children.Add(about);
        d.Body.Children.Add(more);
        d.Body.Children.Add(Line("Colour", colours));
        Colours();
        Fill();
        d.AddButton("Cancel", false);
        save = d.AddButton(fresh ? "Add" : "Save", true, "Button.Accent", true);
        Check();
        d.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        if (d.ShowDialog() != true) return false;

        // The name it came with is kept in English, so it goes on being translated.
        var typed = name.Text.Trim();
        k.Name = typed == DaySettings.Shown(k.Id, DaySettings.NameOf(k.Id)) ? DaySettings.NameOf(k.Id) : typed;
        if (k.Least >= Trackers.Goal(k, false)) k.Least = 0;
        k.Away = false;
        Hub.Day.Arrange(s => { if (s.Kinds.FindIndex(x => x?.Id == k.Id) is var at and >= 0) s.Kinds[at] = k; else s.Kinds.Add(k); });
        return true;
    }

    private static string Said(string id) => id switch
    {
        "study" => Lang.T("violet"), "work" => Lang.T("mint"), "business" => Lang.T("rose"), "water" => Lang.T("sky blue"), "timer" => Lang.T("orange"),
        "brightness" => Lang.T("yellow"), "sound" => Lang.T("green"), "files" => Lang.T("teal"), "ai" => Lang.T("purple"), _ => Lang.T("red")
    };

    /// <summary>The first colour nothing else has yet.</summary>
    private static string Next()
    {
        var kinds = Trackers.Shown(Hub.Settings.Day);
        var used = kinds.Select(k => Trackers.ColourOf(kinds, k.Id)).ToHashSet();
        return Trackers.Colours.FirstOrDefault(c => !used.Contains(c)) ?? "timer";
    }

    private static bool Water()
    {
        var d = new Dialogs.DialogWindow("Water", 420);
        double goal = Math.Clamp(Hub.Settings.Day.WaterGoal, 1, 30);   // the usual one, also on a light day
        var row = Ui.Grid("150,*");
        row.Children.Add(Ui.Text(Lang.T("Glasses a day"), "Text.Body").With(t => t.VerticalAlignment = VerticalAlignment.Center));
        row.Children.Add(Kit.Slider(1, 20, goal, v => goal = v, v => $"{v:0}", 180, 1).With(s => AutomationProperties.SetName(s, Lang.T("Glasses a day"))).At(0, 1));
        d.Body.Children.Add(row);
        d.AddButton("Cancel", false);
        d.AddButton("Save", true, "Button.Accent", true);
        if (d.ShowDialog() != true) return false;
        Hub.Day.Arrange(s => s.WaterGoal = (int)Math.Round(goal));
        return true;
    }
}
