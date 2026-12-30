using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Island;

/// <summary>
/// The Agents tab (opt-in): what each AI coding session on this PC is doing — needs you, working or done — as reported
/// by the tools' own hooks through the local pipe. Plus a card when a session needs you and a short alert when one
/// finishes.
/// </summary>
public partial class IslandWindow
{
    private const string GlyphAgents = "", GlyphBell = "", GlyphWorking = "", GlyphDone = "";
    private static readonly Color AgentWaiting = Color.FromRgb(0xFF, 0xA9, 0x3A), AgentBusy = Color.FromRgb(0x5E, 0x9E, 0xFF), AgentOk = Color.FromRgb(0x34, 0xC7, 0x59);
    private DispatcherTimer? _agentClock;

    private static (string Glyph, Color Color, string Label) AgentLook(AgentState s) => s switch
    {
        AgentState.NeedsYou => (GlyphBell, AgentWaiting, Lang.T("Needs you")),
        AgentState.Working => (GlyphWorking, AgentBusy, Lang.T("Working")),
        _ => (GlyphDone, AgentOk, Lang.T("Done")),
    };

    /// <summary>Whether a coding session is waiting for your answer (the island then keeps an orange rim).</summary>
    private bool AgentsWaiting => S.CodingAgents && Hub.Island?.Agents.Sessions.Any(x => x.State == AgentState.NeedsYou) == true;

    public void OnAgentsChanged()
    {
        ApplyRim();
        if (_expanded && _tab == "agents") RenderAgents();
    }

    public void AgentNeedsYou(AgentSession s)
    {
        if (!S.CodingAgents) return;
        if (_expanded) { if (_tab == "agents") RenderAgents(); return; }
        if (Held("agent note")) return;   // the rim still lights up
        var line = Said(s, Lang.T("Waiting for your answer"));
        ShowCard(GlyphBell, Lang.F($"{s.AgentName} needs you"), s.Folder.Length > 0 ? $"{line} · {s.Folder}" : line, AgentWaiting, 6,
            onClick: () => { Expand(false); ShowTab("agents"); }, actions: BackTo(s));
    }

    /// <summary>What the agent last said, or <paramref name="otherwise"/> when it said nothing.</summary>
    private static string Said(AgentSession s, string otherwise) => s.Text.Length > 0 ? AgentHook.Shown(s.Text) : otherwise;

    /// <summary>The card's button to the agent's window; none when that window is unknown, closed or already in front.</summary>
    private static (string, string, Action)[]? BackTo(AgentSession s) =>
        AgentWindow.Exists(s.Window) && !AgentWindow.InFront(s.Window) ? [(Glyph.Launch, AgentWindow.Label(s.Window), () => AgentWindow.Show(s.Window))] : null;

    private const double WaitGlow = 0.85;
    private bool _breathing;

    /// <summary>While a session waits the rim's light breathes, for the first twenty seconds; after that it stays lit without costing anything.</summary>
    private void BreatheRim(bool waiting)
    {
        if (waiting == _breathing) return;
        _breathing = waiting;
        PillGlow.BeginAnimation(OpacityProperty, null);
        if (!waiting || Motion.Still) return;
        var breath = new System.Windows.Media.Animation.DoubleAnimation(WaitGlow, 0.25, TimeSpan.FromSeconds(1.25))
        {
            AutoReverse = true, RepeatBehavior = new System.Windows.Media.Animation.RepeatBehavior(8), FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
            EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
        };
        System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(breath, 30);
        PillGlow.BeginAnimation(OpacityProperty, breath);
    }

