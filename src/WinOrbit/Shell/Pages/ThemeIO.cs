using System.IO;
using WinOrbit.Core;
using WinOrbit.Design;
using Microsoft.Win32;

namespace WinOrbit.Shell.Pages;

/// <summary>Theme import/export as plain JSON files (".glasstheme").</summary>
public static class ThemeIO
{
    public static void Export(Theme t)
    {
        var dlg = new SaveFileDialog { Title = Lang.T("Export theme"), FileName = string.Concat(t.Name.Split(Path.GetInvalidFileNameChars())) + ".glasstheme", Filter = Lang.T("WinOrbit theme") + "|*.glasstheme|JSON|*.json" };
        if (dlg.ShowDialog() != true) return;
        var copy = t.Clone();
        copy.BuiltIn = false;
        Json.WriteRequired(dlg.FileName, copy);
    }

    public static Theme? Import()
    {
        var dlg = new OpenFileDialog { Title = Lang.T("Import theme"), Filter = Lang.T("WinOrbit theme") + "|*.glasstheme;*.json" };
        if (dlg.ShowDialog() != true) return null;
        var t = Json.Import<Theme>(dlg.FileName);
        if (t is null || t.Dark is null || t.Light is null) { Dialogs.Message("Not a theme", "That file is not a valid WinOrbit theme."); return null; }
        // Sanitise: clamp every number, never trust imported values blindly.
        foreach (var g in new[] { t.Dark, t.Light })
        {
            g.TintOpacity = Math.Clamp(g.TintOpacity, 0.05, 1); g.Blur = Math.Clamp(g.Blur, 0, 90); g.BackdropSaturation = Math.Clamp(g.BackdropSaturation, 0.5, 2);
            g.BorderIntensity = Math.Clamp(g.BorderIntensity, 0, 1.2); g.HighlightIntensity = Math.Clamp(g.HighlightIntensity, 0, 1.2); g.Glow = Math.Clamp(g.Glow, 0, 1);
            g.ShadowIntensity = Math.Clamp(g.ShadowIntensity, 0, 1); g.Refraction = Math.Clamp(g.Refraction, 0, 0.2); g.Liquid = Math.Clamp(g.Liquid, 0, 1);
        }
        t.CornerRadius = Math.Clamp(t.CornerRadius, 0, 36); t.FontScale = Math.Clamp(t.FontScale, 0.85, 1.3); t.Animation = Math.Clamp(t.Animation, 0, 1.5);
        t.Gradient ??= new GradientDef();
        return Hub.Theme.SaveAsNew(t, string.IsNullOrWhiteSpace(t.Name) ? Lang.T("Imported theme") : t.Name);
    }
}
