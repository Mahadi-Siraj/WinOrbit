using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Island;

/// <summary>
/// The Usage tab (opt-in): how much Claude Code has used, from the files Claude Code keeps on this PC. A ring for the
/// current 5-hour window (against your busiest one), when it resets, the last seven days as bars, and today by model
/// and project. Files are only read while this tab is open.
/// </summary>
public partial class IslandWindow
{
    private const string GlyphUsage = "";
    private DispatcherTimer? _usageClock;
    private bool _usageWatching;
    private Action? _usageChanged;

    private static AiUsage Usage => Hub.AiUsage ??= new AiUsage();

    /// <summary>Read and follow Claude Code's files only while the Usage tab is open on this island.</summary>
    private void UpdateUsageLife()
    {
        var need = _expanded && _tab == "usage" && S.AiUsage && IsVisible;
        if (need == _usageWatching) return;
        _usageWatching = need;
        if (need)
        {
            _usageChanged = () => Dispatcher.BeginInvoke(() => { if (_expanded && _tab == "usage") RenderUsage(); });
            Usage.Changed += _usageChanged;
            Usage.Watch(true);
            _ = Usage.RefreshAsync();
            _usageClock ??= new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) => { if (_expanded && _tab == "usage") RenderUsage(); }, Dispatcher);
            _usageClock.Start();
        }
        else
        {
            if (_usageChanged is not null) Usage.Changed -= _usageChanged;
            _usageChanged = null;
            if (Hub.Island?.AnyShowingUsage(this) != true) Usage.Watch(false);
            _usageClock?.Stop();
        }
    }

    /// <summary>Whether this island currently shows the Usage tab.</summary>
    public bool ShowingUsage => _usageWatching;

    private static SolidColorBrush ModelBrush(string family)
    {
        var c = family switch
        {
            "Opus" => Color.FromRgb(0xB3, 0x8C, 0xFF),
            "Sonnet" => Color.FromRgb(0xFF, 0x9F, 0x5A),
            "Haiku" => Color.FromRgb(0x4C, 0xD6, 0xC5),
            "Fable" => Color.FromRgb(0xFF, 0x7E, 0xB6),
            _ => Color.FromRgb(0x8E, 0xA4, 0xC8),
        };
        return c.Solid();
    }

    private void RenderUsage()
    {
        TabUsage.Children.Clear();
        if (!AiUsage.Found)
        {
            TabUsage.Children.Add(UsageEmpty(Lang.T("Claude Code isn't on this PC"),
                Lang.T("The Usage tab reads the session files Claude Code keeps in your user folder (.claude\\projects). Install Claude Code, use it once, and its usage shows here.")));
            return;
        }
        if (!Usage.Ready)
        {
            TabUsage.Children.Add(UsageEmpty(Lang.T("Reading your usage…"), Lang.T("Only token counts, times, model names and project folder names are read. The conversations are skipped, and nothing leaves this PC.")));
            return;
        }
        var sum = Usage.Summary();
        if (!sum.Any)
        {
            TabUsage.Children.Add(UsageEmpty(Lang.T("No Claude Code use this month"), Lang.T("Use Claude Code and the tab fills in as it works: the current 5-hour window, the last seven days, and today by model.")));
            return;
        }

        var root = Ui.Grid("*", "auto,*,auto");
        root.Children.Add(UsageHero(sum));
        root.Children.Add(UsageDays(sum).At(1, 0));
        root.Children.Add(UsageToday(sum).At(2, 0));
        TabUsage.Children.Add(root);
    }

    private static FrameworkElement UsageEmpty(string title, string body)
    {
        var s = new StackPanel { Margin = new Thickness(6, 10, 6, 0) };
        s.Children.Add(Ui.Icon(GlyphUsage, 22, "T.Own.ai").With(t => t.HorizontalAlignment = HorizontalAlignment.Left));
        s.Children.Add(Ui.Text(title, "Text.Sub", 14).With(t => t.Margin = new Thickness(0, 10, 0, 0)));
        s.Children.Add(Ui.Text(body, "Text.Caption", 11.5).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 6, 0, 12); }));
        s.Children.Add(Kit.Btn("Turn off", () => { S.AiUsage = false; Hub.Store.Save(); Hub.Island.Apply(); }).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        return s;
    }

    // The page is drawn again every half minute: the ring and the bars go on from where they stood.
    private Ring? _usageRing;
    private ScaleTransform[]? _usageGrown;

    /// <summary>The ring for the current 5-hour window and what it means.</summary>
    private FrameworkElement UsageHero(UsageSummary sum)
    {
        var g = Ui.Grid("auto,*", "auto");
        var block = sum.Current;
        var used = block?.Tokens ?? 0;
        var scale = Math.Max(sum.Busiest, used);
        var ring = new Ring { Width = 96, Height = 96, Thickness = 6, Value = scale > 0 ? (double)used / scale : 0 };
        if (!Motion.Still && ring.Value > 0)
        {
            var to = ring.Value;
            ring.Value = _usageRing?.Value ?? 0;
            Motion.To(ring, Ring.ValueProperty, to, 620, Motion.Settle);
        }
        _usageRing = ring;
        var centre = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        centre.Children.Add(Ui.Text(block is null ? "—" : AiUsage.Tokens(used), "Text.Body", 17, FontWeights.SemiBold).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        centre.Children.Add(Ui.Text("tokens", "Text.Caption", 10.5).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        var ringBox = new Grid { Width = 96, Height = 96, Margin = new Thickness(2, 0, 16, 0), Children = { ring, centre } };
        ringBox.ToolTip = sum.Busiest > 0 ? Lang.F($"Ring: this window against your busiest 5 hours this month ({AiUsage.Tokens(sum.Busiest)} tokens)") : Lang.T("Ring: fills against your busiest 5 hours once you have one");
        g.Children.Add(ringBox);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(Ui.Text("Claude Code", "Text.Body", 14, FontWeights.SemiBold));
        if (sum.Models.Count > 0)
        {
            var family = sum.Models[0].Model;
            var brush = ModelBrush(family);
            title.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x38, brush.Color.R, brush.Color.G, brush.Color.B)),
                Child = new TextBlock { Text = family, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = brush },
            });
        }
        info.Children.Add(title);
        if (block is not null)
        {
            var now = DateTime.UtcNow;
            var resets = new TextBlock { Margin = new Thickness(0, 6, 0, 0), FontSize = 13 };
            resets.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
            resets.Inlines.Add(new System.Windows.Documents.Run(Lang.T("Resets in ")));
            var left = new System.Windows.Documents.Run(AiUsage.Left(block.End - now)) { FontWeight = FontWeights.SemiBold };
            left.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "T.Own.ai");
            resets.Inlines.Add(left);
            info.Children.Add(resets);
            var from = block.Start.ToLocalTime();
            var to = block.End.ToLocalTime();
            var fmt = Hub.Settings.General.Use24Hour ? "HH:mm" : "h:mm tt";
            info.Children.Add(Ui.Text((block.Replies == 1 ? Lang.F($"Window {from.ToString(fmt)} – {to.ToString(fmt)} · {block.Replies} reply") : Lang.F($"Window {from.ToString(fmt)} – {to.ToString(fmt)} · {block.Replies} replies")), "Text.Caption", 11.5).With(t => t.Margin = new Thickness(0, 3, 0, 0)));
            info.Children.Add(Ui.Text(Lang.F($"{AiUsage.Tokens(block.Fresh)} new · {AiUsage.Tokens(block.Tokens - block.Fresh)} read from cache"), "Text.Caption", 11.5).With(t => t.Margin = new Thickness(0, 2, 0, 0)));
        }
        else
        {
            info.Children.Add(Ui.Text(Lang.T("No 5-hour window running"), "Text.Body", 13).With(t => t.Margin = new Thickness(0, 6, 0, 0)));
            info.Children.Add(Ui.Text(Lang.F($"Your next message starts one{LastUsed(sum.LastAt)}"), "Text.Caption", 11.5).With(t => t.Margin = new Thickness(0, 3, 0, 0)));
        }
        g.Children.Add(info.At(0, 1));
        return g;
    }

    private static string LastUsed(DateTime? last)
    {
        if (last is not { } at) return "";
        var t = DateTime.UtcNow - at;
        return t.TotalDays >= 1 ? Lang.F($" · last used {at.ToLocalTime():ddd d MMM}") : (t.TotalSeconds < 45 ? Lang.F($" · last used {AgentBoard.Ago(t)}") : Lang.F($" · last used {AgentBoard.Ago(t)} ago"));
    }

    /// <summary>The last seven days as bars, today in the accent colour.</summary>
    private FrameworkElement UsageDays(UsageSummary sum)
    {
        var box = new Grid { Margin = new Thickness(2, 12, 2, 6) };
        box.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        box.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var head = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        head.Children.Add(Ui.Text(Lang.T("LAST 7 DAYS"), "Text.Caption", 10, FontWeights.SemiBold).With(t => t.Opacity = 0.8));
        head.Children.Add(Ui.Text(Lang.F($"{AiUsage.Tokens(sum.Days.Sum())} tokens"), "Text.Caption", 10.5).With(t => t.HorizontalAlignment = HorizontalAlignment.Right));
        box.Children.Add(head);

        var bars = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, Rows = 1 };
        var max = Math.Max(1, sum.Days.Max());
        var today = DateTime.Today;
        var grown = new ScaleTransform[7];
        for (var i = 0; i < 7; i++)
        {
            var day = today.AddDays(i - 6);
            var tokens = sum.Days[i];
            var isToday = i == 6;
            var share = (double)tokens / max;
            var col = new Grid { Margin = new Thickness(5, 0, 5, 0) };
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var bar = new Rectangle { RadiusX = 5, RadiusY = 5, VerticalAlignment = VerticalAlignment.Bottom, RenderTransformOrigin = new Point(0.5, 1) };
            bar.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "T.Own.ai");
            if (!isToday) bar.Opacity = 0.38;
            var track = new Border { CornerRadius = new CornerRadius(5), Opacity = 0.55 };
            track.SetResourceReference(Border.BackgroundProperty, "T.Input");
            var holder = new Grid { Width = 22, HorizontalAlignment = HorizontalAlignment.Center, Children = { track, bar } };
            holder.SizeChanged += (_, e) => bar.Height = Math.Max(tokens > 0 ? 4 : 0, e.NewSize.Height * share);
            if (!Motion.Still)
            {
                var grow = grown[i] = new ScaleTransform(1, _usageGrown?[i]?.ScaleY ?? 0);
                bar.RenderTransform = grow;
                Motion.To(grow, ScaleTransform.ScaleYProperty, 1, 420 + i * 40, Motion.Settle);
            }
            col.Children.Add(holder);
            col.Children.Add(Ui.Text(DayLetters(day.ToString("ddd")), "Text.Caption", 10).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 4, 0, 0); if (isToday) t.SetResourceReference(TextBlock.ForegroundProperty, "T.Text"); }).At(1, 0));
            col.ToolTip = Lang.F($"{day:ddd d MMM} · {AiUsage.Tokens(tokens)} tokens");
            bars.Children.Add(col);
        }
        _usageGrown = grown;
        Grid.SetRow(bars, 1);
        box.Children.Add(bars);
        return box;
    }

    /// <summary>Today in one line: how much, and a thin bar split by model.</summary>
    private FrameworkElement UsageToday(UsageSummary sum)
    {
        var s = new StackPanel { Margin = new Thickness(2, 0, 2, 0) };
        var line = new Grid();
        var where = sum.Projects.Count > 0 ? Lang.F($" · mostly {sum.Projects[0].Project}") : "";
        line.Children.Add(Ui.Text((sum.TodayReplies == 1 ? Lang.F($"Today {AiUsage.Tokens(sum.Today)} · {sum.TodayReplies} reply{where}") : Lang.F($"Today {AiUsage.Tokens(sum.Today)} · {sum.TodayReplies} replies{where}")), "Text.Caption", 11.5)
            .With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; t.Margin = new Thickness(0, 0, 120, 0); }));
        var legend = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var (model, tokens) in sum.Models.Take(3))
        {
            legend.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = ModelBrush(model), Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(Ui.Text($"{model} {Math.Round(100.0 * tokens / Math.Max(1, sum.Today))}%", "Text.Caption", 10.5).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        }
        line.Children.Add(legend);
        s.Children.Add(line);
        var split = new Grid { Height = 4, Margin = new Thickness(0, 6, 0, 0), ClipToBounds = true };
        var total = Math.Max(1, sum.Today);
        foreach (var (model, tokens) in sum.Models)
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, (double)tokens / total), GridUnitType.Star) });
        for (var i = 0; i < sum.Models.Count; i++)
            split.Children.Add(new Border { Background = ModelBrush(sum.Models[i].Model), CornerRadius = new CornerRadius(2), Margin = new Thickness(i == 0 ? 0 : 1.5, 0, 0, 0) }.At(0, i));
        if (sum.Models.Count == 0) split.Children.Add(new Border().With(b => b.SetResourceReference(Border.BackgroundProperty, "T.Input")));
        s.Children.Add(split);
        return s;
    }

    /// <summary>A day name cut to two letters; some languages' short names have only one.</summary>
    internal static string DayLetters(string shortName) => shortName.Length > 2 ? shortName[..2] : shortName;

    /// <summary>Preview (Island settings › Preview): opens the Usage tab.</summary>
    private void DemoUsage()
    {
        if (!S.AiUsage) { Peek(GlyphUsage, Lang.T("Turn on the Usage tab first")); return; }
        Expand(false);
        ShowTab("usage");
    }
}