    public void AgentFinished(AgentSession s)
    {
        if (!S.CodingAgents || _expanded && _tab == "agents") return;
        if (!AgentWindow.InFront(s.Window) && !Held("agent note"))   // in front of you, its own window has just told you
        {
            var sub = $"{s.Heading} · {AgentBoard.Took(DateTime.Now - s.Started)}";
            ShowOrOwe(() => ShowCard(GlyphAgents, Lang.F($"{s.AgentName} finished"), sub, AgentOk, 5, finishFrom: AgentBusy,
                onClick: () => { if (AgentWindow.Exists(s.Window)) { EndCard(); AgentWindow.Show(s.Window); } else { Expand(false); ShowTab("agents"); } }));
        }
        if (_expanded) return;
        // A green rim for as long as the note shows (unless another session is still waiting: that stays orange).
        _agentDoneFlash = true;
        ApplyRim();
        _agentFlashTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Normal, (_, _) => { _agentFlashTimer!.Stop(); _agentDoneFlash = false; ApplyRim(); }, Dispatcher);
        _agentFlashTimer.Stop();
        _agentFlashTimer.Start();
    }

    private bool _agentDoneFlash;
    private DispatcherTimer? _agentFlashTimer;

    private void RenderAgents()
    {
        var board = Hub.Island.Agents;
        // Before clearing: a prune raises Changed, which renders this tab again from the top.
        board.Prune();
        TabAgents.Children.Clear();
        var root = Ui.Grid("*", "auto,*");

        // Header: counts on the left, Clear on the right.
        var head = new Grid { Margin = new Thickness(2, 0, 0, 8) };
        var counts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var state in new[] { AgentState.NeedsYou, AgentState.Working, AgentState.Done })
        {
            var n = board.Sessions.Count(x => x.State == state);
            if (n == 0) continue;
            var (_, color, label) = AgentLook(state);
            counts.Children.Add(new Border
            {
                Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(color),
                Margin = new Thickness(counts.Children.Count == 0 ? 0 : 12, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center,
            });
            counts.Children.Add(Ui.Text($"{n} {(state == AgentState.NeedsYou ? (n == 1 ? Lang.T("needs you") : Lang.T("need you")) : label.ToLowerInvariant())}", "Text.Caption", 12).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        }
        if (counts.Children.Count == 0) counts.Children.Add(Ui.Text(Lang.T("Coding agents"), "Text.Caption", 12));
        head.Children.Add(counts);
        if (board.Sessions.Any(x => x.State == AgentState.Done))
            head.Children.Add(new Button { Content = Lang.T("Clear"), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 4, 12, 4), FontSize = 12, ToolTip = Lang.T("Remove finished sessions") }
                .With(b => b.Click += (_, _) => board.ClearFinished()));
        root.Children.Add(head);

        var list = new StackPanel();
        if (board.Sessions.Count == 0)
        {
            list.Margin = new Thickness(4, 6, 4, 0);
            list.Children.Add(Ui.Text(Lang.T("No coding sessions yet"), "Text.Sub", 13));
            list.Children.Add(Ui.Text(Lang.T("When an AI coding tool on this PC (Claude Code, Codex or your own) is connected, each session shows here: when it needs your OK, while it works, and when it's done. Connect a tool in Settings › Dynamic Island › Coding agents."), "Text.Caption", 11.5)
                .With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 6, 0, 12); }));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(Kit.Btn("Set up", () => { Collapse(); App.Current.ShowMain("island"); }, Glyph.Settings, true));
            buttons.Children.Add(Kit.Btn("Turn off", () => { S.CodingAgents = false; Hub.Store.Save(); Hub.Island.Apply(); }).With(b => b.Margin = new Thickness(8, 0, 0, 0)));
            list.Children.Add(buttons);
        }
        for (var i = 0; i < board.Sessions.Count; i++)
            list.Children.Add(i == 0 && board.Sessions[i].State != AgentState.Done ? AgentCard(board.Sessions[i]) : AgentRow(board.Sessions[i]));
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = list }.At(1, 0));
        TabAgents.Children.Add(root);

        // "4 min" keeps counting while the tab is open, and only then.
        _agentClock ??= new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) =>
        {
            if (_expanded && _tab == "agents") RenderAgents(); else _agentClock!.Stop();
        }, Dispatcher);
        if (board.Sessions.Count > 0) _agentClock.Start(); else _agentClock.Stop();
    }

    /// <summary>The session that matters most, in full: its stage, its last steps and the way back to its window.</summary>
    private FrameworkElement AgentCard(AgentSession s)
    {
        var (_, color, label) = AgentLook(s.State);
        var ink = new SolidColorBrush(color);
        var card = new Border { Margin = new Thickness(0, 0, 4, 8), Padding = new Thickness(14, 11, 8, 12), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, "T.Input");
        card.BorderBrush = s.State == AgentState.NeedsYou ? new SolidColorBrush(Color.FromArgb(0x90, color.R, color.G, color.B)) : Brushes.Transparent;
        var all = new StackPanel();

        var head = Ui.Grid("*,auto,auto");
        head.Children.Add(Ui.Text(s.Heading, "Text.Sub", 14).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; t.VerticalAlignment = VerticalAlignment.Center; }));
        head.Children.Add(Ui.Text((s.Folder.Length > 0 && s.Folder != s.Heading ? $"{s.AgentName} · {s.Folder} · " : s.AgentName + " · ") + AgentBoard.Ago(DateTime.Now - s.Since), "Text.Caption", 11)
            .With(t => { t.Margin = new Thickness(10, 0, 4, 0); t.VerticalAlignment = VerticalAlignment.Center; t.MaxWidth = 210; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }).At(0, 1));
        head.Children.Add(Ui.IconButton(Glyph.Cancel, "Remove from the list", () => Hub.Island.Agents.Remove(s), 24).At(0, 2));
        all.Children.Add(head);
        all.Children.Add(AgentTrack(s, color).With(t => t.Margin = new Thickness(0, 9, 0, 10)));

        // What it wants, or what it is on, in the state's colour; the steps before it fade.
        var now = Said(s, s.State == AgentState.NeedsYou ? Lang.T("Waiting for your answer") : label);
        var before = s.Steps.AsEnumerable().Reverse().SkipWhile(x => x == now).Take(2).ToList();
        for (var i = before.Count - 1; i >= 0; i--)
        {
            var opacity = i == 0 ? 0.85 : 0.6;
            all.Children.Add(Ui.Text(before[i], "Text.Caption", 11.5).With(t => { t.Opacity = opacity; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; t.Margin = new Thickness(0, 0, 6, 2); }));
        }
        var last = Ui.Grid("*,auto");
        last.Children.Add(Ui.Text(now, "Text.Body", 13).With(t => { t.Foreground = ink; t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxHeight = 36; }));
        if (AgentWindow.Exists(s.Window))
            last.Children.Add(Kit.Btn(AgentWindow.Label(s.Window), () => { Collapse(); AgentWindow.Show(s.Window); }, Glyph.Launch, s.State == AgentState.NeedsYou)
                .With(b => { b.Margin = new Thickness(10, 0, 4, 0); b.VerticalAlignment = VerticalAlignment.Center; if (s.State == AgentState.NeedsYou) { b.Background = ink; b.Foreground = Brushes.Black; } }).At(0, 1));
        all.Children.Add(last);
        card.Child = all;
        return card;
    }

    /// <summary>Read, edit, test, done: a dot for each, joined by a line that fills as it goes. The stage it is at opens into a pill with its name.</summary>
    private static StackPanel AgentTrack(AgentSession s, Color color)
    {
        var track = new StackPanel { Orientation = Orientation.Horizontal, Height = 20 };
        var ink = new SolidColorBrush(color);
        var soft = new SolidColorBrush(Color.FromArgb(0x40, color.R, color.G, color.B));
        var phases = new[] { (AgentPhase.Read, Lang.T("Read")), (AgentPhase.Edit, Lang.T("Edit")), (AgentPhase.Test, Lang.T("Test")), (AgentPhase.Done, Lang.T("Done")) };
        foreach (var (phase, name) in phases)
        {
            var here = s.Phase == phase;
            var been = here || s.Visited.Contains(phase);
            if (track.Children.Count > 0)
            {
                var line = new Border { Width = 26, Height = 2, CornerRadius = new CornerRadius(1), Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
                if (been) line.Background = soft; else line.SetResourceReference(Border.BackgroundProperty, "T.Track");
                track.Children.Add(line);
            }
            var stop = new Border { VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(10) };
            if (here)
            {
                stop.Height = 20; stop.Padding = new Thickness(9, 0, 9, 0); stop.Background = soft;
                stop.Child = Ui.Text(name, "Text.Caption", 11.5).With(t => { t.Foreground = ink; t.FontWeight = FontWeights.SemiBold; t.VerticalAlignment = VerticalAlignment.Center; });
            }
            else
            {
                stop.Width = stop.Height = 8;
                stop.ToolTip = name;
                if (been) stop.Background = ink; else stop.SetResourceReference(Border.BackgroundProperty, "T.Track");
            }
            track.Children.Add(stop);
        }
        System.Windows.Automation.AutomationProperties.SetName(track, Lang.F($"Stage: {(phases.FirstOrDefault(p => p.Item1 == s.Phase).Item2 ?? Lang.T("starting"))}"));
        return track;
    }

    private FrameworkElement AgentRow(AgentSession s)
    {
        var (glyph, color, label) = AgentLook(s.State);
        var ink = new SolidColorBrush(color);
        var row = new Border { Margin = new Thickness(0, 0, 4, 6), Padding = new Thickness(8, 7, 6, 7), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1) };
        row.SetResourceReference(Border.BackgroundProperty, "T.Input");
        row.BorderBrush = s.State == AgentState.NeedsYou ? new SolidColorBrush(Color.FromArgb(0x90, color.R, color.G, color.B)) : Brushes.Transparent;

        var g = Ui.Grid("auto,*,auto,auto", "auto,auto");
        var tile = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 10, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x30, color.R, color.G, color.B)),
            Child = Ui.Icon(glyph, 15, "T.Text").With(t => { t.Foreground = ink; t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }),
        };
        Grid.SetRowSpan(tile, 2);
        g.Children.Add(tile);
        g.Children.Add(Ui.Text(s.Heading, "Text.Body", 13).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }).At(0, 1));
        var status = s.State is AgentState.Working or AgentState.NeedsYou ? Said(s, label) : label;
        g.Children.Add(Ui.Text(status, "Text.Caption", 11.5).With(t => { t.Foreground = ink; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; t.Margin = new Thickness(0, 2, 6, 0); }).At(1, 1));
        g.Children.Add(Ui.Text(AgentBoard.Ago(DateTime.Now - s.Since), "Text.Caption", 11).With(t => { t.HorizontalAlignment = HorizontalAlignment.Right; t.Margin = new Thickness(6, 0, 4, 0); }).At(0, 2));
        var where = s.Folder.Length > 0 ? $"{s.AgentName} · {s.Folder}" : s.AgentName;
        g.Children.Add(Ui.Text(where, "Text.Caption", 11).With(t => { t.HorizontalAlignment = HorizontalAlignment.Right; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; t.MaxWidth = 170; t.Margin = new Thickness(6, 2, 4, 0); }).At(1, 2));
        var remove = Ui.IconButton(Glyph.Cancel, "Remove from the list", () => Hub.Island.Agents.Remove(s), 24).At(0, 3);
        Grid.SetRowSpan(remove, 2);
        g.Children.Add(remove);
        row.Child = g;
        row.ToolTip = $"{s.AgentName} · {label}{(s.Folder.Length > 0 ? " · " + s.Folder : "")}";
        return row;
    }

    /// <summary>Preview (Island settings › Preview): the card a session shows when it needs you. Leaves the real list alone.</summary>
    private void DemoAgents() =>
        ShowCard(GlyphBell, Lang.T("Claude Code needs you"), Lang.T("Claude needs your permission to use Bash · storefront"), AgentWaiting, 5, actions: [(Glyph.Launch, Lang.T("Back to terminal"), () => { })]);
}
