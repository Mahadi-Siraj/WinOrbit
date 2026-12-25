using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// The window a coding agent runs in, so that the island can take you back to it. The hook command finds it once, by going up from
/// itself through the programs that started it to the first with a window (the terminal, an editor or the tool's own app).
/// </summary>
internal static class AgentWindow
{
    /// <summary>Where the way up ends: everything is started by these, and their windows are never the agent's.</summary>
    private static readonly string[] Shells = ["explorer", "services", "svchost", "winlogon", "sihost", "userinit"];
    private static readonly string[] Terminals = ["WindowsTerminal", "WindowsTerminalPreview", "OpenConsole", "conhost", "cmd", "powershell", "pwsh", "wezterm-gui", "alacritty", "mintty", "Hyper", "Tabby", "warp", "ghostty", "kitty"];

    /// <summary>The programs above <paramref name="start"/>, nearest first.</summary>
    internal static List<uint> Above(IReadOnlyDictionary<uint, (uint Parent, string Name)> all, uint start)
    {
        var way = new List<uint>();
        var at = start;
        while (way.Count < 32 && all.TryGetValue(at, out var p) && p.Parent != 0 && !way.Contains(p.Parent) && p.Parent != start)
        {
            if (!all.TryGetValue(p.Parent, out var parent) || Shells.Contains(parent.Name, StringComparer.OrdinalIgnoreCase)) break;
            way.Add(p.Parent);
            at = p.Parent;
        }
        return way;
    }

    /// <summary>The window above this process, or 0.</summary>
    internal static long Find()
    {
        var way = Above(Native.Processes(), (uint)Environment.ProcessId);
        if (way.Count == 0) return 0;
        var best = (Rank: int.MaxValue, Window: IntPtr.Zero);
        Native.EnumWindows((h, _) =>
        {
            // The first one found of a program is its front one: windows come in their order on the screen.
            if (!Usable(h)) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            var rank = way.IndexOf(pid);
            if (rank >= 0 && rank < best.Rank) best = (rank, h);
            return true;
        }, IntPtr.Zero);
        return best.Window;
    }

    /// <summary>A normal window of its own: visible, with a title and not another window's dialog.</summary>
    private static bool Usable(IntPtr h) => Native.IsWindowVisible(h) && Native.GetWindow(h, 4 /* GW_OWNER */) == IntPtr.Zero && Native.GetWindowTextLength(h) > 0;

    /// <summary>Not closed; it may be hidden, as an app in the tray is.</summary>
    internal static bool Open(long window) => Native.IsWindow((IntPtr)window);

    /// <summary>The program a window belongs to; 0 when it is closed.</summary>
    internal static uint ProgramOf(long window) => window == 0 ? 0 : Native.GetWindowThreadProcessId((IntPtr)window, out var pid) == 0 ? 0 : pid;

    /// <summary>Whether a program still has a window, as a terminal does after one of its tabs moved to a window of its own.</summary>
    internal static bool HasWindow(uint program)
    {
        var found = false;
        if (program != 0) Native.EnumWindows((h, _) =>
        {
            Native.GetWindowThreadProcessId(h, out var pid);
            found = pid == program && Usable(h);
            return !found;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>On the screen or the taskbar, so there is something to go back to.</summary>
    internal static bool Exists(long window) => window != 0 && Usable((IntPtr)window);

    /// <summary>Whether you are looking at it already.</summary>
    internal static bool InFront(long window) => window != 0 && Native.GetForegroundWindow() == (IntPtr)window;

    internal static void Show(long window)
    {
        if (!Exists(window)) return;
        if (Native.IsIconic((IntPtr)window)) Native.ShowWindowAsync((IntPtr)window, 9 /* SW_RESTORE */);
        Native.SetForegroundWindow((IntPtr)window);
    }

    /// <summary>What the button that leads there says.</summary>
    internal static string Label(long window)
    {
        Native.GetWindowThreadProcessId((IntPtr)window, out var pid);
        return Label(Native.Processes().TryGetValue(pid, out var p) ? p.Name : "");
    }

    internal static string Label(string program) => Terminals.Contains(program, StringComparer.OrdinalIgnoreCase) ? Lang.T("Back to terminal") : Lang.T("Back to its window");
}
