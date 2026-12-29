using System.Text.Json.Serialization;

namespace WinOrbit.Core;

/// <summary>Where the windows of some apps were, under a name. What the windows showed or were called is not kept.</summary>
public sealed class SavedDesk
{
    public string Name { get; set; } = "";
    /// <summary>Front-most first.</summary>
    public List<DeskWindow> Windows { get; set; } = new();
}

public sealed class DeskWindow
{
    /// <summary>The path of the program, or the id of an app from the Store.</summary>
    public string App { get; set; } = "";
    public string Name { get; set; } = "";
    public string Screen { get; set; } = "";
    /// <summary>Parts of the screen's usable area, 0 to 1.</summary>
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 0.5;
    public double Height { get; set; } = 0.5;
    /// <summary>Maximised; the other numbers are its size when it is made smaller again.</summary>
    public bool Full { get; set; }
}

public sealed class WidgetInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Kind { get; set; } = "clock";
    public string Monitor { get; set; } = "";
    /// <summary>Position in physical pixels relative to the monitor's top-left corner.</summary>
    public double X { get; set; } = 80;
    public double Y { get; set; } = 80;
    /// <summary>Size in device-independent units; WPF scales it for the monitor's DPI.</summary>
    public double Width { get; set; } = 280;
    public double Height { get; set; } = 150;
    public double Opacity { get; set; } = 1.0;
    public bool Visible { get; set; } = true;
    public bool Pinned { get; set; }
    public string Variant { get; set; } = "";
    public Dictionary<string, string> Options { get; set; } = new();

    public WidgetInstance Clone()
    {
        var c = (WidgetInstance)MemberwiseClone();
        c.Options = new Dictionary<string, string>(Options);
        return c;
    }

    public string Opt(string key, string fallback = "") => Options.TryGetValue(key, out var v) ? v : fallback;
}

public sealed class Profile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "Profile";
    public string Description { get; set; } = "";
    public string Glyph { get; set; } = "\uE771";
    public bool BuiltIn { get; set; }
    public string ThemeId { get; set; } = "pure-liquid-glass";
    public IslandSettings Island { get; set; } = new();
    public List<WidgetInstance> Widgets { get; set; } = new();
    public LayoutSettings Layout { get; set; } = new();
    public bool ReducedMotion { get; set; }
    /// <summary>Optional monitor brightness (0-100) applied where DDC/CI is supported. Null leaves it alone.</summary>
    public int? Brightness { get; set; }
    /// <summary>Liquid glass as it was, in a desktop kept for "Restore previous" before a set changed it. Profiles leave it alone (null).</summary>
    public bool? LiquidGlass { get; set; }
}

/// <summary>
/// A desktop set: one whole look in one click: the clock skin, its matching pieces, the island's glance, the theme and
/// liquid glass. Lighter than a profile: it leaves the island's other settings, the layout options and motion alone.
/// Widget X and Y are the centre of each widget as a share (0..1) of the display's work area, so a set fits any screen
/// and can be shared as a file.
/// </summary>
public sealed class DesktopSet
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "My set";
    public string Description { get; set; } = "";
    [JsonIgnore] public bool BuiltIn { get; set; }
    /// <summary>The theme to switch to; empty keeps the current one.</summary>
    public string ThemeId { get; set; } = "";
    /// <summary>What the collapsed island shows; empty keeps the current choice.</summary>
    public string Glance { get; set; } = "";
    /// <summary>Liquid glass on or off; null keeps the current choice.</summary>
    public bool? LiquidGlass { get; set; }
    public List<WidgetInstance> Widgets { get; set; } = new();
}

/// <summary>A desktop set saved as a file to share (.winorbitset): the set, plus its theme when that is your own.</summary>
public sealed class DesktopSetFile
{
    public string Format { get; set; } = "winorbit-desktop-set";
    public int Version { get; set; } = 1;
    public DesktopSet? Set { get; set; }
    public Theme? Theme { get; set; }
}
