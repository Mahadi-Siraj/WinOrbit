using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// A file held over the island: the glass reaches out for it, the shelf lights up under it, and on release the shelf swallows it. The file
/// flies from the pointer into its place, and the glass gulps. None of it moves what you aim at: files are kept wherever on the open
/// island they are let go, unless that is one of the tiles (<see cref="DropTiles"/>), and those take their places before they can be hit.
/// </summary>
public partial class IslandWindow
{
    private readonly TranslateTransform _ghostAt = new();
    private readonly ScaleTransform _ghostSize = new(1, 1);
    private Point _mouth;
    private Action? _swallowed;

    private Color ShelfColour => OwnColour("files");

    /// <summary>How far the glass reaches (0–1) for something held <paramref name="inward"/> (0 at the screen's edge, 1 at the island's far side).</summary>
    internal static double Reach(double inward)
    {
        var x = Math.Clamp((inward - 0.25) / 0.75, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>"Release to park · report.pdf", "Release to park 3 files", "Release to park the text".</summary>
    internal static string ReleaseLabel(IReadOnlyList<string>? files, string? text)
    {
        if (files is { Count: > 1 }) return Lang.F($"Release to park {files.Count} files");
        if (files is { Count: 1 }) return Lang.F($"Release to park · {Path.GetFileName(files[0].TrimEnd('\\', '/'))}");
        return (text is not null && ClipboardHistory.IsLink(text) ? Lang.T("Release to park the link") : Lang.T("Release to park the text"));
    }

    /// <param name="files">What is held, and <paramref name="tiles"/> the other things that could be done with it.</param>
    private void OpenMouth(string label, IReadOnlyList<string>? files = null, IReadOnlyList<ShelfAction>? tiles = null, bool arriving = false)
    {
        EndSwallow();   // the last drop may still be on its way
        ShelfHeader.Text = label;
        ShelfZone.BorderBrush = new SolidColorBrush(ShelfColour);
        var c = ShelfColour;
        var light = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 150, RadiusY = 110 };
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, c.R, c.G, c.B), 0));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0x24, c.R, c.G, c.B), 0.5));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        ShelfMouth.Background = light;
        ShelfMouth.Visibility = Visibility.Visible;
        Motion.To(ShelfMouth, OpacityProperty, 1, 0);   // the last drag may have ended on a tile, with this faded out
        _mouth = default;
        if (files is not null && tiles is { Count: > 0 }) { PutOutTiles(files, tiles, arriving); return; }
        // What is there already makes room, so you see where yours will land.
        if (ShelfList.Children.Count == 0) return;
        var place = new Border { Height = 88, Margin = new Thickness(4), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), BorderBrush = ShelfZone.BorderBrush, Background = new SolidColorBrush(Color.FromArgb(0x1C, c.R, c.G, c.B)), IsHitTestVisible = false };
        ShelfList.Children.Insert(0, place);
        if (Motion.Intensity <= 0.01) { place.Width = 96; return; }
        place.Width = 0;
        Springs.To(place, WidthProperty, 96, 0.34, 0.8);
    }

    /// <summary>The file is held here (in the pill's own coordinates).</summary>
    private void LeanTo(Point at)
    {
        if ((at - _mouth).Length < 1 || Pill.ActualHeight <= 0) return;   // Windows repeats the last position for as long as it is held
        _mouth = at;
        if (ShelfMouth.Background is RadialGradientBrush light)
            light.Center = light.GradientOrigin = Pill.TranslatePoint(at, ShelfMouth);
        if (Motion.Intensity <= 0.01 || _tilesOut) return;   // reaching would stretch the tiles away from the pointer
        var inward = Edge switch
        {
            "Bottom" => 1 - at.Y / Pill.ActualHeight,
            "Left" => at.X / Pill.ActualWidth,
            "Right" => 1 - at.X / Pill.ActualWidth,
            _ => at.Y / Pill.ActualHeight,
        };
        var reach = 1 + 0.03 * Reach(inward);
        Springs.To(PillScale, SideEdge ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty, reach, 0.4, 0.72);
    }

    private void CloseMouth()
    {
        ShelfMouth.Visibility = Visibility.Collapsed;
        ShelfMouth.Background = null;
        ClearTiles();
        ShelfZone.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        SetPillScale(1, 0.4, Feel.IsCalm ? 0.9 : 0.6);
    }

    /// <summary>The first <paramref name="count"/> items on the shelf were just dropped at <paramref name="from"/>: they fly in and land one after another.</summary>
    private void Swallow(int count, Point from)
    {
        EndSwallow();
        if (count <= 0 || Motion.Intensity <= 0.01 || !_expanded || _tab != "shelf" || ShelfList.Children.Count == 0) return;
        ShelfList.UpdateLayout();
        var chips = ShelfList.Children.OfType<FrameworkElement>().Take(Math.Min(count, 8)).ToList();
        var stage = (Visual)ShelfGhost.Parent;
        var start = Pill.TransformToDescendant(stage)?.Transform(from) ?? from;
        var end = chips[0].TransformToVisual(stage).TransformBounds(new Rect(chips[0].RenderSize));

        // A picture of the first one, as it looks on the shelf, held where you let go.
        ShelfGhost.Width = end.Width; ShelfGhost.Height = end.Height;
        ShelfGhost.Background = new VisualBrush(chips[0]) { Stretch = Stretch.None };
        ShelfGhost.RenderTransform = new TransformGroup { Children = { _ghostSize, _ghostAt } };
        ShelfGhost.Visibility = Visibility.Visible;
        // Hidden through a parent's opacity the picture would vanish too, so the chips are only moved out of view.
        foreach (var chip in chips) chip.RenderTransform = Away;

        _ghostSize.ScaleX = _ghostSize.ScaleY = 1.25;
        _ghostAt.X = start.X - end.Width / 2; _ghostAt.Y = start.Y - end.Height / 2;
        _swallowed = () =>
        {
            ShelfGhost.Visibility = Visibility.Collapsed;
            ShelfGhost.Background = null;
            foreach (var chip in chips) chip.RenderTransform = Transform.Identity;
        };
        // It is drawn in along a curve: sideways first, then down its throat.
        Springs.To(_ghostAt, TranslateTransform.XProperty, end.X, 0.26, 0.95);
        Springs.To(_ghostSize, ScaleTransform.ScaleXProperty, 0.72, 0.3, 1);
        Springs.To(_ghostSize, ScaleTransform.ScaleYProperty, 0.72, 0.3, 1);
        Springs.To(_ghostAt, TranslateTransform.YProperty, end.Y, 0.32, 0.95);
        var land = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(300) };
        var mine = _swallowed;
        land.Tick += (_, _) =>
        {
            land.Stop();
            if (_swallowed != mine) return;   // another drop, or the shelf closed, ended this one
            EndSwallow();
            // The first one takes over from its picture as it is; the others appear beside it.
            var grow = new ScaleTransform(0.72, 0.72);
            chips[0].RenderTransformOrigin = new Point(0.5, 0.5);
            chips[0].RenderTransform = grow;
            Springs.To(grow, ScaleTransform.ScaleXProperty, 1, 0.34, 0.62);
            Springs.To(grow, ScaleTransform.ScaleYProperty, 1, 0.34, 0.62);
            for (var i = 1; i < chips.Count; i++) Pop(chips[i], 0.72, delayMs: i * 35);
            KickPill();
        };
        land.Start();
    }

    // ------------------------------------------------------------------ the tiles

    private IReadOnlyList<string> _held = [];
    /// <summary>From the tiles' arrival until a drop is done with them, the shelf's own page keeps off.</summary>
    private bool _tilesOut;

    /// <summary>The one change of layout during a drag: the shelf draws in to a tray and the tiles take the rest.</summary>
    private void PutOutTiles(IReadOnlyList<string> files, IReadOnlyList<ShelfAction> what, bool arriving)
    {
        _held = files;
        _tilesOut = true;
        ShelfTools.Visibility = ShelfEmpty.Visibility = ShelfScroll.Visibility = Visibility.Collapsed;
        ShelfKeep.Visibility = Visibility.Visible;
        ShelfZone.Margin = default;
        Expanded.UpdateLayout();
        // A page that is still arriving moves under the pointer: its tiles wait until it is there.
        var wait = Motion.Intensity <= 0.01 ? 0 : (arriving ? 450 : 150) * Motion.TimeScale;
        ShelfZone.Margin = ShelfTiles.Show(what, files, ShelfZone.RenderSize, Edge, ShelfColour, wait);
    }

    /// <summary>Which tile the files are over now (<paramref name="at"/> in the tiles' coordinates); the heading says what letting go will do.</summary>
    private void AimAt(Point at)
    {
        if (!_tilesOut || !ShelfTiles.Follow(at)) return;
        var aimed = ShelfTiles.Aimed;
        ShelfHeader.Text = aimed is { } what ? DropWords.Release(what, _held) : ReleaseLabel(_held, null);
        Announce(ShelfHeader);
        // One light at a time: the tray's goes out while a tile has it.
        Motion.To(ShelfMouth, OpacityProperty, aimed is null ? 1 : 0, 120);
        if (aimed is null) ShelfZone.BorderBrush = new SolidColorBrush(ShelfColour);
        else ShelfZone.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
    }

    private void ClearTiles()
    {
        _tilesOut = false;
        if (!ShelfTiles.Showing) return;
        ShelfTiles.Clear();
        ShelfZone.Margin = default;
        ShelfZone.SetResourceReference(Border.BorderBrushProperty, "T.Stroke");
        ShelfKeep.Visibility = Visibility.Collapsed;
        ShelfScroll.Visibility = ShelfTools.Visibility = Visibility.Visible;
    }

    /// <summary>The files were let go over a tile: they fly in and it gulps, then <paramref name="done"/> (once, however it ends).</summary>
    private void SwallowInto(ShelfItem first, Point from, Action done)
    {
        ShelfMouth.Visibility = Visibility.Collapsed;
        var place = ShelfTiles.Take();
        if (Motion.Intensity <= 0.01 || !_expanded) { CloseMouth(); done(); return; }
        var stage = (Visual)ShelfGhost.Parent;
        var start = Pill.TransformToDescendant(stage)?.Transform(from) ?? from;
        var end = ShelfTiles.TransformToVisual(stage).Transform(place.TopLeft + new Vector(place.Width / 2, place.Height / 2));
        var chip = ShelfChip(first);
        chip.Margin = default;
        ShelfGhost.Width = chip.Width; ShelfGhost.Height = chip.Height;
        ShelfGhost.Child = chip;
        ShelfGhost.RenderTransform = new TransformGroup { Children = { _ghostSize, _ghostAt } };
        ShelfGhost.Visibility = Visibility.Visible;
        _ghostSize.ScaleX = _ghostSize.ScaleY = 1.1;
        _ghostAt.X = start.X - chip.Width / 2; _ghostAt.Y = start.Y - chip.Height / 2;
        Springs.To(_ghostAt, TranslateTransform.XProperty, end.X - chip.Width / 2, 0.26, 0.95);
        Springs.To(_ghostAt, TranslateTransform.YProperty, end.Y - chip.Height / 2, 0.32, 0.95);
        Springs.To(_ghostSize, ScaleTransform.ScaleXProperty, 0.3, 0.34, 1);
        Springs.To(_ghostSize, ScaleTransform.ScaleYProperty, 0.3, 0.34, 1);
        _swallowed = () =>
        {
            ShelfGhost.Visibility = Visibility.Collapsed;
            ShelfGhost.Child = null;
            // An island that closes now takes the tiles with it as they are; its page is drawn afresh when it opens.
            _tilesOut = false;
            done();
        };
        var land = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(260) };
        var (mine, landed) = (_swallowed, false);
        land.Tick += (_, _) =>
        {
            if (_swallowed != mine || landed) { land.Stop(); if (_swallowed == mine) EndSwallow(); return; }
            landed = true;
            land.Interval = TimeSpan.FromMilliseconds(180);   // long enough to see it go down
            ShelfGhost.Visibility = Visibility.Collapsed;
            ShelfTiles.Gulp(Feel.Droplet);
            KickPill();
        };
        land.Start();
    }

    private void KickPill()
    {
        var (outwards, along) = SideEdge ? (ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty) : (ScaleTransform.ScaleYProperty, ScaleTransform.ScaleXProperty);
        Springs.Kick(PillScale, outwards, 0.32 * Feel.Droplet, _restScale, 0.34, Feel.IsCalm ? 0.85 : 0.6);
        Springs.Kick(PillScale, along, -0.12 * Feel.Droplet, _restScale, 0.34, Feel.IsCalm ? 0.85 : 0.65);
        Pill.Flare();
    }

    private static readonly Transform Away = Frozen(new TranslateTransform(-10000, 0));
    private static Transform Frozen(Transform t) { t.Freeze(); return t; }

    private void EndSwallow()
    {
        var end = _swallowed;
        _swallowed = null;
        end?.Invoke();
    }

    /// <summary>The preview: something is taken off the shelf, carried about and, as nobody takes it, flies back.</summary>
    private void DemoTakeOut()
    {
        Expand(false); ShowTab("shelf");
        var start = DateTime.UtcNow.AddMilliseconds(600);   // let the island open first
        FrameworkElement? chip = null;
        Point from = default;
        // Out to one side, back past the other, and still for a moment: a hand that looks for a place.
        Interop.Native.POINT? Hand()
        {
            var t = Math.Clamp((DateTime.UtcNow - start).TotalSeconds / 1.9, 0, 1);
            var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var (x, y) = Edge switch { "Left" => (300.0, 60.0), "Right" => (-300.0, 60.0), "Bottom" => (0.0, -260.0), _ => (0.0, 260.0) };
            var ease = t * t * (3 - 2 * t);
            return new() { X = (int)(from.X + dpi * (x * ease + 230 * Math.Sin(ease * Math.PI * 2))), Y = (int)(from.Y + dpi * y * ease) };
        }
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            var on = (DateTime.UtcNow - start).TotalSeconds;
            if (!_expanded || _tab != "shelf") { timer.Stop(); if (chip is not null) PutBack(chip, true); return; }
            if (on < 0) return;
            if (chip is null)
            {
                var item = new ShelfItem { Kind = ShelfKind.File, Path = "holiday.jpg" };
                ShelfEmpty.Visibility = Visibility.Collapsed;
                ShelfList.Children.Insert(0, chip = ShelfChip(item).With(c => c.IsHitTestVisible = false));
                ShelfList.UpdateLayout();
                from = chip.PointToScreen(new Point(chip.ActualWidth / 2, 12));
                TakeOut(chip, [ShelfChip(item)], 1, Hand);
                return;
            }
            if (on < 2.6) return;
            timer.Stop();
            PutBack(chip, false);
            var over = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
            over.Tick += (_, _) => { over.Stop(); OnShelfChanged(); };
            over.Start();
        };
        timer.Start();
    }

    /// <summary>The preview: something held over the shelf comes in from below and is let go. Nothing is put on the shelf.</summary>
    private void DemoSwallow()
    {
        Expand(false); ShowTab("shelf");
        var step = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            if (!_expanded || _tab != "shelf") { timer.Stop(); CloseMouth(); return; }
            if (++step < 30) return;   // let the island open first
            if (step == 30) OpenMouth(Lang.F($"Release to park · {"holiday.jpg"}"));
            var t = (step - 30) / 60.0;
            var at = new Point(Pill.ActualWidth * (0.85 - 0.25 * t), Pill.ActualHeight * (0.98 - 0.25 * t));
            LeanTo(at);
            if (t < 1) return;
            timer.Stop();
            CloseMouth();
            RenderShelf();
            // A sample that only looks like it is on the shelf, for as long as the preview lasts.
            ShelfEmpty.Visibility = Visibility.Collapsed;
            ShelfList.Children.Insert(0, ShelfChip(new ShelfItem { Kind = ShelfKind.File, Path = "holiday.jpg" }).With(c => c.IsHitTestVisible = false));
            Swallow(1, at);
            var over = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
            over.Tick += (_, _) => { over.Stop(); OnShelfChanged(); };
            over.Start();
        };
        timer.Start();
    }

    /// <summary>
    /// The preview of the drop tiles, with files that don't exist. "shelf-tiles" carries three pictures in from the
    /// screen's edge and lets go over a tile; "shelf-tiles:zip", ":smaller", ":text" (one picture), ":mixed" (only a zip suits)
    /// and ":keep" hold them still there for eight seconds, to look at. Nothing is made, and nothing is put on the shelf.
    /// </summary>
    private void DemoTiles(string aim)
    {
        if (_dragVisit.Active) return;
        string[] files = aim switch { "text" => ["holiday.jpg"], "mixed" => ["holiday.jpg", "tickets.pdf", Lang.T("packing list.txt")], _ => ["holiday.jpg", "beach.jpg", "sunset.jpg"] };
        var show = aim.Length == 0;
        Expand(false); ShowTab("shelf");
        var start = DateTime.UtcNow;
        var open = false;
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            // Closed, turned to another page, or a real drag came: it has the island now.
            if (!_expanded || _tab != "shelf" || _dragVisit.Active) { timer.Stop(); if (open && !_dragVisit.Active) CloseMouth(); return; }
            ArmCollapse();   // it stays open for as long as this lasts
            var on = (DateTime.UtcNow - start).TotalSeconds - 0.5;   // let the island open first
            if (on < 0) return;
            if (!open)
            {
                open = true;
                OpenMouth(ReleaseLabel(files, null), files, DropTiles.For(files, _ => true, _ => false));
            }
            var tray = ShelfZone.TranslatePoint(new Point(ShelfZone.ActualWidth / 2, ShelfZone.ActualHeight / 2), Pill);
            var target = aim switch { "zip" or "mixed" => ShelfAction.Zip, "text" => ShelfAction.Text, "keep" => (ShelfAction?)null, _ => ShelfAction.Smaller };
            var goal = target is { } what && ShelfTiles.PlaceOf(what) is { } p ? ShelfTiles.TranslatePoint(new Point(p.X + p.Width * 0.6, p.Y + p.Height * 0.6), Pill) : tray;
            var t = show ? Math.Clamp((on - 0.5) / 1.1, 0, 1) : 1;
            var at = tray + (goal - tray) * (t * t * (3 - 2 * t));
            AimAt(Pill.TranslatePoint(at, ShelfTiles));
            LeanTo(at);
            if (on < (show ? 1.9 : 8)) return;
            timer.Stop();
            if (!show || ShelfTiles.Aimed is null) { CloseMouth(); RenderShelf(); return; }
            SwallowInto(new ShelfItem { Kind = ShelfKind.File, Path = files[0] }, at, () =>
            {
                if (_pinned || _dragVisit.Active) RenderShelf(); else Collapse();
                var (title, sub) = DropWords.Result(ShelfAction.Smaller, files, new ShelfMade(ShelfEnd.Done, files, 4299162, 634880));
                ShowOrOwe(() => ShowCard(DropWords.GlyphSmaller, title, sub, ShelfColour, 6, finishFrom: ShelfColour));
            });
        };
        timer.Start();
    }
}
