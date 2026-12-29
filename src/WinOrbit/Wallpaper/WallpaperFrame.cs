
namespace WinOrbit.Wallpaper;

public enum WallpaperFit { Center = 0, Tile = 1, Stretch = 2, Fit = 3, Fill = 4, Span = 5 }

/// <summary>A decoded, downscaled copy of one wallpaper image.</summary>
public sealed class WallpaperFrame
{
    public string Path = "";
    public byte[] Pixels = Array.Empty<byte>();   // BGRA
    public int Width, Height;                     // decoded size
    public int SourceWidth, SourceHeight;         // original image size
    public int Left, Top;                         // live captures: virtual-screen position of the captured layer
    public bool IsLive => Path == "live:";
}
