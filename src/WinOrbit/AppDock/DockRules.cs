using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.AppDock;

/// <summary>A window on screen that belongs in the dock. <paramref name="Key"/> is the app it is grouped under.</summary>
internal sealed record DockWindowInfo(IntPtr Handle, string Key, string Exe, string Title);

/// <summary>One place in the dock: a pinned app, a running one, or both.</summary>
internal sealed record DockItem(string Key, DockPin? Pin, IReadOnlyList<DockWindowInfo> Windows)
{
    public bool Running => Windows.Count > 0;
}

internal enum DockClick { Launch, Front, Minimise, Choose }

/// <summary>The dock's decisions, apart from any window so that each can be tested.</summary>
internal static class DockRules
{
    internal const long AppWindow = 0x40000, ToolWindow = 0x80, NoActivate = 0x08000000;
    internal const int SmallestIcon = 24;

    /// <summary>Windows' own rules for a taskbar button: a window may ask for one or refuse it; a window that belongs to another has none.</summary>
    internal static bool Belongs(bool visible, bool cloaked, long exStyle, bool owned, bool titled)
    {
        if (!visible || cloaked || !titled) return false;
        if ((exStyle & AppWindow) != 0) return true;
        return (exStyle & (ToolWindow | NoActivate)) == 0 && !owned;
    }

    /// <summary>What a window is grouped under: the id it gives itself, else its app's, else its program file.</summary>
    internal static string GroupKey(string? windowId, string? processId, string? exe) =>
        !string.IsNullOrWhiteSpace(windowId) ? windowId : !string.IsNullOrWhiteSpace(processId) ? processId : (exe ?? "").ToLowerInvariant();

    /// <summary>An app pinned by its id may open windows that only show their program file, so either one is enough.</summary>
    internal static bool Matches(DockPin pin, DockWindowInfo w) =>
        pin.AppId.Length > 0 && pin.AppId.Equals(w.Key, StringComparison.OrdinalIgnoreCase)
        || pin.Path.Length > 0 && pin.Path.Equals(w.Exe, StringComparison.OrdinalIgnoreCase);

    /// <summary>Pinned apps first, in your order. Then the other open ones, which keep their places: a new one joins at the end.</summary>
    internal static List<DockItem> Merge(IReadOnlyList<DockPin> pins, IReadOnlyList<DockWindowInfo> windows, IReadOnlyList<DockItem> before, IReadOnlyCollection<string> hidden)
    {
        var left = windows.Where(w => !hidden.Contains(w.Key, StringComparer.OrdinalIgnoreCase)).ToList();
        var items = new List<DockItem>();
        foreach (var pin in pins)
        {
            var own = left.Where(w => Matches(pin, w)).ToList();
            left.RemoveAll(own.Contains);
            items.Add(new DockItem(pin.AppId.Length > 0 ? pin.AppId : pin.Path, pin, own));
        }
        var places = before.Where(i => i.Pin is null).Select(i => i.Key).ToList();
        items.AddRange(left.GroupBy(w => w.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DockItem(g.Key, null, g.ToList()))
            .OrderBy(i => places.FindIndex(k => k.Equals(i.Key, StringComparison.OrdinalIgnoreCase)) is >= 0 and var p ? p : int.MaxValue));   // a stable sort: new ones stay as they came
        return items;
    }

    /// <summary>What a click does. With several windows open it lets you choose; it never minimises them all.</summary>
    internal static DockClick OnClick(IReadOnlyList<DockWindowInfo> windows, IntPtr front) => windows.Count switch
    {
        0 => DockClick.Launch,
        1 => windows[0].Handle == front ? DockClick.Minimise : DockClick.Front,
        _ => DockClick.Choose,
    };

    /// <summary>Icons shrink to fit the edge; when they would get too small to hit, the dock scrolls instead.</summary>
    internal static (double Icon, bool Scrolls) Fit(int count, double icon, double gap, double available)
    {
        if (count <= 0 || count * (icon + gap) <= available) return (icon, false);
        var fits = Math.Floor(available / count - gap);
        return fits >= SmallestIcon ? (fits, false) : (SmallestIcon, true);
    }

    /// <summary>Where the dock's window goes, in screen pixels: the middle of its edge, <paramref name="away"/> from it.</summary>
    internal static (int X, int Y) Spot(string edge, Native.RECT work, int width, int height, int away) => edge switch
    {
        "Left" => (work.Left + away, work.Top + (work.Height - height) / 2),
        "Right" => (work.Right - width - away, work.Top + (work.Height - height) / 2),
        "Top" => (work.Left + (work.Width - width) / 2, work.Top + away),
        _ => (work.Left + (work.Width - width) / 2, work.Bottom - height - away),
    };

    /// <summary>A window's picture inside a box: its own shape, never blown up.</summary>
    internal static (int Width, int Height) FitPicture(int width, int height, int boxWidth, int boxHeight)
    {
        if (width <= 0 || height <= 0) return (0, 0);
        var scale = Math.Min(1.0, Math.Min((double)boxWidth / width, (double)boxHeight / height));
        return (Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
    }

    /// <summary>Moves a pin to another place; anything out of range leaves the list as it is.</summary>
    internal static List<DockPin> Reorder(IReadOnlyList<DockPin> pins, int from, int to)
    {
        var list = pins.ToList();
        if (from < 0 || from >= list.Count || to < 0 || to >= list.Count || from == to) return list;
        var pin = list[from];
        list.RemoveAt(from);
        list.Insert(to, pin);
        return list;
    }

    /// <summary>Whether something Windows reports can change the dock: whole windows only, never their parts.</summary>
    internal static bool Interesting(uint what, int idObject, int idChild) =>
        idObject == 0 && idChild == 0 && what is 0x0003 or 0x0016 or 0x0017 or 0x8001 or 0x8002 or 0x8003 or 0x800C or 0x8017 or 0x8018;
}
