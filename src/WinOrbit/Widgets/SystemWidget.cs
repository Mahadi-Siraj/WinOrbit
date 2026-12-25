using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

internal sealed class SystemWidget : WidgetView
{
    private IDisposable? _sub;
    private readonly Dictionary<string, (TextBlock Value, SegmentBar? Bar, Ring? Ring)> _rows = new();
    private readonly Sparkline _spark = new() { Height = 34 };
    private readonly TextBlock _footer = WidgetLook.Data("", 10.5, "T.Text3");
    /// <summary>The parts that only show when the widget is tall enough (Large): header, graph, network and footer.</summary>
    private readonly List<FrameworkElement> _tallOnly = new();

    /// <summary>The slashes look: (lit slashes, unlit slashes) for each part.</summary>
    private readonly Dictionary<string, (System.Windows.Documents.Run Lit, System.Windows.Documents.Run Off)> _slashes = new();
    internal const int SlashCount = 20;

    public SystemWidget(WidgetInstance i) : base(i)
    {
        if (Instance.Variant == "slashes")
        {
            // A terminal readout for desktop skins: "CPU ////////////////////  12.5%", lit slashes bright and the rest faint.
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var (id, label) in new[] { ("cpu", "CPU"), ("ram", "RAM"), ("gpu", "GPU") })
            {
                var line = new TextBlock { FontFamily = WidgetLook.Mono, FontSize = 13, Margin = new Thickness(0, 0, 0, 5) };
                var name = new System.Windows.Documents.Run(label + " ");
                name.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "T.Text");
                var lit = new System.Windows.Documents.Run("");
                lit.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "T.Text");
                var off = new System.Windows.Documents.Run(new string('/', SlashCount));
                off.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "T.Track");
                var value = new TextBlock { FontFamily = WidgetLook.Mono, FontSize = 13, MinWidth = 64, TextAlignment = TextAlignment.Right, Text = "—" };
                value.SetResourceReference(TextBlock.ForegroundProperty, "T.Text");
                line.Inlines.Add(name); line.Inlines.Add(lit); line.Inlines.Add(off);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(line); row.Children.Add(value);
                lines.Children.Add(row);
                _rows[id] = (value, null, null);
                _slashes[id] = (lit, off);
            }
            var dashes = new Shapes.Line { X2 = 1, Stretch = Stretch.Fill, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 }, Margin = new Thickness(0, 2, 0, 0) };
            dashes.SetResourceReference(Shapes.Shape.StrokeProperty, "T.Text3");
            lines.Children.Add(dashes);
            Children.Add(lines);
            return;
        }
        if (Instance.Variant == "rings")
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            foreach (var (id, label) in new[] { ("cpu", "CPU"), ("ram", "RAM"), ("gpu", "GPU") })
            {
                // A fixed 100 × 100 dial scaled as a whole, so the figures always sit inside the ring.
                var dial = new Grid { Width = 100, Height = 100 };
                var ring = new Ring { Thickness = 6 };
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                var value = WidgetLook.Big(27).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Text = "—"; });
                sp.Children.Add(value);
                sp.Children.Add(WidgetLook.Caps(label, 9.5).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 3, 0, 0); }));
                dial.Children.Add(ring); dial.Children.Add(sp);
                grid.Children.Add(new Viewbox { Child = dial, Margin = new Thickness(4) });
                _rows[id] = (value, null, ring);
            }
            Children.Add(grid);
            return;
        }

        // The HUD: a label and a figure over a segmented meter for each part, network and uptime below.
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var head = WidgetLook.Head("System");
        stack.Children.Add(head); _tallOnly.Add(head);
        if (Instance.Variant == "graph") { stack.Children.Add(_spark.With(s => s.Margin = new Thickness(0, 0, 0, 12))); _tallOnly.Add(_spark); }
        foreach (var (id, label) in new[] { ("cpu", "CPU"), ("ram", "Memory"), ("gpu", "GPU") })
        {
            var line = Ui.Grid("*,auto");
            line.Children.Add(WidgetLook.Caps(label));
            var value = WidgetLook.Data("—", 12, "T.Text").At(0, 1);
            line.Children.Add(value);
            stack.Children.Add(line);
            var bar = new SegmentBar { Margin = new Thickness(0, 6, 0, 12) };
            stack.Children.Add(bar);
            _rows[id] = (value, bar, null);
        }
        var net = Ui.Grid("*,auto");
        net.Children.Add(WidgetLook.Caps("Network"));
        var rate = WidgetLook.Data("—", 12, "T.Text").At(0, 1);
        net.Children.Add(rate);
        net.Margin = new Thickness(0, 0, 0, 10);
        stack.Children.Add(net); _tallOnly.Add(net);
        _rows["net"] = (rate, null, null);
        stack.Children.Add(_footer); _tallOnly.Add(_footer);
        Children.Add(stack);
        // Medium (one row high) keeps just the three meters; Large shows everything.
        SizeChanged += (_, e) =>
        {
            var tall = e.NewSize.Height >= 200;
            foreach (var part in _tallOnly) part.Visibility = tall ? Visibility.Visible : Visibility.Collapsed;
            stack.VerticalAlignment = tall ? VerticalAlignment.Top : VerticalAlignment.Center;   // the header sits at the top, like every other widget's
        };
    }

    private void OnSample(SystemSample s)
    {
        void Set(string id, double? pct, string text)
        {
            if (!_rows.TryGetValue(id, out var r)) return;
            if (r.Value.Text != text) r.Value.Text = text;
            r.Bar?.Set(pct ?? 0);
            if (r.Ring is not null) r.Ring.Value = (pct ?? 0) / 100;
            if (_slashes.TryGetValue(id, out var sl))
            {
                var (lit, off) = Slashes(pct);
                if (sl.Lit.Text != lit) { sl.Lit.Text = lit; sl.Off.Text = off; }
            }
        }
        if (Instance.Variant == "slashes")
        {
            Set("cpu", s.Cpu, $"{s.Cpu:0.0}%");
            Set("ram", s.Ram, $"{s.Ram:0.0}%");
            Set("gpu", s.Gpu, s.Gpu is { } pg ? $"{pg:0.0}%" : "n/a");
            return;
        }
        Set("cpu", s.Cpu, $"{s.Cpu:0}%");
        Set("ram", s.Ram, Instance.Variant == "rings" ? $"{s.Ram:0}%" : $"{s.RamUsedGb:0.0}/{s.RamTotalGb:0} GB");
        Set("gpu", s.Gpu, s.Gpu is { } g ? (s.GpuTemp is { } t && Instance.Variant != "rings" ? $"{g:0}% · {t:0}°C" : $"{g:0}%") : "n/a");
        Set("net", null, $"↓{Fmt.Rate(s.NetDown)}  ↑{Fmt.Rate(s.NetUp)}");
        var footer = Lang.F($"disk {s.DiskActive:0}%  ·  up {Fmt.Uptime(s.Uptime)}{(s.Battery is { } b ? Lang.F($"  ·  battery {b}%") : "")}");
        if (_footer.Text != footer) _footer.Text = footer;
        if (Instance.Variant == "graph") _spark.Update(Hub.Monitor.CpuHistory);
    }

    protected override void OnStart() => _sub = Hub.Monitor.Subscribe(OnSample);
    protected override void OnStop() { _sub?.Dispose(); _sub = null; }
    public override void BuildMenu(ItemCollection items) => items.Add(Choice("Style", "variant", ("Meters", ""), (Lang.T("Meters + CPU graph"), "graph"), ("Rings", "rings"), ("Slashes", "slashes")));

    /// <summary>The slashes readout for a percentage: the lit and the unlit part, together always <see cref="SlashCount"/> long.</summary>
    internal static (string Lit, string Off) Slashes(double? percent)
    {
        var lit = WidgetLook.Lit(percent ?? 0, SlashCount);
        return (new string('/', lit), new string('/', SlashCount - lit));
    }
}
