using System.IO;
using System.Xml;
using WinOrbit.Interop;

namespace WinOrbit.Core;

/// <summary>
/// The Microsoft Store build: the same WinOrbit.exe, installed from an MSIX package (<c>packaging/msix</c>,
/// <c>tools/build-msix.ps1</c>). Windows gives it a package identity, and that changes a few things, all decided here
/// (docs/STORE.md has the whole list):
/// <list type="bullet">
/// <item>Settings and data live in the package's own folder, which Windows deletes on uninstall (<see cref="Paths.Root"/>).
/// The first start copies the installer version's files over (<see cref="ImportInstallerData"/>).</item>
/// <item>"Start with Windows" uses the package's startup task instead of the Run key (<c>WindowsIntegration.Startup</c>).</item>
/// <item>Its opt-in update check asks the Microsoft Store instead of GitHub, and the Store installs updates (<c>Services.Updates.FromStore</c>).</item>
/// <item>Windows may keep its registry writes private to the package (<see cref="CanChangeWindowsSettings"/>).</item>
/// </list>
/// </summary>
public static class AppPackage
{
    private const int ErrorInsufficientBuffer = 122;

    /// <summary>The package family name, or null when this copy wasn't installed from a package (installer, portable or a build).</summary>
    public static string? FamilyName { get; } = ReadFamilyName();

    public static bool Packaged => FamilyName is not null;

    /// <summary>How this copy was installed, for the bug-report summary.</summary>
    public static string Kind => Packaged ? Lang.T("Microsoft Store") : Paths.Portable ? "portable" : "installer";

    private static string? ReadFamilyName()
    {
        try
        {
            uint length = 0;
            if (Native.GetCurrentPackageFamilyName(ref length, null) != ErrorInsufficientBuffer || length == 0) return null;   // 15700: no package
            var name = new char[length];
            return Native.GetCurrentPackageFamilyName(ref length, name) == 0 && length > 1 ? new string(name, 0, (int)length - 1) : null;
        }
        catch { return null; }
    }

    // ----- data folder -----

    /// <summary>The package's own data folder (Windows calls it LocalState). Windows deletes it when the app is uninstalled.</summary>
    internal static string LocalState(string localAppData, string familyName) => Path.Combine(localAppData, "Packages", familyName, "LocalState");

    /// <summary>
    /// The first start of the Store build on a PC that has the installer version: copy that version's settings, themes,
    /// profiles, desktop sets, notes and Windows-settings backup into the Store build's folder, so nothing has to be set up
    /// again. A copy, never a move: the installer version keeps working, and uninstalling either one leaves the other's files.
    /// Runs before the settings load. Returns the number of files copied.
    /// </summary>
    public static int ImportInstallerData()
    {
        var from = Paths.InstallerRoot;
        if (!ShouldImport(Packaged, File.Exists(Paths.Settings), File.Exists(Path.Combine(from, "settings.json")))) return 0;
        var n = 0;
        try
        {
            // The settings last: once they are here, nothing is imported again.
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).OrderBy(f => Path.GetRelativePath(from, f) == "settings.json"))
            {
                var relative = Path.GetRelativePath(from, file);
                if (!Imports(relative)) continue;
                var to = Path.Combine(Paths.Root, relative);
                if (File.Exists(to)) continue;
                try { Directory.CreateDirectory(Path.GetDirectoryName(to)!); CopyPatiently(file, to); n++; }
                catch (Exception ex) { Log.Warn($"Import {relative}: {ex.Message}"); }
            }
            Log.Info($"Copied {n} file(s) from the installer version's folder");
        }
        catch (Exception ex) { Log.Warn("Import from the installer version failed: " + ex.Message); }
        return n;
    }

    /// <summary>The installer version may be saving, or a scanner looking: a file that is held gets most of a second.</summary>
    private static void CopyPatiently(string from, string to)
    {
        for (var wait = 60; ; wait *= 2)
        {
            try { File.Copy(from, to, true); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && wait <= 480) { Thread.Sleep(wait); }
        }
    }

    /// <summary>Only the Store build imports, only into an empty start (no settings of its own yet), and only when there is something to import.</summary>
    internal static bool ShouldImport(bool packaged, bool hasOwnSettings, bool installerHasSettings) => packaged && !hasOwnSettings && installerHasSettings;

    /// <summary>Which files of the installer's folder are copied: everything except logs, half-written, unreadable and set-aside files, and the start-up profile.</summary>
    internal static bool Imports(string relativePath)
    {
        var p = relativePath.Replace('/', '\\');
        if (p.StartsWith("logs\\", StringComparison.OrdinalIgnoreCase)) return false;
        var name = Path.GetFileName(p);
        if (name.Equals(Program.JitProfileName, StringComparison.OrdinalIgnoreCase)) return false;
        var ext = Path.GetExtension(name);
        return !ext.Equals(".tmp", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".corrupt", StringComparison.OrdinalIgnoreCase)
            && !ext.StartsWith(".newer-", StringComparison.OrdinalIgnoreCase);
    }

    // ----- Windows' own settings -----

    private static bool? _canChange;

    /// <summary>
    /// Whether this copy can change Windows' own settings (dark mode, accent colour, taskbar options, night light), which live
    /// under HKEY_CURRENT_USER. Windows keeps a packaged app's registry writes in a private copy that only that app sees, unless
    /// the package turns that off (<c>desktop6:RegistryWriteVirtualization</c> = disabled, which needs the
    /// <c>unvirtualizedResources</c> capability; <c>tools/build-msix.ps1</c> adds both unless told not to). Without it a write
    /// would only fool WinOrbit itself, so those switches open Windows Settings instead.
    /// </summary>
    public static bool CanChangeWindowsSettings => _canChange ??= !Packaged || RegistryWritesReachWindows(ReadManifest());

    /// <summary>What the switches say instead when <see cref="CanChangeWindowsSettings"/> is false.</summary>
    public static string WindowsSettingsNote =>
        Lang.T("This copy of WinOrbit comes from a Microsoft Store package that Windows doesn't let change its own settings, so these open Windows Settings instead. The version from GitHub can change them for you.");

    private static string? ReadManifest()
    {
        try { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppxManifest.xml")); }
        catch { return null; }
    }

    /// <summary>True when the package manifest turns registry write virtualization off; false for a missing or unreadable manifest.</summary>
    internal static bool RegistryWritesReachWindows(string? manifestXml)
    {
        if (string.IsNullOrWhiteSpace(manifestXml)) return false;
        try
        {
            using var reader = XmlReader.Create(new StringReader(manifestXml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "RegistryWriteVirtualization"
                    && reader.NamespaceURI == "http://schemas.microsoft.com/appx/manifest/desktop/windows10/6")
                    return reader.ReadElementContentAsString().Trim().Equals("disabled", StringComparison.OrdinalIgnoreCase);
        }
        catch (XmlException) { }
        return false;
    }

    // ----- start-up -----

    /// <summary>Whether Windows started this copy at sign-in through the package's startup task: the Store build's "--startup".</summary>
    public static bool StartedAtSignIn()
    {
        if (!Packaged) return false;
        try { return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
        catch (Exception ex) { Log.Info("Activation kind unknown: " + ex.Message); return false; }
    }

    /// <summary>Start quietly in the tray: the installer's Run key passes --startup; the Store build's startup task can't pass arguments.</summary>
    internal static bool StartsQuietly(IReadOnlyList<string> args, bool startedAtSignIn) =>
        startedAtSignIn || args.Any(a => a.Equals("--startup", StringComparison.OrdinalIgnoreCase));
}
