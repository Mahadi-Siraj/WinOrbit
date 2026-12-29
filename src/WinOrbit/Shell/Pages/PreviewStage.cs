using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Shell.Pages;

/// <summary>
/// A miniature of the desktop: the real wallpaper with glass surfaces whose backdrop is the matching slice
/// of the blurred wallpaper, so previews show exactly how the material will look on screen.
/// </summary>
public sealed class PreviewStage : Grid
{
    private readonly Image _wall = new() { Stretch = Stretch.UniformToFill };
    private readonly Canvas _layer = new();

    public PreviewStage()
    {
        ClipToBounds = true;
        Children.Add(new Border { Background = Brushes.Black });
        Children.Add(_wall);
        Children.Add(_layer);
        Loaded += (_, _) => { Hub.Wallpaper.BackdropsChanged += Refresh; Hub.Theme.Applied += Layout_; Refresh(); };
        Unloaded += (_, _) => { Hub.Wallpaper.BackdropsChanged -= Refresh; Hub.Theme.Applied -= Layout_; };
        SizeChanged += (_, _) => Layout_();
    }

    /// <summary>Add a glass surface at a relative position (0..1) and size within the stage.</summary>
    public GlassSurface AddGlass(double rx, double ry, double rw, double rh, UIElement? content = null, double radius = -1)
    {
        var g = new GlassSurface { Content = content, Tag = new Rect(rx, ry, rw, rh), ShadowSize = 18 };
        if (radius >= 0) g.CornerRadius = new CornerRadius(radius);
        _layer.Children.Add(g);
        Layout_();
        return g;
    }

    private void Refresh()
    {
        _wall.Source = Hub.Wallpaper.Preview(Monitors.Primary.Device);
        Layout_();
    }

    private void Layout_()
    {
        if (ActualWidth < 2 || ActualHeight < 2) return;
        var blurred = Hub.Wallpaper.Backdrop(Monitors.Primary.Device);
        // The wallpaper image is shown UniformToFill; work out which part of it is visible.
        double imgAspect = blurred is null ? 16 / 9.0 : (double)blurred.PixelWidth / blurred.PixelHeight, stageAspect = ActualWidth / ActualHeight;
        double vx = 0, vy = 0, vw = 1, vh = 1;
        if (imgAspect > stageAspect) { vw = stageAspect / imgAspect; vx = (1 - vw) / 2; } else { vh = imgAspect / stageAspect; vy = (1 - vh) / 2; }
        var refraction = TryFindResource("G.Refraction") as double? ?? 0;
        foreach (var g in _layer.Children.OfType<GlassSurface>())
        {
            var r = (Rect)g.Tag;
            g.Width = r.Width * ActualWidth; g.Height = r.Height * ActualHeight;
            Canvas.SetLeft(g, r.X * ActualWidth); Canvas.SetTop(g, r.Y * ActualHeight);
            if (blurred is null) { g.Backdrop = null; continue; }
            var box = new Rect(vx + r.X * vw, vy + r.Y * vh, r.Width * vw, r.Height * vh);
            box = new Rect(box.X + box.Width * refraction / 2, box.Y + box.Height * refraction / 2, box.Width * (1 - refraction), box.Height * (1 - refraction));
            g.Backdrop = new ImageBrush(blurred) { Viewbox = box, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
        }
    }
}
