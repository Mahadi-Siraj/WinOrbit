using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>
/// What else the island can do with the files held over it: a raised tile each for a zip, a smaller copy and a picture's
/// text, beside the tray that keeps them. They take their places once, before they can be aimed at, and stay there; only
/// the tile under the pointer leans a little, and its hit area does not lean with it.
/// </summary>
internal sealed class DropTiles : Canvas
{
    internal const double MinKeep = 124, LeanBy = 4;
    private const double Gap = 8, Rim = 14;

    private sealed record Tile(ShelfAction What, Rect Place, Rect Hit, FrameworkElement Look, FrameworkElement Lit, RadialGradientBrush Light, ScaleTransform Size, TranslateTransform Shift);

    private readonly List<Tile> _tiles = [];
    private Tile? _aimed;
    private long _ready;

    /// <summary>Tiles are out, or the one just hit is still swallowing its files.</summary>
    internal bool Showing => _tiles.Count > 0;
    internal ShelfAction? Aimed => _aimed?.What;

    public DropTiles() => IsHitTestVisible = false;

    // ------------------------------------------------------------------ decisions (tested)

    /// <summary>The tiles that suit these files. Looks up no more files than the answer needs: on a sleeping drive each one can take a while.</summary>
    internal static IReadOnlyList<ShelfAction> For(IReadOnlyList<string>? files, Func<string, bool> fileExists, Func<string, bool> dirExists, int room = FileShelf.MaxItems)
    {
        if (files is not { Count: > 0 }) return [];
        if (files.Count == 1)
            return dirExists(files[0]) ? [ShelfAction.Zip]
                : FileShelf.IsImage(files[0]) && fileExists(files[0]) ? [ShelfAction.Smaller, ShelfAction.Text] : [];
        if (files.Take(8).Where(f => fileExists(f) || dirExists(f)).Take(2).Count() < 2) return [];
        // More copies than the shelf has room for would push older things off its end.
        return files.Count <= room && files.All(FileShelf.IsImage) ? [ShelfAction.Zip, ShelfAction.Smaller] : [ShelfAction.Zip];
    }

    /// <summary>
    /// Where the tray (as a margin) and the tiles go in the shelf's <paramref name="room"/>. The tray has the side a drag
    /// comes in from, so files that are just let go are kept: the middle on the top and bottom edge with a tile on either
    /// side, the screen's side on the left and right edge with the tiles in a stack beyond it.
    /// </summary>
    internal static (Thickness Keep, IReadOnlyList<Rect> Tiles) Layout(Size room, int count, string edge)
    {
        double w = room.Width, h = room.Height;
        if (count <= 0) return (default, []);
        if (edge is not ("Left" or "Right") && count == 2)
        {
            var keep = Math.Round(Math.Max(MinKeep, (w - 2 * Gap) / 3));
            var side = (w - 2 * Gap - keep) / 2;
            return (new Thickness(side + Gap, 0, side + Gap, 0), [new(0, 0, side, h), new(w - side, 0, side, h)]);
        }
        var wide = Math.Round(count == 1 ? (w - Gap) / 3 : (w - Gap) * 0.55);
        var tall = (h - (count - 1) * Gap) / count;
        var x = edge == "Right" ? 0 : w - wide;
        return (edge == "Right" ? new Thickness(wide + Gap, 0, 0, 0) : new Thickness(0, 0, wide + Gap, 0),
            [.. Enumerable.Range(0, count).Select(i => new Rect(x, i * (tall + Gap), wide, tall))]);
    }

    /// <summary>What counts as on a tile: the tile, and the glass between it and the island's rim. Not upwards, where the heading is.</summary>
    internal static IReadOnlyList<Rect> Hits(Size room, IReadOnlyList<Rect> tiles) => [.. tiles.Select(t =>
    {
        double left = t.Left < 0.5 ? -Rim : t.Left, right = t.Right > room.Width - 0.5 ? room.Width + Rim : t.Right;
        return new Rect(left, t.Top, right - left, (t.Bottom > room.Height - 0.5 ? room.Height + Rim : t.Bottom) - t.Top);
    })];

    /// <summary>How far a tile leans towards the pointer: not at all from its middle, <see cref="LeanBy"/> px from its edge.</summary>
    internal static Vector Lean(Rect tile, Point at)
    {
        var v = new Vector((at.X - tile.X - tile.Width / 2) / (tile.Width / 2), (at.Y - tile.Y - tile.Height / 2) / (tile.Height / 2));
        if (v.Length > 1) v.Normalize();
        return v * LeanBy;
    }

    // ------------------------------------------------------------------ on the island

