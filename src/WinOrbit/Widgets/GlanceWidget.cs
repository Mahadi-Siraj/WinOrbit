using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>
/// One part of your day, big enough to read from across the room: what runs now, the water, your trackers as small pictures, the
/// week, or the line alone. They read and change the same day as the island's Day tab.
/// </summary>
internal sealed class GlanceWidget : WidgetView
{
    /// <summary>(style, name, what it shows, size, straight on the wallpaper). The first is what an unknown style becomes.</summary>
    internal static readonly (string Id, string Name, string About, string Size, bool Bare)[] Styles =
    [
        ("now", Lang.T("Now"), Lang.T("What is running and for how long, or what is next."), "s", false),
        ("water", Lang.T("Water"), Lang.T("A glass that fills up as you drink. Press it for each one."), "s", false),
        ("goals", Lang.T("Goals"), Lang.T("Your first three trackers as pictures that grow to their goals."), "m", false),
        ("week", Lang.T("Week"), Lang.T("The last seven days side by side."), "s", false),
        ("line", Lang.T("Day line"), Lang.T("Only the line of your day, straight on the wallpaper."), "w", true),
    ];

    private readonly DayPulse _pulse;
    private readonly Action<DateTime> _show;
    private Action? _rest, _begin;

    public GlanceWidget(WidgetInstance i) : base(i)
    {
        _show = i.Variant switch { "water" => Water(), "goals" => Goals(), "week" => Week(), "line" => Line(), _ => Now() };
        _pulse = new DayPulse(Dispatcher, Render);
    }

    internal void Render() => _show(DateTime.Now);

    protected override void OnStart() { _pulse.Start(); _begin?.Invoke(); }
    protected override void OnStop() { _pulse.Stop(); _rest?.Invoke(); }

    private void Rows(params (UIElement What, bool Fills)[] rows)
    {
        foreach (var (what, fills) in rows)
        {
            RowDefinitions.Add(new RowDefinition { Height = fills ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Children.Add(what.At(RowDefinitions.Count - 1, 0));
        }
    }

    // ----- what runs now -----

    /// <summary>The kind the button starts: the one you did last.</summary>
    internal static string LastKind(IEnumerable<DaySpan> spans, IReadOnlyList<string> kinds) =>
        spans.Where(s => kinds.Contains(s.Kind)).MaxBy(s => s.End)?.Kind ?? kinds.FirstOrDefault() ?? "";

    private Action<DateTime> Now()
    {
        var name = WidgetLook.Caps("", 10.5);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var big = WidgetLook.Big(38);
        var under = WidgetLook.Data("", 11);
        var bar = new SegmentBar(14, 5) { HotAbove = double.PositiveInfinity };
        var meters = new Grid { Margin = new Thickness(0, 8, 0, 0), Height = 5, Children = { bar } };
        var kind = "";
        var press = Ui.IconButton(Glyph.Play, "Start", () => { if (kind.Length > 0) Hub.Day.Toggle(kind); else TrackerDesk.Choose(); }, 30);
        var foot = Ui.Grid("*,auto");
        foot.Margin = new Thickness(0, 0, -6, -6);
        under.VerticalAlignment = VerticalAlignment.Center;
        under.TextWrapping = TextWrapping.Wrap;
        under.MaxHeight = 30;
        foot.Children.Add(under);
        foot.Children.Add(press.At(0, 1));
        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { big, meters } };
        Rows((name, false), (middle, true), (foot, false));
        return now =>
        {
            var run = Hub.Day.Run;
            var kinds = Hub.Day.KindIds;
            kind = run?.Kind is { } k && kinds.Contains(k) ? k : LastKind(Hub.Store.Data.Spans, kinds);
            if (kind.Length == 0)
            {
                WidgetLook.SetCaps(name, "Now");
                big.Text = "–";
                bar.Visibility = Visibility.Collapsed;
                press.Content = Glyph.Add;
                press.ToolTip = under.Text = Lang.T("No tracker for time");
                AutomationProperties.SetName(press, Lang.T("Choose trackers"));
                return;
            }
            var key = DayLine.ColourKey(kind);
            var state = Hub.Day.State(Hub.Day.Kind(kind), now);
            var today = DayMath.Time(Hub.Day.Pieces(now.Date), kind);
            var goal = Trackers.Goal(Hub.Day.Kind(kind), false);
            var title = Hub.Day.Name(kind);
            WidgetLook.SetCaps(name, title);
            name.SetResourceReference(TextBlock.ForegroundProperty, run is null ? "T.Text2" : key);
            big.Text = DayMath.Short(run is null ? today : Hub.Day.RunTime);
            bar.Visibility = goal > 0 ? Visibility.Visible : Visibility.Collapsed;
            bar.Colour = key;
            if (goal > 0) bar.Set(state.Level * 100);
            press.Content = run is null ? Glyph.Play : "\uE71A";
            press.SetResourceReference(Control.ForegroundProperty, key);
            press.ToolTip = (run is null ? Lang.T("Start ") : Lang.T("Stop ")) + title;
            AutomationProperties.SetName(press, (run is null ? Lang.T("Start ") : Lang.T("Stop ")) + title);
            var next = DayNow.Next(Hub.Store.Data.Events, now);
            under.Text = next is null ? run is null ? Lang.T("today") : Lang.F($"{DayMath.Long(today)} today") : $"{DayNow.When(next, now, Hub.Settings.General.Use24Hour)} · {next.Title}";
            under.ToolTip = next is null ? null : under.Text;
        };
    }

    // ----- water -----

    private Action<DateTime> Water()
    {
        var face = new GlassFace { Width = 62, Height = 80 };
        var press = new Button { Content = face, Padding = new Thickness(8, 6, 8, 4), Margin = new Thickness(-8, 0, 0, -4), MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Left };
        press.SetResourceReference(StyleProperty, "Button.Ghost");
        press.Click += (_, _) => Hub.Day.Sip();
        var big = WidgetLook.Big(40);
        big.HorizontalAlignment = HorizontalAlignment.Center;
        var of = WidgetLook.Data("", 11);
        of.HorizontalAlignment = HorizontalAlignment.Center;
        var count = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { big, of } };
        var body = Ui.Grid("auto,*");
        body.VerticalAlignment = VerticalAlignment.Center;
        body.Children.Add(press);
        body.Children.Add(count.At(0, 1));
        var name = WidgetLook.Caps("Water", 10.5);
        Rows((name, false), (body, true));
        var shown = -1;
        _rest = face.Rest;
        return now =>
        {
            var sips = Hub.Day.Sips(now);
            var goal = Hub.Day.WaterGoal;
            face.Fill(sips.Count / (double)goal, shown >= 0 && shown != sips.Count && IsVisible);
            shown = sips.Count;
            big.Text = sips.Count.ToString(CultureInfo.CurrentCulture);
            of.Text = Lang.F($"of {goal}");
            WidgetLook.SetCaps(name, sips.Count >= goal ? "Goal reached" : "Water");
            name.SetResourceReference(TextBlock.ForegroundProperty, sips.Count >= goal ? "T.Own.water" : "T.Text2");
            var last = sips.Count == 0 ? "" : Lang.F($", the last at {Fmt.Said(now.Date.AddMinutes(sips.Max()), Hub.Settings.General.Use24Hour)}");
            press.ToolTip = sips.Count == 0 ? Lang.T("Press for each glass of water") : Lang.F($"One more glass{last}");
            AutomationProperties.SetName(press, Lang.F($"Water: {sips.Count} of {goal} glasses today{last}. Press for one more"));
        };
    }

