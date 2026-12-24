namespace WinOrbit.Core;

/// <summary>An app kept in the dock: a Start menu app by its id, or a program by its file.</summary>
public sealed class DockPin
{
    public string AppId { get; set; } = "";
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>WinOrbit's own dock (AppDock/). Off by default.</summary>
public sealed class DockSettings
{
    public bool Enabled { get; set; }
    /// <summary>"Bottom", "Top", "Left" or "Right".</summary>
    public string Edge { get; set; } = "Bottom";
    public double IconSize { get; set; } = 40;
    /// <summary>Slide away until the pointer touches the edge.</summary>
    public bool AutoHide { get; set; } = true;
    /// <summary>Open apps that are not pinned.</summary>
    public bool ShowRunning { get; set; } = true;
    public bool EveryScreen { get; set; }
    public List<DockPin> Pins { get; set; } = [];
    /// <summary>Apps never shown, by the key they are grouped under.</summary>
    public List<string> HiddenApps { get; set; } = [];
}