    /// <summary>Puts the tiles out and returns the margin that leaves the tray its place. They can be hit after <paramref name="wait"/> ms, once everything has arrived.</summary>
    internal Thickness Show(IReadOnlyList<ShelfAction> what, IReadOnlyList<string> files, Size room, string edge, Color colour, double wait)
    {
        Clear();
        var (keep, places) = Layout(room, what.Count, edge);
        var hits = Hits(room, places);
        for (var i = 0; i < what.Count; i++)
        {
            var tile = Make(what[i], files, places[i], hits[i], colour);
            _tiles.Add(tile);
            Children.Add(tile.Look);
            if (Motion.Intensity <= 0.01) continue;
            tile.Look.Opacity = 0;
            tile.Size.ScaleX = tile.Size.ScaleY = 0.92;
            Motion.To(tile.Look, OpacityProperty, 1, 150);
            Motion.To(tile.Size, ScaleTransform.ScaleXProperty, 1, 150);
            Motion.To(tile.Size, ScaleTransform.ScaleYProperty, 1, 150);
        }
        _ready = Environment.TickCount64 + (long)wait;
        return keep;
    }

    /// <summary>The tile under this point (in the tiles' own coordinates), or null: the files are kept.</summary>
    private Tile? Under(Point at) => Environment.TickCount64 < _ready ? null : _tiles.Find(t => t.Hit.Contains(at));

    internal Rect? PlaceOf(ShelfAction what) => _tiles.Find(t => t.What == what)?.Place;

    /// <summary>The files are held here. True when that is another tile than before, or none any more.</summary>
    internal bool Follow(Point at)
    {
        var now = Under(at);
        var changed = now != _aimed;
        if (changed && _aimed is { } was)
        {
            Motion.To(was.Lit, OpacityProperty, 0, 120);
            Tilt(was, default);
        }
        _aimed = now;
        if (now is null) return changed;
        now.Light.Center = now.Light.GradientOrigin = at - (Vector)now.Place.TopLeft;
        if (changed) Motion.To(now.Lit, OpacityProperty, 1, 120);
        if (Motion.Intensity > 0.01) Tilt(now, Lean(now.Place, at));
        return changed;
    }

    private static void Tilt(Tile tile, Vector by)
    {
        Springs.To(tile.Shift, TranslateTransform.XProperty, by.X, 0.12, 1);
        Springs.To(tile.Shift, TranslateTransform.YProperty, by.Y, 0.12, 1);
    }

    /// <summary>The files were let go over a tile: it stays, the others leave. Returns its place.</summary>
    internal Rect Take()
    {
        foreach (var other in _tiles) if (other != _aimed) Motion.To(other.Look, OpacityProperty, 0, 120);
        return _aimed!.Place;
    }

    /// <summary>They are in: the tile gulps.</summary>
    internal void Gulp(double strength)
    {
        if (_aimed is not { } tile) return;
        Tilt(tile, default);
        Springs.Kick(tile.Size, ScaleTransform.ScaleXProperty, 1.6 * strength, 1);
        Springs.Kick(tile.Size, ScaleTransform.ScaleYProperty, 1.6 * strength, 1);
    }

    internal void Clear()
    {
        foreach (var t in _tiles)
        {
            Springs.Stop(t.Shift, TranslateTransform.XProperty); Springs.Stop(t.Shift, TranslateTransform.YProperty);
            Springs.Stop(t.Size, ScaleTransform.ScaleXProperty); Springs.Stop(t.Size, ScaleTransform.ScaleYProperty);
        }
        _tiles.Clear();
        _aimed = null;
        Children.Clear();
    }

    private static Tile Make(ShelfAction what, IReadOnlyList<string> files, Rect place, Rect hit, Color c)
    {
        var (glyph, name, about) = DropWords.Tile(what, files);
        var round = new CornerRadius(14);
        var glass = new Border { CornerRadius = round, BorderThickness = new Thickness(1) };
        glass.SetResourceReference(Border.BackgroundProperty, "T.CardHover");
        glass.SetResourceReference(Border.BorderBrushProperty, "T.StrokeStrong");

        // The same light the shelf has under a file, on the tile that would take it.
        var light = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 130, RadiusY = 100, Center = new Point(place.Width / 2, place.Height / 2) };
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, c.R, c.G, c.B), 0));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0x24, c.R, c.G, c.B), 0.55));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0x0C, c.R, c.G, c.B), 1));
        var lit = new Border { CornerRadius = round, BorderThickness = new Thickness(1.5), Background = light, BorderBrush = new SolidColorBrush(c), Opacity = 0 };

        var tall = place.Height >= 100;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Ui.Text(name, "Text.Body", 13, FontWeights.SemiBold));
        words.Children.Add(Ui.Text(about, "Text.Caption", 11).With(t => { t.Margin = new Thickness(0, 2, 0, 0); t.TextTrimming = TextTrimming.CharacterEllipsis; }));
        foreach (TextBlock t in words.Children) t.HorizontalAlignment = tall ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        var icon = Ui.Icon(glyph, tall ? 28 : 22, "T.Own.files").With(t =>
        {
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = tall ? new Thickness(0, 0, 0, 12) : new Thickness(0, 0, 12, 0);
        });
        var inside = new StackPanel { Orientation = tall ? Orientation.Vertical : Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8), Children = { icon, words } };

        var size = new ScaleTransform(1, 1);
        var shift = new TranslateTransform();
        var look = new Part { Width = place.Width, Height = place.Height, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new TransformGroup { Children = { size, shift } }, Children = { glass, lit, inside } };
        AutomationProperties.SetName(look, name);
        AutomationProperties.SetHelpText(look, about);
        SetLeft(look, place.X);
        SetTop(look, place.Y);
        return new(what, place, hit, look, lit, light, size, shift);
    }

    /// <summary>A plain Grid is invisible to screen readers; a tile says its name.</summary>
    private sealed class Part : Grid
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(Part owner) : FrameworkElementAutomationPeer(owner)
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
            protected override string GetClassNameCore() => "DropTile";
        }
    }
}

