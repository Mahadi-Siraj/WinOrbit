using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Launcher;
using WinOrbit.Services;

namespace WinOrbit.Design;

/// <summary>
/// A desk as a small picture: the screens, and a pane for every window. A pane is an outline until its window is in
/// place; then it fills, growing out of its middle.
/// </summary>
internal sealed class DeskMap : Canvas
{
    private readonly WindowPlaces.Run _run;
    private readonly List<(Border Fill, ScaleTransform Grow)> _panes = [];
    private readonly bool[] _shown;

    internal DeskMap(WindowPlaces.Run run, double width, double height)
    {
        _run = run;
        _shown = new bool[run.Desk.Windows.Count];
        Width = width; Height = height;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        AutomationProperties.SetName(this, Lang.T("Where the windows of this desk are"));
        var screens = Monitors.All();
        var layout = Lay(run.Desk.Windows, [.. screens.Select(s => (s.Device, s.Bounds, s.Work))], width, height);
        foreach (var r in layout.Screens) Children.Add(Pane(r, height > 60 ? 6 : 4, "T.Input", "T.Stroke"));
        // The list runs front to back; the picture is painted the other way round.
        for (var i = 0; i < layout.Panes.Count; i++) _panes.Add(default);
        for (var i = layout.Panes.Count - 1; i >= 0; i--)
        {
            var r = layout.Panes[i];
            var ghost = Pane(r, height > 60 ? 4 : 2.5, "T.Input", "T.Text3");
            var fill = Pane(r, height > 60 ? 4 : 2.5, "T.Popup", "T.Accent");      // solid, so a window in front hides the one behind it
            var grow = new ScaleTransform(0, 0);
            fill.RenderTransformOrigin = new Point(0.5, 0.5);
            fill.RenderTransform = grow;
            var side = Math.Min(20, Math.Min(r.Width, r.Height) - 6);
            var tint = new Border { CornerRadius = new CornerRadius(height > 60 ? 3 : 1.5) };
            tint.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft");
            if (side >= 10 && Icon(run.Desk.Windows[i].App) is { } icon) tint.Child = new Image { Source = icon, Width = side, Height = side };
            fill.Child = tint;
            ghost.ToolTip = fill.ToolTip = height > 60 ? run.Desk.Windows[i].Name : null;
            Children.Add(ghost);
            Children.Add(fill);
            _panes[i] = (fill, grow);
        }
        Show(false);
        Loaded += (_, _) => { _run.Changed += OnChanged; Show(true); };
        Unloaded += (_, _) => _run.Changed -= OnChanged;
    }

    private void OnChanged() => Show(true);

    private void Show(bool moving)
    {
        for (var i = 0; i < _panes.Count; i++)
        {
            if (_shown[i] == _run.Landed[i]) continue;
            _shown[i] = _run.Landed[i];
            var to = _shown[i] ? 1.0 : 0.0;
            if (!moving || Motion.Intensity <= 0.01) { _panes[i].Grow.ScaleX = _panes[i].Grow.ScaleY = to; continue; }
            Springs.To(_panes[i].Grow, ScaleTransform.ScaleXProperty, to, 0.34, 0.72);
            Springs.To(_panes[i].Grow, ScaleTransform.ScaleYProperty, to, 0.34, 0.72);
        }
    }

    private static ImageSource? Icon(string app)
    {
        try { return WindowPlaces.IsStoreApp(app) ? AppIcons.Get(app) : WindowPlaces.Runs(app) ? AppIcons.ForFile(app) : null; }
        catch (Exception ex) { Log.Warn("An icon in a desk's map: " + ex.GetType().Name); return null; }
    }

    private static Border Pane(Rect r, double corner, string fill, string edge)
    {
        var b = new Border { Width = r.Width, Height = r.Height, CornerRadius = new CornerRadius(corner), BorderThickness = new Thickness(1) };
        b.SetResourceReference(Border.BackgroundProperty, fill);
        b.SetResourceReference(Border.BorderBrushProperty, edge);
        SetLeft(b, r.X); SetTop(b, r.Y);
        return b;
    }

    internal sealed record Plan(IReadOnlyList<Rect> Screens, IReadOnlyList<Rect> Panes);

    /// <summary>All screens in the picture at one scale, in the middle, and each window's part of its own screen.</summary>
    internal static Plan Lay(IReadOnlyList<DeskWindow> windows, IReadOnlyList<(string Device, Interop.Native.RECT Bounds, Interop.Native.RECT Work)> screens, double width, double height)
    {
        double left = screens.Min(s => s.Bounds.Left), top = screens.Min(s => s.Bounds.Top);
        double wide = Math.Max(1, screens.Max(s => s.Bounds.Right) - left), tall = Math.Max(1, screens.Max(s => s.Bounds.Bottom) - top);
        var scale = Math.Min(width / wide, height / tall);
        double x0 = (width - wide * scale) / 2, y0 = (height - tall * scale) / 2;
        Rect Of(Interop.Native.RECT r) => new(x0 + (r.Left - left) * scale, y0 + (r.Top - top) * scale, Math.Max(0, r.Width) * scale, Math.Max(0, r.Height) * scale);
        var panes = windows.Select(w =>
        {
            var screen = screens.FirstOrDefault(s => s.Device == w.Screen);
            if (screen.Device is null) screen = screens[0];
            var all = Of(screen.Work);
            var r = w.Full ? all : Rect.Intersect(all, Of(WindowPlaces.Pixels(w, screen.Work)));
            if (r.IsEmpty) r = new Rect(all.X, all.Y, 4, 4);
            r.Inflate(-Math.Min(1.5, r.Width / 4), -Math.Min(1.5, r.Height / 4));
            double paneWide = Math.Max(3, r.Width), paneTall = Math.Max(3, r.Height);
            return new Rect(Math.Min(r.X, all.Right - paneWide), Math.Min(r.Y, all.Bottom - paneTall), paneWide, paneTall);
        });
        return new([.. screens.Select(s => Of(s.Bounds))], [.. panes]);
    }
}