    // ----- goals -----

    private Action<DateTime> Goals()
    {
        var row = new Grid { Margin = new Thickness(-6, 4, -6, -6) };
        var listed = "-";
        var sum = WidgetLook.Data("", 11);
        var head = WidgetLook.Head("Today", sum);
        head.Margin = new Thickness(0);
        Rows((head, false), (row, true));
        _rest = () => { foreach (var t in row.Children.OfType<TrackerTile>()) t.Rest(); };
        return now =>
        {
            var kinds = Hub.Day.Shown.Take(Trackers.Front).ToList();
            if (Trackers.Sign(kinds) is var sign && sign != listed)
            {
                listed = sign;
                row.Children.Clear();
                row.ColumnDefinitions.Clear();
                foreach (var kind in kinds)
                {
                    row.Children.Add(new TrackerTile(kind, TileSize.Widget) { Ask = TrackerDesk.Press }.At(0, row.ColumnDefinitions.Count));
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                }
                if (kinds.Count == 0) row.Children.Add(Ui.Button("Choose what to keep track of", TrackerDesk.Choose, "Button.Ghost").With(b => b.VerticalAlignment = VerticalAlignment.Center));
            }
            foreach (var tile in row.Children.OfType<TrackerTile>()) tile.Show(now);
            sum.Text = DayNow.Sum(DayMath.Time(Hub.Day.Pieces(now.Date)), ActualWidth < 240 ? 0 : Hub.Day.Streak(), true);
        };
    }

    // ----- the week -----

    private Action<DateTime> Week()
    {
        var bars = new WeekBars { Margin = new Thickness(0, 8, 0, 0) };
        var sum = WidgetLook.Big(24);
        var name = WidgetLook.Caps("7 days", 10.5);
        sum.Margin = new Thickness(0, 6, 0, 0);
        Rows((name, false), (sum, false), (bars, true));
        return now =>
        {
            bars.Show(now.Date, Hub.Day.Pieces);
            sum.Text = DayMath.Short(Enumerable.Range(0, 7).Aggregate(TimeSpan.Zero, (t, d) => t + DayMath.Time(Hub.Day.Pieces(now.Date.AddDays(-d)))));
        };
    }

    // ----- the line -----

    private Action<DateTime> Line()
    {
        var line = new DayLine { WhenEmpty = Lang.T("Right-click to start your day"), MenuFor = span => DayBoard.Menu(span) };
        Children.Add(line);
        _begin = line.DrawIn;
        _rest = line.Rest;
        return now => line.Show(Hub.Day.Pieces(now.Date), IslandWindow.EventsOn(Hub.Store.Data.Events, now.Date), Hub.Day.Sips(now), now.TimeOfDay);
    }

    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Choice("Shows", "variant", Styles.Select(s => (s.Name, s.Id)).ToArray()));
        DayWidget.DayMenu(items);
    }
}