/// <summary>The words for what the shelf makes from files: on the tiles, while it works, and when it is done.</summary>
internal static class DropWords
{
    internal const string GlyphZip = "\uE7B8", GlyphSmaller = "\uE73F", GlyphText = "\uE8D2";

    private static string Name(string path) => Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : path;   // a whole drive has no other name

    internal static string Icon(ShelfAction what) => what switch { ShelfAction.Zip => GlyphZip, ShelfAction.Smaller => GlyphSmaller, _ => GlyphText };

    internal static (string Glyph, string Name, string About) Tile(ShelfAction what, IReadOnlyList<string> files) => what switch
    {
        ShelfAction.Zip => (GlyphZip, Lang.T("Zip"), files.Count == 1 ? Lang.T("Into one file") : Lang.F($"{files.Count} files into one")),
        ShelfAction.Smaller => (GlyphSmaller, Lang.T("Smaller copy"), files.Count == 1 ? Lang.T("Easy to share") : Lang.F($"Of all {files.Count} pictures")),
        _ => (GlyphText, Lang.T("Copy text"), Lang.T("From the picture")),
    };

    /// <summary>The heading while the files are held over a tile.</summary>
    internal static string Release(ShelfAction what, IReadOnlyList<string> files) => what switch
    {
        ShelfAction.Zip => Lang.F($"Release to zip {(files.Count == 1 ? Name(files[0]) : Lang.F($"{files.Count} files"))}"),
        ShelfAction.Smaller => files.Count == 1 ? Lang.F($"Release for a smaller copy · {Name(files[0])}") : Lang.F($"Release for {files.Count} smaller copies"),
        _ => Lang.F($"Release to copy its text · {Name(files[0])}"),
    };

    internal static string Working(ShelfAction what, IReadOnlyList<string> files) => what == ShelfAction.Zip
        ? Lang.F($"Zipping {(files.Count == 1 ? Name(files[0]) : Lang.F($"{files.Count} files"))}")
        : files.Count == 1 ? Lang.F($"Making {Name(files[0])} smaller") : Lang.F($"Making {files.Count} pictures smaller");

    /// <summary>What came of it. A copy that would not have been smaller is no success, and says so.</summary>
    internal static (string Title, string Subtitle) Result(ShelfAction what, IReadOnlyList<string> files, ShelfMade made)
    {
        if (made.End == ShelfEnd.Cancelled) return (Lang.T("Cancelled"), Lang.T("Nothing was saved"));
        var unread = made.Unread == 0 ? "" : Lang.F($" · {made.Unread} couldn't be read");
        if (made.End == ShelfEnd.NotSmaller) return (Lang.T("Already small"), files.Count == 1 ? Lang.T("No copy made: it would not be smaller") : Lang.F($"No copies made: none would be smaller{unread}"));
        if (made.End == ShelfEnd.Failed)
            return (what == ShelfAction.Zip ? Lang.T("Couldn't make the zip") : files.Count == 1 ? Lang.T("Couldn't read that picture") : Lang.T("Couldn't read those pictures"), Lang.T("Nothing was saved; your files are as they were"));
        // Pictures and films don't shrink in a zip: then there is only one size to tell.
        var (before, after) = (Fmt.Size(made.Before), Fmt.Size(made.After));
        var sizes = made.After >= made.Before || before == after ? after : Lang.F($"{before} to {after}");
        var rest = made.Already + made.Unread == 0 ? Lang.T(" · on the shelf")
            : (made.Already == 0 ? "" : (made.Already == 1 ? Lang.F($" · {made.Already} was small already") : Lang.F($" · {made.Already} were small already"))) + unread;
        var title = what == ShelfAction.Zip ? Lang.F($"{(files.Count == 1 ? Name(files[0]) : files.Count - made.Unread == 1 ? Lang.T("1 file") : Lang.F($"{files.Count - made.Unread} files"))} zipped")
            : files.Count == 1 ? Name(made.Files[0]) : made.Files.Count == 1 ? Lang.T("1 smaller copy") : Lang.F($"{made.Files.Count} smaller copies");
        return (title, sizes + rest);
    }
}
