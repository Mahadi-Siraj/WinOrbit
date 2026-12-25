using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>What else can be done with a result: its folder, its path, running it as administrator, forgetting it.</summary>
internal static class ResultActions
{
    /// <param name="Keys">The shortcut, as shown in the menu.</param>
    internal sealed record Extra(string Id, string Label, string Glyph, string Keys, Action Run);

    /// <summary>The file or program behind a result, and what it is started with.</summary>
    internal sealed record Behind(string Path, string Arguments = "");

    /// <summary>Which of them fit. Windows' own Store apps have no file of their own to show.</summary>
    /// <param name="used">Whether the launcher ranks it by how often you opened it.</param>
    internal static IReadOnlyList<string> Fitting(ItemKind kind, string? path, bool used)
    {
        var fit = new List<string>();
        if (kind is ItemKind.App or ItemKind.Recent or ItemKind.Shelf or ItemKind.File && Plain(path))
        {
            if (kind != ItemKind.Shelf) fit.Add("folder");   // Enter does that for the shelf
            fit.Add("path");
            if (kind == ItemKind.App && Path.GetExtension(path!).Equals(".exe", StringComparison.OrdinalIgnoreCase)) fit.Add("admin");
        }
        if (used) fit.Add("forget");
        return fit;
    }

    /// <summary>A whole path on a drive or share, with nothing in it that would end the quotes it is put in.</summary>
    internal static bool Plain(string? path) => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && !path.Contains('"') && !path.StartsWith(@"\\?\", StringComparison.Ordinal);

    /// <summary>Asked for one result at a time, when its menu or a shortcut is used: Windows needs a moment for an app's file.</summary>
    internal static IReadOnlyList<Extra> For(LauncherItem item)
    {
        var used = Hub.Store.Data.LaunchCounts.ContainsKey(item.Key);
        var behind = item.File?.Invoke() ?? (item.AppId is { } id ? LauncherIndex.ProgramOf(id) : null);
        return [.. Fitting(item.Kind, behind?.Path, used).Select(a => a switch
        {
            "folder" => new Extra(a, Lang.T("Open its folder"), Glyph.Folder, "Ctrl+O", () => ShowInFolder(behind!.Path)),
            "path" => new Extra(a, Lang.T("Copy its path"), Glyph.Copy, "Ctrl+Shift+C", () => Copy(behind!.Path)),
            "admin" => new Extra(a, Lang.T("Run as administrator"), Glyph.Lock, "Ctrl+Shift+Enter", () => { LauncherIndex.Used(item); AsAdministrator(behind!); }),
            _ => new Extra(a, Lang.T("Forget how often I open it"), Glyph.Delete, "", () => LauncherIndex.Forget(item)),
        })];
    }

    internal static void ShowInFolder(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) { Hub.Island.Peek(Glyph.Folder, Lang.T("It isn't there any more")); return; }
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try { Process.Start(explorer, $"/select,\"{Path.TrimEndingDirectorySeparator(path)}\"")?.Dispose(); }
        catch (Win32Exception ex) { Log.Warn("Show in folder: " + ex.Message); }
    }

    private static async void Copy(string path)
    {
        var copied = await Capture.CaptureClipboard.CopyAsync(() => Clipboard.SetText(path));
        Hub.Island.Peek(copied ? Glyph.Copy : Glyph.Warning, copied ? Lang.T("Path copied") : Lang.T("The clipboard is busy. Try again."));
    }

    /// <summary>Windows asks first, as it always does; WinOrbit itself stays an ordinary program.</summary>
    private static void AsAdministrator(Behind app)
    {
        try
        {
            Process.Start(new ProcessStartInfo(app.Path, app.Arguments) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(app.Path) ?? "" })?.Dispose();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { }   // "No" in Windows' own question
    }
}
