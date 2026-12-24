using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Wallpaper;

namespace WinOrbit.Design;

/// <summary>
/// What a thing on the island is about has its own colour: the sound level is green, a timer orange, a download blue.
/// Before, they all took the accent, so a white accent (often picked from the wallpaper) made every one of them white.
/// </summary>
internal static class SubjectColours
{
    internal sealed record Subject(string Id, string Name, string Where, string Glyph, Color Colour)
    {
        internal string Key => "T.Own." + Id;
    }

    /// <summary>In the settings: "take the accent", rather than a colour.</summary>
    internal const string FollowAccent = "accent";

    internal static readonly Subject[] All =
    [
        new("sound", "Sound", "The volume bar and its messages", Glyph.Volume, Color.FromRgb(0x30, 0xD1, 0x58)),
        new("brightness", "Brightness", "The brightness bar", Glyph.Brightness, Color.FromRgb(0xFF, 0xD6, 0x0A)),
        new("music", "Music", "The note and the lyric line, when the cover has no colour", Glyph.Music, Color.FromRgb(0xFF, 0x37, 0x5F)),
        new("timer", "Timer and focus", "The countdown and its ring", Glyph.Stopwatch, Color.FromRgb(0xFF, 0x9F, 0x0A)),
        new("download", "Downloads", "The arrow and its ring", Glyph.Download, Color.FromRgb(0x0A, 0x84, 0xFF)),
        new("files", "File shelf", "Files and the drop area", Glyph.Folder, Color.FromRgb(0x40, 0xC8, 0xE0)),
        new("calendar", "Calendar", "The name of the day", Glyph.Calendar, Color.FromRgb(0xFF, 0x45, 0x3A)),
        new("study", "Study", "Time for study on your day", Glyph.Education, Color.FromRgb(0x9D, 0x8C, 0xFF)),
        new("work", "Work", "Time for work on your day", Glyph.Work, Color.FromRgb(0x3D, 0xDC, 0x97)),
        new("business", "Business", "Time for business on your day", Glyph.Diagnostic, Color.FromRgb(0xFF, 0x7A, 0x93)),
        new("water", "Water", "The glass and its drops", Glyph.Drop, Color.FromRgb(0x4C, 0xC2, 0xFF)),
        new("ai", "AI chat and usage", "The sparkle and the bars", Glyph.Chip, Color.FromRgb(0xBF, 0x5A, 0xF2)),
    ];

    /// <summary>The colour someone chose, else the subject's own, else (own colours off) an accent that has a colour.</summary>
    internal static Color Pick(string? chosen, Color own, Color accent, bool colourful)
    {
        if (chosen == FollowAccent) return accent;
        if (!string.IsNullOrWhiteSpace(chosen) && ColorMath.Parse(chosen, Colors.Transparent) is { A: 255 } c) return c;
        return colourful || ColorMath.IsColourless(accent) ? own : accent;
    }

    /// <summary>The brush for a short message on the island, from the icon it shows.</summary>
    internal static string KeyFor(string glyph) => glyph switch
    {
        Glyph.Volume or Glyph.Mute => "T.Own.sound",
        Glyph.Brightness => "T.Own.brightness",
        Glyph.Music => "T.Own.music",
        Glyph.Clock or Glyph.Stopwatch => "T.Own.timer",
        Glyph.Download => "T.Own.download",
        Glyph.Folder => "T.Own.files",
        Glyph.Calendar => "T.Own.calendar",
        Glyph.Check => "T.Good",
        Glyph.Warning => "T.Warn",
        _ => "T.Accent"
    };

    /// <summary>The control's fill: the accent, unless someone chose a colour for this subject (Master mode).</summary>
    internal static string ControlKey(GeneralSettings s, string id) => s.SubjectColours.ContainsKey(id) ? "T.Own." + id : "T.Accent";

    /// <summary>Keeps the choice; null goes back to automatic.</summary>
    internal static void Choose(GeneralSettings s, string id, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) s.SubjectColours.Remove(id); else s.SubjectColours[id] = value;
    }
}
