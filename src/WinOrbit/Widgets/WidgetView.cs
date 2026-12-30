using System.Windows;
using System.Windows.Controls;
using WinOrbit.Core;

namespace WinOrbit.Widgets;

/// <summary>Base class for the content of a widget. Start/Stop bracket every subscription and timer.</summary>
public abstract class WidgetView : Grid
{
    /// <summary>The one inner margin every widget uses, so their contents line up on the desktop.</summary>
    public const double Inset = 16;

    public WidgetInstance Instance { get; }
    public WidgetWindow? Host { get; internal set; }
    protected bool Running { get; private set; }

    protected WidgetView(WidgetInstance instance)
    {
        Instance = instance;
        Margin = new Thickness(Inset);
        if (Hub.Ready) Resources.MergedDictionaries.Add(Hub.Theme.ChosenAccent);   // the settings' previews look like the desktop
        // Every widget but the clock takes its text font from the clock's lettering (the clock sets the style).
        if (instance.Kind != "clock" && WidgetLook.Current.Text is { } family) System.Windows.Documents.TextElement.SetFontFamily(this, family);
    }

    public void Start() { if (Running) return; Running = true; OnStart(); }
    public void Stop() { if (!Running) return; Running = false; OnStop(); }
    protected abstract void OnStart();
    protected abstract void OnStop();

    /// <summary>Widget-specific entries for the right-click menu.</summary>
    public virtual void BuildMenu(ItemCollection items) { }

    /// <summary>A plain click on the widget: not a drag, and not on a button of its own.</summary>
    protected internal virtual void Click() { }
    /// <summary>The user put it on the desktop just now.</summary>
    protected internal virtual void Added() { }
    /// <summary>The user took hold of it or let go (<see cref="WidgetWindow.Held"/>).</summary>
    protected internal virtual void HeldChanged() { }

    /// <summary>The widget's whole width and height, margin included, also before it is laid out.</summary>
    protected double Across => ActualWidth > 0 ? ActualWidth + 2 * Inset : Instance.Width;
    protected double Down => ActualHeight > 0 ? ActualHeight + 2 * Inset : Instance.Height;

    protected void Save() => Hub.Store.Save();

    protected internal static MenuItem Item(string header, Action click, bool isChecked = false)
    {
        var m = new MenuItem { Header = Lang.T(header), IsChecked = isChecked };
        m.Click += (_, _) => click();
        return m;
    }

    protected MenuItem Choice(string header, string optionKey, params (string Label, string Value)[] options)
    {
        var parent = new MenuItem { Header = Lang.T(header) };
        var current = optionKey == "variant" ? Instance.Variant : Instance.Opt(optionKey);
        foreach (var (label, value) in options)
            parent.Items.Add(Item(label, () =>
            {
                if (optionKey == "variant") Instance.Variant = value; else Instance.Options[optionKey] = value;
                Save();
                Host?.Rebuild();
                if (optionKey == "variant" && Hub.Ready)
                {
                    if (Instance.Kind == "clock") Hub.Widgets.RefreshLettering();   // the other widgets follow the clock's style
                    Hub.Widgets.NotifyChanged();
                }
            }, current == value));
        return parent;
    }
}

public sealed record WidgetKind(string Id, string Name, string Description, string Glyph, string Category,
    double Width, double Height, double MinWidth, double MinHeight, Func<WidgetInstance, WidgetView> Create)
{
    /// <summary>The look a new widget of this kind starts with: "" (glass card) or "bare".</summary>
    public string DefaultStyle { get; init; } = "";

    public string Name { get; } = Lang.T(Name);
    public string Description { get; } = Lang.T(Description);
    public string Category { get; } = Lang.T(Category);
}

/// <summary>
/// The few sizes every widget comes in, like phone widgets: one unit and one gap, so widgets of different kinds line up
/// in a tidy grid. The corner grip still resizes freely; these are what the Size menu and new widgets use.
/// </summary>
public static class WidgetSizes
{
    public const double Unit = 160, Gap = 16;

    public static readonly (string Id, string Name, int Cols, int Rows)[] All =
    {
        ("s", "Small", 1, 1), ("m", "Medium", 2, 1), ("w", "Wide", 3, 1), ("l", "Large", 2, 2)
    };

    internal static Size Of(int cols, int rows) => new(cols * Unit + (cols - 1) * Gap, rows * Unit + (rows - 1) * Gap);

    internal static Size Of(string id)
    {
        foreach (var s in All) if (s.Id == id) return Of(s.Cols, s.Rows);
        return Of(2, 1);
    }

    /// <summary>The size's id when a widget is exactly one of the sizes, or null after a free resize.</summary>
    internal static string? Match(double width, double height)
    {
        foreach (var s in All)
        {
            var size = Of(s.Cols, s.Rows);
            if (Math.Abs(size.Width - width) < 0.5 && Math.Abs(size.Height - height) < 0.5) return s.Id;
        }
        return null;
    }

    /// <summary>The sizes a kind of widget fits in (its content needs at least its minimum size).</summary>
    internal static IEnumerable<(string Id, string Name)> Fitting(double minWidth, double minHeight)
    {
        foreach (var s in All)
        {
            var size = Of(s.Cols, s.Rows);
            if (size.Width >= minWidth && size.Height >= minHeight) yield return (s.Id, Lang.T(s.Name));
        }
    }
}
