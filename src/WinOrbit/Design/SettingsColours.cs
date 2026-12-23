using System.Windows.Media;
using WinOrbit.Wallpaper;

namespace WinOrbit.Design;

/// <summary>
/// The settings window's own colours. A white accent suits the Control Centre, but a page full of white switches no
/// longer shows what is on. So with a colourless accent the settings use the green a phone's switches have, and every
/// row's icon has the colour of its subject.
/// </summary>
internal static class SettingsColours
{
    internal static readonly (string Key, Color Colour)[] Icons =
    [
        ("T.Icon.Blue", Color.FromRgb(0x0A, 0x84, 0xFF)), ("T.Icon.Green", Color.FromRgb(0x30, 0xD1, 0x58)),
        ("T.Icon.Orange", Color.FromRgb(0xFF, 0x9F, 0x0A)), ("T.Icon.Pink", Color.FromRgb(0xFF, 0x37, 0x5F)),
        ("T.Icon.Purple", Color.FromRgb(0xBF, 0x5A, 0xF2)), ("T.Icon.Teal", Color.FromRgb(0x40, 0xC8, 0xE0)),
        ("T.Icon.Yellow", Color.FromRgb(0xFF, 0xD6, 0x0A)), ("T.Icon.Red", Color.FromRgb(0xFF, 0x45, 0x3A))
    ];

    /// <summary>The brush for a row's icon. An icon without a colour of its own keeps the quiet text colour.</summary>
    internal static string Icon(string glyph) => glyph switch
    {
        Glyph.Wifi or Glyph.Bluetooth or Glyph.Ethernet or Glyph.Globe or Glyph.Cloud or Glyph.Folder or Glyph.Download or Glyph.Monitor or Glyph.Launch or Glyph.Link or Glyph.Tiles => "T.Icon.Blue",
        Glyph.Sound or Glyph.Volume or Glyph.Battery or Glyph.Check or Glyph.Shield or Glyph.List or Glyph.Add or Glyph.Undo => "T.Icon.Green",
        Glyph.Clock or Glyph.Stopwatch or Glyph.Usb or Glyph.Keyboard or Glyph.Play => "T.Icon.Orange",
        Glyph.Music or Glyph.Personalize => "T.Icon.Pink",
        Glyph.Moon or Glyph.Color or Glyph.Game or Glyph.Work or Glyph.Profiles or Glyph.Education => "T.Icon.Purple",
        Glyph.Photo or Glyph.Picture or Glyph.Copy or Glyph.Chip or Glyph.Drop or Glyph.Edit or Glyph.View => "T.Icon.Teal",
        Glyph.Brightness or Glyph.Note or Glyph.Home or Glyph.Star => "T.Icon.Yellow",
        Glyph.Calendar or Glyph.Warning or Glyph.Diagnostic => "T.Icon.Red",
        _ => "T.Text2"
    };

    /// <summary>The settings' accent when the chosen one has no colour, or null to use the chosen one.</summary>
    internal static Color? Accent(Color chosen, bool dark, Color tint) => !ColorMath.IsColourless(chosen) ? null
        : ThemeEngine.Readable(dark ? Color.FromRgb(0x30, 0xD1, 0x58) : Color.FromRgb(0x1B, 0x83, 0x3C), dark, tint);
}
